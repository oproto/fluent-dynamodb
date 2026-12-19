using System.Collections.Generic;
using System.Threading.Tasks;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests;
using Xunit;

namespace ConsumerApp;

/// <summary>
/// GitHub issue #306. This project is a consumer of the library with the source generator and its analyzers, and it
/// treats DYNDB147 as an error (see the project file). It compiles only if the calls below that must not be reported
/// are not reported: the async twins of an entity with an [Encrypted] property (<see cref="VaultItem"/>) and the
/// sync accessors of a plain entity (<see cref="Order"/>). The one sync call of <see cref="VaultItem"/> carries a
/// pragma, because DYNDB147 is the point of that call.
/// </summary>
[Trait("Category", "Unit")]
public class AsyncReadAnalyzerTests
{
    // Compiled, never run: the response types have no public constructor
    private static async Task NotReported(
        BatchGetResponse batch, TransactionGetResponse transaction, BatchPartiQLResponse partiql,
        CompoundEntityResult compound, OperationContextData context)
    {
        var options = new FluentDynamoDbOptions();

        // Plain entity: the synchronous accessors are the right ones
        _ = batch.GetItem<Order>(0);
        _ = batch.GetItems<Order>(0, 1);
        _ = transaction.GetItemsRange<Order>(0, 1);
        _ = partiql.GetItems<Order>(0);
        _ = compound.GetEntities<Order>();
        _ = context.DeserializeRawItem<Order>();

        // Entity with [Encrypted]: the async twins
        _ = await batch.GetItemAsync<VaultItem>(0);
        _ = await batch.GetItemsAsync<VaultItem>(new[] { 0, 1 });
        _ = await batch.GetItemsRangeAsync<VaultItem>(0, 1);
        _ = await transaction.GetItemAsync<VaultItem>(0);
        _ = await partiql.GetItemsAsync<VaultItem>(0);
        _ = await compound.GetEntitiesAsync<VaultItem>();
        _ = await compound.GetFirstEntityAsync<VaultItem>();
        _ = await context.DeserializeRawItemAsync<VaultItem>(options);
        _ = await context.DeserializePostOperationValueAsync<VaultItem>(options);
    }

    [Fact]
    public async Task AsyncTwinCalls_Compile_WithDyndb147AsAnError()
    {
        // The proof is that NotReported compiles. Nothing runs here: the methods need a DynamoDB response.
        await Task.CompletedTask;
        Assert.NotNull(typeof(AsyncReadAnalyzerTests).GetMethod(
            nameof(NotReported), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static));
    }

    [Fact]
    public void SyncAccessor_WithAnEncryptedEntity_IsReportedAtBuildTime_AndStillThrowsAtRunTime()
    {
        var context = new OperationContextData
        {
            RawItem = new Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>
            {
                ["pk"] = new Amazon.DynamoDBv2.Model.AttributeValue { S = "v1" },
            },
        };

        // DYNDB147 is reported for this call (warning, error in this project); the pragma keeps the build green on
        // purpose, because the run-time exception is what the test checks
#pragma warning disable DYNDB147
        var call = () => context.DeserializeRawItem<VaultItem>();
#pragma warning restore DYNDB147

        Assert.Throws<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>(call);
    }
}
