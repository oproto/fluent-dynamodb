using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.Storage;

/// <summary>
/// Reproduction for GitHub issue #311. The <see cref="DynamoDbOperationContext.EncryptionContextId"/> setter wrote the id
/// into the <see cref="OperationContextData"/> object that the <see cref="AsyncLocal{T}"/> already held. A child task
/// receives a reference to the parent's object, so a child that set an id changed what the parent and the sibling
/// tasks read. <see cref="AsyncLocal{T}"/> isolates assignments to its value, not mutations of the object it points to.
/// </summary>
[Trait("Category", "Encryption")]
[Trait("Issue", "311")]
[Collection("OperationContext")]
public class EncryptionContextIdCopyOnWriteTests
{
    /// <summary>Releases every participant once all of them have arrived.</summary>
    private sealed class Rendezvous
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _remaining;

        public Rendezvous(int participants) => _remaining = participants;

        public Task ArriveAsync()
        {
            if (Interlocked.Decrement(ref _remaining) == 0)
            {
                _released.TrySetResult();
            }
            return _released.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    private static async Task<(string? AfterBarrier, string? AfterDelay)> SetThenReadAsync(
        string? id, Rendezvous allHaveSet)
    {
        DynamoDbOperationContext.EncryptionContextId = id;
        await allHaveSet.ArriveAsync();
        var afterBarrier = DynamoDbOperationContext.EncryptionContextId;
        await Task.Delay(20);
        return (afterBarrier, DynamoDbOperationContext.EncryptionContextId);
    }

    [Fact]
    public async Task ChildTasks_SettingDifferentIds_EachReadBackTheirOwnIdAfterAwait()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = "parent";
        var allHaveSet = new Rendezvous(2);

        var childA = Task.Run(() => SetThenReadAsync("tenant-a", allHaveSet));
        var childB = Task.Run(() => SetThenReadAsync("tenant-b", allHaveSet));
        var a = await childA;
        var b = await childB;

        a.AfterBarrier.Should().Be("tenant-a", "a sibling's id must not replace this flow's id");
        a.AfterDelay.Should().Be("tenant-a");
        b.AfterBarrier.Should().Be("tenant-b", "a sibling's id must not replace this flow's id");
        b.AfterDelay.Should().Be("tenant-b");
    }

    [Fact]
    public async Task ChildTasks_SettingIds_LeaveTheParentIdAndObjectUnchanged()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = "parent";
        var parentObject = DynamoDbOperationContext.Current;
        var allHaveSet = new Rendezvous(2);

        await Task.WhenAll(
            Task.Run(() => SetThenReadAsync("tenant-a", allHaveSet)),
            Task.Run(() => SetThenReadAsync("tenant-b", allHaveSet)));
        await Task.Delay(1);

