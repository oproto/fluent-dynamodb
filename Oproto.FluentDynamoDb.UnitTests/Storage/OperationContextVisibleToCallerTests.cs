using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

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
}
