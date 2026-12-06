using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// A key part cannot be null (GitHub issue #329). A nullable value-type component of a computed key, a
/// <c>string?</c> component of a computed partition or sort key, and a nullable value-type partition or sort key
/// generated code that does not compile (<c>int??</c> parameters, <c>string.IsNullOrWhiteSpace(int?)</c>,
/// <c>pK.Value</c> on a non-nullable parameter). Those shapes are now the error DYNDB132 and nothing is generated for
/// the entity. The shapes that compiled keep compiling, and the generated <c>Keys</c> class of each is pinned
/// against the text generated before the change (<c>KeyNullableGolden/*.txt</c>).
/// </summary>
[Trait("Category", "Unit")]
public class KeyNullablePartTests
{
    private const string DiagnosticId = "DYNDB132";
    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);
    // The nullable value types of the matrix (13) plus float?, which uses the same generated code
    public static TheoryData<string> NullableValueTypes => new()
    {
        "int?", "long?", "decimal?", "double?", "float?", "bool?", "Guid?", "DateTime?", "DateTimeOffset?",
        "DateOnly?", "TimeOnly?", "Shade?", "char?", "TimeSpan?",
    };
    public static TheoryData<string, string> ValueTypeByPosition
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var position in new[] { "pk", "sk", "gsipk", "gsisk", "lsisk" })
                foreach (var type in new[] { "int?", "long?", "decimal?", "double?", "float?", "bool?", "Guid?", "DateTime?", "DateTimeOffset?", "DateOnly?", "TimeOnly?", "Shade?", "char?", "TimeSpan?" })
                    data.Add(position, type);
            return data;
        }
    }
    // ---- computed key shapes ----
    /// <summary>Builds an entity with one computed key at <paramref name="position"/> whose first component is <paramref name="componentType"/>.</summary>
    private static string ComputedSource(string position, string form, string componentType, string specifier = "D")
    {
        var computed = form switch
        {
            "sep" => "[Computed(\"Val\", \"Marker\", Separator = \"#\")]",
            "fmt" => "[Computed(\"G#{Val}#M#{Marker}\")]",
            "spec" => "[Computed(\"G#{Val:" + specifier + "}#M#{Marker}\")]",
            _ => throw new ArgumentException(form),
        };
        var keyAttribute = position switch
        {
            "pk" => "[PartitionKey]",
            "sk" => "[SortKey]",
            "gsipk" => "[GsiPartitionKey(\"by-c\")]",
            "gsisk" => "[GsiSortKey(\"by-c\")]",
            "lsisk" => "[LsiSortKey(\"by-c\")]",
            "none" => string.Empty,
            _ => throw new ArgumentException(position),
        };
        var others = new List<string>();
        if (position != "pk")
            others.Add("[PartitionKey] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
        if (position == "lsisk")
            others.Add("[SortKey] [DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
        if (position == "gsisk")
            others.Add("[GsiPartitionKey(\"by-c\")] [DynamoDbAttribute(\"g1pk\")] public string GPk { get; set; } = string.Empty;");
        var keyName = position == "pk" ? "Pk" : "Key";
        return $@"
#nullable enable
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Knp")}
{{
    public enum Shade {{ Red = 1, Green = 2 }}
    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{
        {string.Join("\n        ", others)}
        {keyAttribute} [DynamoDbAttribute(""c"")] {computed} public string {keyName} {{ get; set; }} = string.Empty;
        [Extracted(""{keyName}"", 0)] public {componentType} Val {{ get; set; }}
        [Extracted(""{keyName}"", 1)] public string Marker {{ get; set; }} = string.Empty;
    }}
}}";
    }
    private static void AssertKeyPartDiagnostic(IReadOnlyList<Diagnostic> diagnostics, string property, string key)
    {
        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be(DiagnosticId);
        error.Severity.Should().Be(DiagnosticSeverity.Error);
        var message = error.GetMessage();
        message.Should().Contain($"'{property}'").And.Contain($"'{key}'").And.Contain("Key part").And.Contain("cannot be null");
    }
    [Theory]
    [MemberData(nameof(ValueTypeByPosition))]
    public void NullableValueTypeComponent_OfASeparatorKey_IsReportedAsDyndb132(string position, string type)
    {
        var (_, diagnostics) = Generate(ComputedSource(position, "sep", type));
        AssertKeyPartDiagnostic(diagnostics.ToList(), "Val", position == "pk" ? "Pk" : "Key");
    }
    [Theory]
    [MemberData(nameof(ValueTypeByPosition))]
    public void NullableValueTypeComponent_OfAFormatKey_IsReportedAsDyndb132(string position, string type)
    {
        var (_, diagnostics) = Generate(ComputedSource(position, "fmt", type));
        AssertKeyPartDiagnostic(diagnostics.ToList(), "Val", position == "pk" ? "Pk" : "Key");
    }
    [Theory]
    [InlineData("pk", "int?", "D4")]
    [InlineData("sk", "decimal?", "F2")]
    [InlineData("gsipk", "DateTime?", "yyyy-MM-dd")]
    [InlineData("gsisk", "Guid?", "N")]
    [InlineData("lsisk", "Shade?", "D")]
    [InlineData("pk", "DateOnly?", "yyyy-MM-dd")]
    public void NullableValueTypeComponent_WithAFormatSpecifier_IsReportedAsDyndb132(string position, string type, string specifier)
    {
        var (_, diagnostics) = Generate(ComputedSource(position, "spec", type, specifier));
        AssertKeyPartDiagnostic(diagnostics.ToList(), "Val", position == "pk" ? "Pk" : "Key");
    }
    [Fact]
    public void NullableTimeSpanComponent_WithAFormatSpecifier_ReportsBothTheSpecifierAndTheNullableError()
    {
        // DYNDB130 (specifier on a TimeSpan component) was already an error, and the nullable part is a second, independent one
        var (_, diagnostics) = Generate(ComputedSource("gsipk", "spec", "TimeSpan?", "c"));
        Errors(diagnostics).Select(d => d.Id).Should().BeEquivalentTo(new[] { "DYNDB130", DiagnosticId });
    }
    [Theory]
    [InlineData("pk", "sep")]
    [InlineData("pk", "fmt")]
    [InlineData("sk", "sep")]
    [InlineData("sk", "fmt")]
    public void NullableStringComponent_OfAPartitionOrSortKey_IsReportedAsDyndb132(string position, string form)
    {
        var (_, diagnostics) = Generate(ComputedSource(position, form, "string?"));
        AssertKeyPartDiagnostic(diagnostics.ToList(), "Val", position == "pk" ? "Pk" : "Key");
    }
    [Fact]
    public void TwoNullableComponentsOfOneKey_ReportOneErrorEach()
    {
        var source = $@"
#nullable enable
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Knpt")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""A#{{Year}}#{{Month}}"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public int? Year {{ get; set; }}
        [Extracted(""Pk"", 1)] public string? Month {{ get; set; }}
    }}
}}";
        var (_, diagnostics) = Generate(source);
        var errors = Errors(diagnostics).ToList();
        errors.Should().HaveCount(2).And.OnlyContain(d => d.Id == DiagnosticId);
        errors.Select(d => d.GetMessage()).Should().Contain(m => m.Contains("'Year'")).And.Contain(m => m.Contains("'Month'"));
    }
    [Fact]
    public void ComponentOfAPartitionKeyThatIsAlsoAGsiKey_IsReportedOncePerComponentAndKey()
    {
        // The property is the partition key and a GSI key: one report for the component
        var source = $@"
#nullable enable
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Knpg")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{
        [PartitionKey] [GsiPartitionKey(""by-pk"")] [DynamoDbAttribute(""pk"")] [Computed(""A#{{Year}}"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public int? Year {{ get; set; }}
    }}
}}";
        var (_, diagnostics) = Generate(source);
        Errors(diagnostics).Should().ContainSingle().Which.Id.Should().Be(DiagnosticId);
    }
    // ---- bare keys ----
    private static string BareSource(string position, string type, string keyAttribute)
    {
        var pk = position == "pk" ? $"{keyAttribute} [DynamoDbAttribute(\"pk\")] public {type} Pk {{ get; set; }}"
            : "[PartitionKey] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;";
        var second = position switch
        {
            "sk" => $"{keyAttribute} [DynamoDbAttribute(\"sk\")] public {type} Sk {{ get; set; }}",
            "gsipk" => $"[GsiPartitionKey(\"by-n\")] [DynamoDbAttribute(\"n\")] public {type} Sk {{ get; set; }}",
            "gsisk" => $"[GsiPartitionKey(\"by-n\")] [DynamoDbAttribute(\"g\")] public string G {{ get; set; }} = string.Empty;\n        [GsiSortKey(\"by-n\")] [DynamoDbAttribute(\"n\")] public {type} Sk {{ get; set; }}",
            "lsisk" => $"[SortKey] [DynamoDbAttribute(\"sk\")] public string Sk {{ get; set; }} = string.Empty;\n        [LsiSortKey(\"by-n\")] [DynamoDbAttribute(\"n\")] public {type} L {{ get; set; }}",
            _ => string.Empty,
        };
        return $@"
#nullable enable
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Knpb")}
{{
    public enum Shade {{ Red = 1, Green = 2 }}
    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{
        {pk}
        {second}
    }}
}}";
    }
    public static TheoryData<string, string> BareValueTypeByPosition
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var position in new[] { "pk", "sk" })
                foreach (var type in new[] { "int?", "long?", "decimal?", "double?", "float?", "bool?", "Guid?", "DateTime?", "DateTimeOffset?", "DateOnly?", "TimeOnly?", "Shade?", "char?", "TimeSpan?" })
                    data.Add(position, type);
            return data;
        }
    }
    [Theory]
    [MemberData(nameof(BareValueTypeByPosition))]
    public void NullableValueTypePartitionOrSortKey_IsReportedAsDyndb132(string position, string type)
    {
        var (_, diagnostics) = Generate(BareSource(position, type, position == "pk" ? "[PartitionKey]" : "[SortKey]"));
        var property = position == "pk" ? "Pk" : "Sk";
        AssertKeyPartDiagnostic(diagnostics.ToList(), property, property);
    }
    [Theory]
    [InlineData("pk", "int?")]
    [InlineData("sk", "Guid?")]
    [InlineData("pk", "DateTime?")]
    public void NullableValueTypeKeyWithAPrefix_IsReportedAsDyndb129Only(string position, string type)
    {
        // A prefix on a non-string key is already DYNDB129 (#291): the nullable part is not reported a second time
        var (_, diagnostics) = Generate(BareSource(position, type, position == "pk" ? "[PartitionKey(Prefix = \"K\")]" : "[SortKey(Prefix = \"K\")]"));
        Errors(diagnostics).Should().ContainSingle().Which.Id.Should().Be("DYNDB129");
    }
    // ---- shapes that compile today keep compiling, with the same generated Keys class ----
    public static TheoryData<string> PinnedShapes => new()
    {
        "StringGsiComputedSeparator", "StringGsiComputedFormat", "StringLsiComputedSeparator", "StringPrefixedKeys", "StringBareKeys", "NullableBareIndexKeys",
    };
    private static string PinnedSource(string shape)
    {
        string body = shape switch
        {
            "StringGsiComputedSeparator" => @"
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [GsiPartitionKey(""by-c"")] [DynamoDbAttribute(""g1pk"")] [Computed(""Val"", ""Marker"", Separator = ""#"")] public string GPk { get; set; } = string.Empty;
        [Extracted(""GPk"", 0)] public string? Val { get; set; }
        [Extracted(""GPk"", 1)] public string Marker { get; set; } = string.Empty;
        [GsiSortKey(""by-c"")] [DynamoDbAttribute(""g1sk"")] [Computed(""Code"", ""Tag"", Separator = ""#"")] public string GSk { get; set; } = string.Empty;
        [Extracted(""GSk"", 0)] public string? Code { get; set; }
        [Extracted(""GSk"", 1)] public string Tag { get; set; } = string.Empty;",
            "StringGsiComputedFormat" => @"
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [GsiPartitionKey(""by-c"")] [DynamoDbAttribute(""g1pk"")] [Computed(""G#{Val}#M#{Marker}"")] public string GPk { get; set; } = string.Empty;
        [Extracted(""GPk"", 0)] public string? Val { get; set; }
        [Extracted(""GPk"", 1)] public string Marker { get; set; } = string.Empty;
        [GsiSortKey(""by-c"")] [DynamoDbAttribute(""g1sk"")] [Computed(""C#{Code}#T#{Tag}"")] public string GSk { get; set; } = string.Empty;
        [Extracted(""GSk"", 0)] public string? Code { get; set; }
        [Extracted(""GSk"", 1)] public string Tag { get; set; } = string.Empty;",
            "StringLsiComputedSeparator" => @"
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = string.Empty;
        [LsiSortKey(""by-l"")] [DynamoDbAttribute(""l1"")] [Computed(""Val"", ""Marker"", Separator = ""#"")] public string Key { get; set; } = string.Empty;
        [Extracted(""Key"", 0)] public string? Val { get; set; }
        [Extracted(""Key"", 1)] public string Marker { get; set; } = string.Empty;",
            "StringPrefixedKeys" => @"
        [PartitionKey(Prefix = ""K"")] [DynamoDbAttribute(""pk"")] public string? Pk { get; set; }
        [SortKey(Prefix = ""S"", Separator = ""_"")] [DynamoDbAttribute(""sk"")] public string? Sk { get; set; }",
            "StringBareKeys" => @"
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string? Pk { get; set; }
        [SortKey] [DynamoDbAttribute(""sk"")] public string? Sk { get; set; }",
            "NullableBareIndexKeys" => @"
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = string.Empty;
        [GsiPartitionKey(""by-n"")] [DynamoDbAttribute(""n"")] public int? N { get; set; }
        [GsiSortKey(""by-n"")] [DynamoDbAttribute(""d"")] public DateTime? D { get; set; }
        [LsiSortKey(""by-g"")] [DynamoDbAttribute(""g"")] public Guid? G { get; set; }",
            _ => throw new ArgumentException(shape),
        };
        return $@"
#nullable enable
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Knpk")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{{body}
    }}
}}";
    }
    [Theory]
    [MemberData(nameof(PinnedShapes))]
    public void ShapeThatCompiledBefore_StillCompilesWithTheSameKeysClass(string shape)
    {
        var (generated, diagnostics) = Generate(PinnedSource(shape));
        Errors(diagnostics).Should().BeEmpty();
        diagnostics.Should().NotContain(d => d.Id == DiagnosticId);
        var keys = ExtractKeysClass(generated.Single(g => g.Contains("partial class Keyed") && g.Contains("partial class Keys")));
        var fullHash = HashOfGeneratedOutput(generated);
        // Set KEY_NULLABLE_GOLDEN_DIR to a directory to rewrite the golden files from the current generator output
        if (Environment.GetEnvironmentVariable("KEY_NULLABLE_GOLDEN_DIR") is { Length: > 0 } dir)
        {
            File.WriteAllText(Path.Combine(dir, shape + ".txt"), keys + "\n");
            File.WriteAllText(Path.Combine(dir, shape + ".sha256.txt"), fullHash + "\n");
            return;
        }
        keys.Should().Be(ReadGolden(shape + ".txt"), because: $"the Keys class of '{shape}' must stay byte-identical to the text generated before #329");
        fullHash.Should().Be(ReadGolden(shape + ".sha256.txt"), because: $"every file generated for '{shape}' must stay byte-identical (only the timestamp comment and the namespace differ per run)");
    }
    [Theory]
    [InlineData("gsipk", "string?")]
    [InlineData("gsisk", "string?")]
    [InlineData("lsisk", "string?")]
    [InlineData("none", "string?")]
    [InlineData("none", "int?")]
    [InlineData("none", "DateTime?")]
    public void NullableComponentWhereTheCodeCompiledBefore_IsNotReported(string position, string type)
    {
        // string? in an index key and any nullable part of a computed property that is not a key compiled before
        var (_, diagnostics) = Generate(ComputedSource(position, "sep", type));
        Errors(diagnostics).Should().BeEmpty();
        diagnostics.Should().NotContain(d => d.Id == DiagnosticId);
    }
    [Theory]
    [InlineData("gsipk", "string?")]
    [InlineData("gsisk", "string?")]
    [InlineData("lsisk", "string?")]
    public void NullableStringComponent_WithAFormat_OfAnIndexKey_IsNotReported(string position, string type)
    {
        var (_, diagnostics) = Generate(ComputedSource(position, "fmt", type));
        Errors(diagnostics).Should().BeEmpty();
        diagnostics.Should().NotContain(d => d.Id == DiagnosticId);
    }
    [Theory]
    [InlineData("pk", "int")]
    [InlineData("sk", "DateTime")]
    [InlineData("gsipk", "Guid")]
    [InlineData("pk", "string")]
    public void NonNullableComponent_IsNotReported(string position, string type)
    {
        var (_, diagnostics) = Generate(ComputedSource(position, "sep", type));
        Errors(diagnostics).Should().BeEmpty();
    }
    [Fact]
    public void ComponentOfAnObliviousStringType_IsNotReported()
    {
        // Without a nullable context a string is not annotated, so there is no nullable part
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Knpo")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Val"", ""Marker"", Separator = ""#"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public string Val {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;
    }}
}}";
        var (_, diagnostics) = Generate(source);
        Errors(diagnostics).Should().BeEmpty();
    }
    [Fact]
    public void Diagnostic_MessageSatisfiesRs1032()
    {
        var descriptor = Oproto.FluentDynamoDb.SourceGenerator.Diagnostics.DiagnosticDescriptors.KeyPartCannotBeNull;
        var message = descriptor.MessageFormat.ToString();
        message.Should().NotContain("\n").And.NotContain("\r");
        message.Should().Be(message.Trim());
        message.Should().NotEndWith(".");
        message.Should().NotContain(". ");
        descriptor.Id.Should().Be(DiagnosticId);
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
    }
    // ---- golden support ----
    /// <summary>The text of the nested <c>Keys</c> class, trailing whitespace trimmed and line ends normalized.</summary>
    private static string ExtractKeysClass(string generated)
    {
        var lines = generated.Replace("\r\n", "\n").Split('\n');
        var start = Array.FindIndex(lines, l => l.Contains("public static partial class Keys"));
        start.Should().BeGreaterThanOrEqualTo(0);
        var depth = 0;
        var started = false;
        var result = new List<string>();
        for (var i = start; i < lines.Length; i++)
        {
            result.Add(lines[i].TrimEnd());
            foreach (var c in lines[i])
            {
                if (c == '{') { depth++; started = true; }
                else if (c == '}') depth--;
            }
            if (started && depth == 0)
                break;
        }
        return string.Join("\n", result);
    }
    /// <summary>SHA-256 of all generated files of the entity, without the timestamp lines and with the test namespace replaced.</summary>
    private static string HashOfGeneratedOutput(IReadOnlyList<string> generated)
    {
        var text = string.Join("\n=====\n", generated.Select(g =>
        {
            var lines = g.Replace("\r\n", "\n").Split('\n').Where(l => !l.StartsWith("// Generated:") && !l.Contains("<para>Generated on:")).Select(l => l.TrimEnd());
            return System.Text.RegularExpressions.Regex.Replace(string.Join("\n", lines), @"Knpk\d+", "NS");
        }));
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash);
    }
    private static string ReadGolden(string file)
    {
        var name = $"Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.KeyNullableGolden.{file}";
        using var stream = typeof(KeyNullablePartTests).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Golden resource '{name}' is missing");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n").TrimEnd('\n');
    }
}
