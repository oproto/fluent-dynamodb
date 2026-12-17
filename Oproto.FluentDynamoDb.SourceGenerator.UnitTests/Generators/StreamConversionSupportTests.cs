using System.Diagnostics.CodeAnalysis;
using Amazon.Lambda.DynamoDBEvents;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issues #292 (and #281, #310 for the other shapes): the stream mapper that <c>[GenerateStreamConversion]</c>
/// generates compiles for every property type and shape of the entity mapper, and it reads the stored form that the entity
/// mapper writes. The oracle is the entity mapper: each case writes an entity with <c>ToDynamoDb</c>, converts the item to
/// the image type of a Lambda stream record and reads it with <c>FromDynamoDbStream</c>. The result must equal what
/// <c>FromDynamoDb</c> reads from the same item, under en-US, de-DE and sv-SE (maintainer decision A2: the text is invariant).
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class StreamConversionSupportTests
{
    private const string WhenUnspecified = "new DateTime(2024, 12, 28, 14, 30, 45, 123, DateTimeKind.Unspecified).AddTicks(4567)";
    private const string WhenUtc = "new DateTime(2024, 12, 28, 14, 30, 45, 123, DateTimeKind.Utc).AddTicks(4567)";
    private const string WhenLocal = "new DateTime(2024, 12, 28, 14, 30, 45, 123, DateTimeKind.Local).AddTicks(4567)";
    private const string Offset = "new DateTimeOffset(2024, 12, 28, 14, 30, 45, 123, TimeSpan.FromHours(2))";
    private const string GuidValue = "Guid.Parse(\"11111111-2222-3333-4444-555555555555\")";
    private const string UlidValue = "Ulid.Parse(\"01ARZ3NDEKTSV4RRFFQ69G5FAV\")";
    private const string Span = "new TimeSpan(-3, -4, -5, -6, -789)";

    private static IEnumerable<StreamCase> Scalar(string type, string value, string attributeArgs = "", string? nameSuffix = null)
    {
        var name = type + (nameSuffix ?? string.Empty);
        yield return new StreamCase(name, type, value, AttributeArgs: attributeArgs);
        if (type != "string" && type != "byte[]")
        {
            yield return new StreamCase(name + "?", type + "?", value, AttributeArgs: attributeArgs);
            yield return new StreamCase(name + "? null", type + "?", "null", AttributeArgs: attributeArgs);
        }
    }

    /// <summary>Scalar properties: every type of the entity mapper, plain, nullable and nullable with no value.</summary>
    private static readonly IReadOnlyList<StreamCase> ScalarCases = new[]
    {
        Scalar("string", "\"text\""),
        Scalar("int", "-1234567"),
        Scalar("long", "long.MinValue"),
        Scalar("short", "(short)-12345"),
        Scalar("byte", "(byte)200"),
        Scalar("sbyte", "(sbyte)-100"),
        Scalar("ushort", "(ushort)65000"),
        Scalar("uint", "4000000000u"),
        Scalar("ulong", "ulong.MaxValue"),
        Scalar("float", "1.25f"),
        Scalar("double", "1234567.891d"),
        Scalar("decimal", "1234567.891m"),
        Scalar("bool", "true"),
        Scalar("DateTime", WhenUnspecified),
        Scalar("DateTime", WhenUtc, ", DateTimeKind = DateTimeKind.Utc", " Utc"),
        Scalar("DateTime", WhenLocal, ", DateTimeKind = DateTimeKind.Local", " Local"),
        Scalar("DateTimeOffset", Offset),
        Scalar("DateOnly", "new DateOnly(2024, 12, 28)"),
        Scalar("TimeOnly", "new TimeOnly(14, 30, 45, 123)"),
        Scalar("TimeSpan", Span),
        Scalar("char", "'q'"),
        Scalar("Guid", GuidValue),
        Scalar("Ulid", UlidValue),
        Scalar("Color", "Color.Blue"),
        // A byte[] is a Binary (B) value, in the entity mapper too (issue #247)
        Scalar("byte[]", "new byte[] { 1, 2, 3, 250 }"),
        // A format string changes the stored form: a formatted text in S that the stream mapper parses with the same format.
        Scalar("DateTime", "new DateTime(2024, 12, 28)", ", Format = \"yyyy-MM-dd\"", " yyyy-MM-dd"),
        Scalar("DateTime", "new DateTime(2024, 12, 28, 14, 30, 0, DateTimeKind.Utc)", ", Format = \"yyyy-MM-dd HH:mm\", DateTimeKind = DateTimeKind.Utc", " Utc HH:mm"),
        Scalar("DateTimeOffset", "new DateTimeOffset(2024, 12, 28, 14, 30, 45, TimeSpan.FromHours(2))", ", Format = \"yyyy-MM-dd'T'HH:mm:ssK\"", " format"),
        Scalar("DateOnly", "new DateOnly(2024, 12, 28)", ", Format = \"MM/dd/yyyy\"", " MM/dd/yyyy"),
        Scalar("TimeOnly", "new TimeOnly(14, 30)", ", Format = \"h:mm tt\"", " h:mm tt"),
        Scalar("int", "42", ", Format = \"D5\"", " D5"),
        Scalar("long", "123456789012", ", Format = \"D15\"", " D15"),
        Scalar("double", "1234.5d", ", Format = \"F2\"", " F2"),
        Scalar("float", "1234.5f", ", Format = \"F2\"", " F2"),
        Scalar("decimal", "1234.5m", ", Format = \"F2\"", " F2"),
        // [TimeToLive]: Unix epoch seconds in an N attribute
        new[]
        {
            new StreamCase("TTL DateTime", "DateTime", "new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc)", Attributes: "[TimeToLive]"),
            new StreamCase("TTL DateTime?", "DateTime?", "new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc)", Attributes: "[TimeToLive]"),
            new StreamCase("TTL DateTimeOffset", "DateTimeOffset", "new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero)", Attributes: "[TimeToLive]"),
            new StreamCase("TTL DateTimeOffset?", "DateTimeOffset?", "new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero)", Attributes: "[TimeToLive]"),
            // Issue #446: no upper bound, from the second after the 32-bit limit to the last second of the DateTime range
            new StreamCase("TTL DateTime 2038-01-19T03:14:08", "DateTime", "new DateTime(2038, 1, 19, 3, 14, 8, DateTimeKind.Utc)", Attributes: "[TimeToLive]"),
            new StreamCase("TTL DateTime 9999", "DateTime", "new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc)", Attributes: "[TimeToLive]"),
            new StreamCase("TTL DateTime? 9999", "DateTime?", "new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc)", Attributes: "[TimeToLive]"),
            new StreamCase("TTL DateTimeOffset 2038-01-19T03:14:08", "DateTimeOffset", "new DateTimeOffset(2038, 1, 19, 3, 14, 8, TimeSpan.Zero)", Attributes: "[TimeToLive]"),
            new StreamCase("TTL DateTimeOffset 9999", "DateTimeOffset", "new DateTimeOffset(9999, 12, 31, 23, 59, 59, TimeSpan.Zero)", Attributes: "[TimeToLive]"),
            new StreamCase("TTL DateTimeOffset? 9999", "DateTimeOffset?", "new DateTimeOffset(9999, 12, 31, 23, 59, 59, TimeSpan.Zero)", Attributes: "[TimeToLive]"),
        },
    }.SelectMany(g => g).ToList();

    private static IEnumerable<StreamCase> ListOf(string element, string values, string? type = null) =>
        new[] { new StreamCase($"{type ?? "List"}<{element}>", $"{type ?? "List"}<{element}>", $"new List<{element}> {{ {values} }}") };

    private static IEnumerable<StreamCase> SetOf(string element, string values) =>
        new[] { new StreamCase($"HashSet<{element}>", $"HashSet<{element}>", $"new HashSet<{element}> {{ {values} }}") };

    /// <summary>Collection properties: lists (L), sets (SS, NS, BS) and string maps (M).</summary>
    private static readonly IReadOnlyList<StreamCase> CollectionCases = new[]
    {
        ListOf("string", "\"a\", \"b\""),
        ListOf("int", "-1, 2, 1234567"),
        ListOf("long", "long.MinValue, 7"),
        ListOf("short", "(short)-3, (short)4"),
        ListOf("byte", "(byte)1, (byte)200"),
        ListOf("sbyte", "(sbyte)-1, (sbyte)100"),
        ListOf("ushort", "(ushort)1, (ushort)65000"),
        ListOf("uint", "1u, 4000000000u"),
        ListOf("ulong", "1ul, ulong.MaxValue"),
        ListOf("float", "1.25f, -0.5f"),
        ListOf("double", "1234567.891d, 0.1d"),
        ListOf("decimal", "1234567.891m, 0.5m"),
        ListOf("bool", "true, false"),
        ListOf("DateTime", WhenUtc),
        ListOf("DateTimeOffset", Offset),
        ListOf("DateOnly", "new DateOnly(2024, 12, 28), new DateOnly(2025, 1, 2)"),
        ListOf("TimeOnly", "new TimeOnly(14, 30, 45, 123)"),
        ListOf("TimeSpan", Span),
        ListOf("char", "'a', 'b'"),
        ListOf("Guid", GuidValue),
        ListOf("Ulid", UlidValue),
        ListOf("byte[]", "new byte[] { 1, 2 }, new byte[] { 3 }"),
        SetOf("string", "\"a\", \"b\""),
        SetOf("int", "-1, 2, 1234567"),
        SetOf("long", "long.MinValue, 7"),
        SetOf("float", "1.25f, -0.5f"),
        SetOf("double", "1234567.891d, 0.1d"),
        SetOf("decimal", "1234567.891m, 0.5m"),
        SetOf("byte[]", "new byte[] { 1, 2 }, new byte[] { 3 }"),
        new[] { new StreamCase("Dictionary<string, string>", "Dictionary<string, string>", "new Dictionary<string, string> { [\"a\"] = \"1\", [\"b\"] = \"2\" }") },
    }.SelectMany(g => g).ToList();

    /// <summary>
    /// Shapes that the stream mapper reads but that the entity analyzer rejects (a set of the number types that have no
    /// <c>NS</c> conversion in the entity mapper, DYNDB106). They are not part of the entity mapper parity. The test only
    /// requires that the stream mapper file itself compiles. A <c>Format</c> on a string is not in this group any more: it is
    /// DYNDB145, so no entity code and no stream mapper is generated (see <c>FormatOnUnformattedTypeTests</c>, issues #340
    /// and #362). The interface collections are entity properties now (issue #339).
    /// </summary>
    private static readonly IReadOnlyList<StreamCase> StreamOnlyCases = new[]
    {
        // The entity analyzer rejects a set of these number types (DYNDB106); the stream mapper reads them.
        new StreamCase("HashSet<short>", "HashSet<short>", "new HashSet<short> { 1 }"),
        new StreamCase("HashSet<sbyte>", "HashSet<sbyte>", "new HashSet<sbyte> { -1 }"),
        new StreamCase("HashSet<ulong>", "HashSet<ulong>", "new HashSet<ulong> { ulong.MaxValue }"),
    };

    private static readonly Lazy<StreamCompilation> StreamOnlyCompilation =
        new(() => StreamCompilation.Compile(StreamCompilation.BuildSource(Namespace + "C", StreamOnlyCases)));

    public static IEnumerable<object[]> StreamOnlyNames() => StreamOnlyCases.Select(c => new object[] { c.Name });

    [Theory]
    [MemberData(nameof(StreamOnlyNames))]
    public void StreamOnlyShape_StreamMapperCompiles(string name)
    {
        var compilation = StreamOnlyCompilation.Value;
        var cls = StreamCompilation.ClassName(IndexOf(StreamOnlyCases, name));
        compilation.GeneratedSources.Should().ContainKey(cls + "StreamMapper.g.cs");
        compilation.CompileErrors
            .Where(d => d.Location.SourceTree?.FilePath.EndsWith(cls + "StreamMapper.g.cs", StringComparison.Ordinal) == true)
            .Select(d => d.ToString()).Should().BeEmpty($"the stream mapper of {name} must compile");
    }

    private static readonly string Namespace = "Stm" + Guid.NewGuid().ToString("N")[..8];

    private static readonly Lazy<StreamCompilation> ScalarCompilation =
        new(() => StreamCompilation.Compile(StreamCompilation.BuildSource(Namespace + "A", ScalarCases)));

    private static readonly Lazy<StreamCompilation> CollectionCompilation =
        new(() => StreamCompilation.Compile(StreamCompilation.BuildSource(Namespace + "B", CollectionCases)));

    public static IEnumerable<object[]> ScalarNames() => ScalarCases.Select(c => new object[] { c.Name });

    public static IEnumerable<object[]> CollectionNames() => CollectionCases.Select(c => new object[] { c.Name });

    // ---- The generated stream mapper compiles ------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(ScalarNames))]
    public void ScalarProperty_StreamMapperCompiles(string name) => AssertCompiles(ScalarCompilation.Value, ScalarCases, name);

    [Theory]
    [MemberData(nameof(CollectionNames))]
    public void CollectionProperty_StreamMapperCompiles(string name) => AssertCompiles(CollectionCompilation.Value, CollectionCases, name);

    [Fact]
    public void ScalarEntities_GenerateNoErrorDiagnosticAndCompile()
    {
        var compilation = ScalarCompilation.Value;
        compilation.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        compilation.CompileErrors.Should().BeEmpty();
    }

    [Fact]
    public void CollectionEntities_GenerateNoErrorDiagnosticAndCompile()
    {
        var compilation = CollectionCompilation.Value;
        compilation.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        compilation.CompileErrors.Should().BeEmpty();
    }

    private static void AssertCompiles(StreamCompilation compilation, IReadOnlyList<StreamCase> cases, string name)
    {
        var index = IndexOf(cases, name);
        var cls = StreamCompilation.ClassName(index);
        compilation.GeneratedSources.Should().ContainKey(cls + "StreamMapper.g.cs");
        compilation.CompileErrorsIn(cls).Select(d => d.ToString()).Should().BeEmpty($"the stream mapper of {name} must compile");
    }

    // ---- The stream mapper reads what the entity mapper writes ---------------------------------------------------

    [Theory]
    [MemberData(nameof(ScalarNames))]
    public void ScalarProperty_StreamMapperReadsWhatTheEntityMapperWrites(string name) =>
        AssertParity(ScalarCompilation.Value, Namespace + "A", ScalarCases, name);

    [Theory]
    [MemberData(nameof(CollectionNames))]
    public void CollectionProperty_StreamMapperReadsWhatTheEntityMapperWrites(string name) =>
        AssertParity(CollectionCompilation.Value, Namespace + "B", CollectionCases, name);

    private static void AssertParity(StreamCompilation compilation, string ns, IReadOnlyList<StreamCase> cases, string name)
    {
        var index = IndexOf(cases, name);
        var type = TypeOf(compilation.RequireAssembly(), ns, StreamCompilation.ClassName(index));
        var created = Create(type);
        var original = Describe(Get(created, "V"));

        // The item is written under en-US and read under every culture, and written and read under the same culture
        Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> reference = null!;
        WithCulture("en-US", () => reference = ToItem(type, created));
        foreach (var culture in Cultures)
        {
            WithCulture(culture, () =>
            {
                AssertSameRead(type, reference, original, name, $"written under en-US, read under {culture}");
                var written = ToItem(type, created);
                AssertSameRead(type, written, original, name, $"written and read under {culture}");
            });
        }
    }

    private static void AssertSameRead(Type type, Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> item, string original, string name, string scenario)
    {
        var fromEntityMapper = Describe(Get(ReadEntity(type, item), "V"));
        var fromStreamMapper = Describe(Get(ReadStream(type, ToLambdaImage(item))!, "V"));
        fromStreamMapper.Should().Be(fromEntityMapper, $"{name} ({scenario}): the stream mapper reads what the entity mapper reads");
        fromStreamMapper.Should().Be(original, $"{name} ({scenario}): the value survives the write and the stream read");
    }

    private static int IndexOf(IReadOnlyList<StreamCase> cases, string name)
    {
        for (var i = 0; i < cases.Count; i++)
        {
            if (cases[i].Name == name)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"No case named '{name}'.");
    }

    // ---- Stored forms that are written by hand: invariant text, old and new image -----------------------------------

    private static readonly Lazy<StreamCompilation> ExplicitCompilation = new(() => StreamCompilation.Compile($@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {Namespace}E
{{
    [DynamoDbTable(""explicit"")]
    [GenerateStreamConversion]
    public partial class Reading
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""price"")] public decimal Price {{ get; set; }}
        [DynamoDbAttribute(""rate"")] public double Rate {{ get; set; }}
        [DynamoDbAttribute(""ratio"")] public float Ratio {{ get; set; }}
        [DynamoDbAttribute(""count"")] public int Count {{ get; set; }}
        [DynamoDbAttribute(""big"")] public ulong Big {{ get; set; }}
        [DynamoDbAttribute(""signed"")] public sbyte Signed {{ get; set; }}
        [DynamoDbAttribute(""at"")] public DateTime At {{ get; set; }}
        [DynamoDbAttribute(""offset"")] public DateTimeOffset Offset {{ get; set; }}
        [DynamoDbAttribute(""day"")] public DateOnly Day {{ get; set; }}
        [DynamoDbAttribute(""time"")] public TimeOnly Time {{ get; set; }}
        [DynamoDbAttribute(""span"")] public TimeSpan Span {{ get; set; }}
        [DynamoDbAttribute(""prices"")] public List<decimal> Prices {{ get; set; }} = new();
        [DynamoDbAttribute(""rates"")] public HashSet<double> Rates {{ get; set; }} = new();
    }}
}}"));

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void FromDynamoDbStream_ReadsTheInvariantTextOfNumbersAndDates(string culture)
    {
        var type = TypeOf(ExplicitCompilation.Value.RequireAssembly(), Namespace + "E", "Reading");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["price"] = new() { N = "1234567.891" },
            ["rate"] = new() { N = "-0.1" },
            ["ratio"] = new() { N = "1.25" },
            ["count"] = new() { N = "-5" },
            ["big"] = new() { N = "18446744073709551615" },
            ["signed"] = new() { N = "-100" },
            ["at"] = new() { S = "2024-12-28T14:30:45.1234567Z" },
            ["offset"] = new() { S = "2024-12-28T14:30:45.1230000+02:00" },
            ["day"] = new() { S = "2024-12-28" },
            ["time"] = new() { S = "14:30:45.1234560" },
            ["span"] = new() { N = new TimeSpan(-3, -4, -5, -6, -789).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            ["prices"] = new() { L = new List<DynamoDBEvent.AttributeValue> { new() { N = "1.5" }, new() { N = "2.25" } } },
            ["rates"] = new() { NS = new List<string> { "0.5", "1234567.891" } },
        };

        WithCulture(culture, () =>
        {
            var entity = ReadStream(type, image)!;
            Get(entity, "Pk").Should().Be("p");
            Get(entity, "Price").Should().Be(1234567.891m);
            Get(entity, "Rate").Should().Be(-0.1d);
            Get(entity, "Ratio").Should().Be(1.25f);
            Get(entity, "Count").Should().Be(-5);
            Get(entity, "Big").Should().Be(ulong.MaxValue);
            Get(entity, "Signed").Should().Be((sbyte)-100);
            var at = (DateTime)Get(entity, "At")!;
            at.Ticks.Should().Be(new DateTime(2024, 12, 28, 14, 30, 45).AddTicks(1234567).Ticks, "a DateTime without a declared kind keeps its clock time");
            at.Kind.Should().Be(DateTimeKind.Unspecified);
            Get(entity, "Offset").Should().Be(new DateTimeOffset(2024, 12, 28, 14, 30, 45, 123, TimeSpan.FromHours(2)));
            Get(entity, "Day").Should().Be(new DateOnly(2024, 12, 28));
            Get(entity, "Time").Should().Be(new TimeOnly(14, 30, 45, 123).Add(TimeSpan.FromTicks(4560)));
            Get(entity, "Span").Should().Be(new TimeSpan(-3, -4, -5, -6, -789));
            ((List<decimal>)Get(entity, "Prices")!).Should().Equal(1.5m, 2.25m);
            ((HashSet<double>)Get(entity, "Rates")!).Should().BeEquivalentTo(new[] { 0.5, 1234567.891 });
        });
    }

    [Theory]
    [InlineData("de-DE", "3,5")]
    [InlineData("sv-SE", "3,5")]
    [InlineData("en-US", "1,234")]
    public void FromDynamoDbStream_DoesNotReadAGroupedNumberAsAnotherValue(string culture, string text)
    {
        var type = TypeOf(ExplicitCompilation.Value.RequireAssembly(), Namespace + "E", "Reading");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["rate"] = new() { N = text },
        };

        WithCulture(culture, () =>
        {
            Action read = () => ReadStream(type, image);
            read.Should().Throw<FormatException>($"'{text}' under {culture} must not read as {text.Replace(",", "")}");
        });
    }

    [Fact]
    public void FromStreamImage_SelectsTheOldAndTheNewImageAndTheNullImage()
    {
        var type = TypeOf(ExplicitCompilation.Value.RequireAssembly(), Namespace + "E", "Reading");
        var record = new DynamoDBEvent.StreamRecord
        {
            OldImage = new Dictionary<string, DynamoDBEvent.AttributeValue>
            {
                ["pk"] = new() { S = "old" },
                ["price"] = new() { N = "1.5" },
                ["day"] = new() { S = "2024-01-02" },
            },
            NewImage = new Dictionary<string, DynamoDBEvent.AttributeValue>
            {
                ["pk"] = new() { S = "new" },
                ["price"] = new() { N = "2.5" },
                ["day"] = new() { S = "2025-03-04" },
            },
        };

        var method = type.GetMethod("FromStreamImage", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
            new[] { typeof(DynamoDBEvent.StreamRecord), typeof(bool) })!;
        var oldEntity = Invoke(method, record, false)!;
        var newEntity = Invoke(method, record, true)!;

        Get(oldEntity, "Pk").Should().Be("old");
        Get(oldEntity, "Price").Should().Be(1.5m);
        Get(oldEntity, "Day").Should().Be(new DateOnly(2024, 1, 2));
        Get(newEntity, "Pk").Should().Be("new");
        Get(newEntity, "Price").Should().Be(2.5m);
        Get(newEntity, "Day").Should().Be(new DateOnly(2025, 3, 4));
        Invoke(method, new DynamoDBEvent.StreamRecord(), true).Should().BeNull("a stream record without an image maps to null");
        ReadStream(type, null).Should().BeNull();
    }
}
