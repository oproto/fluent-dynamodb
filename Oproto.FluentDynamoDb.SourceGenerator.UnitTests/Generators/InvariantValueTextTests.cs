using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Providers.Encryption;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issues #277 and #305 (maintainer decision A2, a hard switch): the text that the generated mapper writes and
/// reads for a scalar value does not depend on the current culture. A number goes into <c>N</c> with <c>.</c> as the
/// decimal separator, and an encrypted number, <see cref="DateTime"/>, <see cref="DateTimeOffset"/>,
/// <see cref="DateOnly"/> and <see cref="TimeOnly"/> is the invariant round-trip text (<c>"O"</c> for the dates and
/// times). The reader accepts only that text: there is no fallback to the old current-culture text, and a text such
/// as <c>3,5</c> fails instead of reading as 35.
/// </summary>
/// <remarks>
/// Every test runs under en-US, de-DE, en-GB, fr-FR and ar-SA. <see cref="CultureInfo.CurrentCulture"/> is set in the
/// test and restored afterwards.
/// </remarks>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2077:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class InvariantValueTextTests
{
    private static readonly string Ns = NextNamespace("Inv");

    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "en-GB", "fr-FR", "ar-SA" }.Select(c => new object[] { c });

    private static readonly string Source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {Ns}
{{
    [DynamoDbTable(""plain"")]
    public partial class Plain
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""price"")] public decimal Price {{ get; set; }}
        [DynamoDbAttribute(""rate"")] public double Rate {{ get; set; }}
        [DynamoDbAttribute(""ratio"")] public float Ratio {{ get; set; }}
        [DynamoDbAttribute(""count"")] public int Count {{ get; set; }}
        [DynamoDbAttribute(""big"")] public long Big {{ get; set; }}
        [DynamoDbAttribute(""small"")] public short Small {{ get; set; }}
        [DynamoDbAttribute(""tiny"")] public byte Tiny {{ get; set; }}
        [DynamoDbAttribute(""stiny"")] public sbyte STiny {{ get; set; }}
        [DynamoDbAttribute(""us"")] public ushort US {{ get; set; }}
        [DynamoDbAttribute(""ui"")] public uint UI {{ get; set; }}
        [DynamoDbAttribute(""ul"")] public ulong UL {{ get; set; }}
        [DynamoDbAttribute(""offset"")] public DateTimeOffset Offset {{ get; set; }}
        [DynamoDbAttribute(""day"")] public DateOnly Day {{ get; set; }}
        [DynamoDbAttribute(""at"")] public TimeOnly At {{ get; set; }}
        [DynamoDbAttribute(""prices"")] public List<decimal> Prices {{ get; set; }} = new();
        [DynamoDbAttribute(""rates"")] public HashSet<double> Rates {{ get; set; }} = new();
        [TimeToLive][DynamoDbAttribute(""ttl"")] public DateTime Expires {{ get; set; }}
    }}

    [DynamoDbTable(""secret"")]
    public partial class Secret
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [Encrypted][DynamoDbAttribute(""price"")] public decimal Price {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""rate"")] public double Rate {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""ratio"")] public float Ratio {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""count"")] public int Count {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""big"")] public long Big {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""small"")] public short Small {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""tiny"")] public byte Tiny {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""stiny"")] public sbyte STiny {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""us"")] public ushort US {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""ui"")] public uint UI {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""ul"")] public ulong UL {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""flag"")] public bool Flag {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""id"")] public Guid Id {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""span"")] public TimeSpan Span {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""mark"")] public char Mark {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""when"")] public DateTime When {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""whenutc"", DateTimeKind = DateTimeKind.Utc)] public DateTime WhenUtc {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""offset"")] public DateTimeOffset Offset {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""day"")] public DateOnly Day {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""at"")] public TimeOnly At {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""countn"")] public int? CountN {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""pricen"")] public decimal? PriceN {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""whenn"")] public DateTime? WhenN {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""atn"")] public TimeOnly? AtN {{ get; set; }}
    }}
}}";

    private static readonly Lazy<(Type Plain, Type Secret)> Types = new(() =>
    {
        var plain = CompileTypes(Source, $"{Ns}.Plain", $"{Ns}.Plain");
        return (plain.EntityType, plain.Assembly.GetType($"{Ns}.Secret", throwOnError: true)!);
    });

    // ---- The values -----------------------------------------------------------------------------------------

    private static readonly DateTimeOffset Offset = new(2024, 12, 28, 14, 30, 45, 123, TimeSpan.FromHours(2));
    private static readonly DateTime WhenValue = new DateTime(2024, 12, 28, 14, 30, 45, 123, DateTimeKind.Unspecified).AddTicks(4567);
    private static readonly DateTime WhenUtcValue = new DateTime(2024, 12, 28, 14, 30, 45, 123, DateTimeKind.Utc).AddTicks(4567);
    private static readonly TimeOnly AtValue = new(14, 30, 45, 123, 456);

    private static object NewPlain()
    {
        var e = Activator.CreateInstance(Types.Value.Plain)!;
        Set(e, "Pk", "p");
        Set(e, "Price", 1234567.891m);
        Set(e, "Rate", 0.1d);
        Set(e, "Ratio", 1.25f);
        Set(e, "Count", -5);
        Set(e, "Big", long.MinValue);
        Set(e, "Small", (short)-12345);
        Set(e, "Tiny", (byte)200);
        Set(e, "STiny", (sbyte)-100);
        Set(e, "US", (ushort)65000);
        Set(e, "UI", 4000000000u);
        Set(e, "UL", ulong.MaxValue);
        Set(e, "Offset", Offset);
        Set(e, "Day", new DateOnly(2024, 12, 28));
        Set(e, "At", AtValue);
        Set(e, "Prices", new List<decimal> { 1.5m, 2.25m });
        Set(e, "Rates", new HashSet<double> { 0.5, 1234567.891 });
        Set(e, "Expires", new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        return e;
    }

    private static object NewSecret()
    {
        var e = Activator.CreateInstance(Types.Value.Secret)!;
        Set(e, "Pk", "p");
        Set(e, "Price", 1234567.891m);
        Set(e, "Rate", 0.1d);
        Set(e, "Ratio", 1.25f);
        Set(e, "Count", -5);
        Set(e, "Big", long.MinValue);
        Set(e, "Small", (short)-12345);
        Set(e, "Tiny", (byte)200);
        Set(e, "STiny", (sbyte)-100);
        Set(e, "US", (ushort)65000);
        Set(e, "UI", 4000000000u);
        Set(e, "UL", ulong.MaxValue);
        Set(e, "Flag", true);
        Set(e, "Id", Guid.Parse("11111111-2222-3333-4444-555555555555"));
        Set(e, "Span", new TimeSpan(-3, -4, -5, -6, -789));
        Set(e, "Mark", 'q');
        Set(e, "When", WhenValue);
        Set(e, "WhenUtc", WhenUtcValue);
        Set(e, "Offset", Offset);
        Set(e, "Day", new DateOnly(2024, 12, 28));
        Set(e, "At", AtValue);
        Set(e, "CountN", 7);
        Set(e, "PriceN", 3.5m);
        Set(e, "WhenN", WhenValue);
        Set(e, "AtN", AtValue);
        return e;
    }

    /// <summary>The plaintext that each property of <see cref="NewSecret"/> encrypts, in every culture.</summary>
    private static readonly Dictionary<string, string> ExpectedSecretText = new()
    {
        ["Price"] = "1234567.891",
        ["Rate"] = "0.1",
        ["Ratio"] = "1.25",
        ["Count"] = "-5",
        ["Big"] = "-9223372036854775808",
        ["Small"] = "-12345",
        ["Tiny"] = "200",
        ["STiny"] = "-100",
        ["US"] = "65000",
        ["UI"] = "4000000000",
        ["UL"] = "18446744073709551615",
        // Unchanged by the fix: bool, Guid, TimeSpan (tick count) and char were culture independent already
        ["Flag"] = "True",
        ["Id"] = "11111111-2222-3333-4444-555555555555",
        ["Span"] = new TimeSpan(-3, -4, -5, -6, -789).Ticks.ToString(CultureInfo.InvariantCulture),
        ["Mark"] = "q",
        // "O": the ticks and the kind are kept, and the seconds of a TimeOnly (the old Put wrote HH:mm)
        ["When"] = "2024-12-28T14:30:45.1234567",
        ["WhenUtc"] = "2024-12-28T14:30:45.1234567Z",
        ["Offset"] = "2024-12-28T14:30:45.1230000+02:00",
        ["Day"] = "2024-12-28",
        ["At"] = "14:30:45.1234560",
        ["CountN"] = "7",
        ["PriceN"] = "3.5",
        ["WhenN"] = "2024-12-28T14:30:45.1234567",
        ["AtN"] = "14:30:45.1234560",
    };

    // ---- Plain properties: N, S, NS, L ----------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Plain_WritesTheInvariantTextInEveryCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var item = ToItem(Types.Value.Plain, NewPlain(), options: null);

            item["price"].N.Should().Be("1234567.891");
            item["rate"].N.Should().Be("0.1");
            item["ratio"].N.Should().Be("1.25");
            item["count"].N.Should().Be("-5");
            item["big"].N.Should().Be("-9223372036854775808");
            item["small"].N.Should().Be("-12345");
            item["tiny"].N.Should().Be("200");
            item["stiny"].N.Should().Be("-100");
            item["us"].N.Should().Be("65000");
            item["ui"].N.Should().Be("4000000000");
            item["ul"].N.Should().Be("18446744073709551615");
            item["offset"].S.Should().Be("2024-12-28T14:30:45.1230000+02:00");
            item["day"].S.Should().Be("2024-12-28");
            item["at"].S.Should().Be("14:30:45.1234560");
            item["prices"].L.Select(v => v.N).Should().Equal("1.5", "2.25");
            item["rates"].NS.OrderBy(n => n, StringComparer.Ordinal).Should().Equal("0.5", "1234567.891");
            item["ttl"].N.Should().Be(new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Plain_ReadsAnItemThatWasWrittenUnderAnotherCulture(string culture)
    {
        // Written under en-US and read under the culture of the test: 1234567.891 must not read as 1234567891
        var item = default(Dictionary<string, AttributeValue>)!;
        WithCulture("en-US", () => item = ToItem(Types.Value.Plain, NewPlain(), options: null));

        WithCulture(culture, () =>
        {
            var read = ReadSync(Types.Value.Plain, item);
            Describe(read).Should().Be(Describe(NewPlain()),
                $"the item must read back the same values under {culture}");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Plain_RoundTripsUnderTheSameCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var read = ReadSync(Types.Value.Plain, ToItem(Types.Value.Plain, NewPlain(), options: null));
            Describe(read).Should().Be(Describe(NewPlain()));
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Plain_ExtremeFloatingPointValuesRoundTripWithoutLosingDigits(string culture)
    {
        WithCulture(culture, () =>
        {
            foreach (var (name, value) in new (string, object)[]
            {
                ("Rate", 1234567.891d), ("Rate", 0.1d), ("Rate", double.MaxValue), ("Rate", double.Epsilon), ("Rate", -double.MaxValue),
                ("Ratio", float.Epsilon), ("Ratio", float.MaxValue), ("Ratio", 0.1f), ("Ratio", 16777217f),
                ("Price", decimal.MaxValue), ("Price", decimal.MinValue), ("Price", 0.0000000000000000000000000001m),
            })
            {
                var entity = NewPlain();
                Set(entity, name, value);
                var item = ToItem(Types.Value.Plain, entity, options: null);
                item[name.ToLowerInvariant()].N.Should().NotContain(",").And.NotContain(" ");
                Get(ReadSync(Types.Value.Plain, item), name).Should().Be(value, $"{name} {value} under {culture}");
            }
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Plain_ATextWithACommaIsRejectedAndNeverReadAsAnotherNumber(string culture)
    {
        WithCulture(culture, () =>
        {
            foreach (var (property, text) in new[]
            {
                ("price", "3,5"), ("rate", "3,5"), ("ratio", "3,5"), ("price", "1.234,5"), ("rate", "1,234.5"),
                ("count", "1,000"), ("big", "1,000"), ("small", "1,5"), ("ui", "1,000"),
            })
            {
                var item = ToItem(Types.Value.Plain, NewPlain(), options: null);
                item[property] = new AttributeValue { N = text };
                Action read = () => ReadSync(Types.Value.Plain, item);
                var thrown = read.Should().Throw<Exception>($"{property} = '{text}' under {culture} must not read as another value").Which;
                FormatExceptionIn(thrown).Should().BeTrue($"{property} = '{text}': {thrown.Message}");
            }
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Plain_DecimalRejectsExponentAndGroupTextButDoubleAndFloatKeepTheExponent(string culture)
    {
        // decimal.Parse("1E-300", NumberStyles.Float) silently returns 0. A decimal is written without an exponent, so
        // the read does not allow one. A double or float round-trip text can have one.
        WithCulture(culture, () =>
        {
            foreach (var text in new[] { "1E-300", "1E5", "1e5", "1E+2", "3,5", "1,234.5", " 3.5", "3.5 ", "1\u00A0234.5" })
            {
                var item = ToItem(Types.Value.Plain, NewPlain(), options: null);
                item["price"] = new AttributeValue { N = text };
                Action read = () => ReadSync(Types.Value.Plain, item);
                var thrown = read.Should().Throw<Exception>($"decimal '{text}' under {culture} must not read as another value").Which;
                FormatExceptionIn(thrown).Should().BeTrue($"price = '{text}': {thrown.Message}");
            }
            foreach (var (property, text, expected) in new (string, string, object)[]
            {
                ("rate", "1E-05", 1E-05d), ("rate", "1.5E+20", 1.5E+20d), ("ratio", "1E-05", 1E-05f), ("ratio", "-1.5", -1.5f),
            })
            {
                var item = ToItem(Types.Value.Plain, NewPlain(), options: null);
                item[property] = new AttributeValue { N = text };
                Get(ReadSync(Types.Value.Plain, item), property == "rate" ? "Rate" : "Ratio").Should().Be(expected, $"{property} '{text}' under {culture}");
            }
            var plain = ToItem(Types.Value.Plain, NewPlain(), options: null);
            plain["price"] = new AttributeValue { N = "-0.0000000000000000000000000001" };
            Get(ReadSync(Types.Value.Plain, plain), "Price").Should().Be(-0.0000000000000000000000000001m);
        });
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public void Encrypted_DecimalRejectsExponentTextButDoubleAndFloatKeepTheExponent(string culture)
    {
        WithCulture(culture, () =>
        {
            foreach (var text in new[] { "1E-300", "1E5", "1e5", "3,5", "1,234.5", " 3.5" })
            {
                var encryptor = new TestEncryptor();
                var item = ToItemAsync(Types.Value.Secret, NewSecret(), encryptor);
                Replace(item, encryptor, "price", text);
                Action read = () => ReadAsync(Types.Value.Secret, item, encryptor);
                var thrown = read.Should().Throw<Exception>($"decimal '{text}' under {culture} must not read as another value").Which;
                FormatExceptionIn(thrown).Should().BeTrue($"price = '{text}': {thrown.Message}");
            }
            var ok = new TestEncryptor();
            var secret = ToItemAsync(Types.Value.Secret, NewSecret(), ok);
            Replace(secret, ok, "rate", "1E-05");
            Replace(secret, ok, "ratio", "1E-05");
            var read2 = ReadAsync(Types.Value.Secret, secret, ok);
            Get(read2, "Rate").Should().Be(1E-05d);
            Get(read2, "Ratio").Should().Be(1E-05f);
        });
    }
    // ---- Integers under a culture with a non-ASCII negative sign (maintainer decision I2) --------------------

    [Fact]
    public void Integers_UnderSvSE_UseTheAsciiMinusInNAndInEncryptedText()
    {
        // sv-SE writes the negative sign as U+2212 (MINUS SIGN) in ToString(). DynamoDB rejects that in an N attribute,
        // and the same text went into an encrypted integer. The integer text is invariant now.
        WithCulture("sv-SE", () =>
        {
            var item = ToItem(Types.Value.Plain, NewPlain(), options: null);
            item["count"].N.Should().Be("-5");
            item["big"].N.Should().Be("-9223372036854775808");
            item["small"].N.Should().Be("-12345");
            item["stiny"].N.Should().Be("-100");
            foreach (var name in new[] { "count", "big", "small", "stiny" })
                item[name].N.Should().NotContain("\u2212", name).And.StartWith("-", name);
            Describe(ReadSync(Types.Value.Plain, item)).Should().Be(Describe(NewPlain()));

            var encryptor = new TestEncryptor();
            var secret = ToItemAsync(Types.Value.Secret, NewSecret(), encryptor);
            encryptor.Plaintexts["Count"].Should().Be("-5");
            encryptor.Plaintexts["Big"].Should().Be("-9223372036854775808");
            encryptor.Plaintexts["Small"].Should().Be("-12345");
            encryptor.Plaintexts["STiny"].Should().Be("-100");
            Describe(ReadAsync(Types.Value.Secret, secret, encryptor)).Should().Be(Describe(NewSecret()));
        });
    }

    // ---- Encrypted properties --------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Encrypted_WritesTheSameInvariantPlaintextInEveryCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var encryptor = new TestEncryptor();
            ToItemAsync(Types.Value.Secret, NewSecret(), encryptor);

            encryptor.Plaintexts.Should().BeEquivalentTo(ExpectedSecretText);
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Encrypted_RoundTripsEveryTypeUnderTheSameCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var encryptor = new TestEncryptor();
            var item = ToItemAsync(Types.Value.Secret, NewSecret(), encryptor);
            var read = ReadAsync(Types.Value.Secret, item, encryptor);

            Describe(read).Should().Be(Describe(NewSecret()));
            ((DateTime)Get(read, "WhenUtc")!).Kind.Should().Be(DateTimeKind.Utc);
            ((TimeOnly)Get(read, "At")!).Should().Be(AtValue, "the seconds of a TimeOnly are kept");
            ((DateTime)Get(read, "When")!).Ticks.Should().Be(WhenValue.Ticks, "the fractional seconds of a DateTime are kept");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Encrypted_ReadsAnItemThatWasWrittenUnderAnotherCulture(string culture)
    {
        var encryptor = new TestEncryptor();
        var item = default(Dictionary<string, AttributeValue>)!;
        WithCulture("en-US", () => item = ToItemAsync(Types.Value.Secret, NewSecret(), encryptor));

        WithCulture(culture, () => Describe(ReadAsync(Types.Value.Secret, item, encryptor)).Should().Be(Describe(NewSecret())));
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Encrypted_AnOldTextThatEqualsTheNewFormStillReads(string culture)
    {
        // Under en-US or the invariant culture the old text of these types is the new text, so an old item reads.
        WithCulture(culture, () =>
        {
            var encryptor = new TestEncryptor();
            var item = ToItemAsync(Types.Value.Secret, NewSecret(), encryptor);
            Replace(item, encryptor, "price", "3.5");
            Replace(item, encryptor, "rate", "1234567.891");
            Replace(item, encryptor, "ratio", "1.25");
            Replace(item, encryptor, "count", "-5");
            Replace(item, encryptor, "flag", "False");

            var read = ReadAsync(Types.Value.Secret, item, encryptor);
            Get(read, "Price").Should().Be(3.5m, "an en-US text '3.5' reads as 3.5 under every culture, never as 35");
            Get(read, "Rate").Should().Be(1234567.891d);
            Get(read, "Ratio").Should().Be(1.25f);
            Get(read, "Count").Should().Be(-5);
            Get(read, "Flag").Should().Be(false);
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Encrypted_AnOldCurrentCultureNumberTextIsRejectedAndNeverReadAsAnotherNumber(string culture)
    {
        WithCulture(culture, () =>
        {
            foreach (var (property, text) in new[]
            {
                ("price", "3,5"), ("price", "1234567,891"), ("price", "1.234.567,891"), ("price", "1 234 567,891"), ("price", "1\u00A0234\u00A0567,891"),
                ("rate", "3,5"), ("rate", "1234567,891"), ("rate", "1.234.567,891"),
                ("ratio", "1,25"), ("ratio", "3,5"),
                ("count", "1.000"), ("count", "1,000"), ("big", "1,000"), ("small", "1,5"), ("ui", "1,000"),
                // an old negative integer written under sv-SE (U+2212 MINUS SIGN)
                ("count", "\u22125"), ("big", "\u22125"), ("small", "\u22125"),
            })
            {
                var encryptor = new TestEncryptor();
                var item = ToItemAsync(Types.Value.Secret, NewSecret(), encryptor);
                Replace(item, encryptor, property, text);
                Action read = () => ReadAsync(Types.Value.Secret, item, encryptor);
                var thrown = read.Should().Throw<Exception>($"{property} = '{text}' under {culture} must not read as another value").Which;
                FormatExceptionIn(thrown).Should().BeTrue($"{property} = '{text}': {thrown.Message}");
            }
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Encrypted_AnOldCurrentCultureDateAndTimeTextIsRejectedAndNeverReadAsAnotherValue(string culture)
    {
        WithCulture(culture, () =>
        {
            foreach (var (property, text) in new[]
            {
                // DateTime: the old Put wrote DateTime.ToString() of the current culture
                ("when", "28.12.2024 14:30:45"),          // de-DE
                ("when", "12/28/2024 2:30:45 PM"),        // en-US
                ("when", "12/28/2024 14:30:45"),          // invariant general
                ("when", "01/02/2024 10:00:00"),          // en-GB: 1 February, but a month-first parse reads January 2
                ("when", "28/12/2024 14:30:45"),          // fr-FR
                ("when", "2024-12-28 14:30:45"),
                ("when", "2024-12-28T14:30:45"),          // no fractional digits: not "O"
                ("whenutc", "28.12.2024 14:30:45"),
                ("whenutc", "01/02/2024 10:00:00"),
                ("whenn", "01/02/2024 10:00:00"),
                // DateTimeOffset
                ("offset", "28.12.2024 14:30:45 +02:00"),
                ("offset", "12/28/2024 2:30:45 PM +02:00"),
                ("offset", "01/02/2024 10:00:00 +00:00"),
                // DateOnly
                ("day", "28.12.2024"),
                ("day", "12/28/2024"),
                ("day", "01/02/2024"),
                ("day", "28/12/2024"),
                // TimeOnly: the old Put wrote the short pattern, which dropped the seconds
                ("at", "14:30"),
                ("at", "2:30 PM"),
                ("at", "14:30:45"),
                ("atn", "14:30"),
            })
            {
                var encryptor = new TestEncryptor();
                var item = ToItemAsync(Types.Value.Secret, NewSecret(), encryptor);
                Replace(item, encryptor, property, text);
                Action read = () => ReadAsync(Types.Value.Secret, item, encryptor);
                var thrown = read.Should().Throw<Exception>($"{property} = '{text}' under {culture} must not read as another value").Which;
                FormatExceptionIn(thrown).Should().BeTrue($"{property} = '{text}': {thrown.Message}");
            }
        });
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------

    private static void WithCulture(string name, Action action)
    {
        var original = CultureInfo.CurrentCulture;
        var originalUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            CultureInfo.CurrentCulture.Name.Should().Be(name, "the culture must exist on this machine for the test to prove anything");
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }

    private static bool FormatExceptionIn(Exception? ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            if (current is FormatException)
                return true;
        }

        return false;
    }

    private static void Set(object instance, string name, object? value) =>
        instance.GetType().GetProperty(name)!.SetValue(instance, value);

    private static Dictionary<string, AttributeValue> ToItem(Type type, object entity, FluentDynamoDbOptions? options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2)
            .MakeGenericMethod(type);
        return (Dictionary<string, AttributeValue>)Invoke(method, entity, options)!;
    }

    private static object ReadSync(Type type, Dictionary<string, AttributeValue> item)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return Invoke(method, item, null)!;
    }

    private static Dictionary<string, AttributeValue> ToItemAsync(Type type, object entity, TestEncryptor encryptor)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDbAsync" && m.IsGenericMethod).MakeGenericMethod(type);
        return AwaitResult<Dictionary<string, AttributeValue>>(Invoke(method,
            new object?[] { entity, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None }));
    }

    private static object ReadAsync(Type type, Dictionary<string, AttributeValue> item, TestEncryptor encryptor)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return AwaitResult<object>(Invoke(method,
            new object?[] { item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None }));
    }

    /// <summary>Replaces the ciphertext of an attribute with the encryption of a plaintext that an older version wrote.</summary>
    private static void Replace(Dictionary<string, AttributeValue> item, TestEncryptor encryptor, string attribute, string plaintext)
    {
        item[attribute] = new AttributeValue { B = new MemoryStream(encryptor.Encrypt(plaintext)) };
    }

    private static object? Invoke(MethodInfo method, object? first, FluentDynamoDbOptions? options) =>
        Invoke(method, new[] { first, options });

    private static object? Invoke(MethodInfo method, object?[] arguments)
    {
        try
        {
            return method.Invoke(null, arguments);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static T AwaitResult<T>(object? task)
    {
        ((Task)task!).GetAwaiter().GetResult();
        return (T)task!.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    private sealed class TestEncryptor : IFieldEncryptor
    {
        public Dictionary<string, string> Plaintexts { get; } = new();

        public byte[] Encrypt(string plaintext) => System.Text.Encoding.UTF8.GetBytes(plaintext).Select(b => (byte)(b ^ 0x5A)).ToArray();

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        {
            Plaintexts[fieldName] = System.Text.Encoding.UTF8.GetString(plaintext);
            return Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());
        }

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
    }
}
