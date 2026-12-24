using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;
/// <summary>
/// API surface compile tests for the typed overloads of an entity with a computed key and a bare non-string key
/// (issue #433): the bare key keeps its own type in the typed overload.
/// </summary>
public class NonStringKeyTypedOverloadsApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task TypedOverloads_ComputedPartitionKeyAndDateTimeOffsetSortKey_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        var table = new DayKeyTable(client, "dayKeys", options: null);
        var at = DateTimeOffset.UtcNow;
        GetItemRequestBuilder<DayKeyEntity> get = table.DayKeyEntitys.Get(7, new DateOnly(2025, 3, 4), at);
        DeleteItemRequestBuilder<DayKeyEntity> delete = table.DayKeyEntitys.Delete(7, new DateOnly(2025, 3, 4), at);
        DayKeyEntity? read = await table.DayKeyEntitys.GetAsync(7, new DateOnly(2025, 3, 4), at);
        await table.DayKeyEntitys.DeleteAsync(7, new DateOnly(2025, 3, 4), at);
        // Table level
        read = await table.GetAsync(7, new DateOnly(2025, 3, 4), at);
        await table.DeleteAsync(7, new DateOnly(2025, 3, 4), at);
        // The standard overload takes the key text of the computed key and the sort key in its own type.
        get = table.DayKeyEntitys.Get("TENANT#7#2025-03-04", at);
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task TypedOverloads_BareDateTimePartitionKeyAndComputedSortKey_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        var table = new BareDateKeyTable(client, "bareDateKeys", options: null);
        var day = DateTime.UtcNow;
        GetItemRequestBuilder<BareDateKeyEntity> get = table.BareDateKeyEntitys.Get(day, "r1", 3);
        DeleteItemRequestBuilder<BareDateKeyEntity> delete = table.BareDateKeyEntitys.Delete(day, "r1", 3);
        BareDateKeyEntity? read = await table.BareDateKeyEntitys.GetAsync(day, "r1", 3);
        await table.BareDateKeyEntitys.DeleteAsync(day, "r1", 3);
        get = table.BareDateKeyEntitys.Get(day, "R#r1#3");
    }
}
