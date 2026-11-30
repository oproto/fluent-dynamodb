using System.Collections.Generic;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Mapping;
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
}
