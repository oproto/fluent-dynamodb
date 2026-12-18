using System.Globalization;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.UnitTests.Entities;

namespace Oproto.FluentDynamoDb.UnitTests.Entities;

/// <summary>
/// GitHub issue #379 at run time: the mapper of an entity whose <c>DateTimeKind</c> or <c>Format</c> is spelled as a named
/// constant, with a static import, a cast, a parenthesis, a concatenation, an interpolated constant or a raw string behaves
/// as if the argument were written as a literal. The expected text is computed in the test, so the tests hold in every machine
/// time zone; run the project with the TZ environment variable set to check the zones.
/// </summary>
public class DateTimeAttributeSpellingTests
{
    private static DateTime Value(DateTimeKind kind) => new(2025, 3, 4, 22, 30, 0, 123, kind);

    public static IEnumerable<object[]> ValueKinds() =>
        new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified }.Select(kind => new object[] { kind });

    [Theory]
    [MemberData(nameof(ValueKinds))]
    public void EverySpellingOfDeclaredUtc_ConvertsToUtcOnAPut(DateTimeKind valueKind)
    {
        var value = Value(valueKind);
        var expected = value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        var item = DateTimeAttributeSpellingEntity.ToDynamoDb(new DateTimeAttributeSpellingEntity
        {
            Pk = "p",
            KindLiteral = value, KindFull = value, KindUsingStatic = value, KindConst = value, KindCast = value,
            KindCastConst = value, KindParenthesized = value, KindNullable = value, KindLocalUsingStatic = value,
            FormatLiteral = value, FormatConst = value, FormatConcat = value, FormatVerbatim = value,
            FormatParenthesized = value, FormatInterpolated = value, FormatRaw = value, Both = value,
        });
        foreach (var attribute in new[] { "k_literal", "k_full", "k_using_static", "k_const", "k_cast", "k_cast_const", "k_parenthesized", "k_nullable" })
        {
            item[attribute].S.Should().Be(expected, $"{attribute} declares Utc");
        }
        item["k_local_using_static"].S.Should().Be(value.ToLocalTime().ToString("O", CultureInfo.InvariantCulture), "k_local_using_static declares Local");
    }

    [Theory]
    [MemberData(nameof(ValueKinds))]
    public void EverySpellingOfAFormat_AppliesTheFormat(DateTimeKind valueKind)
    {
        var value = Value(valueKind);
        var item = DateTimeAttributeSpellingEntity.ToDynamoDb(new DateTimeAttributeSpellingEntity
        {
            Pk = "p",
            FormatLiteral = value, FormatConst = value, FormatConcat = value, FormatVerbatim = value,
            FormatParenthesized = value, FormatInterpolated = value, FormatRaw = value, Both = value,
        });
        var expected = value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var attribute in new[] { "f_literal", "f_const", "f_concat", "f_verbatim", "f_parenthesized", "f_interpolated", "f_raw" })
        {
            item[attribute].S.Should().Be(expected, $"{attribute} declares the format yyyy-MM-dd");
        }
        item["kind_and_format"].S.Should().Be(value.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Both declares Utc and the format");
    }

    // The read labels the result with the declared kind, for every spelling.
    [Fact]
    public void EverySpellingOfDeclaredUtc_ReadsUtc()
    {
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p" } };
        foreach (var attribute in new[] { "k_literal", "k_full", "k_using_static", "k_const", "k_cast", "k_cast_const", "k_parenthesized", "k_nullable" })
        {
            item[attribute] = new AttributeValue { S = "2025-03-04T15:30:00.1230000+01:00" };
        }
        item["k_local_using_static"] = new AttributeValue { S = "2025-03-04T15:30:00.1230000Z" };
        var entity = DateTimeAttributeSpellingEntity.FromDynamoDb<DateTimeAttributeSpellingEntity>(item);
        var instant = new DateTime(2025, 3, 4, 14, 30, 0, 123, DateTimeKind.Utc);
        foreach (var read in new[] { entity.KindLiteral, entity.KindFull, entity.KindUsingStatic, entity.KindConst, entity.KindCast, entity.KindCastConst, entity.KindParenthesized, entity.KindNullable!.Value })
        {
            read.Kind.Should().Be(DateTimeKind.Utc);
            read.Should().Be(instant);
        }
        entity.KindLocalUsingStatic.Kind.Should().Be(DateTimeKind.Local);
        entity.KindLocalUsingStatic.ToUniversalTime().Should().Be(new DateTime(2025, 3, 4, 15, 30, 0, 123, DateTimeKind.Utc));
    }

    // The generated metadata carries the declared kind and format of every spelling, so the lambda translators convert too (#378).
    [Fact]
    public void Metadata_CarriesTheKindAndFormatOfEverySpelling()
    {
        var properties = DateTimeAttributeSpellingEntity.GetEntityMetadata().Properties.ToDictionary(p => p.PropertyName);
        foreach (var name in new[] { "KindLiteral", "KindFull", "KindUsingStatic", "KindConst", "KindCast", "KindCastConst", "KindParenthesized", "KindNullable", "Both" })
        {
            properties[name].DateTimeKind.Should().Be(DateTimeKind.Utc, name);
        }
        properties["KindLocalUsingStatic"].DateTimeKind.Should().Be(DateTimeKind.Local);
        foreach (var name in new[] { "FormatLiteral", "FormatConst", "FormatConcat", "FormatVerbatim", "FormatParenthesized", "FormatInterpolated", "FormatRaw", "Both" })
        {
            properties[name].Format.Should().Be("yyyy-MM-dd", name);
        }
    }
}

public class DateTimeAttributeSpellingReadOfOldTextTests
{
    // Items written while the Format was ignored hold the full O text: the Format that now applies does not parse it.
    [Fact]
    public void FormatSpelledAsConstant_ReadOfTextWrittenWithoutIt_Throws()
    {
        var item = new Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["f_const"] = new() { S = "2025-03-04T15:30:00.1230000Z" },
        };
        var act = () => DateTimeAttributeSpellingEntity.FromDynamoDb<DateTimeAttributeSpellingEntity>(item);
        act.Should().Throw<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>().WithMessage("*'FormatConst'*");
    }
}
