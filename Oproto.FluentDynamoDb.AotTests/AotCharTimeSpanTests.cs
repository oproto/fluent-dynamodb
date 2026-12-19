using System.Globalization;
using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// Maps char and TimeSpan properties through the generated mapper and translates a char filter and a TimeSpan
/// range condition, in the native binary (GitHub issue #285). A char is stored as a one-character string and a
/// TimeSpan as its tick count (N). The project uses invariant globalization, so no culture is switched here.
/// </summary>
public static class AotCharTimeSpanTests
{
    public static int Run()
    {
        Console.WriteLine("Running AotCharTimeSpanTests...");
        try
        {
            RunMapping();
            Console.WriteLine("  ✓ char, TimeSpan, nullable and list properties map through the generated mapper");
            RunTranslation();
            Console.WriteLine("  ✓ char filter sends a string and TimeSpan comparisons send tick counts");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  ✗ char and TimeSpan failed: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static void RunMapping()
    {
        var negative = -(TimeSpan.FromDays(2) + TimeSpan.FromTicks(7));
        var entity = new AotCharTimeSpanItem
        {
            Pk = "p",
            At = negative,
            C = '\0',
            CN = ' ',
            Ts = TimeSpan.MaxValue,
            TsN = TimeSpan.MinValue,
            CList = new List<char> { 'a', 'z' },
            TsList = new List<TimeSpan> { TimeSpan.FromTicks(1), negative },
        };

        var item = AotCharTimeSpanItem.ToDynamoDb(entity);
        Check(item["c"].S == "\0", "char stored as S");
        Check(item["tk"].N == "-1728000000007", "TimeSpan key stored as ticks");
        Check(item["ts"].N == "9223372036854775807", "TimeSpan.MaxValue stored as ticks");
        Check(item["tsList"].L[1].N == "-1728000000007", "TimeSpan list element stored as ticks");

        var loaded = AotCharTimeSpanItem.FromDynamoDb<AotCharTimeSpanItem>(item);
        Check(loaded.At == negative, "TimeSpan key read back");
        Check(loaded.C == '\0' && loaded.CN == ' ', "char and char? read back");
        Check(loaded.Ts == TimeSpan.MaxValue && loaded.TsN == TimeSpan.MinValue, "TimeSpan and TimeSpan? read back");
        Check(loaded.CList.SequenceEqual(new[] { 'a', 'z' }), "List<char> read back");
        Check(loaded.TsList.SequenceEqual(new[] { TimeSpan.FromTicks(1), negative }), "List<TimeSpan> read back");

        var sparse = AotCharTimeSpanItem.ToDynamoDb(new AotCharTimeSpanItem { Pk = "p", C = 'x' });
        Check(!sparse.ContainsKey("cN") && !sparse.ContainsKey("tsN"), "null nullables are omitted");
    }

    private static void RunTranslation()
    {
        var wanted = 'z';
        var span = TimeSpan.FromDays(-1);
        var context = NewContext();
        Expression<Func<AotCharTimeSpanItem, bool>> filter = x => x.C == wanted && x.Ts > span;

        var translated = new ExpressionTranslator().Translate(filter, context);

        Check(translated.Contains("AND"), "both conditions translated");
        var values = context.AttributeValues.AttributeValues.Values.ToList();
        Check(values.Any(v => v.S == "z" && v.N == null), "char compared as the string z, not the number 122");
        Check(values.Any(v => v.N == (-TimeSpan.TicksPerDay).ToString(CultureInfo.InvariantCulture)),
            "TimeSpan compared as its tick count");
    }

    private static ExpressionContext NewContext() => new ExpressionContext(
        new AttributeValueInternal(),
        new AttributeNameInternal(),
        AotCharTimeSpanItem.GetEntityMetadata(),
        ExpressionValidationMode.None);

    private static void Check(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Unexpected value: {what}");
        }
    }
}
