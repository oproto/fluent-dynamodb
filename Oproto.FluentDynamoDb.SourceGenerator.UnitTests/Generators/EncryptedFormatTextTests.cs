using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using Amazon.DynamoDBv2.Model;
using Microsoft.CodeAnalysis;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// One declaration of the matrix of <see cref="EncryptedFormatTextTests"/>: an <c>[Encrypted]</c> property with a <c>Format</c>.
/// </summary>
/// <param name="Name">A short name; the entity gets <c>P{Name}</c> (encrypted with the Format), <c>T{Name}</c> (not encrypted, same Format, a twin of the
/// text a plain property stores) and <c>U{Name}</c> (encrypted, same kind, no Format: the invariant text that a Put of an earlier 1.2 build wrote).</param>
/// <param name="Type">The C# type.</param>
/// <param name="Format">The <c>Format</c>.</param>
/// <param name="Value">A C# expression of the value that is written.</param>
/// <param name="PutText">The plaintext that the Put must encrypt.</param>
/// <param name="Kind">The declared <c>DateTimeKind</c> name, or null.</param>
/// <param name="Read">What the read of <paramref name="PutText"/> returns when it is not the written value (a lossy format), or null.</param>
/// <param name="Applies">False for a type that ignores the Format (there is no plain twin).</param>
/// <param name="Unreadable">True when the text of the Format cannot be read back (hexadecimal with letters).</param>
/// <param name="PlainTwin">False for hexadecimal text with a letter (the plain twin cannot be read back either), and for a number type that a property that is not encrypted cannot declare a Format on (the generated read of
/// <c>short</c>, <c>byte</c>, <c>sbyte</c>, <c>ushort</c>, <c>uint</c> and <c>ulong</c> does not compile on develop), so there is no twin.</param>
/// <param name="PermutedShape">True when the Format has the shape of the old ISO text with permuted fields, so the old text reads under the Format.</param>
internal sealed record FormatCase(
    string Name,
    string Type,
    string Format,
    string Value,
    string PutText,
    string? Kind = null,
    Func<object?>? Read = null,
    bool Applies = true,
    bool Unreadable = false,
    bool PermutedShape = false,
    bool PlainTwin = true)
{
    public bool HasPlainTwin => Applies && PlainTwin;
    public string Args => (Kind != null ? $", DateTimeKind = DateTimeKind.{Kind}" : string.Empty) + $", Format = \"{Format}\"";
    public string KindArgs => Kind != null ? $", DateTimeKind = DateTimeKind.{Kind}" : string.Empty;
    public override string ToString() => Name;
}
/// <summary>
/// GitHub issue #425. A <c>Format</c> on an <c>[Encrypted]</c> property is applied before the value is encrypted, as on a property that
/// is not encrypted: the plaintext is the text of the Format. The read parses that text and falls back to the invariant text that
/// a Put of an earlier 1.2 build wrote (invariant-form compatibility; 1.1.1 culture text is DataMigration group 1). These tests compile one entity with the real generator and run its mappers (entity, projection) and
/// the stream mapper, under en-US and de-DE.
/// </summary>
[Collection("LocalTimeZone")]
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class EncryptedFormatTextTests
{
    private const string Secret = "SECRET-12/28/1990-9f3";
    private static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990", "1234,5", "01/02/2024" };
    private const string DtSample = "new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Utc).AddTicks(4567)";
    private static readonly DateTime DtUtcSample = new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Utc).AddTicks(4567);
    private static readonly string FloatText = 1.25f.ToString("F1", CultureInfo.InvariantCulture);
    private static readonly FormatCase[] Cases =
    {
        new("DtDate", "DateTime", "yyyy-MM-dd", DtSample, "2025-03-04", Read: () => new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Unspecified)),
        new("DtDotted", "DateTime", "dd.MM.yyyy", DtSample, "04.03.2025", Read: () => new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Unspecified)),
        new("DtMinuteUtc", "DateTime", "yyyy-MM-dd HH:mm", DtSample, "2025-03-04 09:30", Kind: "Utc", Read: () => new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc)),
        new("DtZ", "DateTime", "yyyy-MM-ddTHH:mm:ss.fffZ", DtSample, "2025-03-04T09:30:15.123Z", Read: () => new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Unspecified)),
        new("DtNullable", "DateTime?", "yyyy-MM-dd HH:mm", DtSample, "2025-03-04 09:30", Read: () => new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Unspecified)),
        new("DtLocal", "DateTime", "yyyy-MM-dd HH:mm", "DateTime.SpecifyKind(new DateTime(2025, 3, 4, 9, 30, 0), DateTimeKind.Local)", "2025-03-04 09:30", Kind: "Local"),
        new("DtRoundTrip", "DateTime", "o", DtSample, "2025-03-04T09:30:15.1234567Z", Kind: "Utc"),
        new("Offset", "DateTimeOffset", "yyyy-MM-dd HH:mm zzz", "new DateTimeOffset(2025, 3, 4, 9, 30, 15, 123, TimeSpan.FromMinutes(330))", "2025-03-04 09:30 +05:30",
            Read: () => new DateTimeOffset(2025, 3, 4, 9, 30, 0, TimeSpan.FromMinutes(330))),
        new("DateCompact", "DateOnly", "yyyyMMdd", "new DateOnly(2025, 3, 4)", "20250304"),
        new("DateDotted", "DateOnly", "dd.MM.yyyy", "new DateOnly(2025, 3, 4)", "04.03.2025"),
        new("DateDayFirstIso", "DateOnly", "yyyy-dd-MM", "new DateOnly(2025, 3, 4)", "2025-04-03", PermutedShape: true),
        new("TimeMinute", "TimeOnly", "HH:mm", "new TimeOnly(14, 30, 45, 123)", "14:30", Read: () => new TimeOnly(14, 30)),
        new("IntGrouped", "int", "N0", "1234567", "1,234,567"),
        new("IntPadded", "int", "D5", "42", "00042"),
        new("ShortPadded", "short", "D4", "(short)7", "0007", PlainTwin: false),
        new("BytePadded", "byte", "D3", "(byte)7", "007", PlainTwin: false),
        new("UIntGrouped", "uint", "N0", "4000000000u", "4,000,000,000", PlainTwin: false),
        new("ULongGrouped", "ulong", "N0", "18446744073709551615UL", "18,446,744,073,709,551,615", PlainTwin: false),
        new("SBytePadded", "sbyte", "D3", "(sbyte)-5", "-005", PlainTwin: false),
        new("UShortPadded", "ushort", "D5", "(ushort)42", "00042", PlainTwin: false),
        // Hexadecimal is not reversible, as on a property that is not encrypted: a text with a letter cannot be read back,
        // and a text of digits only reads as the decimal number (4096 is written as "1000", read as 1000).
        new("LongHexLetters", "long", "X", "255L", "FF", Unreadable: true, PlainTwin: false),
        new("LongHexDigits", "long", "X", "4096L", "1000", Read: () => 1000L),
        new("DecGrouped", "decimal", "N2", "1234567.89m", "1,234,567.89"),
        new("DecRounded", "decimal", "F2", "12345.6789m", "12345.68", Read: () => 12345.68m),
        new("DecNullable", "decimal?", "N2", "1234567.89m", "1,234,567.89"),
        new("DoubleExp", "double", "E3", "12345.6789d", "1.235E+004", Read: () => 12350d),
        new("FloatRounded", "float", "F1", "1.25f", FloatText, Read: () => float.Parse(FloatText, CultureInfo.InvariantCulture)),
        new("EnumNumber", "Hue", "D", "Hue.Green", "2"),
        new("EnumName", "Hue", "G", "Hue.Green", "Green"),
        new("EnumFlagsNames", "Perm", "F", "Perm.Read | Perm.Write", "Read, Write"),
        new("EnumFlagsNumber", "Perm", "D", "Perm.Read | Perm.Write", "3"),
        new("EnumNullableNumber", "Hue?", "D", "Hue.Green", "2"),
        // Types for which a property that is not encrypted rejects a Format (DYNDB128, DYNDB138, DYNDB145): there is no text to
        // copy, so the Format stays ignored, as the Put ignored it before.
        new("IgnoredString", "string", "X", "\"abc\"", "abc", Applies: false),
        new("IgnoredGuid", "Guid", "N", "Guid.Parse(\"6f9619ff-8b86-d011-b42d-00c04fc964ff\")", "6f9619ff-8b86-d011-b42d-00c04fc964ff", Applies: false),
        new("IgnoredBool", "bool", "X", "true", "True", Applies: false),
        new("IgnoredEnum", "Hue", "X", "Hue.Green", "Green", Applies: false),
    };
    private static readonly Dictionary<string, FormatCase> ByName = Cases.ToDictionary(c => c.Name);
    private const string HueAndPerm = "public enum Hue { Red = 1, Green = 2, Blue = 3 } [Flags] public enum Perm { None = 0, Read = 1, Write = 2 }";
    private static readonly string Ns = NextNamespace("EncFmt");
    private static readonly Lazy<CompiledSample> Sample = new(() =>
    {
        var properties = new List<MatrixProperty>();
        foreach (var c in Cases)
        {
            properties.Add(new MatrixProperty(c.Type, "P" + c.Name, c.Value, "[Encrypted]", c.Args));
            if (c.HasPlainTwin)
                properties.Add(new MatrixProperty(c.Type, "T" + c.Name, c.Value, string.Empty, c.Args));
            properties.Add(new MatrixProperty(c.Type, "U" + c.Name, c.Value, "[Encrypted]", c.KindArgs));
        }
        var compiled = Compile(BuildMatrixSource(Ns, properties, sharedTypes: HueAndPerm), Ns);
        compiled.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        return compiled;
    });
    private static readonly string StreamNs = NextNamespace("EncFmtStream");
    private static readonly Lazy<StreamCompilation> Stream = new(() =>
    {
        var cases = Cases.Select(c => new StreamCase(c.Name, c.Type, c.Value, "[Encrypted]", c.Args)).ToList();
        var source = StreamCompilation.BuildSource(StreamNs, cases, HueAndPerm);
        var compilation = StreamCompilation.Compile(source);
        compilation.CompileErrors.Select(d => d.ToString()).Should().BeEmpty();
        return compilation;
    });
    public static IEnumerable<object[]> CaseCultures() =>
        Cases.SelectMany(c => new[] { "en-US", "de-DE" }.Select(culture => new object[] { c.Name, culture }));
    public static IEnumerable<object[]> AppliedCaseCultures() =>
        Cases.Where(c => c.Applies && !c.PermutedShape).SelectMany(c => new[] { "en-US", "de-DE" }.Select(culture => new object[] { c.Name, culture }));
    public static IEnumerable<object[]> RejectionCaseCultures() =>
        Cases.Where(c => c.Type.TrimEnd('?') != "string").SelectMany(c => new[] { "en-US", "de-DE" }.Select(culture => new object[] { c.Name, culture }));
    // ---- 1. Put: the plaintext is the text of the Format -----------------------------------------------------------------
    // Proves: for every type that applies a Format the plaintext that the encryptor receives equals the S text of a property that is
    // not encrypted with the same Format and value, and the text of the table (so no second formatter exists); for a type that has no
    // Format on a plain property the plaintext is the one of the same property without a Format.
    [Theory]
    [MemberData(nameof(CaseCultures))]
    public async Task Put_EncryptsTheTextOfTheFormat(string name, string culture)
    {
        using var _ = new CultureScope(culture);
        var c = ByName[name];
        var sample = Sample.Value;
        var encryptor = new RecordingEncryptor();
        var item = await ToItemAsync(sample, sample.CreateEntity(), encryptor);
        encryptor.PlaintextOf("P" + name).Should().Be(c.PutText);
        if (c.HasPlainTwin)
            item["m_t" + name.ToLowerInvariant()].S.Should().Be(c.PutText, "a plain property with the same Format stores this text");
        encryptor.PlaintextOf("P" + name).Should().Be(c.Applies ? c.PutText : encryptor.PlaintextOf("U" + name));
    }
    // Proves: a property without a Format keeps the invariant plaintext of earlier 1.2 builds, under both cultures.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task Put_WithoutAFormat_KeepsTheInvariantText(string culture)
    {
        using var _ = new CultureScope(culture);
        var sample = Sample.Value;
        var encryptor = new RecordingEncryptor();
        await ToItemAsync(sample, sample.CreateEntity(), encryptor);
        encryptor.PlaintextOf("UDtDate").Should().Be("2025-03-04T09:30:15.1234567Z");
        encryptor.PlaintextOf("UDtMinuteUtc").Should().Be("2025-03-04T09:30:15.1234567Z");
        encryptor.PlaintextOf("UOffset").Should().Be("2025-03-04T09:30:15.1230000+05:30");
        encryptor.PlaintextOf("UDateCompact").Should().Be("2025-03-04");
        encryptor.PlaintextOf("UTimeMinute").Should().Be("14:30:45.1230000");
        encryptor.PlaintextOf("UIntGrouped").Should().Be("1234567");
        encryptor.PlaintextOf("UDecGrouped").Should().Be("1234567.89");
        encryptor.PlaintextOf("UDoubleExp").Should().Be("12345.6789");
        encryptor.PlaintextOf("ULongHexLetters").Should().Be("255");
        encryptor.PlaintextOf("UEnumNumber").Should().Be("Green");
        encryptor.PlaintextOf("UEnumFlagsNames").Should().Be("Read, Write");
    }
    // ---- 2. Read of the text that a Put of this version wrote ------------------------------------------------------------
    // Proves: Put, then read, returns the value (or the value that the Format keeps: a rounded number, a date without its time), for
    // the async entity mapper and the async projection mapper, under en-US and de-DE. Text of a Format that cannot be read back
    // (hexadecimal with a letter) throws a FormatException of the sanitized form.
    [Theory]
    [MemberData(nameof(CaseCultures))]
    public async Task Read_OfThePutText_ReturnsTheValue(string name, string culture)
    {
        using var _ = new CultureScope(culture);
        var c = ByName[name];
        var sample = Sample.Value;
        var encryptor = new RecordingEncryptor();
        var created = sample.CreateEntity();
        var item = await ToItemAsync(sample, created, encryptor, keepUnreadable: c.Unreadable);
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        if (c.Unreadable)
        {
            var caught = await CatchAsync(() => ReadEntityAsync(sample.EntityType, item, options));
            caught.Should().NotBeNull($"{c.PutText} is hexadecimal text with a letter: it cannot be read back, as on a plain property");
            ChainOfExceptions(caught!).Should().Contain(e => e is FormatException);
            return;
        }
        var expected = Describe(c.Read != null ? c.Read() : Get(created, "P" + name));
        Describe(Get(await ReadEntityAsync(sample.EntityType, item, options), "P" + name)).Should().Be(expected, $"entity read of '{c.PutText}'");
        Describe(Get(await ReadProjectionAsync(sample.ProjectionType, item, options), "P" + name)).Should().Be(expected, $"projection read of '{c.PutText}'");
    }
    // Proves: the Local and Utc kinds of the property are applied on the read of a text of the Format as on a plain property.
    [Fact]
    public void Read_OfADateTimeWithAKind_AppliesTheDeclaredKind_InEveryZone()
    {
        var sample = Sample.Value;
        foreach (var zone in new[] { "UTC", "America/Chicago", "Asia/Tokyo" })
        {
            DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () => Task.Run(async () =>
            {
                var encryptor = new RecordingEncryptor();
                var created = sample.CreateEntity();
                var item = await ToItemAsync(sample, created, encryptor);
                var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
                var entity = await ReadEntityAsync(sample.EntityType, item, options);
                var utc = (DateTime)Get(entity, "PDtMinuteUtc")!;
                utc.Kind.Should().Be(DateTimeKind.Utc, zone);
                utc.Ticks.Should().Be(new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc).Ticks, zone);
                var local = (DateTime)Get(entity, "PDtLocal")!;
                local.Kind.Should().Be(DateTimeKind.Local, zone);
                local.Ticks.Should().Be(new DateTime(2025, 3, 4, 9, 30, 0).Ticks, zone);
                Describe(Get(entity, "PDtLocal")).Should().Be(Describe(Get(entity, "TDtLocal")), "the plain twin reads the same");
            }).GetAwaiter().GetResult());
        }
    }
    // Proves: the converted value is formatted: a Local value written to a Utc property is written as its UTC clock time.
    [Fact]
    public void Put_OfALocalValueIntoAUtcProperty_FormatsTheUtcClockTime()
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone("Asia/Tokyo", () => Task.Run(async () =>
        {
            var entity = sample.CreateEntity();
            entity.GetType().GetProperty("PDtMinuteUtc")!.SetValue(entity, DateTime.SpecifyKind(new DateTime(2025, 3, 4, 9, 30, 0), DateTimeKind.Local));
            entity.GetType().GetProperty("TDtMinuteUtc")!.SetValue(entity, DateTime.SpecifyKind(new DateTime(2025, 3, 4, 9, 30, 0), DateTimeKind.Local));
            var encryptor = new RecordingEncryptor();
            var item = await ToItemAsync(sample, entity, encryptor);
            var utcClock = DateTime.SpecifyKind(new DateTime(2025, 3, 4, 9, 30, 0), DateTimeKind.Local).ToUniversalTime()
                .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            encryptor.PlaintextOf("PDtMinuteUtc").Should().Be(utcClock, "the local clock time is converted to UTC, then formatted");
            item["m_tdtminuteutc"].S.Should().Be(utcClock);
        }).GetAwaiter().GetResult());
    }
    // ---- 2b. DateTimeEnforcement.Strict ---------------------------------------------------------------------------------
    private static readonly string StrictNs = NextNamespace("EncFmtStrict");
    private static readonly Lazy<CompiledSample> StrictSample = new(() =>
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {StrictNs}
{{
    [DynamoDbTable(""strict"", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class StrictItem
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = ""p"";
        [Encrypted][DynamoDbAttribute(""when"", DateTimeKind = DateTimeKind.Utc, Format = ""yyyy-MM-dd HH:mm"")] public DateTime When {{ get; set; }}
    }}
}}";
        var compiled = CompileTypes(source, $"{StrictNs}.StrictItem", $"{StrictNs}.StrictItem");
        compiled.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        return compiled;
    });
    // Proves: under Strict, the kind check runs on the raw value before the text of the Format is built: a Utc value is written as the
    // text of the Format and reads back as Utc; a Local value is refused with a DynamoDbMappingException before any encryption.
    [Fact]
    public async Task Strict_ChecksTheKindFirst_ThenWritesTheTextOfTheFormat()
    {
        var sample = StrictSample.Value;
        var entity = Activator.CreateInstance(sample.EntityType)!;
        sample.EntityType.GetProperty("When")!.SetValue(entity, new DateTime(2025, 3, 4, 9, 30, 15, DateTimeKind.Utc));
        var encryptor = new RecordingEncryptor();
        var item = await ToItemAsync(sample, entity, encryptor);
        encryptor.PlaintextOf("When").Should().Be("2025-03-04 09:30");
        var read = await ReadEntityAsync(sample.EntityType, item, new FluentDynamoDbOptions().WithEncryption(encryptor));
        var when = (DateTime)Get(read, "When")!;
        when.Kind.Should().Be(DateTimeKind.Utc);
        when.Ticks.Should().Be(new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc).Ticks);
        sample.EntityType.GetProperty("When")!.SetValue(entity, new DateTime(2025, 3, 4, 9, 30, 15, DateTimeKind.Local));
        var strictEncryptor = new RecordingEncryptor();
        var caught = await CatchAsync(() => ToItemAsync(sample, entity, strictEncryptor));
        caught.Should().BeOfType<DynamoDbMappingException>();
        strictEncryptor.Calls.Should().Be(0, "nothing is encrypted for a value of the wrong kind");
    }
    // ---- 3. Read of the text that an older Put wrote: the fallback --------------------------------------------------------
    // Proves: the invariant text of earlier 1.2 builds (what the same property writes without a Format) reads through the fallback as
    // the same value that the property without a Format reads, except for the Formats of the permuted shape (see below).
    [Theory]
    [MemberData(nameof(AppliedCaseCultures))]
    public async Task Read_OfTheOldInvariantText_FallsBackToIt(string name, string culture)
    {
        using var _ = new CultureScope(culture);
        var sample = Sample.Value;
        var encryptor = new RecordingEncryptor();
        var item = await ToItemAsync(sample, sample.CreateEntity(), encryptor);
        var oldText = encryptor.PlaintextOf("U" + name);
        item["m_p" + name.ToLowerInvariant()] = Cipher(encryptor, oldText);
        item["m_u" + name.ToLowerInvariant()] = Cipher(encryptor, oldText);
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var entity = await ReadEntityAsync(sample.EntityType, item, options);
        var projection = await ReadProjectionAsync(sample.ProjectionType, item, options);
        var expected = Describe(Get(entity, "U" + name));
        Describe(Get(entity, "P" + name)).Should().Be(expected, $"the old text '{oldText}' must read as before");
        Describe(Get(projection, "P" + name)).Should().Be(expected, $"the old text '{oldText}' must read as before, in the projection");
    }
    // Pins: a Format that has the shape of the old ISO text with permuted fields reads the old text under the Format (the Format comes
    // first). 2025-03-04 is read as the 3rd of April by yyyy-dd-MM. A rewrite before the deploy is needed (DataMigration).
    [Fact]
    public async Task Read_OfAnOldIsoText_UnderAPermutedIsoFormat_ReadsItByTheFormat()
    {
        var sample = Sample.Value;
        var encryptor = new RecordingEncryptor();
        var item = await ToItemAsync(sample, sample.CreateEntity(), encryptor);
        item["m_pdatedayfirstiso"] = Cipher(encryptor, "2025-03-04");
        var entity = await ReadEntityAsync(sample.EntityType, item, new FluentDynamoDbOptions().WithEncryption(encryptor));
        Get(entity, "PDateDayFirstIso").Should().Be(new DateOnly(2025, 4, 3));
    }
    // Proves: a text that 1.1.1 wrote under de-DE for a date Format that has the same shape (dd.MM.yyyy) reads by the Format.
    [Fact]
    public async Task Read_OfAGermanDateText_UnderADayFirstFormat_ReadsTheDate()
    {
        var sample = Sample.Value;
        var encryptor = new RecordingEncryptor();
        var item = await ToItemAsync(sample, sample.CreateEntity(), encryptor);
        item["m_pdatedotted"] = Cipher(encryptor, "04.03.2025");
        var entity = await ReadEntityAsync(sample.EntityType, item, new FluentDynamoDbOptions().WithEncryption(encryptor));
        Get(entity, "PDateDotted").Should().Be(new DateOnly(2025, 3, 4));
    }
    // ---- 4. Texts that match neither form -------------------------------------------------------------------------------
    // Proves: a text that matches neither the Format nor the invariant form is rejected, and the exception, its chain, its Data and the
    // log hold no part of the text. A property that ignores the Format rejects it as before.
    [Theory]
    [MemberData(nameof(RejectionCaseCultures))]
    public async Task Read_OfATextOfNeitherForm_Throws_WithoutTheText(string name, string culture)
    {
        using var _ = new CultureScope(culture);
        var c = ByName[name];
        var sample = Sample.Value;
        foreach (var text in RejectedTexts(c))
        {
            var encryptor = new RecordingEncryptor();
            var item = await ToItemAsync(sample, sample.CreateEntity(), encryptor);
            item["m_p" + name.ToLowerInvariant()] = Cipher(encryptor, text);
            var logger = new TestLogger();
            var options = new FluentDynamoDbOptions().WithEncryption(encryptor).WithLogger(logger);
            foreach (var read in new Func<Task>[]
            {
                () => ReadEntityAsync(sample.EntityType, item, options),
                () => ReadProjectionAsync(sample.ProjectionType, item, options),
            })
            {
                var caught = await CatchAsync(read);
                caught.Should().NotBeNull($"'{name}' must reject the text {text.Length} characters long");
                AssertNoMarker(caught!, logger);
            }
        }
    }
    private static IEnumerable<string> RejectedTexts(FormatCase c)
    {
        yield return Secret;
        var baseType = c.Type.TrimEnd('?');
        if (baseType is "int" or "short" or "byte" or "uint" or "ulong" or "sbyte" or "ushort" or "long" or "decimal" or "double" or "float")
        {
            // The text that 1.1.1 wrote under de-DE, and a text that a group separator makes ambiguous
            yield return "1234,5";
            yield return "3,5";
        }
        if (baseType is "DateTime" or "DateTimeOffset" or "DateOnly" or "TimeOnly")
        {
            yield return "01/02/2024 10:00:00";
            yield return "12/28/1990";
        }
    }
    private static void AssertNoMarker(Exception caught, TestLogger logger)
    {
        var texts = ChainTexts(caught).ToList();
        foreach (var entry in logger.LogEntries)
        {
            texts.Add(entry.Message);
            texts.AddRange((entry.Args ?? Array.Empty<object>()).Select(a => a?.ToString() ?? string.Empty));
            if (entry.Exception != null)
                texts.AddRange(ChainTexts(entry.Exception));
        }
        texts.Where(t => Markers.Any(m => t.Contains(m, StringComparison.OrdinalIgnoreCase))).Should().BeEmpty("no text of the chain or of the log may hold the decrypted value");
    }
    private static IEnumerable<string> ChainTexts(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Exception>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var ex = pending.Pop();
            if (!seen.Add(ex)) continue;
            yield return ex.Message;
            yield return ex.ToString();
            foreach (System.Collections.DictionaryEntry entry in ex.Data)
                yield return $"{entry.Key}={entry.Value}";
            if (ex is DynamoDbMappingException mapping)
            {
                foreach (var kvp in mapping.Context)
                    yield return $"{kvp.Key}={kvp.Value}";
                foreach (var kvp in mapping.DynamoDbItem ?? new Dictionary<string, AttributeValue>())
                    yield return kvp.Value.B != null ? Encoding.UTF8.GetString(kvp.Value.B.ToArray()) : kvp.Value.S ?? kvp.Value.N ?? string.Empty;
            }
            if (ex is AggregateException aggregate)
                foreach (var inner in aggregate.InnerExceptions) pending.Push(inner);
            if (ex.InnerException != null) pending.Push(ex.InnerException);
        }
    }
    // Pins: the exception of a text that fails both parses is the sanitized FormatException of today.
    [Fact]
    public async Task Read_OfATextOfNeitherForm_ThrowsTheSanitizedMessage()
    {
        var sample = Sample.Value;
        var encryptor = new RecordingEncryptor();
        var item = await ToItemAsync(sample, sample.CreateEntity(), encryptor);
        item["m_pdtdate"] = Cipher(encryptor, Secret);
        var caught = await CatchAsync(() => ReadEntityAsync(sample.EntityType, item, new FluentDynamoDbOptions().WithEncryption(encryptor)));
        var format = ChainOfExceptions(caught!).OfType<FormatException>().Single();
        format.Message.Should().Be("The decrypted value of 'PDtDate' is not a valid DateTime in the expected invariant text form.");
        format.InnerException.Should().BeNull();
    }
    private static IEnumerable<Exception> ChainOfExceptions(Exception root)
    {
        for (var ex = root; ex != null; ex = ex.InnerException)
            yield return ex;
    }
    // ---- 5. The stream mapper ----------------------------------------------------------------------------------------------
    // Proves: the stream mapper (FromDynamoDbStreamAsync) reads the text of the Format and, through the fallback, the old text, and
    // rejects another text without holding it. It shares the generated read with the entity mapper.
    [Theory]
    [MemberData(nameof(CaseCultures))]
    public async Task StreamMapper_ReadsTheTextOfTheFormat_AndTheOldText(string name, string culture)
    {
        using var _ = new CultureScope(culture);
        var c = ByName[name];
        var compilation = Stream.Value;
        var index = Array.IndexOf(Cases, c);
        var type = StreamTestRunner.TypeOf(compilation.RequireAssembly(), StreamNs, StreamCompilation.ClassName(index));
        var matrix = Sample.Value;
        var matrixEncryptor = new RecordingEncryptor();
        var matrixItem = await ToItemAsync(matrix, matrix.CreateEntity(), matrixEncryptor);
        var oldText = matrixEncryptor.PlaintextOf("U" + name);
        var created = StreamTestRunner.Create(type);
        var expected = Describe(c.Read != null ? c.Read() : StreamTestRunner.Get(created, "V"));
        if (!c.Unreadable)
        {
            var read = await ReadStreamAsync(type, new RecordingEncryptor(), c.PutText);
            Describe(StreamTestRunner.Get(read!, "V")).Should().Be(expected, $"stream read of '{c.PutText}'");
        }
        if (c.Applies && !c.PermutedShape)
        {
            var oldRead = await ReadStreamAsync(type, new RecordingEncryptor(), oldText);
            var matrixRead = await ReadEntityAsync(matrix.EntityType,
                new Dictionary<string, AttributeValue>(matrixItem) { ["m_u" + name.ToLowerInvariant()] = Cipher(matrixEncryptor, oldText) },
                new FluentDynamoDbOptions().WithEncryption(matrixEncryptor));
            Describe(StreamTestRunner.Get(oldRead!, "V")).Should().Be(Describe(Get(matrixRead, "U" + name)), $"the old text '{oldText}' must read in the stream mapper as before");
        }
        if (c.Type.TrimEnd('?') != "string")
        {
            var logger = new TestLogger();
            var caught = await CatchAsync(() => ReadStreamAsync(type, new RecordingEncryptor(), Secret));
            caught.Should().NotBeNull();
            AssertNoMarker(caught!, logger);
        }
    }
    private static async Task<object?> ReadStreamAsync(Type type, RecordingEncryptor encryptor, string plaintext)
    {
        var item = new Dictionary<string, Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["v"] = new() { B = new MemoryStream(encryptor.Encrypt(Encoding.UTF8.GetBytes(plaintext))) },
        };
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbStreamAsync" && m.GetParameters().Length == 3 && m.GetParameters()[1].ParameterType == typeof(IFieldEncryptor));
        try
        {
            var task = (Task)method.Invoke(null, new object?[] { item, encryptor, CancellationToken.None })!;
            await task.ConfigureAwait(false);
            return task.GetType().GetProperty("Result")!.GetValue(task);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
    // ---- helpers ------------------------------------------------------------------------------------------------------------
    private static AttributeValue Cipher(RecordingEncryptor encryptor, string plaintext) =>
        new() { B = new MemoryStream(encryptor.Encrypt(Encoding.UTF8.GetBytes(plaintext))) };
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private static async Task<Dictionary<string, AttributeValue>> ToItemAsync(
        CompiledSample sample, object entity, RecordingEncryptor encryptor, bool keepUnreadable = false)
    {
        var type = sample.EntityType;
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var method = type.GetMethods(PublicStatic)
            .Single(m => m.Name == "ToDynamoDbAsync" && m.IsGenericMethod)
            .MakeGenericMethod(type);
        var item = (Dictionary<string, AttributeValue>)await AwaitResult(
            Invoke(method, entity, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None)!);
        // The text of PLongHexLetters (hexadecimal with a letter) cannot be read back: the other tests of the class read the whole item
        if (!keepUnreadable && item.ContainsKey("m_plonghexletters"))
            item["m_plonghexletters"] = Cipher(encryptor, "1");
        return item;
    }
    private static async Task<object> ReadEntityAsync(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(PublicStatic)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters().Length == 5
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return await AwaitResult(Invoke(method, item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None)!);
    }
    private static async Task<object> ReadProjectionAsync(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(PublicStatic)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters().Length == 3
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return await AwaitResult(Invoke(method, item, options, CancellationToken.None)!);
    }
    private static object? Invoke(MethodInfo method, params object?[] arguments)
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
    private static async Task<object> AwaitResult(object task)
    {
        await ((Task)task).ConfigureAwait(false);
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }
    private static async Task<Exception?> CatchAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
        public CultureScope(string name)
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            CultureInfo.CurrentUICulture = new CultureInfo(name);
        }
        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }
    /// <summary>Records the plaintext per field and "encrypts" by XOR, so a test can seed any text.</summary>
    internal sealed class RecordingEncryptor : IFieldEncryptor
    {
        private readonly Dictionary<string, string> _plaintexts = new();
        public int Calls { get; private set; }
        public string PlaintextOf(string field) => _plaintexts[field];
        public byte[] Encrypt(byte[] plaintext) => plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray();
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        {
            Calls++;
            _plaintexts[fieldName] = Encoding.UTF8.GetString(plaintext);
            return Task.FromResult(Encrypt(plaintext));
        }
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(Encrypt(ciphertext));
    }
}
