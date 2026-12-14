using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// Writes a <c>Strict</c> entity through the generated mapper in the native binary (GitHub issue #330, PR 4): a value with the declared
/// kind is written, a value with another kind throws <see cref="DynamoDbMappingException"/> with the property, the message holds no value,
/// and the exception of a list element and a map value reaches the caller. No reflection is involved.
/// </summary>
public static class AotStrictDateTimeTests
{
    public static int Run()
    {
        Console.WriteLine("Running AotStrictDateTimeTests...");
        try
        {
            RunWrites();
            Console.WriteLine("  ✓ a Strict entity writes values of the declared kind and rejects the others");
            RunTranslators();
            Console.WriteLine("  ✓ the expression translators check the Kind of conditions and update values of a Strict entity");
            RunKeyComponents();
            Console.WriteLine("  ✓ the key builders and the mapper check the Kind of the DateTime components of a Strict entity");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  ✗ Strict DateTime failed: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static void RunWrites()
    {
        var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
        var valid = new AotStrictDateTimeItem
        {
            Pk = "p",
            CreatedAt = utc,
            UpdatedAt = null,
            Dates = new List<DateTime> { utc },
            Meta = new Dictionary<string, DateTime> { ["k"] = utc },
            Inner = new AotStrictDateTimeInner { Moment = utc },
        };
        var item = AotStrictDateTimeItem.ToDynamoDb(valid);
        Check(item["created"].S == "2025-03-04T09:30:00.1230000Z", "a Utc value is written as UTC text");
        Check(item["dates"].L[0].S == "2025-03-04T09:30:00.1230000Z", "a Utc element is written");
        Check(item["meta"].M["k"].S == "2025-03-04T09:30:00.1230000Z", "a Utc map value is written");
        Check(item["nested_value"].M["moment"].S == "2025-03-04T09:30:00.1230000Z", "a nested value is written");
        Check(!item.ContainsKey("updated"), "a null value is not written and not checked");

        var marker = new DateTime(1987, 6, 5, 4, 3, 2, 987, DateTimeKind.Local);
        ExpectRejected(new AotStrictDateTimeItem { Pk = "p", CreatedAt = marker }, "CreatedAt", null);
        ExpectRejected(new AotStrictDateTimeItem { Pk = "p", CreatedAt = utc, UpdatedAt = utc }, "UpdatedAt", null);
        ExpectRejected(new AotStrictDateTimeItem { Pk = "p", CreatedAt = utc, Dates = new List<DateTime> { utc, marker } }, "Dates", "element 1");
        ExpectRejected(new AotStrictDateTimeItem { Pk = "p", CreatedAt = utc, Meta = new Dictionary<string, DateTime> { ["closed"] = marker } }, "Meta", "key 'closed'");
        ExpectRejected(new AotStrictDateTimeItem { Pk = "p", CreatedAt = utc, Inner = new AotStrictDateTimeInner { Moment = marker } }, "Moment", null);
    }

    // GitHub issue #330, PR 5: the translators read the generated metadata and compare Kind values; no reflection is involved
    private static void RunTranslators()
    {
        var metadata = AotStrictDateTimeItem.GetEntityMetadata();
        var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
        var marker = new DateTime(1987, 6, 5, 4, 3, 2, 987, DateTimeKind.Local);
        ExpressionContext Context() => new(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);

        var translator = new ExpressionTranslator();
        Expression<Func<AotStrictDateTimeItem, bool>> good = x => x.CreatedAt == utc && x.Dates == new List<DateTime> { utc };
        Check(translator.Translate(good, Context()).Length > 0, "a condition with the declared kind is translated");
        Expression<Func<AotStrictDateTimeItem, bool>> bad = x => x.CreatedAt >= marker;
        ExpectRejected(() => translator.Translate(bad, Context()), "CreatedAt");

        var updates = new UpdateExpressionTranslator(null, null, null, null);
        Expression<Func<AotStrictDateTimeItemUpdateExpressions, AotStrictDateTimeItemUpdateModel>> goodUpdate =
            x => new AotStrictDateTimeItemUpdateModel { CreatedAt = utc, Dates = new List<DateTime> { utc } };
        Check(updates.TranslateUpdateExpression(goodUpdate, Context()).Length > 0, "an update with the declared kind is translated");
        Expression<Func<AotStrictDateTimeItemUpdateExpressions, AotStrictDateTimeItemUpdateModel>> badUpdate =
            x => new AotStrictDateTimeItemUpdateModel { Dates = new List<DateTime> { utc, marker } };
        ExpectRejected(() => updates.TranslateUpdateExpression(badUpdate, Context()), "Dates");
    }

    // GitHub issue #330, PR 6: the check of a key component is a plain static call, no reflection
    private static void RunKeyComponents()
    {
        var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
        var local = new DateTime(2025, 3, 4, 9, 30, 0, 0, DateTimeKind.Local);
        var marker = new DateTime(1987, 6, 5, 4, 3, 2, 987, DateTimeKind.Unspecified);
        Check(AotStrictDateTimeKeyItem.Keys.Pk(utc, "m") == "2025-03-04T09:30:00.123Z#m", "a Utc component builds the key text of Lenient");
        var item = AotStrictDateTimeKeyItem.ToDynamoDb(new AotStrictDateTimeKeyItem { Day = utc, Marker = "m", Stamp = local, Zone = "z" });
        Check(item["pk"].S == "2025-03-04T09:30:00.123Z#m", "the mapper writes the key text of a Utc component");
        try
        {
            AotStrictDateTimeKeyItem.Keys.Pk(marker, "m");
            throw new InvalidOperationException("Keys.Pk: a component with another kind was not rejected");
        }
        catch (ArgumentException ex)
        {
            Check(ex.ParamName == "day", "Keys.Pk: the exception names the parameter");
            Check(!ex.Message.Contains("1987"), "Keys.Pk: the message holds no value");
        }
        try
        {
            AotStrictDateTimeKeyItem.ToDynamoDb(new AotStrictDateTimeKeyItem { Day = utc, Marker = "m", Stamp = utc, Zone = "z" });
            throw new InvalidOperationException("ToDynamoDb: a component with another kind was not rejected");
        }
        catch (DynamoDbMappingException ex)
        {
            Check(ex.PropertyName == "Stamp", "ToDynamoDb: the exception names the component");
        }
    }
    private static void ExpectRejected(Action translate, string property)
    {
        try
        {
            translate();
        }
        catch (ExpressionTranslationException ex)
        {
            Check(ex.Message.Contains($"Property '{property}' of AotStrictDateTimeItem"), $"{property}: the message names the entity and the property");
            Check(!ex.Message.Contains("1987") && !ex.ToString().Contains("1987"), $"{property}: the message holds no value");
            return;
        }
        throw new InvalidOperationException($"{property}: a value with another kind was not rejected");
    }

    private static void ExpectRejected(AotStrictDateTimeItem entity, string property, string? where)
    {
        try
        {
            AotStrictDateTimeItem.ToDynamoDb(entity);
        }
        catch (DynamoDbMappingException ex)
        {
            Check(ex.PropertyName == property, $"{property}: the exception names the property");
            Check(where == null || ex.Message.Contains(where), $"{property}: the message names {where}");
            Check(!ex.Message.Contains("1987") && !ex.ToString().Contains("1987"), $"{property}: the message holds no value");
            return;
        }
        throw new InvalidOperationException($"{property}: a value with another kind was not rejected");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Unexpected value: {what}");
        }
    }
}
