using Oproto.FluentDynamoDb.Mapping;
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
