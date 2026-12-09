using Xunit;

namespace ConsumerApp;

/// <summary>
/// Issue #383. The real proof is that this project compiles with <see cref="FormatEscapingItem"/> and
/// <see cref="FormatEscapingTimeItem"/> and <see cref="FormatEscapingKeyItem"/> (Format and key specifiers with backslashes, quotes and verbatim literals).
/// These tests also run the generated code.
/// </summary>
[Trait("Category", "Unit")]
public class FormatEscapingTests
{
    private static readonly System.DateTime Instant = new System.DateTime(2024, 12, 25, 14, 30, 45, System.DateTimeKind.Utc);

    [Fact]
    public void Entity_WritesAndReadsFormatsWithBackslashesAndQuotes()
    {
        var entity = new FormatEscapingItem
        {
            Pk = "p",
            When = Instant,
            WhenVerbatim = Instant,
            Offset = new System.DateTimeOffset(Instant),
            Day = new System.DateOnly(2024, 12, 25),
            Amount = 3.5m,
        };

        var item = FormatEscapingItem.ToDynamoDb(entity);

        Assert.Equal("2024-12-25T14:30:45Z", item["seen_at"].S);
        Assert.Equal("2024-12-25T14:30:45Z", item["seen_verbatim"].S);
        Assert.Equal("2024-12-25T14:30:45Z", item["seen_offset"].S);
        Assert.Equal("2024-12-25", item["seen_day"].S);
        Assert.Equal("3.500", item["amount"].S);

        var loaded = FormatEscapingItem.FromDynamoDb<FormatEscapingItem>(item);
        Assert.Equal(Instant, loaded.When);
        Assert.Equal(System.DateTimeKind.Utc, loaded.When.Kind);
        Assert.Equal(Instant, loaded.WhenVerbatim);
        Assert.Equal(new System.DateOnly(2024, 12, 25), loaded.Day);
        Assert.Equal(3.5m, loaded.Amount);
    }

    [Fact]
    public void Entity_WritesAndReadsAQuotedTimeFormat()
    {
        var item = FormatEscapingTimeItem.ToDynamoDb(new FormatEscapingTimeItem { Pk = "p", Quoted = new System.TimeOnly(14, 30), QuotedVerbatim = new System.TimeOnly(9, 5) });

        Assert.Equal("14h30", item["quoted"].S);
        Assert.Equal("09h05", item["quotedVerbatim"].S);

        var loaded = FormatEscapingTimeItem.FromDynamoDb<FormatEscapingTimeItem>(item);
        Assert.Equal(new System.TimeOnly(14, 30), loaded.Quoted);
        Assert.Equal(new System.TimeOnly(9, 5), loaded.QuotedVerbatim);
    }

    [Fact]
    public void ComputedKey_BuildsAndReadsSpecifiersWithBackslashes()
    {
        var entity = new FormatEscapingKeyItem { Day = Instant, Marker = "m", Time = new System.TimeOnly(9, 5), Name = "n" };

        var item = FormatEscapingKeyItem.ToDynamoDb(entity);

        Assert.Equal("G#2024-12-25T14:30:45Z#M#m", item["pk"].S);
        Assert.Equal(item["pk"].S, FormatEscapingKeyItem.Keys.Pk(Instant, "m"));
        Assert.Equal("T#09:05#N#n", item["sk"].S);
        Assert.Equal(item["sk"].S, FormatEscapingKeyItem.Keys.Sk(new System.TimeOnly(9, 5), "n"));

        var loaded = FormatEscapingKeyItem.FromDynamoDb<FormatEscapingKeyItem>(item);
        Assert.Equal(Instant, loaded.Day);
        Assert.Equal("m", loaded.Marker);
        Assert.Equal(new System.TimeOnly(9, 5), loaded.Time);
        Assert.Equal("n", loaded.Name);
    }
}
