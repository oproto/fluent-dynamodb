using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.Requests.Extensions;

namespace Oproto.FluentDynamoDb.UnitTests.Storage;

/// <summary>
/// Issue #418: a terminal that sets <see cref="DynamoDbOperationContext.Current"/> must leave the data readable by
/// the caller after the <c>await</c>. These tests read <c>Current</c> in the test method itself, not through the
/// internal <c>ContextAssigned</c> event.
/// </summary>
[Collection("OperationContext")]
public class OperationContextVisibleToCallerTests
{
    private class TestEntity : IDynamoDbEntity
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity
        {
            var testEntity = entity as TestEntity;
            return new Dictionary<string, AttributeValue>
            {
                ["pk"] = new AttributeValue { S = testEntity?.Id ?? string.Empty },
                ["name"] = new AttributeValue { S = testEntity?.Name ?? string.Empty }
            };
        }

        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options, KeyInputMode keyInputMode)
            where TSelf : IDynamoDbEntity => ToDynamoDb(entity, options);

        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null) where TSelf : IReadOnlyEntity
        {
            var entity = new TestEntity
            {
                Id = item.TryGetValue("pk", out var pk) ? pk.S : string.Empty,
                Name = item.TryGetValue("name", out var name) ? name.S : string.Empty
            };
            return (TSelf)(object)entity;
        }

        public static TSelf FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity
        {
            return FromDynamoDb<TSelf>(items.First(), options);
        }

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item)
        {
            return item.TryGetValue("pk", out var pk) ? pk.S : string.Empty;
        }

        public static bool MatchesEntity(Dictionary<string, AttributeValue> item)
        {
            return item.ContainsKey("pk");
        }

        public static EntityMetadata GetEntityMetadata()
        {
            return new EntityMetadata
            {
                TableName = "test-table",
                Properties = Array.Empty<PropertyMetadata>(),
                Indexes = Array.Empty<IndexMetadata>(),
                Relationships = Array.Empty<RelationshipMetadata>()
            };
        }
    

        public static bool RequiresWriteTransaction => false;
        public static Task<TSelf> FromDynamoDbAsync<TSelf>(IList<Dictionary<string, AttributeValue>> items, IBlobStorageProvider? blobProvider, IFieldEncryptor? fieldEncryptor, FluentDynamoDbOptions? options, CancellationToken cancellationToken) where TSelf : IDynamoDbEntity => Task.FromResult(FromDynamoDb<TSelf>(items, options));
    }

    private static readonly Dictionary<string, AttributeValue> StoredItem = new()
    {
        ["pk"] = new AttributeValue { S = "id1" },
        ["name"] = new AttributeValue { S = "n1" }
    };

    [Fact]
    public async Task GetItemAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GetItemResponse
            {
                Item = StoredItem,
                ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 0.5 }
            }));
        var builder = new GetItemRequestBuilder<TestEntity>(client).ForTable("T1").WithKey("pk", "id1");
        DynamoDbOperationContext.Clear();

        var entity = await builder.GetItemAsync<TestEntity>();

        entity.Should().NotBeNull();
        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull();
        context!.OperationType.Should().Be("GetItem");
        context.TableName.Should().Be("T1");
        context.RawItem.Should().BeSameAs(StoredItem);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(0.5);
    }

    [Fact]
    public async Task QueryToListAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse
            {
                Items = new List<Dictionary<string, AttributeValue>> { StoredItem },
                Count = 1,
                ScannedCount = 4,
                ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1.5 }
            }));
        var builder = new QueryRequestBuilder<TestEntity>(client).ForTable("T2");
        DynamoDbOperationContext.Clear();

        var entities = await builder.ToListAsync<TestEntity>();

        entities.Should().HaveCount(1);
        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull();
        context!.OperationType.Should().Be("Query");
        context.TableName.Should().Be("T2");
        context.ItemCount.Should().Be(1);
        context.ScannedCount.Should().Be(4);
        context.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(1.5);
    }

    [Fact]
    public async Task ScanToListAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ScanResponse
            {
                Items = new List<Dictionary<string, AttributeValue>> { StoredItem },
                Count = 1,
                ScannedCount = 9,
                ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 2.5 }
            }));
        var builder = new ScanRequestBuilder<TestEntity>(client).ForTable("T3");
        DynamoDbOperationContext.Clear();

        var entities = await builder.ToListAsync<TestEntity>();

        entities.Should().HaveCount(1);
        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull();
        context!.OperationType.Should().Be("Scan");
        context.TableName.Should().Be("T3");
        context.ScannedCount.Should().Be(9);
        context.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task PutAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PutItemResponse
            {
                Attributes = StoredItem,
                ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 3.5 }
            }));
        var builder = new PutItemRequestBuilder<TestEntity>(client)
            .ForTable("T4")
            .WithItem(new TestEntity { Id = "id1", Name = "n1" }, e => TestEntity.ToDynamoDb(e));
        DynamoDbOperationContext.Clear();

        await builder.PutAsync<TestEntity>();

        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull();
        context!.OperationType.Should().Be("PutItem");
        context.TableName.Should().Be("T4");
        context.PreOperationValues.Should().BeSameAs(StoredItem);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(3.5);
    }

    [Fact]
    public async Task UpdateAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new UpdateItemResponse
            {
                Attributes = StoredItem,
                ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 4.5 }
            }));
        var builder = new UpdateItemRequestBuilder<TestEntity>(client)
            .ForTable("T5")
            .WithKey("pk", "id1")
            .Set("SET #name = :name")
            .ReturnAllNewValues();
        DynamoDbOperationContext.Clear();

        await builder.UpdateAsync<TestEntity>();

        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull();
        context!.OperationType.Should().Be("UpdateItem");
        context.TableName.Should().Be("T5");
        context.PostOperationValues.Should().BeSameAs(StoredItem);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(4.5);
    }

    [Fact]
    public async Task DeleteAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new DeleteItemResponse
            {
                Attributes = StoredItem,
                ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 5.5 }
            }));
        var builder = new DeleteItemRequestBuilder<TestEntity>(client)
            .ForTable("T6")
            .WithKey("pk", "id1")
            .ReturnAllOldValues();
        DynamoDbOperationContext.Clear();

        await builder.DeleteAsync<TestEntity>();

        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull();
        context!.OperationType.Should().Be("DeleteItem");
        context.TableName.Should().Be("T6");
        context.PreOperationValues.Should().BeSameAs(StoredItem);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(5.5);
    }

    private static List<Dictionary<string, AttributeValue>> StoredItems() => new() { StoredItem };

    // ----- the other terminals that set Current -----

    [Fact]
    public async Task QueryToCompositeEntityAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse { Items = StoredItems(), Count = 1, ScannedCount = 2 }));
        DynamoDbOperationContext.Clear();

        var entity = await new QueryRequestBuilder<TestEntity>(client).ForTable("C1").ToCompositeEntityAsync<TestEntity>();

        entity.Should().NotBeNull();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Query");
        DynamoDbOperationContext.Current.TableName.Should().Be("C1");
        DynamoDbOperationContext.Current.ScannedCount.Should().Be(2);
        DynamoDbOperationContext.Current.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task QueryToCompositeEntityListAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse { Items = StoredItems(), Count = 1 }));
        DynamoDbOperationContext.Clear();

        var entities = await new QueryRequestBuilder<TestEntity>(client).ForTable("C2").ToCompositeEntityListAsync<TestEntity>();

        entities.Should().ContainSingle();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.TableName.Should().Be("C2");
        DynamoDbOperationContext.Current.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task ScanToCompositeEntityListAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ScanResponse { Items = StoredItems(), Count = 1 }));
        DynamoDbOperationContext.Clear();

        var entities = await new ScanRequestBuilder<TestEntity>(client).ForTable("C3").ToCompositeEntityListAsync<TestEntity>();

        entities.Should().ContainSingle();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Scan");
        DynamoDbOperationContext.Current.TableName.Should().Be("C3");
    }

    [Fact]
    public async Task ProjectionTerminalsCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["kind"] = new AttributeValue { S = "probe" }
        };
        client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse
            {
                Items = new List<Dictionary<string, AttributeValue>> { item },
                Count = 1,
                ScannedCount = 3
            }));

        DynamoDbOperationContext.Clear();
        await new QueryRequestBuilder<ProjectionAsyncExecutionTests.ProbeProjection>(client).ForTable("P1")
            .SetConditionExpression("pk = :pk").ToListAsync();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.TableName.Should().Be("P1");
        DynamoDbOperationContext.Current.RawItems.Should().ContainSingle().Which.Should().BeSameAs(item);

        DynamoDbOperationContext.Clear();
        await new QueryRequestBuilder<ProjectionAsyncExecutionTests.ProbeEntity>(client).ForTable("P2")
            .SetConditionExpression("pk = :pk").ToListAsync<ProjectionAsyncExecutionTests.ProbeEntity, ProjectionAsyncExecutionTests.AsyncProbe>();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.TableName.Should().Be("P2");
        DynamoDbOperationContext.Current.ScannedCount.Should().Be(3);

        DynamoDbOperationContext.Clear();
        await new QueryRequestBuilder<ProjectionAsyncExecutionTests.ProbeEntity>(client).ForTable("P3")
            .SetConditionExpression("pk = :pk").ToDiscriminatedListAsync<ProjectionAsyncExecutionTests.ProbeEntity, ProjectionAsyncExecutionTests.AsyncProbe>();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.TableName.Should().Be("P3");
    }

    [Fact]
    public async Task PartiQLTerminalsCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.ExecuteStatementAsync(Arg.Any<ExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ExecuteStatementResponse
            {
                Items = StoredItems(),
                ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 6.5 }
            }));

        DynamoDbOperationContext.Clear();
        await new PartiQLRequestBuilder<TestEntity>(client).WithStatement("SELECT * FROM T").ToListAsync();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("PartiQL");
        DynamoDbOperationContext.Current.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(6.5);

        DynamoDbOperationContext.Clear();
        await new PartiQLRequestBuilder<TestEntity>(client).WithStatement("SELECT * FROM T").ToCompoundEntityAsync();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);

        DynamoDbOperationContext.Clear();
        await new PartiQLRequestBuilder<TestEntity>(client).WithStatement("DELETE FROM T WHERE pk = 'x'").ExecuteAsync();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("PartiQL");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(6.5);
    }

    [Fact]
    public async Task BatchPartiQLTerminalsCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.BatchExecuteStatementAsync(Arg.Any<BatchExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BatchExecuteStatementResponse
            {
                Responses = new List<BatchStatementResponse> { new() { Item = StoredItem } },
                ConsumedCapacity = new List<ConsumedCapacity> { new() { CapacityUnits = 7.5 } }
            }));
        PartiQLRequestBuilder<TestEntity> Statement() => new PartiQLRequestBuilder<TestEntity>(client).WithStatement("SELECT * FROM T");

        DynamoDbOperationContext.Clear();
        await DynamoDbBatch.PartiQL.Add(Statement()).ExecuteAsync();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("BatchPartiQL");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(7.5);

        DynamoDbOperationContext.Clear();
        var entity = await DynamoDbBatch.PartiQL.Add(Statement()).ExecuteAndMapAsync<TestEntity>();
        entity.Should().NotBeNull();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("BatchPartiQL");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(7.5);
    }

    [Fact]
    public async Task DynamoDbBatchWriteAsyncAndGetAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BatchWriteItemResponse { ConsumedCapacity = new List<ConsumedCapacity> { new() { CapacityUnits = 8.5 } } }));
        client.BatchGetItemAsync(Arg.Any<BatchGetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BatchGetItemResponse { ConsumedCapacity = new List<ConsumedCapacity> { new() { CapacityUnits = 9.5 } } }));

        DynamoDbOperationContext.Clear();
        await DynamoDbBatch.WriteAsync(client, new BatchWriteItemRequest());
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("BatchWriteItem");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(8.5);

        DynamoDbOperationContext.Clear();
        await DynamoDbBatch.GetAsync(client, new BatchGetItemRequest());
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("BatchGetItem");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(9.5);
    }

    [Fact]
    public async Task DynamoDbTransactionsWriteAsyncAndGetAsyncCurrentIsReadableAfterAwait()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TransactWriteItemsResponse { ConsumedCapacity = new List<ConsumedCapacity> { new() { CapacityUnits = 10.5 } } }));
        client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TransactGetItemsResponse { ConsumedCapacity = new List<ConsumedCapacity> { new() { CapacityUnits = 11.5 } } }));

        DynamoDbOperationContext.Clear();
        await DynamoDbTransactions.WriteAsync(client, new TransactWriteItemsRequest());
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("TransactWriteItems");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(10.5);

        DynamoDbOperationContext.Clear();
        await DynamoDbTransactions.GetAsync(client, new TransactGetItemsRequest());
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("TransactGetItems");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(11.5);
    }

    // ----- what the caller sees around the call -----

    private static IAmazonDynamoDB GetItemClient(Func<GetItemRequest, GetItemResponse> respond)
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(respond(call.Arg<GetItemRequest>())));
        return client;
    }

    private static GetItemRequestBuilder<TestEntity> GetBuilder(IAmazonDynamoDB client, string table)
        => new GetItemRequestBuilder<TestEntity>(client).ForTable(table).WithKey("pk", "id1");

    [Fact]
    public async Task AnEncryptionContextIdSetBeforeTheCallIsKept()
    {
        var client = GetItemClient(_ => new GetItemResponse { Item = StoredItem });
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";

        await GetBuilder(client, "E1").GetItemAsync<TestEntity>();

        DynamoDbOperationContext.EncryptionContextId.Should().Be("tenant-a");
        DynamoDbOperationContext.Current!.EncryptionContextId.Should().Be("tenant-a");
        DynamoDbOperationContext.Current.RawItem.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task ASecondCallReplacesTheContextAndDoesNotChangeTheFirstObject()
    {
        var client = GetItemClient(r => new GetItemResponse
        {
            Item = StoredItem,
            ConsumedCapacity = new ConsumedCapacity { CapacityUnits = r.TableName == "S1" ? 1 : 2 }
        });
        DynamoDbOperationContext.Clear();

        await GetBuilder(client, "S1").GetItemAsync<TestEntity>();
        var first = DynamoDbOperationContext.Current;
        await GetBuilder(client, "S2").GetItemAsync<TestEntity>();
        var second = DynamoDbOperationContext.Current;

        second.Should().NotBeSameAs(first);
        first!.TableName.Should().Be("S1");
        first.ConsumedCapacity!.CapacityUnits.Should().Be(1);
        second!.TableName.Should().Be("S2");
        second.ConsumedCapacity!.CapacityUnits.Should().Be(2);
    }

    [Fact]
    public async Task WhileTheCallRunsCurrentIsTheLastCompletedContext()
    {
        var gate = new TaskCompletionSource<GetItemResponse>();
        var client = Substitute.For<IAmazonDynamoDB>();
        client.GetItemAsync(Arg.Is<GetItemRequest>(r => r.TableName == "W1"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GetItemResponse { Item = StoredItem }));
        client.GetItemAsync(Arg.Is<GetItemRequest>(r => r.TableName == "W2"), Arg.Any<CancellationToken>())
            .Returns(gate.Task);
        DynamoDbOperationContext.Clear();
        await GetBuilder(client, "W1").GetItemAsync<TestEntity>();
        var completed = DynamoDbOperationContext.Current;

        var running = GetBuilder(client, "W2").GetItemAsync<TestEntity>();

        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
        gate.SetResult(new GetItemResponse { Item = StoredItem });
        await running;
        DynamoDbOperationContext.Current.Should().NotBeSameAs(completed);
        DynamoDbOperationContext.Current!.TableName.Should().Be("W2");
    }

    [Fact]
    public async Task AFailedCallLeavesTheLastCompletedContextInPlace()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.GetItemAsync(Arg.Is<GetItemRequest>(r => r.TableName == "F1"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GetItemResponse { Item = StoredItem }));
        client.GetItemAsync(Arg.Is<GetItemRequest>(r => r.TableName == "F2"), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<GetItemResponse>(new InvalidOperationException("boom")));
        DynamoDbOperationContext.Clear();
        await GetBuilder(client, "F1").GetItemAsync<TestEntity>();
        var completed = DynamoDbOperationContext.Current;

        var act = () => GetBuilder(client, "F2").GetItemAsync<TestEntity>();

        await act.Should().ThrowAsync<DynamoDbMappingException>();
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
    }

    [Fact]
    public async Task ACallInAChildFlowDoesNotChangeTheContextTheParentHolds()
    {
        var client = GetItemClient(r => new GetItemResponse { Item = StoredItem, ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1 } });
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = "parent";
        var parent = DynamoDbOperationContext.Current;

        var child = await Task.Run(async () =>
        {
            await GetBuilder(client, "CH").GetItemAsync<TestEntity>();
            return DynamoDbOperationContext.Current;
        });

        child.Should().NotBeSameAs(parent);
        child!.TableName.Should().Be("CH");
        child.EncryptionContextId.Should().Be("parent");
        DynamoDbOperationContext.Current.Should().BeSameAs(parent);
        parent!.TableName.Should().BeNull();
        parent.RawItem.Should().BeNull();
    }

    [Fact]
    public async Task SeparateFlowsEachReadTheirOwnResult()
    {
        var client = GetItemClient(r => new GetItemResponse
        {
            Item = new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = r.TableName } }
        });
        DynamoDbOperationContext.Clear();

        var seen = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
        {
            await GetBuilder(client, "R" + i).GetItemAsync<TestEntity>();
            await Task.Yield();
            return (Table: DynamoDbOperationContext.Current!.TableName, Raw: DynamoDbOperationContext.Current.RawItem!["pk"].S);
        })));

        seen.Select(x => x.Table).Should().Equal(Enumerable.Range(0, 8).Select(i => "R" + i));
        seen.Select(x => x.Raw).Should().Equal(Enumerable.Range(0, 8).Select(i => "R" + i));
    }

    [Fact]
    public async Task ParallelCallsFromOneFlowFillTheirOwnHolderAndCurrentPointsAtTheLastStarted()
    {
        var gateA = new TaskCompletionSource<GetItemResponse>();
        var gateB = new TaskCompletionSource<GetItemResponse>();
        var client = Substitute.For<IAmazonDynamoDB>();
        client.GetItemAsync(Arg.Is<GetItemRequest>(r => r.TableName == "PA"), Arg.Any<CancellationToken>()).Returns(gateA.Task);
        client.GetItemAsync(Arg.Is<GetItemRequest>(r => r.TableName == "PB"), Arg.Any<CancellationToken>()).Returns(gateB.Task);
        var assigned = new List<OperationContextData?>();
        void Handler(OperationContextData? context) { lock (assigned) { assigned.Add(context); } }
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContextDiagnostics.ContextAssigned += Handler;
        try
        {
            var a = GetBuilder(client, "PA").GetItemAsync<TestEntity>();
            var b = GetBuilder(client, "PB").GetItemAsync<TestEntity>();
            // B completes first, A last: each call must still fill only its own object
            gateB.SetResult(new GetItemResponse { Item = StoredItem, ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 22 } });
            gateA.SetResult(new GetItemResponse { Item = StoredItem, ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 11 } });
            await Task.WhenAll(a, b);
        }
        finally
        {
            DynamoDbOperationContextDiagnostics.ContextAssigned -= Handler;
        }

        var forA = assigned.Single(c => c!.TableName == "PA")!;
        var forB = assigned.Single(c => c!.TableName == "PB")!;
        forA.Should().NotBeSameAs(forB);
        forA.ConsumedCapacity!.CapacityUnits.Should().Be(11);
        forB.ConsumedCapacity!.CapacityUnits.Should().Be(22);
        DynamoDbOperationContext.Current.Should().BeSameAs(forB);
    }

    [Fact]
    public async Task ContextAssignedFiresOncePerCallWithTheObjectThatCurrentReturns()
    {
        var client = GetItemClient(_ => new GetItemResponse { Item = StoredItem });
        var assigned = new List<OperationContextData?>();
        void Handler(OperationContextData? context) { lock (assigned) { assigned.Add(context); } }
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContextDiagnostics.ContextAssigned += Handler;
        try
        {
            await GetBuilder(client, "D1").GetItemAsync<TestEntity>();
        }
        finally
        {
            DynamoDbOperationContextDiagnostics.ContextAssigned -= Handler;
        }

        assigned.Should().ContainSingle(c => c!.TableName == "D1")
            .Which.Should().BeSameAs(DynamoDbOperationContext.Current);
        assigned.Single(c => c!.TableName == "D1")!.RawItem.Should().BeSameAs(StoredItem);
    }
}
