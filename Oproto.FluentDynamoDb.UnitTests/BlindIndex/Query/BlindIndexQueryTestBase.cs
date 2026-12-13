using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

/// <summary>
/// A copy of what one Query or Scan request carried when the client received it. The builder reuses its request object, so
/// the test reads the copy and not the object.
/// </summary>
public sealed record SentSearch(
    string? TableName,
    string? IndexName,
    string? KeyCondition,
    string? Filter,
    string? Projection,
    int? Limit,
    Dictionary<string, string> Names,
    Dictionary<string, string?> Values,
    string? StartKeyPk = null)
{
    /// <summary>The attribute names that the expression refers to, in the order of the placeholders.</summary>
    public IEnumerable<string> AttributeNames => Names.Values;
}

/// <summary>
/// The substitute client of the blind index search tests. It records every Query and Scan request, answers from a list of
/// stored items, and can store items through the real write path (so the ciphertext and the index text are the ones that a
/// <c>Put</c> writes, under the ambient tenant of the moment).
/// </summary>
public abstract class BlindIndexQueryTestBase : BlindIndexWriteTestBase
{
    protected List<SentSearch> Searches { get; } = new();
    protected int SearchCount => Searches.Count;

    /// <summary>The items that the next Query or Scan returns, in order (every call returns all of them).</summary>
    protected new List<Dictionary<string, AttributeValue>> Stored { get; } = new();

    /// <summary>The <c>LastEvaluatedKey</c> that the next search returns, or <c>null</c>.</summary>
    protected Dictionary<string, AttributeValue>? NextLastEvaluatedKey { get; set; }

    /// <summary>The count that the server reports: <c>null</c> means the number of returned items.</summary>
    protected int? ServerCount { get; set; }

    protected BlindIndexQueryTestBase()
    {
        Client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var request = call.Arg<QueryRequest>();
            Searches.Add(Snapshot(request.TableName, request.IndexName, request.KeyConditionExpression, request.FilterExpression,
                request.ProjectionExpression, request.Limit, request.ExpressionAttributeNames, request.ExpressionAttributeValues,
                request.ExclusiveStartKey));
            return Task.FromResult(new QueryResponse
            {
                Items = Stored.Select(Clone).ToList(),
                Count = ServerCount ?? Stored.Count,
                ScannedCount = Stored.Count,
                LastEvaluatedKey = NextLastEvaluatedKey,
            });
        });
        Client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var request = call.Arg<ScanRequest>();
            Searches.Add(Snapshot(request.TableName, request.IndexName, null, request.FilterExpression,
                request.ProjectionExpression, request.Limit, request.ExpressionAttributeNames, request.ExpressionAttributeValues,
                request.ExclusiveStartKey));
            return Task.FromResult(new ScanResponse
            {
                Items = Stored.Select(Clone).ToList(),
                Count = ServerCount ?? Stored.Count,
                ScannedCount = Stored.Count,
                LastEvaluatedKey = NextLastEvaluatedKey,
            });
        });
    }

    private static SentSearch Snapshot(
        string? table, string? index, string? keyCondition, string? filter, string? projection, int? limit,
        Dictionary<string, string>? names, Dictionary<string, AttributeValue>? values,
        Dictionary<string, AttributeValue>? startKey) =>
        new(table, index, keyCondition, filter, projection, limit,
            names == null ? new() : new Dictionary<string, string>(names),
            values == null ? new() : values.ToDictionary(p => p.Key, p => p.Value?.S),
            startKey != null && startKey.TryGetValue("pk", out var pk) ? pk.S : null);

    /// <summary>A deep enough copy: a test changes the attributes of a stored item without changing the original.</summary>
    protected static Dictionary<string, AttributeValue> Clone(Dictionary<string, AttributeValue> item) =>
        item.ToDictionary(p => p.Key, p => new AttributeValue
        {
            S = p.Value.S,
            N = p.Value.N,
            B = p.Value.B == null ? null : new MemoryStream(p.Value.B.ToArray()),
            NULL = p.Value.NULL,
        });

    /// <summary>The item that a <c>PutItem</c> of the entity would store, written by the real mapper under the ambient tenant.</summary>
    protected async Task<Dictionary<string, AttributeValue>> StoredItemAsync(Func<Task> put)
    {
        Puts.Clear();
        await put().ConfigureAwait(false);
        Puts.Should().ContainSingle();
        return Clone(Puts[0].Item);
    }

    /// <summary>The value of the placeholder that an expression compares the attribute <paramref name="attribute"/> with.</summary>
    protected static string? ValueSentFor(SentSearch search, string attribute)
    {
        var placeholder = search.Names.Single(n => n.Value == attribute).Key;
        var expression = string.Join(" ", new[] { search.KeyCondition, search.Filter }.Where(e => e != null));
        var index = expression.IndexOf(placeholder + " = ", StringComparison.Ordinal);
        index.Should().BeGreaterThanOrEqualTo(0, $"the expression compares {attribute} with a value: {expression}");
        var rest = expression[(index + placeholder.Length + 3)..];
        var end = rest.IndexOfAny(new[] { ' ', ')' });
        var valueName = end < 0 ? rest : rest[..end];
        return search.Values[valueName];
    }

    protected static string? AttributeText(Dictionary<string, AttributeValue> item, string attribute) =>
        item.TryGetValue(attribute, out var value) ? value.S : null;

    protected static async Task<Exception> Capture(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new Xunit.Sdk.XunitException("The call was expected to throw.");
    }
}
