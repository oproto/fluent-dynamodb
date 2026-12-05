using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// <c>char</c>, <c>char?</c>, <c>TimeSpan</c>, <c>TimeSpan?</c>, <c>List&lt;char&gt;</c> and
/// <c>List&lt;TimeSpan&gt;</c> are supported entity property types (GitHub issue #285).
/// A <c>char</c> is stored as a one-character string (<c>S</c>). A <c>TimeSpan</c> is stored as its tick
/// count (<c>N</c>), because a number sorts chronologically and the "c" text form does not (days, negatives).
/// Every compile asserts that the generator reports no error: the defect behind #285 was an analyzer error
/// (DYNDB009) that a test which only looked at the emit result could not see.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class CharAndTimeSpanSupportTests
{
    private static readonly MatrixProperty[] Properties =
    {
        new("char", "C", "'x'"),
        new("char?", "CN", "'y'"),
        new("TimeSpan", "Ts", "new TimeSpan(-3, -4, -5, -6, -789)"),
        new("TimeSpan?", "TsN", "TimeSpan.FromDays(2)"),
        new("List<char>", "Lc", "new List<char> { 'a', 'b' }", Initializer: " = new();"),
        new("List<TimeSpan>", "Lts", "new List<TimeSpan> { TimeSpan.FromHours(-1), TimeSpan.FromDays(10) }", Initializer: " = new();"),
    };

    private static readonly string Namespace = NextNamespace("Cts");
    private static readonly Lazy<CompiledSample> Shared = new(() => Compile(BuildMatrixSource(Namespace, Properties), Namespace));

    private static CompiledSample Sample => Shared.Value;

    private static string Ticks(TimeSpan value) => value.Ticks.ToString(CultureInfo.InvariantCulture);

    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    [Fact]
    public void Compile_ReportsNoErrorDiagnostic()
    {
        // The compile of an entity with these types must not report DYNDB009 or any other generator error.
        Errors(Sample.GeneratorDiagnostics).Should().BeEmpty();
        Sample.GeneratorDiagnostics.Should().NotContain(d => d.Id == "DYNDB009");
    }

    [Fact]
    public void ToDynamoDb_StoresCharAsStringAndTimeSpanAsTicks()
    {
        var item = Sample.ToItem(Sample.CreateEntity());

        item["m_c"].S.Should().Be("x");
        item["m_cn"].S.Should().Be("y");
        item["m_ts"].N.Should().Be(Ticks(new TimeSpan(-3, -4, -5, -6, -789)));
        item["m_tsn"].N.Should().Be(Ticks(TimeSpan.FromDays(2)));
        item["m_lc"].L.Select(v => v.S).Should().Equal("a", "b");
        item["m_lts"].L.Select(v => v.N).Should().Equal(Ticks(TimeSpan.FromHours(-1)), Ticks(TimeSpan.FromDays(10)));
    }

    [Fact]
    public void RoundTrip_ThroughTheEntityAndTheProjection_PreservesEveryShape()
    {
        var original = Sample.CreateEntity();
        var item = Sample.ToItem(original);

        var entity = Sample.ReadEntity(item);
        var projection = Sample.ReadProjection(item);

        foreach (var name in new[] { "C", "CN", "Ts", "TsN", "Lc", "Lts" })
        {
            Describe(Get(entity, name)).Should().Be(Describe(Get(original, name)), $"the entity reads {name} back");
            Describe(Get(projection, name)).Should().Be(Describe(Get(original, name)), $"the projection reads {name} back");
        }
    }

    [Fact]
    public void RoundTrip_OfNullableValuesThatAreNull_OmitsTheAttributeAndReadsNull()
    {
        var entity = Sample.CreateEntity();
        entity.GetType().GetProperty("CN")!.SetValue(entity, null);
        entity.GetType().GetProperty("TsN")!.SetValue(entity, null);

        var item = Sample.ToItem(entity);

        item.Should().NotContainKey("m_cn").And.NotContainKey("m_tsn");
        Get(Sample.ReadEntity(item), "CN").Should().BeNull();
        Get(Sample.ReadEntity(item), "TsN").Should().BeNull();
        Get(Sample.ReadProjection(item), "CN").Should().BeNull();
        Get(Sample.ReadProjection(item), "TsN").Should().BeNull();
    }

    [Fact]
    public void Read_OfAnExplicitDynamoDbNull_ReadsNullForNullableValues()
    {
        var item = Sample.ToItem(Sample.CreateEntity());
        item["m_cn"] = new AttributeValue { NULL = true };
        item["m_tsn"] = new AttributeValue { NULL = true };

        Get(Sample.ReadEntity(item), "CN").Should().BeNull();
        Get(Sample.ReadEntity(item), "TsN").Should().BeNull();
    }

    public static IEnumerable<object[]> TimeSpanEdgeValues() => new[]
    {
        new object[] { TimeSpan.Zero },
        new object[] { TimeSpan.FromTicks(1) },
        new object[] { TimeSpan.FromTicks(-1) },
        new object[] { new TimeSpan(-3, -4, -5, -6, -789).Subtract(TimeSpan.FromTicks(1234)) },
        new object[] { TimeSpan.FromDays(25) },
        new object[] { TimeSpan.MinValue },
        new object[] { TimeSpan.MaxValue },
    };

    [Theory]
    [MemberData(nameof(TimeSpanEdgeValues))]
    public void TimeSpan_EdgeValues_RoundTripExactlyAndStoreTheTickCount(TimeSpan value)
    {
        var entity = Sample.CreateEntity();
        entity.GetType().GetProperty("Ts")!.SetValue(entity, value);
        entity.GetType().GetProperty("TsN")!.SetValue(entity, value);

        var item = Sample.ToItem(entity);

        item["m_ts"].N.Should().Be(Ticks(value));
        item["m_tsn"].N.Should().Be(Ticks(value));
        Get(Sample.ReadEntity(item), "Ts").Should().Be(value);
        Get(Sample.ReadEntity(item), "TsN").Should().Be(value);
        Get(Sample.ReadProjection(item), "Ts").Should().Be(value);
        Get(Sample.ReadProjection(item), "TsN").Should().Be(value);
    }

    public static IEnumerable<object[]> CharEdgeValues() => new[]
    {
        new object[] { 'x' },
        new object[] { '\0' },
        new object[] { ' ' },
        new object[] { '\n' },
        new object[] { '#' },
        new object[] { 'ä' },
        new object[] { '\uFFFF' },
        // A lone surrogate is a valid char. The mapper keeps it in memory. A real DynamoDB request cannot
        // carry it in UTF-8 (it comes back as U+FFFD), which is a transport limit, not a mapper one.
        new object[] { '\uD800' },
        new object[] { '\uDC00' },
    };

    [Theory]
    [MemberData(nameof(CharEdgeValues))]
    public void Char_EdgeValues_RoundTripAsAOneCharacterString(char value)
    {
        var entity = Sample.CreateEntity();
        entity.GetType().GetProperty("C")!.SetValue(entity, value);
        entity.GetType().GetProperty("CN")!.SetValue(entity, value);
        entity.GetType().GetProperty("Lc")!.SetValue(entity, new List<char> { value, value });

        var item = Sample.ToItem(entity);

        item["m_c"].S.Should().Be(value.ToString()).And.HaveLength(1);
        Get(Sample.ReadEntity(item), "C").Should().Be(value);
        Get(Sample.ReadEntity(item), "CN").Should().Be(value);
        Get(Sample.ReadEntity(item), "Lc").Should().BeEquivalentTo(new List<char> { value, value });
        Get(Sample.ReadProjection(item), "C").Should().Be(value);
    }

    [Fact]
    public void Char_StoredAsASurrogatePair_IsRejectedBecauseItIsNotOneChar()
    {
        // A non-BMP code point (U+1F600) is two UTF-16 chars and cannot be a single char value.
        var item = Sample.ToItem(Sample.CreateEntity());
        item["m_c"] = new AttributeValue { S = "\U0001F600" };

        var act = () => Sample.ReadEntity(item);

        act.Should().Throw<DynamoDbMappingException>().Which.InnerException.Should().BeOfType<FormatException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    public void Char_StoredAsAStringThatIsNotOneCharacter_ThrowsAMappingException(string stored)
    {
        var item = Sample.ToItem(Sample.CreateEntity());
        item["m_c"] = new AttributeValue { S = stored };

        var act = () => Sample.ReadEntity(item);

        act.Should().Throw<DynamoDbMappingException>().Which.InnerException.Should().BeOfType<FormatException>();
    }

    [Fact]
    public void TimeSpan_StoredAsTheOldTextForm_ThrowsAMappingException()
    {
        // The "c" text form is not the stored form, so it is not read back silently.
        var item = Sample.ToItem(Sample.CreateEntity());
        item["m_ts"] = new AttributeValue { S = "01:30:00" };

        var act = () => Sample.ReadEntity(item);

        act.Should().Throw<DynamoDbMappingException>();
    }

    [Fact]
    public void TimeSpan_StoredAsANumberThatIsNotAWholeTickCount_ThrowsAMappingException()
    {
        var item = Sample.ToItem(Sample.CreateEntity());
        item["m_ts"] = new AttributeValue { N = "1.5" };

        var act = () => Sample.ReadEntity(item);

        act.Should().Throw<DynamoDbMappingException>().Which.InnerException.Should().BeOfType<FormatException>();
    }

    [Fact]
    public void StoredTickCounts_SortLikeTheTimeSpansThemselves()
    {
        // Negative values, zero, one tick and multi-day values: the numeric order of the stored N equals the
        // order of the TimeSpan values. The "c" text form does not have this property, for example
        // "10.00:00:00" sorts before "2.00:00:00" and "-2.00:00:00" sorts after "-1.00:00:00".
        var values = new[]
        {
            TimeSpan.MinValue, TimeSpan.FromDays(-10), TimeSpan.FromDays(-2), TimeSpan.FromDays(-1),
            TimeSpan.FromTicks(-1), TimeSpan.Zero, TimeSpan.FromTicks(1), TimeSpan.FromHours(23),
            TimeSpan.FromDays(1), TimeSpan.FromDays(2), TimeSpan.FromDays(10), TimeSpan.MaxValue,
        };
        var stored = values.Select(v =>
        {
            var entity = Sample.CreateEntity();
            entity.GetType().GetProperty("Ts")!.SetValue(entity, v);
            return (Value: v, Number: decimal.Parse(Sample.ToItem(entity)["m_ts"].N, CultureInfo.InvariantCulture));
        }).ToArray();

        stored.OrderBy(s => s.Number).Select(s => s.Value).Should().Equal(values);
        values.Select(v => v.ToString("c", CultureInfo.InvariantCulture)).OrderBy(s => s, StringComparer.Ordinal)
            .Should().NotEqual(values.Select(v => v.ToString("c", CultureInfo.InvariantCulture)),
                "the text form is the reason ticks are stored");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    [InlineData("ar-SA")]
    public void RoundTrip_UnderANonInvariantCulture_StoresTheInvariantForm(string cultureName)
    {
        // sv-SE writes a Unicode minus sign and ar-SA other digits when a number is formatted with the current culture.
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);
            var entity = Sample.CreateEntity();

            var item = Sample.ToItem(entity);

            item["m_ts"].N.Should().Be(Ticks(new TimeSpan(-3, -4, -5, -6, -789)));
            item["m_lts"].L[0].N.Should().Be(Ticks(TimeSpan.FromHours(-1)));
            Describe(Get(Sample.ReadEntity(item), "Ts")).Should().Be(Describe(Get(entity, "Ts")));
            Describe(Get(Sample.ReadProjection(item), "Lts")).Should().Be(Describe(Get(entity, "Lts")));
            Get(Sample.ReadEntity(item), "C").Should().Be('x');
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("HashSet<char>")]
    [InlineData("HashSet<TimeSpan>")]
    public void SetsOfCharAndTimeSpan_AreStillRejectedWithDyndb106(string type)
    {
        var ns = NextNamespace("Cset");
        var source = BuildMatrixSource(ns, new[] { new MatrixProperty(type, "S", $"new {type}()", Initializer: " = new();") });

        var (_, diagnostics) = Generate(source);

        diagnostics.Should().Contain(d => d.Id == "DYNDB106" && d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("char", "x")]
    [InlineData("char?", "x")]
    [InlineData("TimeSpan", "c")]
    [InlineData("TimeSpan?", "c")]
    public void FormatOnACharOrTimeSpanProperty_IsReportedAsDyndb128(string type, string format)
    {
        // A plain entity (no projection or sample code that refers to it), so any other error would come
        // from the generated code of the invalid entity itself.
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Cfmt")}
{{
    [DynamoDbTable(""fmt"")]
    public partial class Formatted
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""v"", Format = ""{format}"")] public {type} V {{ get; set; }}
    }}
}}";
        var (_, diagnostics) = Generate(source);
        // The diagnostic replaces the generated code, so it is the only error: no CS0029 from a mapper that
        // assigns the formatted string to the char or TimeSpan property.
        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB128");
        error.GetMessage().Should().Contain("'V'").And.Contain(type.TrimEnd('?'));
        diagnostics.Should().NotContain(d => d.Id == "DYNDB009");
    }

    [Fact]
    public void FormatOnOtherTypes_IsNotReportedAsDyndb128()
    {
        var ns = NextNamespace("Cfmt");
        var source = BuildMatrixSource(ns, new[]
        {
            new MatrixProperty("DateOnly", "D", "new DateOnly(2024, 6, 1)", AttributeArgs: ", Format = \"MM/dd/yyyy\""),
            new MatrixProperty("int", "I", "1", AttributeArgs: ", Format = \"D4\""),
        });

        var (_, diagnostics) = Generate(source);

        diagnostics.Should().NotContain(d => d.Id == "DYNDB128");
    }

    [Theory]
    [InlineData("[PartitionKey(Prefix = \"K\")]", "char", "[SortKey]", "string")]
    [InlineData("[PartitionKey(Prefix = \"K\")]", "TimeSpan", "[SortKey]", "string")]
    [InlineData("[PartitionKey]", "string", "[SortKey(Prefix = \"K\")]", "char?")]
    [InlineData("[PartitionKey]", "string", "[SortKey(Prefix = \"K\")]", "TimeSpan?")]
    public void PrefixOnACharOrTimeSpanKey_IsReportedAsDyndb129(string pkAttribute, string pkType, string skAttribute, string skType)
    {
        // A prefixed key is written as the string "prefix#value". The mapper cannot read that back into a char
        // or a TimeSpan, so the combination is an error instead of a runtime failure on the first read.
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Cpfx")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{
        {pkAttribute}[DynamoDbAttribute(""pk"")] public {pkType} Pk {{ get; set; }}
        {skAttribute}[DynamoDbAttribute(""sk"")] public {skType} Sk {{ get; set; }}
    }}
}}";

        var (_, diagnostics) = Generate(source);

        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB129");
        error.GetMessage().Should().Contain("cannot have a Prefix");
        diagnostics.Should().NotContain(d => d.Id == "DYNDB009");
    }

    [Fact]
    public void PrefixDiagnostic_MessageSatisfiesRs1032()
    {
        var descriptor = Oproto.FluentDynamoDb.SourceGenerator.Diagnostics.DiagnosticDescriptors.PrefixNotSupportedForCharOrTimeSpanKey;
        var message = descriptor.MessageFormat.ToString();

        message.Should().NotContain("\n").And.NotContain("\r");
        message.Should().Be(message.Trim());
        message.Should().NotEndWith(".");
        message.Should().NotContain(". ");
        descriptor.Id.Should().Be("DYNDB129");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
    }

    [Fact]
    public void FormatDiagnostic_MessageSatisfiesRs1032()
    {
        // RS1032: a message is a single sentence without a trailing period (or several sentences with one),
        // with no line return and no leading or trailing whitespace.
        var descriptor = Oproto.FluentDynamoDb.SourceGenerator.Diagnostics.DiagnosticDescriptors.FormatNotSupportedForCharOrTimeSpan;
        var message = descriptor.MessageFormat.ToString();

        message.Should().NotContain("\n").And.NotContain("\r");
        message.Should().Be(message.Trim());
        message.Should().NotEndWith(".");
        message.Should().NotContain(". ");
        descriptor.Id.Should().Be("DYNDB128");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
    }
    [Theory]
    [InlineData("G#{Duration:c}#M#{Marker}")]
    [InlineData("G#{Duration:g}#M#{Marker}")]
    [InlineData("G#{Duration:G}#M#{Marker}")]
    public void FormatSpecifierOnATimeSpanComputedKeyComponent_IsReportedAsDyndb130(string format)
    {
        // The component is written with the specifier (01:30:00.1234567), and Extract*Components and [Extracted]
        // read a tick count, so the text could not be read back.
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Cts")}
{{
    [DynamoDbTable(""slots"")]
    public partial class Slot
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")][Computed(""{format}"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public TimeSpan Duration {{ get; set; }}
        [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;
    }}
}}";
        var (_, diagnostics) = Generate(source);
        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB130");
        error.GetMessage().Should().Contain("'Pk'").And.Contain("'Duration'");
    }
    [Fact]
    public void TimeSpanComputedKeyComponentWithoutASpecifier_HasNoDyndb130()
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Cts2")}
{{
    [DynamoDbTable(""slots"")]
    public partial class Slot
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")][Computed(""G#{{Duration}}#M#{{Marker:D4}}"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public TimeSpan Duration {{ get; set; }}
        [Extracted(""Pk"", 1)] public int Marker {{ get; set; }}
    }}
}}";
        var (_, diagnostics) = Generate(source);
        diagnostics.Should().NotContain(d => d.Id == "DYNDB130");
    }
    [Fact]
    public void TimeSpanKeyComponentDiagnostic_MessageSatisfiesRs1032()
    {
        var descriptor = Oproto.FluentDynamoDb.SourceGenerator.Diagnostics.DiagnosticDescriptors.FormatSpecifierNotSupportedOnTimeSpanKeyComponent;
        var message = descriptor.MessageFormat.ToString();
        message.Should().NotContain("\n").And.NotContain("\r");
        message.Should().Be(message.Trim());
        message.Should().NotEndWith(".");
        message.Should().NotContain(". ");
        descriptor.Id.Should().Be("DYNDB130");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
    }
}
