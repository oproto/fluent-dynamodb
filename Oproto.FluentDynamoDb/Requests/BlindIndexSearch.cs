using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Requests;

/// <summary>
/// One blind index equality of a search, as the expression translator recorded it on the builder (specification 5.6). The
/// translator is synchronous and the hasher is not, so the translator writes a placeholder parameter and this record; the
/// terminal hashes the text for its own call.
/// </summary>
/// <remarks>
/// The record is the builder's canonical state. A terminal never replaces the placeholder in the builder, and never removes or
/// edits a record, so a builder can run again, also under another ambient tenant id. The text lives as long as the builder,
/// like the closure of the lambda it came from, and it is never logged or put into an exception.
/// </remarks>
internal sealed class BlindIndexSearchPredicate
{
    internal BlindIndexSearchPredicate(
        string parameterName,
        BlindIndexMetadata index,
        string? sourceAttributeName,
        string searchText,
        string normalizedSearchText)
    {
        ParameterName = parameterName;
        Index = index;
        SourceAttributeName = sourceAttributeName;
        SearchText = searchText;
        NormalizedSearchText = normalizedSearchText;
    }

    /// <summary>The placeholder parameter (<c>:p3</c>) that the expression compares the index attribute with.</summary>
    internal string ParameterName { get; }

    /// <summary>The declaration of the index: label, provider, key version, normalization and bits.</summary>
    internal BlindIndexMetadata Index { get; }

    /// <summary>The DynamoDB attribute name of the source property, or <c>null</c> when it is not known.</summary>
    internal string? SourceAttributeName { get; }

    /// <summary>The search text as the caller wrote it.</summary>
    internal string SearchText { get; }

    /// <summary>The search text after the normalization of the index (never empty).</summary>
    internal string NormalizedSearchText { get; }
}

/// <summary>What the re-check compares: the index to read the hydrated source text of, how to normalize it, and the text.</summary>
internal sealed record BlindIndexRecheck(string IndexAttributeName, BlindIndexNormalization Normalization, string NormalizedSearchText);

/// <summary>
/// The result of hashing the search texts of one terminal call: the stored text of each placeholder and the records that the
/// re-check of the same call uses. It is request-local: a terminal creates it at the start of a call and drops it when the call
/// returns, so a reused builder never carries a hash from an earlier call or another tenant (review finding BI-R4-002).
/// </summary>
internal sealed class ResolvedBlindIndexSearch
{
    private readonly Dictionary<string, string> _storedTexts;
    private readonly List<(string AttributeName, string StoredText)> _sent;

    internal ResolvedBlindIndexSearch(
        Dictionary<string, string> storedTexts,
        List<(string AttributeName, string StoredText)> sent,
        List<BlindIndexRecheck> rechecks)
    {
        _storedTexts = storedTexts;
        _sent = sent;
        Rechecks = rechecks;
    }

    /// <summary>The re-check records of this call, one per predicate.</summary>
    internal IReadOnlyList<BlindIndexRecheck> Rechecks { get; }

    /// <summary>The attribute names of the indexes that this call searches.</summary>
    internal IEnumerable<string> IndexAttributeNames => Rechecks.Select(r => r.IndexAttributeName).Distinct(StringComparer.Ordinal);

    /// <summary>
    /// Copies the values of a request and replaces each placeholder by its stored text. The builder's own dictionary is not changed.
    /// </summary>
    internal Dictionary<string, AttributeValue> Substitute(Dictionary<string, AttributeValue> values)
    {
        var copy = new Dictionary<string, AttributeValue>(values);
        foreach (var (parameter, stored) in _storedTexts)
        {
            copy[parameter] = new AttributeValue { S = stored };
        }
        return copy;
    }

    /// <summary>Tells the error boundary which stored texts this call sends, so that it can recognize them in an exception.</summary>
    internal void RecordSentTags(BlindIndexErrorScope? scope)
    {
        if (scope is null)
        {
            return;
        }

        foreach (var (attributeName, storedText) in _sent)
        {
            scope.RecordSentTag(storedText, attributeName);
        }
    }

