using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Xunit;
namespace Oproto.FluentDynamoDb.UnitTests.TtlRange;
/// <summary>
/// GitHub issue #446: a <c>[TimeToLive]</c> property accepts every instant from 1970-01-01 on, whatever its type. DynamoDB takes any
/// Number of Unix epoch seconds and the seconds of a date after 2038-01-19 03:14:07 are an ordinary 64-bit number, so the mapper has
/// no upper bound (a <see cref="DateTime"/> was rejected after 2038 and a <see cref="DateTimeOffset"/> never was). The expected
/// number is computed with <see cref="DateTimeOffset.ToUnixTimeSeconds"/> in the test, so the tests hold in every machine time zone.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "TimeToLive")]
public class TtlRangeTests
{
    private static readonly IAmazonDynamoDB Client = Substitute.For<IAmazonDynamoDB>();
    private const string BeforeTheEpoch = "is before Unix epoch (1970-01-01). TTL values must be after 1970-01-01.";
    /// <summary>The last second that fits 32 bits, the second after it, a round year and the last second of the DateTime range.</summary>
    public static IEnumerable<object[]> Instants() => new[]
    {
        new DateTime(2038, 1, 19, 3, 14, 7, DateTimeKind.Utc),
        new DateTime(2038, 1, 19, 3, 14, 8, DateTimeKind.Utc),
        new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc),
    }.Select(value => new object[] { value });
    public static IEnumerable<object[]> LateClockValues() =>
        new[] { DateTimeKind.Local, DateTimeKind.Unspecified }.SelectMany(kind => new[]
        {
            new DateTime(2038, 1, 19, 3, 14, 8, kind),
            new DateTime(2100, 6, 15, 12, 30, 45, kind),
            new DateTime(2500, 1, 1, 0, 0, 0, kind),
        }).Select(value => new object[] { value });
    /// <summary>The number that a Put writes for a value: the Unix seconds of the instant (a local or unspecified value is local time).</summary>
    private static string Seconds(DateTime value) => new DateTimeOffset(value).ToUnixTimeSeconds().ToString();
    private static string Seconds(DateTimeOffset value) => value.ToUnixTimeSeconds().ToString();
    private static AttributeValue Stored(IDictionary<string, AttributeValue> item)
    {
        item["ttl"].S.Should().BeNull("a TTL value is stored in an N");
        return item["ttl"];
    }
    private static string Number(IDictionary<string, AttributeValue> values)
    {
        var numbers = values.Values.Where(v => v.N != null || v.S != "p" && v.S != "n").ToList();
        numbers.Should().ContainSingle();
        numbers[0].S.Should().BeNull("the TTL value of a lambda is the number a Put writes");
        return numbers[0].N;
    }
    // ---- Put and read back -------------------------------------------------------------------------------------
    [Theory]
    [MemberData(nameof(Instants))]
    public void DateTime_PutWritesTheSeconds_AndReadsTheValueBack(DateTime value)
    {
        var item = TtlRangeDt.ToDynamoDb(new TtlRangeDt { Ttl = value });
        Stored(item).N.Should().Be(Seconds(value));
        var read = TtlRangeDt.FromDynamoDb<TtlRangeDt>(item);
        read.Ttl.Should().Be(value);
        read.Ttl.Kind.Should().Be(DateTimeKind.Utc);
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public void NullableDateTime_PutWritesTheSeconds_AndReadsTheValueBack(DateTime value)
    {
        var item = TtlRangeDtNullable.ToDynamoDb(new TtlRangeDtNullable { Ttl = value });
        Stored(item).N.Should().Be(Seconds(value));
        TtlRangeDtNullable.FromDynamoDb<TtlRangeDtNullable>(item).Ttl.Should().Be(value);
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public void DateTimeOffset_PutWritesTheSeconds_AndReadsTheValueBack(DateTime instant)
    {
        var value = new DateTimeOffset(instant);
        var item = TtlRangeDto.ToDynamoDb(new TtlRangeDto { Ttl = value });
        Stored(item).N.Should().Be(Seconds(value));
        TtlRangeDto.FromDynamoDb<TtlRangeDto>(item).Ttl.Should().Be(value);
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public void NullableDateTimeOffset_PutWritesTheSeconds_AndReadsTheValueBack(DateTime instant)
    {
        var value = new DateTimeOffset(instant);
        var item = TtlRangeDtoNullable.ToDynamoDb(new TtlRangeDtoNullable { Ttl = value });
        Stored(item).N.Should().Be(Seconds(value));
        TtlRangeDtoNullable.FromDynamoDb<TtlRangeDtoNullable>(item).Ttl.Should().Be(value);
    }
    // A Local and an Unspecified value is local time: the stored number is the UTC instant, and the read returns it as Utc.
    [Theory]
    [MemberData(nameof(LateClockValues))]
    public void DateTime_LocalAndUnspecifiedAfter2038_AreWrittenAsTheirUtcInstant(DateTime value)
    {
        var item = TtlRangeDt.ToDynamoDb(new TtlRangeDt { Ttl = value });
        Stored(item).N.Should().Be(Seconds(value));
        TtlRangeDt.FromDynamoDb<TtlRangeDt>(item).Ttl.Should().Be(value.ToUniversalTime());
        TtlRangeDtNullable.FromDynamoDb<TtlRangeDtNullable>(TtlRangeDtNullable.ToDynamoDb(new TtlRangeDtNullable { Ttl = value })).Ttl.Should().Be(value.ToUniversalTime());
    }
    // DateTime.MaxValue is the usual "never expires" value. Its UTC clock time is 100 ns short of year 10000: the seconds are
    // 253402300799 (a division of the double TotalSeconds rounded them up to 253402300800, which no reader can convert back).
    // A Local or Unspecified value is local time, so in a zone east of UTC its instant is earlier (and in a zone west of UTC it is
    // clamped to MaxValue): the expected seconds come from ToUniversalTime().
    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void DateTime_MaxValue_IsWrittenAndReadBack(DateTimeKind kind)
    {
        var value = DateTime.SpecifyKind(DateTime.MaxValue, kind);
        var expectedSeconds = (value.ToUniversalTime().Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerSecond;
        if (kind == DateTimeKind.Utc)
        {
            expectedSeconds.Should().Be(253402300799);
        }
        var expectedRead = DateTime.UnixEpoch.AddSeconds(expectedSeconds);
        var item = TtlRangeDt.ToDynamoDb(new TtlRangeDt { Ttl = value });
        Stored(item).N.Should().Be(expectedSeconds.ToString());
        TtlRangeDt.FromDynamoDb<TtlRangeDt>(item).Ttl.Should().Be(expectedRead);
        var nullable = TtlRangeDtNullable.ToDynamoDb(new TtlRangeDtNullable { Ttl = value });
        Stored(nullable).N.Should().Be(expectedSeconds.ToString());
        TtlRangeDtNullable.FromDynamoDb<TtlRangeDtNullable>(nullable).Ttl.Should().Be(expectedRead);
    }
    [Fact]
    public void DateTimeOffset_MaxValue_IsWrittenAndReadBack()
    {
        var item = TtlRangeDto.ToDynamoDb(new TtlRangeDto { Ttl = DateTimeOffset.MaxValue });
        Stored(item).N.Should().Be("253402300799");
        TtlRangeDto.FromDynamoDb<TtlRangeDto>(item).Ttl.Should().Be(new DateTimeOffset(9999, 12, 31, 23, 59, 59, TimeSpan.Zero));
        var nullable = TtlRangeDtoNullable.ToDynamoDb(new TtlRangeDtoNullable { Ttl = DateTimeOffset.MaxValue });
        Stored(nullable).N.Should().Be("253402300799");
    }
    // The seconds are truncated, never rounded: a value 100 ns before a whole second is that second minus one, as for a DateTimeOffset.
    [Theory]
    [InlineData(2038, 1, 19, 3, 14, 7)]
    [InlineData(2100, 1, 1, 0, 0, 0)]
    [InlineData(2024, 6, 15, 12, 30, 45)]
    public void DateTime_SubSecondValue_IsTruncatedToTheSecond(int year, int month, int day, int hour, int minute, int second)
    {
        var wholeSecond = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc);
        var expected = new DateTimeOffset(wholeSecond).ToUnixTimeSeconds().ToString();
        foreach (var ticks in new[] { 1L, 5_000_000L, TimeSpan.TicksPerSecond - 1 })
        {
            var value = wholeSecond.AddTicks(ticks);
            Stored(TtlRangeDt.ToDynamoDb(new TtlRangeDt { Ttl = value })).N.Should().Be(expected, $"{value:O}");
            Stored(TtlRangeDto.ToDynamoDb(new TtlRangeDto { Ttl = new DateTimeOffset(value) })).N.Should().Be(expected, $"{value:O} as a DateTimeOffset");
        }
    }
    // ---- the lower bound stays -------------------------------------------------------------------------------------
    [Fact]
    public void TheEpochItself_IsWrittenAsZero()
    {
        var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Stored(TtlRangeDt.ToDynamoDb(new TtlRangeDt { Ttl = epoch })).N.Should().Be("0");
        Stored(TtlRangeDto.ToDynamoDb(new TtlRangeDto { Ttl = DateTimeOffset.UnixEpoch })).N.Should().Be("0");
    }
    [Fact]
    public void ValueBeforeTheEpoch_StillThrowsForEveryShape()
    {
        var before = new DateTime(1969, 12, 31, 23, 59, 59, DateTimeKind.Utc);
        var acts = new Dictionary<string, Action>
        {
            ["DateTime"] = () => TtlRangeDt.ToDynamoDb(new TtlRangeDt { Ttl = before }),
            ["DateTime?"] = () => TtlRangeDtNullable.ToDynamoDb(new TtlRangeDtNullable { Ttl = before }),
            ["DateTimeOffset"] = () => TtlRangeDto.ToDynamoDb(new TtlRangeDto { Ttl = new DateTimeOffset(before) }),
            ["DateTimeOffset?"] = () => TtlRangeDtoNullable.ToDynamoDb(new TtlRangeDtoNullable { Ttl = new DateTimeOffset(before) }),
        };
        foreach (var (shape, act) in acts)
        {
            var thrown = act.Should().Throw<DynamoDbMappingException>(shape).Which;
            thrown.Message.Should().Contain("'Ttl'", shape);
            var cause = thrown.InnerException.Should().BeOfType<ArgumentOutOfRangeException>(shape).Which;
            cause.Message.Should().Contain(BeforeTheEpoch, shape);
        }
    }
    // ---- a lambda writes the number a Put writes -----------------------------------------------------------------------
    [Theory]
    [MemberData(nameof(Instants))]
    public void DateTime_FilterConditionAndUpdate_AreTheNumberAPutWrites(DateTime value)
    {
        var table = new TtlRangeDtTable(Client, "ttl_dt");
        var expected = Seconds(value);
        Number(table.TtlRangeDts.Query(x => x.Pk == "p").WithFilter(x => x.Ttl > value).ToQueryRequest().ExpressionAttributeValues).Should().Be(expected, "filter");
        Number(table.TtlRangeDts.Query(x => x.Pk == "p", x => x.Ttl == value).ToQueryRequest().ExpressionAttributeValues).Should().Be(expected, "key condition and filter");
        Number(table.TtlRangeDts.Put(new TtlRangeDt { Ttl = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc) }).Where(x => x.Ttl <= value).ToPutItemRequest().ExpressionAttributeValues).Should().Be(expected, "put condition");
        Number(table.TtlRangeDts.Update("p").Set(x => new TtlRangeDtUpdateModel { Note = "n" }).Where(x => x.Ttl == value).ToUpdateItemRequest().ExpressionAttributeValues).Should().Be(expected, "update condition");
        Number(table.TtlRangeDts.Update("p").Set(x => new TtlRangeDtUpdateModel { Ttl = value }).ToUpdateItemRequest().ExpressionAttributeValues).Should().Be(expected, "update Set");
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public void NullableDateTime_FilterConditionAndUpdate_AreTheNumberAPutWrites(DateTime value)
    {
        var table = new TtlRangeDtNullableTable(Client, "ttl_dtn");
        var expected = Seconds(value);
        Number(table.TtlRangeDtNullables.Query(x => x.Pk == "p").WithFilter(x => x.Ttl > value).ToQueryRequest().ExpressionAttributeValues).Should().Be(expected, "filter");
        Number(table.TtlRangeDtNullables.Update("p").Set(x => new TtlRangeDtNullableUpdateModel { Ttl = value }).ToUpdateItemRequest().ExpressionAttributeValues).Should().Be(expected, "update Set");
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public void DateTimeOffset_FilterConditionAndUpdate_AreTheNumberAPutWrites(DateTime instant)
    {
        var value = new DateTimeOffset(instant);
        var table = new TtlRangeDtoTable(Client, "ttl_dto");
        var expected = Seconds(value);
        Number(table.TtlRangeDtos.Query(x => x.Pk == "p").WithFilter(x => x.Ttl > value).ToQueryRequest().ExpressionAttributeValues).Should().Be(expected, "filter");
        Number(table.TtlRangeDtos.Update("p").Set(x => new TtlRangeDtoUpdateModel { Note = "n" }).Where(x => x.Ttl == value).ToUpdateItemRequest().ExpressionAttributeValues).Should().Be(expected, "update condition");
        Number(table.TtlRangeDtos.Update("p").Set(x => new TtlRangeDtoUpdateModel { Ttl = value }).ToUpdateItemRequest().ExpressionAttributeValues).Should().Be(expected, "update Set");
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public void NullableDateTimeOffset_FilterConditionAndUpdate_AreTheNumberAPutWrites(DateTime instant)
    {
        var value = new DateTimeOffset(instant);
        var table = new TtlRangeDtoNullableTable(Client, "ttl_dton");
        var expected = Seconds(value);
        Number(table.TtlRangeDtoNullables.Query(x => x.Pk == "p").WithFilter(x => x.Ttl > value).ToQueryRequest().ExpressionAttributeValues).Should().Be(expected, "filter");
        Number(table.TtlRangeDtoNullables.Update("p").Set(x => new TtlRangeDtoNullableUpdateModel { Ttl = value }).ToUpdateItemRequest().ExpressionAttributeValues).Should().Be(expected, "update Set");
    }
    // A condition on DateTime.MaxValue or a value 100 ns below a whole second must find what a Put stored: the same seconds.
    [Fact]
    public void DateTime_LambdaOfTheEdgeValues_IsTheNumberAPutWrites()
    {
        var table = new TtlRangeDtTable(Client, "ttl_dt");
        foreach (var value in new[]
                 {
                     DateTime.MaxValue,
                     new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddTicks(TimeSpan.TicksPerSecond - 1),
                 })
        {
            var stored = Stored(TtlRangeDt.ToDynamoDb(new TtlRangeDt { Ttl = value })).N;
            Number(table.TtlRangeDts.Query(x => x.Pk == "p").WithFilter(x => x.Ttl == value).ToQueryRequest().ExpressionAttributeValues).Should().Be(stored, $"filter {value:O}");
            Number(table.TtlRangeDts.Update("p").Set(x => new TtlRangeDtUpdateModel { Ttl = value }).ToUpdateItemRequest().ExpressionAttributeValues).Should().Be(stored, $"update Set {value:O}");
        }
    }
}
