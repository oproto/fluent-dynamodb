using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Indexes;

/// <summary>
/// The <c>ProjectedProperties</c> setting of the index attributes (issue #300): an Include index lists the
/// non-key properties it projects, and listing them does not change the shape of the index.
/// </summary>
public class IncludeProjectedPropertiesApiSurface
{
    [Fact]
    public void IncludeIndexMetadata_CarriesTheAttributeNamesOfTheListedProperties()
    {
        var indexes = IncludeProjectedOrder.GetEntityMetadata().Indexes;

        var gsi = Assert.Single(indexes, i => i.IndexName == "status-index");
        Assert.Equal(Oproto.FluentDynamoDb.Metadata.ProjectionType.Include, gsi.ProjectionType);
        Assert.Equal(new[] { "total", "customer_name" }, gsi.ProjectedProperties);

        var lsi = Assert.Single(indexes, i => i.IndexName == "created-index");
        Assert.Equal(Oproto.FluentDynamoDb.Metadata.ProjectionType.Include, lsi.ProjectionType);
        Assert.Equal(new[] { "total" }, lsi.ProjectedProperties);
    }

    [Fact]
    public void IncludeIndex_OfAMultiEntityTable_IsAPlainIndexQueriedWithAType()
    {
        var table = new IncludeProjectedPropertiesTable(Substitute.For<IAmazonDynamoDB>(), "includeProjectedProperties", options: null);

        Oproto.FluentDynamoDb.Storage.DynamoDbIndex index = table.StatusIndex;
        var query = table.StatusIndex.Query<IncludeProjectedOrder>(x => x.Status == "open");

        Assert.NotNull(index);
        Assert.IsType<Oproto.FluentDynamoDb.Requests.QueryRequestBuilder<IncludeProjectedOrder>>(query);
    }
}
