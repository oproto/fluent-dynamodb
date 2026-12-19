using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Amazon.DynamoDBv2.Model;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #431: a <c>Format</c> on a <c>short</c>, <c>byte</c>, <c>sbyte</c>, <c>ushort</c>, <c>uint</c> or <c>ulong</c>
/// property (also nullable) generated a mapper that did not compile (CS0029). The write stored the formatted text as <c>S</c>
/// for all eleven number types, and the read had a parse only for <c>int</c>, <c>long</c>, <c>double</c>, <c>float</c> and
/// <c>decimal</c>: every other type assigned the stored text (<c>attr.S</c>) to the property. The six types are now read like
/// the five, with the same exact parse (<c>NumberStyles.Any</c>, invariant culture) and the same error text.
/// </summary>
/// <remarks>
/// Each test runs under en-US and de-DE (the stored text and the parse never depend on the current culture). The sample
/// holds the edge value of each type: <c>short.MinValue</c>, <c>byte.MaxValue</c>, <c>sbyte.MinValue</c>,
/// <c>ushort.MaxValue</c>, <c>uint.MaxValue</c> and <c>ulong.MaxValue</c>.
/// </remarks>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2077:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class FormattedSmallNumberReadTests
{
    /// <summary>One of the six types: its edge value and the text of that value for each format.</summary>
    private sealed record NumberCase(string Type, string Literal, string Value, string D5, string N0, string Zero);

    private static readonly NumberCase[] Cases =
    {
        new("short", "short.MinValue", "-32768", "-32768", "-32,768", "-32768"),
        new("byte", "byte.MaxValue", "255", "00255", "255", "255"),
        new("sbyte", "sbyte.MinValue", "-128", "-00128", "-128", "-128"),
        new("ushort", "ushort.MaxValue", "65535", "65535", "65,535", "65535"),
        new("uint", "uint.MaxValue", "4294967295", "4294967295", "4,294,967,295", "4294967295"),
        new("ulong", "ulong.MaxValue", "18446744073709551615", "18446744073709551615", "18,446,744,073,709,551,615", "18446744073709551615"),
    };

    private static readonly string[] Formats = { "D5", "N0", "0" };

    public static IEnumerable<object[]> CultureNames() =>
        new[] { "en-US", "de-DE" }.Select(c => new object[] { c });

    private static string Cap(string type) => char.ToUpperInvariant(type[0]) + type.Substring(1);

    private static string Name(NumberCase c, string format, bool nullable) =>
        (nullable ? "Null" : "") + Cap(c.Type) + (format == "0" ? "Zero" : format);

    private static string Expected(NumberCase c, string format) => format switch
    {
        "D5" => c.D5,
        "N0" => c.N0,
        _ => c.Zero,
    };

    /// <summary>Each of the six types with each format, not nullable and nullable, and an <c>int</c> and a <c>long</c> as control.</summary>
    private static readonly MatrixProperty[] Properties = Cases
        .SelectMany(c => Formats.SelectMany(f => new[]
        {
            new MatrixProperty(c.Type, Name(c, f, false), c.Literal, AttributeArgs: $", Format = \"{f}\""),
            new MatrixProperty(c.Type + "?", Name(c, f, true), c.Literal, AttributeArgs: $", Format = \"{f}\""),
        }))
        .Concat(new[]
        {
            new MatrixProperty("int", "IntD5", "int.MaxValue", AttributeArgs: ", Format = \"D5\""),
            new MatrixProperty("long", "LongD5", "long.MinValue", AttributeArgs: ", Format = \"D5\""),
        })
        .ToArray();

    private static readonly string Ns = NextNamespace("FmtSmall");
    private static readonly Lazy<CompiledSample> Sample = new(() => Compile(BuildMatrixSource(Ns, Properties), Ns));

    /// <summary>The same properties and an <c>[Encrypted]</c> one, so that the entity and the projection get an async mapper of their own.</summary>
    private static readonly string AsyncNs = NextNamespace("FmtSmallAsync");
    private static readonly Lazy<CompiledSample> AsyncSample = new(() => Compile(BuildMatrixSource(AsyncNs,
        Properties.Append(new MatrixProperty("string?", "Secret", "null", Attributes: "[Encrypted]")).ToArray()), AsyncNs));

    private static void WithCulture(string cultureName, Action action)
    {
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    private static string Attribute(string name) => "m_" + name.ToLowerInvariant();

    [Fact]
    public void FormattedSmallNumbers_GenerateCodeThatCompiles_AndNothingRejectsThem()
    {
        var sample = Sample.Value;
        sample.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        sample.EmitDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        // DYNDB128 (char, TimeSpan), DYNDB138 (enum) and DYNDB145 (string, Guid, Ulid, bool, byte[]) do not apply to a number
        sample.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain(new[] { "DYNDB128", "DYNDB138", "DYNDB145" });
    }

    [Theory]
    [MemberData(nameof(CultureNames))]
    public void FormattedSmallNumbers_AreStoredAsTheFormattedTextInS(string culture)
    {
        var sample = Sample.Value;
        WithCulture(culture, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            foreach (var c in Cases)
            foreach (var f in Formats)
            foreach (var nullable in new[] { false, true })
            {
                var attribute = item[Attribute(Name(c, f, nullable))];
                attribute.S.Should().Be(Expected(c, f), $"{Name(c, f, nullable)} under {culture}");
                attribute.N.Should().BeNull(Name(c, f, nullable));
            }
            item[Attribute("IntD5")].S.Should().Be("2147483647");
            item[Attribute("LongD5")].S.Should().Be("-9223372036854775808");
        });
    }

    [Theory]
    [MemberData(nameof(CultureNames))]
    public void FormattedSmallNumbers_RoundTripThroughTheEntityAndTheProjection(string culture)
    {
        var sample = Sample.Value;
        WithCulture(culture, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            foreach (var (label, read) in new[] { ("entity", sample.ReadEntity(item)), ("projection", sample.ReadProjection(item)) })
            {
                foreach (var c in Cases)
                foreach (var f in Formats)
                foreach (var nullable in new[] { false, true })
                {
                    Describe(Get(read, Name(c, f, nullable))).Should().Be(c.Value, $"{label} {Name(c, f, nullable)} under {culture}");
                }
            }
        });
    }

    [Theory]
    [MemberData(nameof(CultureNames))]
    public void FormattedSmallNumbers_RoundTripThroughTheAsyncMappers(string culture)
    {
        var sample = AsyncSample.Value;
        // an [Encrypted] property gives the entity and the projection an async mapper that reads the formatted properties itself
        WithCulture(culture, () =>
        {
            var item = ToItemAsync(sample.EntityType, sample.CreateEntity());
            foreach (var c in Cases)
            foreach (var f in Formats)
            foreach (var nullable in new[] { false, true })
            {
                item[Attribute(Name(c, f, nullable))].S.Should().Be(Expected(c, f));
            }
            foreach (var (label, type) in new[] { ("entity", sample.EntityType), ("projection", sample.ProjectionType) })
            {
                var read = ReadAsync(type, item);
                foreach (var c in Cases)
                foreach (var f in Formats)
                foreach (var nullable in new[] { false, true })
                {
                    Describe(Get(read, Name(c, f, nullable))).Should().Be(c.Value, $"async {label} {Name(c, f, nullable)} under {culture}");
                }
            }
        });
    }

    [Fact]
    public void FormattedNullableSmallNumbers_ReadAMissingAttributeAndANullAttributeAsNull()
    {
        var sample = Sample.Value;
        var sparse = sample.ToItem(sample.CreateEntity());
        var withNull = sample.ToItem(sample.CreateEntity());
        foreach (var c in Cases)
        foreach (var f in Formats)
        {
            var attribute = Attribute(Name(c, f, true));
            sparse.Remove(attribute);
            withNull[attribute] = new AttributeValue { NULL = true };
        }
        foreach (var item in new[] { sparse, withNull })
        foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
        {
            foreach (var c in Cases)
            foreach (var f in Formats)
            {
                Get(read, Name(c, f, true)).Should().BeNull(Name(c, f, true));
                Describe(Get(read, Name(c, f, false))).Should().Be(c.Value);
            }
        }
    }

    [Theory]
    [InlineData("00007", "7")]
    [InlineData("7", "7")]
    [InlineData(" 7 ", "7")]
    [InlineData("+7", "7")]
    [InlineData("0", "0")]
    [InlineData("00000", "0")]
    [InlineData("1,0", "10")]
    [InlineData("7.0", "7")]
    public void FormattedSmallNumbers_ReadTheTextOfOtherWriters_LikeInt(string text, string expected)
    {
        // NumberStyles.Any in the invariant culture: padding, a sign, white space, a group separator and a zero fraction
        var sample = Sample.Value;
        WithCulture("de-DE", () =>
        {
            foreach (var c in Cases)
            {
                var item = sample.ToItem(sample.CreateEntity());
                var attribute = Attribute(Name(c, "D5", false));
                item[attribute] = new AttributeValue { S = text };
                item[Attribute("IntD5")] = new AttributeValue { S = text };
                var read = sample.ReadEntity(item);
                Describe(Get(read, "IntD5")).Should().Be(expected, "the int control");
                Describe(Get(read, Name(c, "D5", false))).Should().Be(expected, c.Type);
                Describe(Get(sample.ReadProjection(item), Name(c, "D5", false))).Should().Be(expected, c.Type + " projection");
            }
        });
    }

    [Theory]
    [InlineData("not a number")]
    [InlineData("")]
    [InlineData("1.5")]
    [InlineData("1e2x")]
    public void FormattedSmallNumbers_RejectTextThatIsNotAWholeNumber_LikeInt(string text)
    {
        var sample = Sample.Value;
        foreach (var c in Cases)
        {
            var item = sample.ToItem(sample.CreateEntity());
            item[Attribute(Name(c, "D5", false))] = new AttributeValue { S = text };
            var act = () => sample.ReadEntity(item);
            var ex = act.Should().Throw<Exception>().Which;
            ex.GetType().Name.Should().Be("DynamoDbMappingException", c.Type);
            ex.ToString().Should().Contain($"Failed to parse {c.Type} value '{text}' for property '{Name(c, "D5", false)}'", c.Type);
        }
        var intItem = sample.ToItem(sample.CreateEntity());
        intItem[Attribute("IntD5")] = new AttributeValue { S = text };
        var intAct = () => sample.ReadEntity(intItem);
        intAct.Should().Throw<Exception>().Which.ToString().Should().Contain($"Failed to parse int value '{text}'");
    }

    [Fact]
    public void FormattedSmallNumbers_RejectAValueOutsideTheRangeOfTheType()
    {
        var sample = Sample.Value;
        var outOfRange = new Dictionary<string, string>
        {
            ["short"] = "32768", ["byte"] = "256", ["sbyte"] = "128", ["ushort"] = "-1", ["uint"] = "4294967296", ["ulong"] = "18446744073709551616",
        };
        foreach (var c in Cases)
        {
            var item = sample.ToItem(sample.CreateEntity());
            item[Attribute(Name(c, "D5", false))] = new AttributeValue { S = outOfRange[c.Type] };
            var act = () => sample.ReadEntity(item);
            act.Should().Throw<Exception>().Which.ToString().Should().Contain($"Failed to parse {c.Type} value '{outOfRange[c.Type]}'", c.Type);
        }
    }

    [Fact]
    public void FormattedSmallNumbers_ErrorTextNamesTheTypeTheAttributeAndTheFormatHint()
    {
        var sample = Sample.Value;
        var item = sample.ToItem(sample.CreateEntity());
        item[Attribute("ByteD5")] = new AttributeValue { S = "abc" };
        var act = () => sample.ReadEntity(item);
        var text = act.Should().Throw<Exception>().Which.ToString();
        text.Should().Contain("Failed to parse byte value 'abc' for property 'ByteD5' (DynamoDB attribute: 'm_byted5')");
        text.Should().Contain("If using a format string, verify it matches the stored data format.");
    }

    // ---- X: hex text is not reversible, for the six types as for int --------------------------------------------

    private static readonly string XNs = NextNamespace("FmtSmallX");
    private static readonly MatrixProperty[] XProperties =
        new[] { new MatrixProperty("int", "IntX", "255", AttributeArgs: ", Format = \"X\"") }
            .Concat(Cases.Select(c => new MatrixProperty(c.Type, Cap(c.Type) + "X", c.Literal, AttributeArgs: ", Format = \"X\"")))
            .ToArray();
    private static readonly Lazy<CompiledSample> XSample = new(() => Compile(BuildMatrixSource(XNs, XProperties), XNs));

    private static Dictionary<string, AttributeValue> XItemWith(CompiledSample sample, params (string Property, string Text)[] overrides)
    {
        var item = sample.ToItem(sample.CreateEntity());
        foreach (var p in XProperties)
        {
            item[Attribute(p.Name)] = new AttributeValue { S = "1" };
        }
        foreach (var (property, text) in overrides)
        {
            item[Attribute(property)] = new AttributeValue { S = text };
        }
        return item;
    }

    [Fact]
    public void FormatX_IsWrittenAsHex()
    {
        var sample = XSample.Value;
        var item = sample.ToItem(sample.CreateEntity());
        item[Attribute("IntX")].S.Should().Be("FF");
        item[Attribute("ShortX")].S.Should().Be("8000");
        item[Attribute("ByteX")].S.Should().Be("FF");
        item[Attribute("SbyteX")].S.Should().Be("80");
        item[Attribute("UshortX")].S.Should().Be("FFFF");
        item[Attribute("UintX")].S.Should().Be("FFFFFFFF");
        item[Attribute("UlongX")].S.Should().Be("FFFFFFFFFFFFFFFF");
    }

    [Theory]
    [InlineData("Int", "FF")]
    [InlineData("Byte", "FF")]
    [InlineData("Ushort", "FFFF")]
    [InlineData("Uint", "FFFFFFFF")]
    [InlineData("Ulong", "FFFFFFFFFFFFFFFF")]
    public void FormatX_HexTextWithALetterIsNotRead_ForIntAndTheSixTypes(string name, string hex)
    {
        // NumberStyles.Any has no AllowHexSpecifier: the same as for int, the text that the write produced does not read back
        var sample = XSample.Value;
        var act = () => sample.ReadEntity(XItemWith(sample, (name + "X", hex)));
        act.Should().Throw<Exception>().Which.ToString().Should().Contain($"Failed to parse {name.ToLowerInvariant()} value '{hex}'");
    }

    [Fact]
    public void FormatX_HexTextOfDecimalDigitsReadsAsADecimalNumber_ForIntAndTheSixTypes()
    {
        // The hex text of 16 is "10" and of the short -32768 it is "8000": both read as decimal numbers, a different value
        var sample = XSample.Value;
        var read = sample.ReadEntity(XItemWith(sample, ("IntX", "10"), ("ShortX", "8000"), ("ByteX", "10"), ("UshortX", "10"), ("UintX", "10"), ("UlongX", "10")));
        Describe(Get(read, "IntX")).Should().Be("10");
        Describe(Get(read, "ShortX")).Should().Be("8000");
        Describe(Get(read, "ByteX")).Should().Be("10");
        Describe(Get(read, "UshortX")).Should().Be("10");
        Describe(Get(read, "UintX")).Should().Be("10");
        Describe(Get(read, "UlongX")).Should().Be("10");
        // "80" is the hex text of sbyte.MinValue (-128), and it reads as the decimal number 80
        Describe(Get(sample.ReadEntity(XItemWith(sample, ("SbyteX", "80"))), "SbyteX")).Should().Be("80");
        // "7F" is the hex text of sbyte.MaxValue and does not read
        var act = () => sample.ReadEntity(XItemWith(sample, ("SbyteX", "7F")));
        act.Should().Throw<Exception>().Which.ToString().Should().Contain("Failed to parse sbyte value '7F'");
    }

    // ---- The other readers of a property with a Format ----------------------------------------------------------

    private static readonly string CompositeNs = NextNamespace("FmtSmallComposite");

    [Theory]
    [MemberData(nameof(CultureNames))]
    public void FormattedSmallNumbers_ReadByTheMultiItemMapper(string culture)
    {
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {CompositeNs}
{{
    [DynamoDbTable(""invoices"", IsDefault = true)]
    public partial class Invoice
    {{
        [PartitionKey(Prefix = ""CUSTOMER"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey(Prefix = ""INVOICE"")] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""a"", Format = ""D5"")] public short A {{ get; set; }}
        [DynamoDbAttribute(""b"", Format = ""D5"")] public byte B {{ get; set; }}
        [DynamoDbAttribute(""c"", Format = ""D5"")] public sbyte C {{ get; set; }}
        [DynamoDbAttribute(""d"", Format = ""N0"")] public ushort? D {{ get; set; }}
        [DynamoDbAttribute(""e"", Format = ""N0"")] public uint? E {{ get; set; }}
        [DynamoDbAttribute(""f"", Format = ""0"")] public ulong F {{ get; set; }}
        [RelatedEntity(""INVOICE#*#LINE#*"", EntityType = typeof(InvoiceLine))]
        public List<InvoiceLine> Lines {{ get; set; }} = new();
    }}
    [DynamoDbTable(""invoices"")]
    public partial class InvoiceLine
    {{
        [PartitionKey(Prefix = ""CUSTOMER"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""qty"", Format = ""D3"")] public byte Quantity {{ get; set; }}
        [DynamoDbAttribute(""units"", Format = ""D3"")] public ushort? Units {{ get; set; }}
    }}
}}";
        var result = DynamicCompilationHelper.CompileAndLoad(source, DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator());
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        var invoice = result.Assembly.GetType($"{CompositeNs}.Invoice", throwOnError: true)!;
        var items = new List<Dictionary<string, AttributeValue>>
        {
            new()
            {
                ["pk"] = new() { S = "CUSTOMER#c1" }, ["sk"] = new() { S = "INVOICE#i1" },
                ["a"] = new() { S = "-32768" }, ["b"] = new() { S = "00255" }, ["c"] = new() { S = "-00128" },
                ["d"] = new() { S = "65,535" }, ["e"] = new() { S = "4,294,967,295" }, ["f"] = new() { S = "18446744073709551615" },
            },
            new()
            {
                ["pk"] = new() { S = "CUSTOMER#c1" }, ["sk"] = new() { S = "INVOICE#i1#LINE#1" },
                ["qty"] = new() { S = "007" }, ["units"] = new() { S = "1,234" },
            },
        };
        WithCulture(culture, () =>
        {
            var method = invoice.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                    && m.GetParameters()[0].ParameterType == typeof(IList<Dictionary<string, AttributeValue>>))
                .MakeGenericMethod(invoice);
            var entity = Invoke(method, items, null)!;
            Describe(Get(entity, "A")).Should().Be("-32768");
            Describe(Get(entity, "B")).Should().Be("255");
            Describe(Get(entity, "C")).Should().Be("-128");
            Describe(Get(entity, "D")).Should().Be("65535");
            Describe(Get(entity, "E")).Should().Be("4294967295");
            Describe(Get(entity, "F")).Should().Be("18446744073709551615");
            var lines = (System.Collections.IList)Get(entity, "Lines")!;
            lines.Count.Should().Be(1);
            Describe(Get(lines[0]!, "Quantity")).Should().Be("7");
            Describe(Get(lines[0]!, "Units")).Should().Be("1234");
        });
    }

    [Theory]
    [MemberData(nameof(CultureNames))]
    public void FormattedSmallNumbers_ReadByTheStreamMapper(string culture)
    {
        var ns = NextNamespace("FmtSmallStream");
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""s"")]
    [GenerateStreamConversion]
    public partial class Event
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""a"", Format = ""D5"")] public short A {{ get; set; }}
        [DynamoDbAttribute(""b"", Format = ""D5"")] public byte B {{ get; set; }}
        [DynamoDbAttribute(""c"", Format = ""D5"")] public sbyte C {{ get; set; }}
        [DynamoDbAttribute(""d"", Format = ""N0"")] public ushort D {{ get; set; }}
        [DynamoDbAttribute(""e"", Format = ""N0"")] public uint E {{ get; set; }}
        [DynamoDbAttribute(""f"", Format = ""0"")] public ulong F {{ get; set; }}
        [DynamoDbAttribute(""an"", Format = ""D5"")] public short? AN {{ get; set; }}
        [DynamoDbAttribute(""fn"", Format = ""0"")] public ulong? FN {{ get; set; }}
    }}
}}";
        var references = DynamicCompilationHelper.GetLambdaReferences()
            .Append(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.Streams.Processing.StreamRecordProcessorBuilder)));
        var result = DynamicCompilationHelper.CompileAndLoad(source, references, new DynamoDbSourceGenerator());
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        var type = result.Assembly.GetType($"{ns}.Event", throwOnError: true)!;
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["a"] = new() { S = "-32768" }, ["b"] = new() { S = "00255" }, ["c"] = new() { S = "-00128" },
            ["d"] = new() { S = "65,535" }, ["e"] = new() { S = "4,294,967,295" }, ["f"] = new() { S = "18446744073709551615" },
            ["an"] = new() { S = "-00001" }, ["fn"] = new() { S = "18446744073709551615" },
        };
        WithCulture(culture, () =>
        {
            var entity = type.GetMethod("FromDynamoDbStream", BindingFlags.Public | BindingFlags.Static,
                new[] { typeof(Dictionary<string, DynamoDBEvent.AttributeValue>) })!.Invoke(null, new object[] { image })!;
            Describe(Get(entity, "A")).Should().Be("-32768");
            Describe(Get(entity, "B")).Should().Be("255");
            Describe(Get(entity, "C")).Should().Be("-128");
            Describe(Get(entity, "D")).Should().Be("65535");
            Describe(Get(entity, "E")).Should().Be("4294967295");
            Describe(Get(entity, "F")).Should().Be("18446744073709551615");
            Describe(Get(entity, "AN")).Should().Be("-1");
            Describe(Get(entity, "FN")).Should().Be("18446744073709551615");
        });
    }

    // ---- A nested entity ------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(CultureNames))]
    public void FormattedSmallNumbers_InANestedEntity_AreReadByTheEntityMapperAndTheStreamMapper(string culture)
    {
        var ns = NextNamespace("FmtSmallNested");
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbEntity]
    public partial class Dims
    {{
        [DynamoDbAttribute(""w"", Format = ""D4"")] public byte W {{ get; set; }}
        [DynamoDbAttribute(""h"", Format = ""N0"")] public ushort? H {{ get; set; }}
        [DynamoDbAttribute(""big"", Format = ""0"")] public ulong Big {{ get; set; }}
        [DynamoDbAttribute(""s"", Format = ""D3"")] public sbyte S {{ get; set; }}
    }}
    [DynamoDbTable(""boxes"")]
    [GenerateStreamConversion]
    public partial class Box
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""dims"")] public Dims Dims {{ get; set; }} = new();
    }}
}}";
        var references = DynamicCompilationHelper.GetLambdaReferences()
            .Append(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.Streams.Processing.StreamRecordProcessorBuilder)));
        var result = DynamicCompilationHelper.CompileAndLoad(source, references, new DynamoDbSourceGenerator());
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        var box = result.Assembly.GetType($"{ns}.Box", throwOnError: true)!;
        var dimsType = result.Assembly.GetType($"{ns}.Dims", throwOnError: true)!;
        var dims = Activator.CreateInstance(dimsType)!;
        dimsType.GetProperty("W")!.SetValue(dims, byte.MaxValue);
        dimsType.GetProperty("H")!.SetValue(dims, ushort.MaxValue);
        dimsType.GetProperty("Big")!.SetValue(dims, ulong.MaxValue);
        dimsType.GetProperty("S")!.SetValue(dims, sbyte.MinValue);
        var entity = Activator.CreateInstance(box)!;
        box.GetProperty("Pk")!.SetValue(entity, "p");
        box.GetProperty("Dims")!.SetValue(entity, dims);
        var toDynamoDb = box.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2).MakeGenericMethod(box);
        var fromDynamoDb = box.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>)).MakeGenericMethod(box);
        WithCulture(culture, () =>
        {
            var item = (Dictionary<string, AttributeValue>)Invoke(toDynamoDb, entity, null)!;
            item["dims"].M["w"].S.Should().Be("0255");
            item["dims"].M["h"].S.Should().Be("65,535");
            item["dims"].M["big"].S.Should().Be("18446744073709551615");
            item["dims"].M["s"].S.Should().Be("-128");
            var read = Invoke(fromDynamoDb, item, null)!;
            var readDims = Get(read, "Dims")!;
            Describe(Get(readDims, "W")).Should().Be("255");
            Describe(Get(readDims, "H")).Should().Be("65535");
            Describe(Get(readDims, "Big")).Should().Be("18446744073709551615");
            Describe(Get(readDims, "S")).Should().Be("-128");
            var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
            {
                ["pk"] = new() { S = "p" },
                ["dims"] = new()
                {
                    M = new Dictionary<string, DynamoDBEvent.AttributeValue>
                    {
                        ["w"] = new() { S = "0255" }, ["h"] = new() { S = "65,535" }, ["big"] = new() { S = "18446744073709551615" }, ["s"] = new() { S = "-128" },
                    },
                },
            };
            var streamMethod = box.GetMethod("FromDynamoDbStream", BindingFlags.Public | BindingFlags.Static,
                new[] { typeof(Dictionary<string, DynamoDBEvent.AttributeValue>), typeof(FluentDynamoDbOptions) })!;
            var fromStream = streamMethod.Invoke(null, new object?[] { image, new FluentDynamoDbOptions() })!;
            var streamDims = Get(fromStream, "Dims")!;
            Describe(Get(streamDims, "W")).Should().Be("255");
            Describe(Get(streamDims, "H")).Should().Be("65535");
            Describe(Get(streamDims, "Big")).Should().Be("18446744073709551615");
            Describe(Get(streamDims, "S")).Should().Be("-128");
        });
    }

    // ---- Keys -----------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(CultureNames))]
    public void FormattedSmallNumberKeys_AreStoredAsTextInS_AndReadBack(string culture)
    {
        var ns = NextNamespace("FmtSmallKey");
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}.Entities
{{
    [DynamoDbTable(""keyed"")]
    public partial class Keyed
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"", Format = ""D5"")] public ushort Id {{ get; set; }}
        [SortKey] [DynamoDbAttribute(""sk"", Format = ""D3"")] public sbyte Rank {{ get; set; }}
        [DynamoDbAttribute(""n"", Format = ""D4"")] public byte Count {{ get; set; }}
    }}
    [DynamoDbProjection(typeof(Keyed))]
    public partial class KeyedView
    {{
        public ushort Id {{ get; set; }}
        public sbyte Rank {{ get; set; }}
    }}
    [DynamoDbTable(""computed"")]
    public partial class Computed
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""T#{{Tenant:D5}}"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""S#{{Small:D3}}#{{Big:D4}}#{{Signed:D3}}"")] public string Sk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public ushort Tenant {{ get; set; }}
        [Extracted(""Sk"", 0)] public byte Small {{ get; set; }}
        [Extracted(""Sk"", 1)] public uint Big {{ get; set; }}
        [Extracted(""Sk"", 2)] public short Signed {{ get; set; }}
    }}
    public static class Sample
    {{
        public static Keyed Create() => new Keyed {{ Id = 42, Rank = -7, Count = 9 }};
    }}
}}";
        var (_, diagnostics) = Generate(source);
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        var sample = CompileTypes(source, $"{ns}.Entities.Keyed", $"{ns}.Entities.KeyedView");
        WithCulture(culture, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item["pk"].S.Should().Be("00042");
            item["sk"].S.Should().Be("-007");
            item["n"].S.Should().Be("0009");
            Describe(Get(sample.ReadEntity(item), "Id")).Should().Be("42");
            Describe(Get(sample.ReadEntity(item), "Rank")).Should().Be("-7");
            Describe(Get(sample.ReadProjection(item), "Rank")).Should().Be("-7");
            var computed = sample.Assembly.GetType($"{ns}.Entities.Computed", throwOnError: true)!;
            var keys = computed.GetNestedType("Keys")!;
            keys.GetMethod("Sk", new[] { typeof(byte), typeof(uint), typeof(short) })!.Invoke(null, new object[] { (byte)7, 4294967295u, (short)-5 })
                .Should().Be("S#007#4294967295#-005");
            keys.GetMethod("Pk", new[] { typeof(ushort) })!.Invoke(null, new object[] { (ushort)65535 }).Should().Be("T#65535");
        });
    }

    // ---- A Format on a collection of numbers is not applied to the elements ---------------------------------------

    [Fact]
    public void FormatOnACollectionOfNumbers_IsNotAppliedToTheElements_ForSmallTypesAndInt()
    {
        var ns = NextNamespace("FmtSmallColl");
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""c"")]
    public partial class Coll
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""li"", Format = ""D5"")] public List<int> Li {{ get; set; }} = new();
        [DynamoDbAttribute(""lb"", Format = ""D5"")] public List<byte> Lb {{ get; set; }} = new();
        [DynamoDbAttribute(""lu"", Format = ""D5"")] public List<ulong> Lu {{ get; set; }} = new();
        [DynamoDbAttribute(""hs"", Format = ""D5"")] public HashSet<ushort> Hs {{ get; set; }} = new();
        [DynamoDbAttribute(""ds"", Format = ""D5"")] public Dictionary<string, short> Ds {{ get; set; }} = new();
    }}
    [DynamoDbProjection(typeof(Coll))]
    public partial class CollView
    {{
        public List<byte> Lb {{ get; set; }} = new();
        public Dictionary<string, short> Ds {{ get; set; }} = new();
    }}
    public static class Sample
    {{
        public static Coll Create() => new Coll
        {{
            Pk = ""p"",
            Li = new() {{ 7 }}, Lb = new() {{ 255 }}, Lu = new() {{ ulong.MaxValue }}, Hs = new() {{ 65535 }},
            Ds = new() {{ [""k""] = -32768 }},
        }};
    }}
}}";
        var sample = CompileTypes(source, $"{ns}.Coll", $"{ns}.CollView");
        var item = sample.ToItem(sample.CreateEntity());
        // stored as numbers, the Format is not applied to an element (an int list is the control)
        item["li"].L[0].N.Should().Be("7");
        item["lb"].L[0].N.Should().Be("255");
        item["lu"].L[0].N.Should().Be("18446744073709551615");
        item["hs"].NS.Should().Equal("65535");
        item["ds"].M["k"].N.Should().Be("-32768");
        var read = sample.ReadEntity(item);
        Describe(Get(read, "Lb")).Should().Be("[255]");
        Describe(Get(read, "Ds")).Should().Be("{\"k\":-32768}");
        Describe(Get(sample.ReadProjection(item), "Lb")).Should().Be("[255]");
    }

    // ---- helpers ------------------------------------------------------------------------------------------------

    private static Dictionary<string, AttributeValue> ToItemAsync(Type type, object entity)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(new XorEncryptor());
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDbAsync" && m.IsGenericMethod).MakeGenericMethod(type);
        var task = Invoke(method, new object?[] { entity, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None });
        ((Task)task!).GetAwaiter().GetResult();
        return (Dictionary<string, AttributeValue>)task!.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    private static object ReadAsync(Type type, Dictionary<string, AttributeValue> item)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(new XorEncryptor());
        // the entity takes (item, blobProvider, fieldEncryptor, options, ct), the projection (item, options, ct)
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        var arguments = method.GetParameters().Length == 5
            ? new object?[] { item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None }
            : new object?[] { item, options, CancellationToken.None };
        var task = Invoke(method, arguments);
        ((Task)task!).GetAwaiter().GetResult();
        return task!.GetType().GetProperty("Result")!.GetValue(task)!;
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

    /// <summary>An encryptor that the entity with an <c>[Encrypted]</c> property needs to be mapped asynchronously (the sample never encrypts a value).</summary>
    private sealed class XorEncryptor : IFieldEncryptor
    {
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
    }
}