        DynamoDbOperationContext.EncryptionContextId.Should().Be("parent");
        DynamoDbOperationContext.Current.Should().BeSameAs(parentObject);
        parentObject!.EncryptionContextId.Should().Be("parent");
    }

    [Fact]
    public async Task ChildTask_ClearingTheId_DoesNotClearTheParentOrASibling()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = "parent";
        var allHaveSet = new Rendezvous(2);

        var clearing = Task.Run(() => SetThenReadAsync(null, allHaveSet));
        var setting = Task.Run(() => SetThenReadAsync("tenant-b", allHaveSet));
        var cleared = await clearing;
        var kept = await setting;

        cleared.AfterBarrier.Should().BeNull();
        cleared.AfterDelay.Should().BeNull();
        kept.AfterBarrier.Should().Be("tenant-b");
        kept.AfterDelay.Should().Be("tenant-b");
        DynamoDbOperationContext.EncryptionContextId.Should().Be("parent");
    }

    [Fact]
    public async Task ChildTasks_SettingIds_WhenParentHasNoContext_StayIsolatedAndParentStaysEmpty()
    {
        DynamoDbOperationContext.Clear();
        var allHaveSet = new Rendezvous(2);

        var childA = Task.Run(() => SetThenReadAsync("tenant-a", allHaveSet));
        var childB = Task.Run(() => SetThenReadAsync("tenant-b", allHaveSet));
        var a = await childA;
        var b = await childB;

        a.AfterDelay.Should().Be("tenant-a");
        b.AfterDelay.Should().Be("tenant-b");
        DynamoDbOperationContext.Current.Should().BeNull();
        DynamoDbOperationContext.EncryptionContextId.Should().BeNull();
    }

    [Fact]
    public void Setter_WhenCurrentIsNull_CreatesContextWithOnlyTheId()
    {
        DynamoDbOperationContext.Clear();

        DynamoDbOperationContext.EncryptionContextId = "tenant-a";

        var current = DynamoDbOperationContext.Current;
        current.Should().NotBeNull();
        current!.EncryptionContextId.Should().Be("tenant-a");
        current.OperationType.Should().BeNull();
        current.TableName.Should().BeNull();
    }

    [Fact]
    public void Setter_WhenCurrentIsSet_DoesNotMutateTheExistingObjectAndCopiesEveryOtherProperty()
    {
        DynamoDbOperationContext.Clear();
        var original = FullyPopulatedContext("old");
        DynamoDbOperationContext.Current = original;

        DynamoDbOperationContext.EncryptionContextId = "new";

        var replaced = DynamoDbOperationContext.Current;
        replaced.Should().NotBeSameAs(original, "the setter must assign a copy instead of mutating the shared object");
        replaced!.EncryptionContextId.Should().Be("new");
        original.EncryptionContextId.Should().Be("old");

        // Reflection keeps this test honest when a property is added to OperationContextData later.
        foreach (var property in typeof(OperationContextData).GetProperties())
        {
            if (property.Name == nameof(OperationContextData.EncryptionContextId))
            {
                continue;
            }

            property.GetValue(replaced).Should().Be(property.GetValue(original),
                $"{property.Name} must be carried over to the copy");
            property.GetValue(replaced).Should().NotBeNull($"the fixture must populate {property.Name}");
        }
    }

    [Fact]
    public void Setter_WithNull_ClearsOnlyTheIdInTheCopy()
    {
        DynamoDbOperationContext.Clear();
        var original = FullyPopulatedContext("old");
        DynamoDbOperationContext.Current = original;

        DynamoDbOperationContext.EncryptionContextId = null;

        DynamoDbOperationContext.EncryptionContextId.Should().BeNull();
        DynamoDbOperationContext.Current!.TableName.Should().Be(original.TableName);
        original.EncryptionContextId.Should().Be("old");
    }

    [Fact]
    public async Task ChildTasks_RunningEntityTerminals_EachDecryptWithTheirOwnId()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = "parent";
        var allHaveSet = new Rendezvous(2);
        var allInsideClient = new Rendezvous(2);

        async Task<IReadOnlyList<string>> QueryAsChildAsync(string id)
        {
            var encryptor = new RecordingFieldEncryptor();
            var client = Substitute.For<IAmazonDynamoDB>();
            client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
                .Returns(async _ =>
                {
                    await allInsideClient.ArriveAsync();
                    return new QueryResponse
                    {
                        Items = new List<Dictionary<string, AttributeValue>>
                        {
                            new()
                            {
                                ["pk"] = new AttributeValue { S = "p1" },
                                ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
                            }
                        },
                        Count = 1,
                    };
                });
            var table = new CtxIdTable(client, "ctxid-items", new FluentDynamoDbOptions().WithEncryption(encryptor));

            DynamoDbOperationContext.EncryptionContextId = id;
            await allHaveSet.ArriveAsync();
            await table.CtxIdItems.Query("pk = {0}", "p1").ToListAsync();
            return encryptor.DecryptContextIds;
        }

        var childA = Task.Run(() => QueryAsChildAsync("tenant-a"));
        var childB = Task.Run(() => QueryAsChildAsync("tenant-b"));

        (await childA).Should().Equal("tenant-a");
        (await childB).Should().Equal("tenant-b");
        DynamoDbOperationContext.EncryptionContextId.Should().Be("parent");
    }

    [Fact]
    public async Task TerminalResponseMetadata_InOneFlow_IsNotVisibleToASiblingFlow()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = "parent";
        var parentObject = DynamoDbOperationContext.Current;
        var terminalDone = new Rendezvous(1);

        var client = Substitute.For<IAmazonDynamoDB>();
        client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(new QueryResponse
            {
                Items = new List<Dictionary<string, AttributeValue>>(),
                Count = 0,
                ScannedCount = 7,
                ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 3.5 },
                ResponseMetadata = new ResponseMetadata { RequestId = "request-a" },
            });
        var table = new CtxIdTable(client, "ctxid-items", new FluentDynamoDbOptions());

        var writer = Task.Run(async () =>
        {
            DynamoDbOperationContext.EncryptionContextId = "tenant-a";
            var assigned = await OperationContextCapture.CaptureAsync(
                () => table.CtxIdItems.Query("pk = {0}", "p1").ToListAsync());
            await terminalDone.ArriveAsync();
            return assigned;
        });
        var sibling = Task.Run(async () =>
        {
            DynamoDbOperationContext.EncryptionContextId = "tenant-b";
            var mine = DynamoDbOperationContext.Current;
            await terminalDone.ArriveAsync();
            await Task.Delay(20);
            return (Before: mine, After: DynamoDbOperationContext.Current);
        });

        var written = await writer;
        var seen = await sibling;

        written.Should().NotBeNull();
        written!.ResponseMetadata!.RequestId.Should().Be("request-a");
        written.EncryptionContextId.Should().Be("tenant-a");
        seen.After.Should().BeSameAs(seen.Before);
        seen.After!.EncryptionContextId.Should().Be("tenant-b");
        seen.After.ResponseMetadata.Should().BeNull();
        seen.After.OperationType.Should().BeNull();
        DynamoDbOperationContext.Current.Should().BeSameAs(parentObject);
        parentObject!.EncryptionContextId.Should().Be("parent");
    }

    private static OperationContextData FullyPopulatedContext(string id) => new()
    {
        OperationType = "Query",
        TableName = "T",
        IndexName = "I",
        ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1 },
        ItemCount = 1,
        ScannedCount = 2,
        ItemCollectionMetrics = new ItemCollectionMetrics(),
        LastEvaluatedKey = new Dictionary<string, AttributeValue>(),
        RawItems = new List<Dictionary<string, AttributeValue>>(),
        RawItem = new Dictionary<string, AttributeValue>(),
        PreOperationValues = new Dictionary<string, AttributeValue>(),
        PostOperationValues = new Dictionary<string, AttributeValue>(),
        EncryptionContextId = id,
        ResponseMetadata = new ResponseMetadata(),
    };
}
