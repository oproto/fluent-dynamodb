using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Utility;
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

/// <summary>
/// Compile-time validation of the <c>DateTimeEnforcement</c> API (GitHub issue #330, docs/core-features/datetime-kind-guide.md).
/// <c>Strict</c> checks the <c>Kind</c> of the attribute values that an entity writes (PR 4: the guard, the exception factory and the
/// Strict entity of the sample set), of the values of lambda conditions, filters, key conditions and updates (PR 5: the check of the
/// translators) and of the <c>DateTime</c> components of a computed key (PR 6: <c>[Extracted(DateTimeKind, DateTimeEnforcement)]</c>).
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

        // === A Strict entity: every DateTime declares its kind, and the mapper calls the guard ===
        var strictOrder = new StrictOrder { Pk = "p", CreatedAt = DateTime.UtcNow, Events = new List<DateTime> { DateTime.UtcNow } };
        Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> strictItem = StrictOrder.ToDynamoDb(strictOrder);
        // === A Strict key component: the key builder and the mapper check its Kind, and the declared kind never converts it (PR 6) ===
        string keyText = EnforcementEvent.Keys.Pk(DateTime.UtcNow, "m");
        Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> keyedItem = EnforcementEvent.ToDynamoDb(entity);
        // === The metadata carries the mode of a Strict DateTime property for the expression translators, and null for every other property ===
        EntityMetadata metadata = EnforcementEvent.GetEntityMetadata();
        DateTimeEnforcement? mode = metadata.Properties[0].DateTimeEnforcement;
    }

    [Fact(Skip = "API Surface Validation")]
    public void TheStrictGuardAndTheExceptionFactory_ShouldCompile()
    {
        // The guard is public so that generated code in the application's assembly can call it, and is hidden from IntelliSense
        DateTime checkedValue = DateTimeKindGuard.Require(DateTime.UtcNow, DateTimeKind.Utc, typeof(StrictOrder), "CreatedAt");
        DateTime argument = DateTimeKindGuard.RequireArgument(DateTime.UtcNow, DateTimeKind.Utc, "pK");
        DateTime instant = DateTimeKindGuard.RequireInstant(DateTime.UtcNow, typeof(StrictOrder), "ExpiresAt");
        DateTime element = DateTimeKindGuard.RequireElement(DateTime.UtcNow, DateTimeKind.Utc, typeof(StrictOrder), "Events", 0);
        DateTime mapValue = DateTimeKindGuard.RequireMapValue(DateTime.UtcNow, DateTimeKind.Utc, typeof(StrictOrder), "Marks", "key", includeKey: true);
        // The exception that a rejected value throws, and the factory that builds it
        DynamoDbMappingException mismatch = DynamoDbMappingException.DateTimeKindMismatch(typeof(StrictOrder), "CreatedAt", DateTimeKind.Utc, DateTimeKind.Local);
        DynamoDbMappingException inCollection = DynamoDbMappingException.DateTimeKindMismatch(typeof(StrictOrder), "Events", DateTimeKind.Utc, DateTimeKind.Local, "element 2");
        string? property = mismatch.PropertyName;
        Type? entityType = inCollection.EntityType;
    }

    [Fact(Skip = "API Surface Validation")]
    public void TheStrictCheckOfConditionAndUpdateValues_ShouldCompile()
    {
        // The translators call the checks with the raw value of a lambda before any conversion; both are public and hidden from IntelliSense
        EntityMetadata entityMetadata = EnforcementEvent.GetEntityMetadata();
        PropertyMetadata propertyMetadata = entityMetadata.Properties[0];
        object? condition = DateTimeKindChecks.ValidateConditionValue(DateTime.UtcNow, propertyMetadata);
        object? update = DateTimeKindChecks.ValidateUpdateValue(new List<DateTime> { DateTime.UtcNow }, propertyMetadata, entityMetadata, "EnforcementEvent");
        // A mismatch throws ExpressionTranslationException from Where, WithFilter or Set, with no value in the message
        ExpressionTranslationException? rejected = null;
        string? message = rejected?.Message;
    }
}
