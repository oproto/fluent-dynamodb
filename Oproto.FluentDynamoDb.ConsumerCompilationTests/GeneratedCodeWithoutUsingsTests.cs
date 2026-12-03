using System.Collections.Generic;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Xunit;

namespace ConsumerApp;

/// <summary>
/// Regression tests for GitHub issue #245. The real proof is that this project compiles at all:
/// it has no global usings, and the types in Samples.cs contains a projection, a discriminated
/// projection and a KeysOnly index. These tests also run the generated code.
/// </summary>
[Trait("Category", "Unit")]
public class GeneratedCodeWithoutUsingsTests
{
    [Fact]
    public void Projection_MapsItem()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "order-1" },
            ["total"] = new AttributeValue { N = "12.5" },
        };

        var summary = OrderSummary.FromDynamoDb(item);

        Assert.Equal("order-1", summary.Pk);
        Assert.Equal(12.5m, summary.Total);
    }

    [Fact]
    public void Projection_MissingRequiredAttribute_ThrowsMappingException()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "order-1" },
        };

        Assert.Throws<DynamoDbMappingException>(() => OrderSummary.FromDynamoDb(item));
    }

    [Fact]
    public void DiscriminatedProjection_MapsMatchingItem()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["entity_type"] = new AttributeValue { S = "CUSTOMER" },
            ["name"] = new AttributeValue { S = "Ada" },
        };

        Assert.Equal("Ada", CustomerSummary.FromDynamoDb(item).Name);
    }

    [Fact]
    public void DiscriminatedProjection_MismatchedItem_ThrowsMappingExceptionWithDiscriminatorMismatch()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["entity_type"] = new AttributeValue { S = "ORDER" },
            ["name"] = new AttributeValue { S = "Ada" },
        };

        // The generated catch block wraps the mismatch in a DynamoDbMappingException.
        var ex = Assert.Throws<DynamoDbMappingException>(() => CustomerSummary.FromDynamoDb(item));
        Assert.IsType<DiscriminatorMismatchException>(ex.InnerException);
    }

    [Fact]
    public void MapProjection_MapsNestedMap()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["label"] = new AttributeValue { S = "box" },
            ["address"] = new AttributeValue
            {
                M = new Dictionary<string, AttributeValue> { ["city"] = new AttributeValue { S = "Oslo" } }
            },
        };
        var projection = VaultLabel.FromDynamoDb(item);
        Assert.Equal("box", projection.Label);
        Assert.Equal("Oslo", projection.Address.City);
    }
    [Fact]
    public void EncryptedProjection_SyncMapperThrowsNotSupportedExceptionNamingTheAsyncMapper()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["label"] = new AttributeValue { S = "box" },
        };
        var ex = Assert.Throws<System.NotSupportedException>(() => VaultSecret.FromDynamoDb(item));
        Assert.Contains("FromDynamoDbAsync", ex.Message);
    }
    [Fact]
    public async System.Threading.Tasks.Task EncryptedProjection_AsyncMapperDecryptsWithTheOptionsEncryptor()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["label"] = new AttributeValue { S = "box" },
            ["secret"] = new AttributeValue { B = new System.IO.MemoryStream(new byte[] { 1 }) },
        };
        var options = new Oproto.FluentDynamoDb.FluentDynamoDbOptions().WithEncryption(new PlainTextEncryptor());

        var projection = await VaultSecret.FromDynamoDbAsync<VaultSecret>(item, options, System.Threading.CancellationToken.None);

        Assert.Equal("box", projection.Label);
        Assert.Equal("opened", projection.Secret);
    }

    private sealed class PlainTextEncryptor : Oproto.FluentDynamoDb.Providers.Encryption.IFieldEncryptor
    {
        public System.Threading.Tasks.Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName,
            Oproto.FluentDynamoDb.Providers.Encryption.FieldEncryptionContext context, System.Threading.CancellationToken cancellationToken = default)
            => System.Threading.Tasks.Task.FromResult(plaintext);

        public System.Threading.Tasks.Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName,
            Oproto.FluentDynamoDb.Providers.Encryption.FieldEncryptionContext context, System.Threading.CancellationToken cancellationToken = default)
            => System.Threading.Tasks.Task.FromResult(System.Text.Encoding.UTF8.GetBytes("opened"));
    }

    [Fact]
    public void KeysOnlyRecord_MapsKeys()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["status"] = new AttributeValue { S = "open" },
            ["pk"] = new AttributeValue { S = "order-1" },
            ["sk"] = new AttributeValue { S = "META" },
        };

        var keys = OrdersTable.StatusIndexKeysProjection.FromDynamoDb(item);

        Assert.Equal("open", keys.Status);
        Assert.Equal("order-1", keys.GetPartitionKey());
        Assert.Equal("META", keys.GetSortKey());
    }

    // Issue #250: the KeysOnly record must be queryable like a hand-written projection. Compile-only:
    // the method is never called, a CS0311 here would fail the build of this project.
    private static System.Threading.Tasks.Task<List<OrdersTable.StatusIndexKeysProjection>> QueryKeysOnlyRecord(OrdersTable table) =>
        table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>("status = {0}", "open").ToListAsync();

    [Fact]
    public void KeysOnlyRecord_IsAProjectionModel_WithKeyProjectedAttributeNames()
    {
        Assert.Equal(new[] { "status", "pk", "sk" }, OrdersTable.StatusIndexKeysProjection.ProjectedAttributeNames);
        Assert.Equal("open", Hydrate<OrdersTable.StatusIndexKeysProjection>(
            new Dictionary<string, AttributeValue> { ["status"] = new AttributeValue { S = "open" } }).Status);
        Assert.NotNull((System.Func<OrdersTable, System.Threading.Tasks.Task<List<OrdersTable.StatusIndexKeysProjection>>>)QueryKeysOnlyRecord);
    }

    private static T Hydrate<T>(Dictionary<string, AttributeValue> item) where T : IProjectionModel<T> => T.FromDynamoDb<T>(item);
}
