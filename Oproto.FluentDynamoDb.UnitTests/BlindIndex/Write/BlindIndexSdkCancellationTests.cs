using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// BI4-007. The cancellation convention of the write paths of an entity with a blind index, the same in every path: a
/// cancellation of the DynamoDB call is logged once at Error level through the safe logger line (operation, table, index
/// attributes, exception type), exactly as the write builders of the library log every failure of the call, and it
/// propagates as the same exception object, never replaced and never wrapped. The typed terminals wrap other failures in a
/// <see cref="Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException"/> and let a cancellation through, as they do for an
/// entity without a blind index.
/// The cancellation message holds a marker with characters outside 0-9a-f and the sent stored text of the item. Neither may
/// reach a log call, and the log call never receives the exception object.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexSdkCancellationTests : BlindIndexWriteTestBase
{
    private const string Marker = "BIDX-cancel-marker-qz9/ssn";
    private static readonly string Tag = Stored("V01")!;
    private readonly RecordingLogger _logger = new();

    private FluentDynamoDbOptions LoggedOptions() => Options().WithLogger(_logger);

    private static string Text => $"cancelled {Marker} {Tag}";

    private static Exception Cancellation(string kind) => kind switch
    {
        "OperationCanceled" => new OperationCanceledException(Text),
        "TaskCanceled" => new TaskCanceledException(Text),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static IEnumerable<object[]> Cases()
    {
        foreach (var operation in new[] { "TypedPutAsync", "TypedDeleteAsync", "BuilderPut", "BuilderDelete", "Batch", "Transaction" })
        {
            foreach (var kind in new[] { "OperationCanceled", "TaskCanceled" })
            {
                yield return new object[] { operation, kind };
            }
        }
    }

    private void Fail(string operation, Exception exception)
    {
        switch (operation)
        {
            case "TypedPutAsync":
            case "BuilderPut":
                Client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>()).Returns<PutItemResponse>(_ => throw exception);
                break;
            case "TypedDeleteAsync":
            case "BuilderDelete":
                Client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>()).Returns<DeleteItemResponse>(_ => throw exception);
                break;
            case "Batch":
                Client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>()).Returns<BatchWriteItemResponse>(_ => throw exception);
                break;
            default:
                Client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>()).Returns<TransactWriteItemsResponse>(_ => throw exception);
                break;
        }
    }

    private Task Run(string operation, BiPlainTable table) => operation switch
    {
        "TypedPutAsync" => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).PutAsync(),
        "TypedDeleteAsync" => table.BiPlains.Delete("p1").DeleteAsync(),
        "BuilderPut" => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync(),
        "BuilderDelete" => table.BiPlains.Delete("p1").ToDynamoDbResponseAsync(),
        "Batch" => DynamoDbBatch.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync(),
        _ => DynamoDbTransactions.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync(),
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ACancellation_PropagatesUnchanged_AndIsLoggedOnceWithoutTheExceptionTheMessageOrTheTag(string operation, string kind)
    {
        var original = Cancellation(kind);
        Fail(operation, original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        Exception? caught = null;
        try
        {
            await Run(operation, table);
        }
        catch (Exception ex)
        {
            caught = ex;
        }

        caught.Should().BeSameAs(original, "a cancellation is never replaced and never wrapped");
        caught!.GetType().Should().Be(original.GetType());
        caught.Message.Should().Be(Text, "the exception is the one the SDK threw, untouched");

        _logger.Entries.Where(e => e.Level == Oproto.FluentDynamoDb.Logging.LogLevel.Error).Should().ContainSingle(
            "the cancellation is logged once, like every other failure of the call (BI4-007)");
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "no log call receives the exception object");
        var logged = _logger.Strings().ToList();
        logged.Should().NotContain(s => s.Text.Contains(Marker, StringComparison.OrdinalIgnoreCase), "nor the marker of the message");
        logged.Should().NotContain(s => s.Text.Contains(Tag, StringComparison.OrdinalIgnoreCase), "nor the sent stored text");
        logged.Should().NotContain(s => s.Text.Contains(Text, StringComparison.Ordinal), "nor the message of the exception");
        logged.Should().Contain(s => s.Text.Contains(original.GetType().Name), "the safe line names the type of the cause");
        LeakChain.AssertNoMarker(null, _logger, Marker, Tag, Tag.ToUpperInvariant());
    }
}
