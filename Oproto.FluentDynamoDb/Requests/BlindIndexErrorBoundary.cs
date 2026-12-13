using System.Collections;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Requests;

/// <summary>
/// The error boundary of a write operation on an entity that has a blind index (specification, 5.11). It records the stored
/// index texts that the operation sent, and when the SDK call fails it
/// (1) removes the declared blind index attributes from the item maps that the SDK exception carries
/// (<see cref="ConditionalCheckFailedException.Item"/> and <see cref="CancellationReason.Item"/>), in place,
/// (2) replaces the exception by a <see cref="BlindIndexException"/> when its text or a remaining item value holds a sent tag.
/// </summary>
/// <remarks>
/// The scope is <c>null</c> for an operation on entities without a blind index, so those operations keep their code path, their
/// log lines and the exception object that the SDK threw. The library never writes a stored tag into a message or a log line.
/// A tag is recognized by its content only when it has at least 16 hex digits: without a version prefix a shorter tag is a bare
/// run of hex digits that would match unrelated text. The declared attribute names are removed from item maps in every case.
/// </remarks>
internal sealed class BlindIndexErrorScope
{
    internal const int MinRecognizableTagLength = 16;
    private const int MaxDepth = 16;

    private readonly HashSet<string> _indexAttributeNames = new(StringComparer.Ordinal);
    // sent tag text (compared ignoring case) -> the index attribute it was sent under
    private readonly Dictionary<string, string> _sentTags = new(StringComparer.OrdinalIgnoreCase);

    private BlindIndexErrorScope()
    {
    }

    /// <summary>Gets the names of the blind index attributes that the operation knows (every entity type of the operation).</summary>
    internal IReadOnlyCollection<string> IndexAttributeNames => _indexAttributeNames;

    /// <summary>Creates a scope for an entity type, or returns <c>null</c> when the entity declares no blind index.</summary>
    internal static BlindIndexErrorScope? Create<TEntity>() where TEntity : IEntityMetadataProvider
    {
        BlindIndexErrorScope? scope = null;
        Add<TEntity>(ref scope);
        return scope;
    }

    /// <summary>Adds the blind index attribute names of an entity type to the scope, creating the scope when the type has any.</summary>
    internal static void Add<TEntity>(ref BlindIndexErrorScope? scope) where TEntity : IEntityMetadataProvider
    {
        var names = BlindIndexEntityInfo<TEntity>.IndexAttributeNames;
        if (names.Length == 0)
        {
            return;
        }

        scope ??= new BlindIndexErrorScope();
        foreach (var name in names)
        {
            scope._indexAttributeNames.Add(name);
        }
    }

    /// <summary>
    /// Adds blind index attribute names that the operation itself names (a search typed on a projection, whose own metadata does not
    /// list the index property), creating the scope when it does not exist yet.
    /// </summary>
    internal static void Add(ref BlindIndexErrorScope? scope, IEnumerable<string> attributeNames)
    {
        foreach (var name in attributeNames)
        {
            scope ??= new BlindIndexErrorScope();
            scope._indexAttributeNames.Add(name);
        }
    }

    /// <summary>
    /// Records the stored texts that an item carries under a declared index attribute name. A raw item that the caller built
    /// is read the same way as the item of the mapper.
    /// </summary>
    internal void RecordSentTags(IReadOnlyDictionary<string, AttributeValue>? item)
    {
        if (item is null)
        {
            return;
        }

        foreach (var name in _indexAttributeNames)
        {
            if (item.TryGetValue(name, out var value) && IsRecognizableTag(value?.S))
            {
                _sentTags[value!.S] = name;
            }
        }
    }

    /// <summary>Records one stored text that the operation sent under an index attribute (an update resolves its tags at execution).</summary>
    internal void RecordSentTag(string? text, string attributeName)
    {
        if (IsRecognizableTag(text))
        {
            _sentTags[text!] = attributeName;
        }
    }

