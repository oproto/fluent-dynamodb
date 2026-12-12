using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Metadata;
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

/// <summary>
/// Compile-time validation of the <c>DateTimeEnforcement</c> API (GitHub issue #330, docs/core-features/datetime-kind-guide.md).
/// The setting is accepted and validated; this version gives the modes no effect.
/// </summary>
public class DateTimeEnforcementApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public void AllDateTimeEnforcementPatterns_ShouldCompile()
    {
        // === The enum: Lenient (default), Declared, Strict ===
        DateTimeEnforcement lenient = DateTimeEnforcement.Lenient;
        DateTimeEnforcement declared = DateTimeEnforcement.Declared;
        DateTimeEnforcement strict = DateTimeEnforcement.Strict;

        // === The named property on the attributes (a table default, a nested type default, a property, a key component) ===
        var table = new DynamoDbTableAttribute("events") { DateTimeEnforcement = strict };
        var nested = new DynamoDbEntityAttribute { DateTimeEnforcement = declared };
        var property = new DynamoDbAttributeAttribute("ts") { DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = lenient };
        var component = new ExtractedAttribute("Pk", 0) { DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = strict };
        DateTimeEnforcement fromTable = table.DateTimeEnforcement;
        DateTimeEnforcement fromNested = nested.DateTimeEnforcement;
        DateTimeEnforcement fromProperty = property.DateTimeEnforcement;
        DateTimeEnforcement fromComponent = component.DateTimeEnforcement;
        DateTimeKind componentKind = component.DateTimeKind;

        // === The entities of the sample set use every placement (Entities/DateTimeEnforcementEntities.cs) ===
        var entity = new EnforcementEvent { Marker = "m", Day = new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Utc) };
        var window = new EnforcementWindow { From = DateTime.UtcNow, To = DateTime.UtcNow };

        // === The metadata does not carry the mode in this version ===
        EntityMetadata metadata = EnforcementEvent.GetEntityMetadata();
        DateTimeEnforcement? mode = metadata.Properties[0].DateTimeEnforcement;
    }
}
