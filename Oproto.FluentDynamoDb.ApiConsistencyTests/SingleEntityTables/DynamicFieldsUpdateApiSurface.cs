using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

/// <summary>
/// API surface compile tests for DynamicFieldCollection.ChangesOnly() inside a Set lambda (issue #235).
/// Expression trees cannot contain calls that use optional or named arguments (CS0854, CS0853),
/// so only the parameterless and positional overloads are valid here.
/// </summary>
public class DynamicFieldsUpdateApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task ChangesOnlyInsideSetLambda_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        var table = new DynamicFieldsTable(client, "dynamicFields", options: null);
        DynamicFieldCollection dynamicFields = new DynamicFieldCollection();

        // === Parameterless overload (resets change tracking) ===
        await table.Update("pk", "sk")
            .Set(x => new DynamicFieldsEntityUpdateModel { DynamicFields = dynamicFields.ChangesOnly() })
            .UpdateAsync();

        // === Positional overload (preserves tracking for retries) ===
        await table.Update("pk", "sk")
            .Set(x => new DynamicFieldsEntityUpdateModel { DynamicFields = dynamicFields.ChangesOnly(false) })
            .UpdateAsync();

        // === Combined with other properties and a condition ===
        await table.Update("pk", "sk")
            .Set(x => new DynamicFieldsEntityUpdateModel
            {
                Version = x.Version + 1,
                DynamicFields = dynamicFields.ChangesOnly()
            })
            .Where(x => x.Version == 1)
            .UpdateAsync();

        // === Outside expression trees the named argument still compiles ===
        DynamicFieldCollection changes = dynamicFields.ChangesOnly(resetTracking: false);
    }
}