    /// <summary>
    /// The re-check of the specification (5.7): the hydrated item matches when, for every record, its source text normalized with
    /// the normalization of that index equals the normalized search text. An item whose source is <c>null</c>, or empty after
    /// normalization, is not a match. The comparison is ordinal and makes no call to a hasher.
    /// </summary>
    /// <exception cref="InvalidOperationException">The item does not implement <see cref="IBlindIndexSource"/> (fail closed).</exception>
    internal bool Matches(object item)
    {
        if (item is not IBlindIndexSource source)
        {
            throw new InvalidOperationException(
                $"The type '{item.GetType().Name}' cannot be checked against a blind index search: it does not implement IBlindIndexSource. " +
                "The search is not answered, because its result could not be verified.");
        }

        foreach (var record in Rechecks)
        {
            string? text;
            try
            {
                text = source.GetBlindIndexSourceText(record.IndexAttributeName);
            }
            catch (ArgumentException)
            {
                throw new InvalidOperationException(
                    $"The type '{item.GetType().Name}' has no blind index '{record.IndexAttributeName}'. The search is not answered, because its result could not be verified.");
            }

            string? normalized;
            try
            {
                normalized = BlindIndexAlgorithm.Normalize(text, record.Normalization);
            }
            catch (BlindIndexException)
            {
                // A stored source that is not valid Unicode cannot have been written by this library, so it is not a match
                return false;
            }

            if (normalized is null || !string.Equals(normalized, record.NormalizedSearchText, StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
    }
}

/// <summary>The helpers that the Query and Scan terminals share for a search by a blind index.</summary>
internal static class BlindIndexSearch
{
    /// <summary>Whether the builder's expressions hold at least one blind index equality.</summary>
    internal static bool HasPredicates(AttributeValueInternal values) => values.BlindIndexPredicates.Count > 0;

    /// <summary>
    /// Builds the exception of a terminal that cannot answer a blind index search. The message names the terminal and the reason
    /// and never holds a value.
    /// </summary>
    internal static InvalidOperationException Unsupported(string terminal, string reason) =>
        new($"{terminal} cannot be used with a blind index search: {reason} " +
            "Only ToListAsync() of an entity, or of a projection that lists the source property of the index, can answer a blind index " +
            "search, because only it checks every returned item against the decrypted value.");

    /// <summary>
    /// Creates the error boundary of a search terminal: the scope of the entity type (when it declares a blind index) plus the
    /// index attribute names of the search itself. A builder typed on a projection has no index property in its metadata, so its
    /// scope would otherwise be empty and the sent text would not be recognized in a failure.
    /// </summary>
    internal static BlindIndexErrorScope? CreateScope<T>(ResolvedBlindIndexSearch? resolved)
        where T : IEntityMetadataProvider
    {
        BlindIndexErrorScope? scope = null;
        BlindIndexErrorScope.Add<T>(ref scope);
        if (resolved is not null)
        {
            BlindIndexErrorScope.Add(ref scope, resolved.IndexAttributeNames);
        }
        return scope;
    }

    /// <summary>
    /// Hashes the search texts of one terminal call. The ambient tenant id is read now, not when the lambda was written, and
    /// one hash is computed per predicate with the provider and the key version of its own index.
    /// </summary>
    /// <returns>The request-local result, or <c>null</c> when the builder holds no blind index equality.</returns>
    internal static async Task<ResolvedBlindIndexSearch?> ResolveAsync(
        AttributeValueInternal values,
        FluentDynamoDbOptions options,
        CancellationToken cancellationToken)
    {
        var predicates = values.BlindIndexPredicates;
        if (predicates.Count == 0)
        {
            return null;
        }

        var stored = new Dictionary<string, string>(predicates.Count, StringComparer.Ordinal);
        var sent = new List<(string AttributeName, string StoredText)>(predicates.Count);
        var rechecks = new List<BlindIndexRecheck>(predicates.Count);
        foreach (var predicate in predicates)
        {
            var index = predicate.Index;
            var text = await BlindIndexWriteSupport.ComputeStoredValueAsync(
                options, index.Label, index.ProviderName, index.KeyVersion, index.Normalization, index.Bits,
                predicate.SearchText, cancellationToken).ConfigureAwait(false);
            if (text is null)
            {
                // The translator checked that the text is not empty after normalization, so this does not happen
                throw new BlindIndexException($"The blind index '{index.Label}' has no value for the search text.");
            }

            stored[predicate.ParameterName] = text;
            sent.Add((index.Label, text));
            rechecks.Add(new BlindIndexRecheck(index.Label, index.Normalization, predicate.NormalizedSearchText));
        }
        return new ResolvedBlindIndexSearch(stored, sent, rechecks);
    }

    /// <summary>Logs how many items of a page the re-check dropped: the index attribute names and the counts, never a value.</summary>
    internal static void LogDropped(IDynamoDbLogger? logger, ResolvedBlindIndexSearch resolved, int returned, int dropped)
    {
        if (logger?.IsEnabled(LogLevel.Debug) != true)
        {
            return;
        }

        logger.LogDebug(
            LogEventIds.OperationComplete,
            "Blind index search on {IndexAttributes}: the re-check kept {Kept} of {Returned} returned items and dropped {Dropped}",
            string.Join(",", resolved.IndexAttributeNames), returned - dropped, returned, dropped);
    }

    /// <summary>Rejects a terminal that cannot answer a blind index search of a query, before anything is sent.</summary>
    internal static void RejectQuery<T>(QueryRequestBuilder<T> builder, string terminal, bool listOfEntities)
        where T : class, IReadOnlyEntity
    {
        if (!builder.HasBlindIndexSearch)
        {
            return;
        }
        if (!listOfEntities)
        {
            throw Unsupported(terminal, "its result is assembled from items that the search filter removes.");
        }
        RejectResultShape(builder.IsCountQuery, builder.HasManualProjection);
        EnsureIndexProjectsSource(T.GetEntityMetadata(), builder.RequestIndexName, builder.GetAttributeValueHelper().BlindIndexPredicates, terminal);
    }

    /// <summary>Rejects a terminal that cannot answer a blind index search of a scan, before anything is sent.</summary>
    internal static void RejectScan<T>(ScanRequestBuilder<T> builder, string terminal, bool listOfEntities)
        where T : class, IReadOnlyEntity
    {
        if (!builder.HasBlindIndexSearch)
        {
            return;
        }
        if (!listOfEntities)
        {
            throw Unsupported(terminal, "its result is assembled from items that the search filter removes.");
        }
        RejectResultShape(builder.IsCountScan, builder.HasManualProjection);
        EnsureIndexProjectsSource(T.GetEntityMetadata(), builder.RequestIndexName, builder.GetAttributeValueHelper().BlindIndexPredicates, terminal);
    }

    private static void RejectResultShape(bool isCount, bool hasManualProjection)
    {
        if (isCount)
        {
            throw Unsupported("Count()", "a count returns no items, so nothing can be checked against the decrypted value.");
        }
        if (hasManualProjection)
        {
            throw Unsupported("WithProjection()", "a projection that the caller wrote may not hold the source property that the re-check reads.");
        }
    }

    /// <summary>
    /// The preflight of a projection terminal (specification 5.7), before anything is sent: the result type must list the source
    /// property of every searched index in its static <c>ProjectedAttributeNames</c>, and must be able to give its text to the
    /// re-check. No generic constraint is added and nothing is called on the result type.
    /// </summary>
    internal static void RejectProjection<TEntity, TResult>(QueryRequestBuilder<TEntity> builder, string terminal)
        where TEntity : class, IReadOnlyEntity
        where TResult : class, IProjectionModel<TResult>
    {
        if (!builder.HasBlindIndexSearch)
        {
            return;
        }
        RejectResultShape(builder.IsCountQuery, builder.HasManualProjection);
        var predicates = builder.GetAttributeValueHelper().BlindIndexPredicates;
        var listed = TResult.ProjectedAttributeNames;
        foreach (var predicate in predicates)
        {
            if (predicate.SourceAttributeName is null || !listed.Contains(predicate.SourceAttributeName, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    $"{terminal} cannot answer this blind index search: the projection '{typeof(TResult).Name}' does not list the source property " +
                    $"'{predicate.Index.SourcePropertyName}' of the index '{predicate.Index.Label}', so the returned items cannot be checked against the " +
                    $"decrypted value. Add '{predicate.Index.SourcePropertyName}' to the projection, or search with ToListAsync() of the entity.");
            }
        }
        if (!typeof(IBlindIndexSource).IsAssignableFrom(typeof(TResult)))
        {
            throw new InvalidOperationException(
                $"{terminal} cannot answer this blind index search: the projection '{typeof(TResult).Name}' cannot give the text of its source to the " +
                "re-check (it does not implement IBlindIndexSource), so the returned items cannot be checked against the decrypted value.");
        }
        EnsureIndexProjectsSource(TEntity.GetEntityMetadata(), builder.RequestIndexName, predicates, terminal);
    }

    /// <summary>
    /// The run-time counterpart of the build error BIDX010: a search through an index whose projection leaves out the source
    /// property cannot be re-checked, because the returned items do not carry it. The build reports the rule for the index that
    /// the blind index property keys; this check also covers another index that a filter search names with <c>UsingIndex</c>.
    /// Nothing is checked when the metadata does not describe the index.
    /// </summary>
    internal static void EnsureIndexProjectsSource(
        EntityMetadata? metadata,
        string? indexName,
        IReadOnlyList<BlindIndexSearchPredicate> predicates,
        string terminal)
    {
        if (string.IsNullOrEmpty(indexName) || metadata?.Indexes is null)
        {
            return;
        }

        var index = metadata.Indexes.FirstOrDefault(i => string.Equals(i.IndexName, indexName, StringComparison.OrdinalIgnoreCase));
        if (index is null)
        {
            return;
        }

        foreach (var predicate in predicates)
        {
            var projectsSource = index.ProjectionType switch
            {
                ProjectionType.KeysOnly => false,
                ProjectionType.Include => predicate.SourceAttributeName is not null &&
                                          index.ProjectedProperties.Contains(predicate.SourceAttributeName, StringComparer.Ordinal),
                _ => true,
            };
            if (!projectsSource)
            {
                throw new InvalidOperationException(
                    $"{terminal} cannot answer this blind index search: the index '{index.IndexName}' does not project the source property " +
                    $"'{predicate.Index.SourcePropertyName}' of the blind index '{predicate.Index.Label}', so the returned items cannot be checked " +
                    "against the decrypted value. Query an index with ProjectionType.All, or with the source property in ProjectedProperties.");
            }
        }
    }

    /// <summary>
    /// Sends a query. The failure of an entity that has a blind index goes through the error boundary of 5.11: the failure is logged
    /// without its message, the item maps lose the declared index attributes, and an exception that holds a sent tag is replaced.
    /// </summary>
    internal static async Task<QueryResponse> SendQueryAsync<T>(
        QueryRequestBuilder<T> builder,
        QueryRequest request,
        BlindIndexErrorScope? scope,
        CancellationToken cancellationToken)
        where T : class, IReadOnlyEntity
    {
        if (scope is null)
        {
            return await builder.GetDynamoDbClient().QueryAsync(request, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return await builder.GetDynamoDbClient().QueryAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            scope.LogFailure(builder.GetOptions().Logger, "Query", request.TableName, failure);
            var replacement = failure is OperationCanceledException ? null : scope.Process(failure, "Query");
            if (replacement != null)
            {
                throw replacement;
            }
            throw;
        }
    }

    /// <summary>Sends a scan through the same boundary as <see cref="SendQueryAsync{T}"/>.</summary>
    internal static async Task<ScanResponse> SendScanAsync<T>(
        ScanRequestBuilder<T> builder,
        ScanRequest request,
        BlindIndexErrorScope? scope,
        CancellationToken cancellationToken)
        where T : class, IReadOnlyEntity
    {
        if (scope is null)
        {
            return await builder.GetDynamoDbClient().ScanAsync(request, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return await builder.GetDynamoDbClient().ScanAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            scope.LogFailure(builder.GetOptions().Logger, "Scan", request.TableName, failure);
            var replacement = failure is OperationCanceledException ? null : scope.Process(failure, "Scan");
            if (replacement != null)
            {
                throw replacement;
            }
            throw;
        }
    }
}