    internal static bool IsRecognizableTag(string? text)
    {
        if (text is null || text.Length < MinRecognizableTagLength)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F'))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Handles a failure of the SDK call. Removes the declared index attributes from the item maps of the exception tree in
    /// place, and returns the exception that replaces it when a sent tag remains in its text or in an item value.
    /// </summary>
    /// <returns><c>null</c> when the caller rethrows the original exception (<c>throw;</c>), otherwise the replacement to throw.</returns>
    internal Exception? Process(Exception exception, string operation)
    {
        var hit = Inspect(exception);
        if (hit is null)
        {
            return null;
        }

        var cause = exception.GetType().Name;
        var detail = exception is AmazonServiceException service
            ? $": {cause}, error code {service.ErrorCode}, status {(int)service.StatusCode}"
            : $": {cause}";
        return new BlindIndexException($"DynamoDB {operation} failed for index '{hit}'{detail}");
    }

    /// <summary>
    /// Logs a failure without the exception object and without its message: the operation, the table, the index attributes, the
    /// cause type and, for an SDK service exception, the error code and the status.
    /// </summary>
    internal void LogFailure(IDynamoDbLogger? logger, string operation, string? table, Exception exception)
    {
        if (logger is null)
        {
            return;
        }

        var errorCode = "n/a";
        var status = "n/a";
        if (exception is AmazonServiceException service)
        {
            errorCode = service.ErrorCode ?? "n/a";
            status = ((int)service.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        logger.LogError(
            LogEventIds.DynamoDbOperationError,
            "{Operation} failed on table {TableName} (blind index attributes: {IndexAttributes}): {CauseType}, error code {ErrorCode}, status {Status}",
            operation, table ?? "Unknown", string.Join(",", _indexAttributeNames), exception.GetType().Name, errorCode, status);
    }

    // ---- the exception tree ------------------------------------------------------------------------------------------------

    private string? Inspect(Exception root)
    {
        var stack = new Stack<(Exception Exception, int Depth)>();
        stack.Push((root, 0));
        string? hit = null;
        while (stack.Count > 0)
        {
            var (current, depth) = stack.Pop();
            hit ??= InspectNode(current);

            if (depth >= MaxDepth)
            {
                continue;
            }
            if (current.InnerException is { } inner)
            {
                stack.Push((inner, depth + 1));
            }
            if (current is AggregateException aggregate)
            {
                foreach (var member in aggregate.InnerExceptions)
                {
                    stack.Push((member, depth + 1));
                }
            }
        }
        return hit;
    }

    private string? InspectNode(Exception node)
    {
        // The item maps first: they are redacted in place whatever the text says.
        string? hit = null;
        switch (node)
        {
            case ConditionalCheckFailedException conditional:
                hit = RedactAndVerify(conditional.Item);
                break;
            case TransactionCanceledException canceled when canceled.CancellationReasons is { } reasons:
                foreach (var reason in reasons)
                {
                    hit ??= RedactAndVerify(reason?.Item);
                }
                break;
        }

        return hit ?? FindTagInText(node);
    }

    private string? RedactAndVerify(Dictionary<string, AttributeValue>? item)
    {
        if (item is null)
        {
            return null;
        }

        foreach (var name in _indexAttributeNames)
        {
            item.Remove(name);
        }

        if (_sentTags.Count == 0)
        {
            return null;
        }

        foreach (var value in item.Values)
        {
            var hit = FindTagInValue(value, 0);
            if (hit is not null)
            {
                return hit;
            }
        }
        return null;
    }

    private string? FindTagInValue(AttributeValue? value, int depth)
    {
        if (value is null || depth > MaxDepth)
        {
            return null;
        }

        var hit = FindTagInString(value.S);
        if (hit is not null)
        {
            return hit;
        }

        if (value.SS is { } set)
        {
            foreach (var text in set)
            {
                hit = FindTagInString(text);
                if (hit is not null)
                {
                    return hit;
                }
            }
        }

        if (value.L is { } list)
        {
            foreach (var element in list)
            {
                hit = FindTagInValue(element, depth + 1);
                if (hit is not null)
                {
                    return hit;
                }
            }
        }

        if (value.M is { } map)
        {
            foreach (var element in map.Values)
            {
                hit = FindTagInValue(element, depth + 1);
                if (hit is not null)
                {
                    return hit;
                }
            }
        }
        return null;
    }

    private string? FindTagInText(Exception node)
    {
        if (_sentTags.Count == 0)
        {
            return null;
        }

        try
        {
            var hit = FindTagInString(node.Message) ?? FindTagInString(node.ToString());
            if (hit is not null)
            {
                return hit;
            }

            foreach (DictionaryEntry entry in node.Data)
            {
                hit = FindTagInString(entry.Key?.ToString()) ?? FindTagInString(entry.Value?.ToString());
                if (hit is not null)
                {
                    return hit;
                }
            }
            return null;
        }
        catch
        {
            // Text that cannot be read cannot be shown to be free of a tag: replace the exception.
            return _indexAttributeNames.First();
        }
    }

    private string? FindTagInString(string? text)
    {
        if (string.IsNullOrEmpty(text) || _sentTags.Count == 0)
        {
            return null;
        }

        foreach (var (tag, attribute) in _sentTags)
        {
            if (text.Contains(tag, StringComparison.OrdinalIgnoreCase))
            {
                return attribute;
            }
        }
        return null;
    }
}
