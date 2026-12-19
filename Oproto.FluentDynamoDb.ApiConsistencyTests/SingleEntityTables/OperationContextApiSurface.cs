using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

public class OperationContextApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task OperationContext_AsyncDeserialization_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        var options = new FluentDynamoDbOptions();
        BasicPkTable table = new BasicPkTable(client, "basicPk", options);

        await table.Get("1234").GetItemAsync();
        var context = DynamoDbOperationContext.Current!;

        // === Sync deserialization (entities without [Encrypted] or [BlobStorage] properties) ===
        var item = context.DeserializeRawItem<BasicPkEntity>();
        var items = context.DeserializeRawItems<BasicPkEntity>();
        var before = context.DeserializePreOperationValue<BasicPkEntity>();
        var after = context.DeserializePostOperationValue<BasicPkEntity>();

        // === Async twins: options carry the field encryptor and the blob storage provider ===
        item = await context.DeserializeRawItemAsync<BasicPkEntity>(options);
        item = await context.DeserializeRawItemAsync<BasicPkEntity>(options, CancellationToken.None);
        items = await context.DeserializeRawItemsAsync<BasicPkEntity>(options);
        before = await context.DeserializePreOperationValueAsync<BasicPkEntity>(options);
        after = await context.DeserializePostOperationValueAsync<BasicPkEntity>(options, CancellationToken.None);
    }
}
