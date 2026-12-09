using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Providers.Encryption;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #381. (1) A property with <c>Format = "o"</c> read with <c>TryParseExact("o")</c>, which needs exactly seven
/// fraction digits, so ISO 8601 text from JavaScript (<c>...09:30:00.123Z</c>) or Go threw for the whole item, where the same
/// text read by a property without a <c>Format</c> was accepted. It is now read like a property without a <c>Format</c>.
/// (2) A property with no declared kind read a text with an offset as the clock of the machine, and a <c>Format</c> with a
/// zone (<c>o</c>, <c>zzz</c>, <c>K</c>) returned <c>Local</c> and the local clock for <c>Z</c> text. A property with no
/// declared kind now returns the date and time written in the text, with <c>DateTimeKind.Unspecified</c>, in every zone.
/// </summary>
/// <remarks>The time zone is set through <c>TZ</c> (Unix only), so the tests carry the <c>TimeZone</c> trait.</remarks>
[Collection("LocalTimeZone")]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DateTimeFormatReadTests
{
    private static readonly string Ns = NextNamespace("DtFmtRead");

    private const string Unspec = "new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Unspecified)";

    private static readonly MatrixProperty[] Properties =
    {
        // the property with Format = "o" and its twin without a Format, for each declared kind
        new("DateTime", "OUtc", Unspec, AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"o\""),
        new("DateTime", "PUtc", Unspec, AttributeArgs: ", DateTimeKind = DateTimeKind.Utc"),
        new("DateTime", "OLocal", Unspec, AttributeArgs: ", DateTimeKind = DateTimeKind.Local, Format = \"o\""),
        new("DateTime", "PLocal", Unspec, AttributeArgs: ", DateTimeKind = DateTimeKind.Local"),
        new("DateTime", "OUnspec", Unspec, AttributeArgs: ", DateTimeKind = DateTimeKind.Unspecified, Format = \"o\""),
        new("DateTime", "PUnspec", Unspec, AttributeArgs: ", DateTimeKind = DateTimeKind.Unspecified"),
        new("DateTime?", "OUtcNullable", Unspec, AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"o\""),
        // no declared kind
        new("DateTime", "ONone", Unspec, AttributeArgs: ", Format = \"o\""),
        new("DateTime", "PNone", Unspec),
        new("DateTime", "ZzzNone", Unspec, AttributeArgs: ", Format = \"yyyy-MM-dd'T'HH:mm:sszzz\""),
        new("DateTime", "KNone", Unspec, AttributeArgs: ", Format = \"yyyy-MM-dd'T'HH:mm:ssK\""),
        new("DateTime", "DateNone", Unspec, AttributeArgs: ", Format = \"yyyy-MM-dd\""),
        // collections
        new("List<DateTime>", "LiOUtc", "new()", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"o\"", Initializer: " = new();"),
        new("Dictionary<string, DateTime>", "MaOUtc", "new()", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"o\"", Initializer: " = new();"),
        new("Dictionary<string, DateTime>", "MaNone", "new()", Initializer: " = new();"),
    };

    private static readonly Lazy<CompiledSample> Sample = new(() => Compile(BuildMatrixSource(Ns, Properties), Ns));

    private static readonly string[] Zones = { "UTC", "America/Chicago", "Asia/Tokyo" };

    /// <summary>ISO 8601 text of the instant 09:30:00.123 UTC as other writers produce it.</summary>
    private static readonly string[] IsoTexts =
    {
        "2025-03-04T09:30:00.1230000Z",         // .NET "o"
        "2025-03-04T09:30:00.123Z",             // JavaScript toISOString()
        "2025-03-04T09:30:00Z",                 // no fraction
        "2025-03-04T09:30:00.123456+00:00",     // Python isoformat(): six digits
        "2025-03-04T09:30:00.123456789Z",       // Go RFC3339Nano: nine digits
        "2025-03-04T10:30:00.1230000+01:00",    // seven digits and an offset
        "2025-03-04T09:30:00.123",              // no zone, three digits
        "2025-03-04T09:30:00.1230000",          // no zone, seven digits
        "2025-03-04T09:30:00",                  // no zone, no fraction
    };

    public static IEnumerable<object[]> FormatOCases() =>
        from zone in Zones
        from text in IsoTexts
        from property in new[] { "Utc", "Local", "Unspec" }
        select new object[] { zone, text, property };

    private static void Set(Dictionary<string, AttributeValue> item, string property, string text) =>
        item["m_" + property.ToLowerInvariant()] = new AttributeValue { S = text };

    // ---- Problem 1: Format = "o" ----------------------------------------------------------------------------------

    /// <summary>A property with <c>Format = "o"</c> reads the text that the same property without a <c>Format</c> reads, to the same value.</summary>
    [Theory]
    [MemberData(nameof(FormatOCases))]
    public void FormatO_ReadsEveryIsoTextThatThePropertyWithoutAFormatReads(string zone, string text, string kind)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            Set(item, "O" + kind, text);
            Set(item, "P" + kind, text);
            foreach (var (label, read) in new[] { ("entity", sample.ReadEntity(item)), ("projection", sample.ReadProjection(item)) })
            {
                Describe(Get(read, "O" + kind)).Should().Be(Describe(Get(read, "P" + kind)), $"{label} '{text}' under {zone}");
            }
        });
    }

    [Theory]
    [MemberData(nameof(ZoneData))]
    public void FormatO_ReadsTheJavaScriptTextOfADeclaredUtcPropertyAsUtc(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            Set(item, "OUtc", "2025-03-04T09:30:00.123Z");
            Set(item, "OUtcNullable", "2025-03-04T09:30:00Z");
            var read = sample.ReadEntity(item);
            Describe(Get(read, "OUtc")).Should().Be(Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)));
            Describe(Get(read, "OUtcNullable")).Should().Be(Describe(new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc)));
        });
    }

    public static IEnumerable<object[]> ZoneData() => Zones.Select(zone => new object[] { zone });

    [Theory]
    [MemberData(nameof(ZoneData))]
    public void FormatO_StillRejectsTextThatIsNotADate(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            Set(item, "OUtc", "not a date");
            var act = () => sample.ReadEntity(item);
            act.Should().Throw<Exception>().Which.GetType().Name.Should().Be("DynamoDbMappingException");
        });
    }

    [Theory]
    [MemberData(nameof(ZoneData))]
    public void FormatO_OnAListAndADictionaryReadsTheShortIsoText(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item["m_lioutc"] = new AttributeValue { L = new List<AttributeValue> { new() { S = "2025-03-04T09:30:00.123Z" }, new() { S = "2025-03-04T09:30:00Z" } } };
            item["m_maoutc"] = new AttributeValue { M = new Dictionary<string, AttributeValue> { ["k"] = new() { S = "2025-03-04T09:30:00.123Z" } } };
            foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
            {
                ((List<DateTime>)Get(read, "LiOUtc")!).Select(d => Describe(d)).Should().Equal(
                    Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)),
                    Describe(new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc)));
                Describe(((Dictionary<string, DateTime>)Get(read, "MaOUtc")!)["k"]).Should().Be(Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)));
            }
        });
    }

    /// <summary>The text that a property with <c>Format = "o"</c> writes does not change.</summary>
    [Theory]
    [MemberData(nameof(ZoneData))]
    public void FormatO_WritesTheSameTextAsBefore(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var entity = sample.CreateEntity();
            var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
            entity.GetType().GetProperty("OUtc")!.SetValue(entity, utc);
            entity.GetType().GetProperty("ONone")!.SetValue(entity, utc);
            var item = sample.ToItem(entity);
            item["m_outc"].S.Should().Be("2025-03-04T09:30:00.1230000Z");
            item["m_onone"].S.Should().Be("2025-03-04T09:30:00.1230000Z");
        });
    }

    // ---- Problem 2: no declared kind ----------------------------------------------------------------------------------

    /// <summary>
    /// A property with no declared kind returns the date and time of the text with <c>Unspecified</c>: the zone designator
    /// is not applied, so the value is the same in every zone. A text that ends in <c>Z</c> and a text without a zone gave
    /// this result already on a property without a <c>Format</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(ZoneData))]
    public void UndeclaredKind_ReadsTheDateAndTimeOfTheTextInEveryZone(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var clock = Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Unspecified));
            var clockSeconds = Describe(new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Unspecified));
            var cases = new (string Property, string Text, string Expected)[]
            {
                ("PNone", "2025-03-04T09:30:00.1230000Z", clock),
                ("PNone", "2025-03-04T09:30:00.1230000+01:00", clock),
                ("PNone", "2025-03-04T09:30:00.1230000-06:00", clock),
                ("PNone", "2025-03-04T09:30:00.1230000", clock),
                ("PNone", "2025-03-04T09:30:00.123Z", clock),
                ("ONone", "2025-03-04T09:30:00.1230000Z", clock),
                ("ONone", "2025-03-04T09:30:00.1230000+01:00", clock),
                ("ONone", "2025-03-04T09:30:00.1230000", clock),
                ("ONone", "2025-03-04T09:30:00.123Z", clock),
                ("ZzzNone", "2025-03-04T09:30:00+00:00", clockSeconds),
                ("ZzzNone", "2025-03-04T09:30:00+01:00", clockSeconds),
                ("KNone", "2025-03-04T09:30:00Z", clockSeconds),
                ("KNone", "2025-03-04T09:30:00+01:00", clockSeconds),
                ("KNone", "2025-03-04T09:30:00", clockSeconds),
                ("DateNone", "2025-03-04", Describe(new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Unspecified))),
            };
            var mismatches = new List<string>();
            foreach (var (property, text, expected) in cases)
            {
                var item = sample.ToItem(sample.CreateEntity());
                Set(item, property, text);
                foreach (var (label, read) in new[] { ("entity", sample.ReadEntity(item)), ("projection", sample.ReadProjection(item)) })
                {
                    var actual = Describe(Get(read, property));
                    if (actual != expected)
                        mismatches.Add($"{label} {property} '{text}': {actual}, expected {expected}");
                }
            }
            mismatches.Should().BeEmpty($"an undeclared kind reads the same value in every zone ({zone})");
        });
    }

    /// <summary>A value of a dictionary with no declared kind is read like a scalar property with no declared kind.</summary>
    [Theory]
    [MemberData(nameof(ZoneData))]
    public void UndeclaredKind_ReadsADictionaryValueLikeAScalar(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item["m_manone"] = new AttributeValue
            {
                M = new Dictionary<string, AttributeValue>
                {
                    ["z"] = new() { S = "2025-03-04T09:30:00.1230000Z" },
                    ["off"] = new() { S = "2025-03-04T09:30:00.1230000+01:00" },
                    ["none"] = new() { S = "2025-03-04T09:30:00.1230000" },
                }
            };
            var expected = Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Unspecified));
            var map = (Dictionary<string, DateTime>)Get(sample.ReadEntity(item), "MaNone")!;
            map.Values.Select(d => Describe(d)).Should().OnlyContain(d => d == expected);
        });
    }

    /// <summary>A property with a declared kind is not changed by this fix: the text with an offset is the same instant in every zone.</summary>
    [Theory]
    [MemberData(nameof(ZoneData))]
    public void DeclaredKinds_KeepReadingAnOffsetAsTheSameInstant(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            Set(item, "OUtc", "2025-03-04T10:30:00.1230000+01:00");
            Set(item, "OUnspec", "2025-03-04T10:30:00.1230000+01:00");
            Set(item, "OLocal", "2025-03-04T10:30:00.1230000+01:00");
            var read = sample.ReadEntity(item);
            var instant = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
            Describe(Get(read, "OUtc")).Should().Be(Describe(instant));
            Describe(Get(read, "OUnspec")).Should().Be(Describe(DateTime.SpecifyKind(instant, DateTimeKind.Unspecified)));
            Describe(Get(read, "OLocal")).Should().Be(Describe(instant.ToLocalTime()));
        });
    }

    // ---- Encrypted ----------------------------------------------------------------------------------------------------

    private static readonly string EncNs = NextNamespace("DtFmtReadEnc");

    private static readonly MatrixProperty[] EncryptedProperties =
    {
        new("DateTime", "EncNone", Unspec, "[Encrypted]"),
    };

    private static readonly Lazy<CompiledSample> EncryptedSample = new(() => Compile(BuildMatrixSource(EncNs, EncryptedProperties), EncNs));

    /// <summary>An <c>[Encrypted]</c> property with no declared kind reads the text of a Put of a <c>Local</c> value (it has an offset) as the same clock in every zone.</summary>
    [Theory]
    [MemberData(nameof(ZoneData))]
    public void EncryptedUndeclaredKind_ReadsTheDateAndTimeOfTheTextInEveryZone(string zone)
    {
        var sample = EncryptedSample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var encryptor = new XorEncryptor();
            var expected = Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Unspecified));
            foreach (var text in new[] { "2025-03-04T09:30:00.1230000-06:00", "2025-03-04T09:30:00.1230000+09:00", "2025-03-04T09:30:00.1230000Z", "2025-03-04T09:30:00.1230000" })
            {
                var item = new Dictionary<string, AttributeValue>
                {
                    ["pk"] = new() { S = "p1" },
                    ["m_encnone"] = new() { B = new MemoryStream(encryptor.Encrypt(text)) },
                };
                var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
                var entity = ReadEntityAsync(sample.EntityType, item, options).GetAwaiter().GetResult();
                Describe(Get(entity, "EncNone")).Should().Be(expected, $"'{text}' under {zone}");
            }
        });
    }

    private static async Task<object> ReadEntityAsync(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        var task = (Task)method.Invoke(null, new object?[] { item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None })!;
        await task;
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    private sealed class XorEncryptor : IFieldEncryptor
    {
        public byte[] Encrypt(string plaintext) => System.Text.Encoding.UTF8.GetBytes(plaintext).Select(b => (byte)(b ^ 0x5A)).ToArray();
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
    }
}
