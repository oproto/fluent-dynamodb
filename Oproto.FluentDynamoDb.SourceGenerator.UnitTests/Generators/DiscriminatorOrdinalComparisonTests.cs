using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;
using SdkAttributeValue = Amazon.DynamoDBv2.Model.AttributeValue;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #342: the discriminator check compares the stored key text, so it compares ordinally. A culture-sensitive
/// <c>StartsWith</c>, <c>EndsWith</c> or <c>IndexOf</c> skips ignorable characters (a soft hyphen, a zero-width space),
/// treats a combining sequence as its composed letter and, in cs-CZ, reads "ch" as one letter, so an item of another
/// entity type is read as this one or an item of this type is rejected. The same cases run through the stream mapper that the
/// generator writes, through <c>MatchesEntity</c>, and through the stream processor builder, under tr-TR, cs-CZ and en-US.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DiscriminatorOrdinalComparisonTests
{
    private static readonly string Namespace = "Ord" + Guid.NewGuid().ToString("N")[..8];

    // Each case: the entity, its pattern, the stored text and whether the text matches the pattern as plain characters.
    // "\u00AD" is a soft hyphen and "\u200B" a zero-width space (both ignorable), "a\u0308" is the decomposed form of the letter a-umlaut.
    private static readonly (string Entity, string Pattern, string Value, bool Matches)[] Cases =
    {
        ("Prefixed", "ORDER#*", "ORDER#1", true),
        ("Prefixed", "ORDER#*", "\u00ADORDER#1", false),
        ("Prefixed", "ORDER#*", "ORDER\u200B#1", false),
        ("Suffixed", "*#LINE", "X#LINE", true),
        ("Suffixed", "*#LINE", "X#LINE\u00AD", false),
        ("Containing", "*#MID#*", "X#MID#Y", true),
        ("Containing", "*#MID#*", "X#MI\u200BD#Y", false),
        ("Czech", "c*", "cx", true),
        ("Czech", "c*", "ch1", true),
        ("Umlaut", "\u00E4#*", "\u00E4#1", true),
        ("Umlaut", "\u00E4#*", "a\u0308#1", false),
        ("Multi", "INVOICE#*#LINE#*", "INVOICE#1#LINE#2", true),
        ("Multi", "INVOICE#*#LINE#*", "\u00ADINVOICE#1#LINE#2", false),
        ("Multi", "INVOICE#*#LINE#*", "INVOICE#1#LI\u00ADNE#2", false),
        ("Multi", "INVOICE#*#LINE#*", "INVOICE#1\u00AD#LINE#2", true),
    };

    private static readonly Lazy<StreamCompilation> Compilation = new(() =>
    {
        var entities = Cases.Select(c => (c.Entity, c.Pattern)).Distinct().ToList();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.Threading.Tasks;");
        sb.AppendLine("using Amazon.Lambda.DynamoDBEvents;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Streams.Extensions;");
        sb.AppendLine($"namespace {Namespace}");
        sb.AppendLine("{");
        foreach (var (entity, pattern) in entities)
        {
            sb.AppendLine($"    [DynamoDbTable(\"{entity.ToLowerInvariant()}\", DiscriminatorProperty = \"sk\", DiscriminatorPattern = \"{pattern}\")]");
            sb.AppendLine("    [GenerateStreamConversion]");
            sb.AppendLine($"    public partial class {entity}");
            sb.AppendLine("    {");
            sb.AppendLine("        [PartitionKey][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
            sb.AppendLine("        [SortKey][DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
            sb.AppendLine("    }");
        }

        // An entity without a discriminator: the builder routes by the pattern that the handler registration gives it
        sb.AppendLine("    [DynamoDbTable(\"plain\")]");
        sb.AppendLine("    [GenerateStreamConversion]");
        sb.AppendLine("    public partial class Plain");
        sb.AppendLine("    {");
        sb.AppendLine("        [PartitionKey][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
        sb.AppendLine("        [SortKey][DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
        sb.AppendLine("    }");
        // A composite entity with a related child: the generated mapper finds the parent and the children by their sort key text
        sb.AppendLine("    [DynamoDbTable(\"invoices\", IsDefault = true)]");
        sb.AppendLine("    public partial class Invoice");
        sb.AppendLine("    {");
        sb.AppendLine("        [PartitionKey(Prefix = \"CUSTOMER\")][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
        sb.AppendLine("        [SortKey(Prefix = \"INVOICE\")][DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
        sb.AppendLine("        [RelatedEntity] public List<InvoiceLine> Lines { get; set; } = new();");
        sb.AppendLine("    }");
        sb.AppendLine("    [DynamoDbTable(\"invoices\")]");
        sb.AppendLine("    public partial class InvoiceLine");
        sb.AppendLine("    {");
        sb.AppendLine("        [PartitionKey(Prefix = \"CUSTOMER\")][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
        sb.AppendLine("        [SortKey][DynamoDbAttribute(\"sk\")][Computed(\"INVOICE#{InvoiceId}#LINE#{LineNumber}\")] public string Sk { get; set; } = string.Empty;");
        sb.AppendLine("        [Extracted(\"Sk\", 0)] public string InvoiceId { get; set; } = string.Empty;");
        sb.AppendLine("        [Extracted(\"Sk\", 1)] public int LineNumber { get; set; }");
        sb.AppendLine("    }");
        // A parent with a single related child under an exact sort key: the generated mapper finds the child by StartsWith on the sort key text
        sb.AppendLine("    [DynamoDbTable(\"orders2\", IsDefault = true)]");
        sb.AppendLine("    public partial class OrderHeader");
        sb.AppendLine("    {");
        sb.AppendLine("        [PartitionKey(Prefix = \"ORDER\")][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
        sb.AppendLine("        [SortKey][DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = \"META\";");
        sb.AppendLine("        [RelatedEntity(\"SHIPPING\")] public OrderShipping? Ship { get; set; }");
        sb.AppendLine("    }");
        sb.AppendLine("    [DynamoDbTable(\"orders2\")]");
        sb.AppendLine("    public partial class OrderShipping");
        sb.AppendLine("    {");
        sb.AppendLine("        [PartitionKey(Prefix = \"ORDER\")][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
        sb.AppendLine("        [SortKey][DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = \"SHIPPING\";");
        sb.AppendLine("    }");
        sb.AppendLine("    public static class Handlers");
        sb.AppendLine("    {");
        sb.AppendLine("        public static async Task<bool> Route(string pattern, DynamoDBEvent.DynamodbStreamRecord record)");
        sb.AppendLine("        {");
        sb.AppendLine("            var handled = false;");
        sb.AppendLine("            await record.Process().WithDiscriminator(\"sk\")");
        sb.AppendLine("                .For<Plain>(pattern).OnInsert((_, _) => { handled = true; return Task.CompletedTask; })");
        sb.AppendLine("                .ProcessAsync();");
        sb.AppendLine("            return handled;");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return StreamCompilation.Compile(sb.ToString());
    });

    public static IEnumerable<object[]> CultureCases() =>
        from culture in new[] { "tr-TR", "cs-CZ", "en-US" }
        from c in Cases
        select new object[] { culture, c.Entity, c.Pattern, c.Value, c.Matches };

    [Fact]
    public void Entities_GenerateNoErrorDiagnosticAndCompile()
    {
        Compilation.Value.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        Compilation.Value.CompileErrors.Select(d => d.ToString()).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public void StreamMapper_ComparesTheDiscriminatorOrdinally(string culture, string entity, string pattern, string value, bool matches)
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, entity);

        WithCulture(culture, () =>
        {
            Action read = () => ReadStream(type, Image(value));
            if (matches)
            {
                read.Should().NotThrow($"'{value}' matches {pattern} as plain characters");
            }
            else
            {
                read.Should().Throw<Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException>($"'{value}' does not match {pattern} as plain characters");
            }
        });
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public void MatchesEntity_ComparesTheDiscriminatorOrdinally(string culture, string entity, string pattern, string value, bool matches)
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, entity);
        var matchesEntity = type.GetMethod("MatchesEntity", new[] { typeof(Dictionary<string, SdkAttributeValue>) })!;
        var item = new Dictionary<string, SdkAttributeValue> { ["pk"] = new() { S = "p" }, ["sk"] = new() { S = value } };

        WithCulture(culture, () =>
            ((bool)Invoke(matchesEntity, item)!).Should().Be(matches, $"'{value}' {(matches ? "matches" : "does not match")} {pattern} as plain characters"));
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public void StreamProcessorBuilder_ComparesTheDiscriminatorOrdinally(string culture, string entity, string pattern, string value, bool matches)
    {
        _ = entity;
        var assembly = Compilation.Value.RequireAssembly();
        var route = TypeOf(assembly, Namespace, "Handlers").GetMethod("Route")!;
        var record = new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = "INSERT",
            Dynamodb = new DynamoDBEvent.StreamRecord { Keys = Image("x"), NewImage = Image(value) },
        };

        WithCulture(culture, () =>
        {
            var handled = ((Task<bool>)Invoke(route, pattern, record)!).GetAwaiter().GetResult();
            handled.Should().Be(matches, $"'{value}' {(matches ? "matches" : "does not match")} {pattern} as plain characters");
        });
    }

    [Fact]
    public void GeneratedCode_HasNoCultureSensitiveStringComparison()
    {
        // Every string comparison that the generated code makes on stored text names its comparison. A call without
        // StringComparison.Ordinal compares in the current culture (StartsWith, EndsWith, IndexOf with a string, CompareTo).
        var culturalCall = new Regex("\\.(StartsWith|EndsWith|CompareTo)\\(|\\.(IndexOf|LastIndexOf)\\(\\s*\"", RegexOptions.CultureInvariant);
        var offenders = Compilation.Value.GeneratedSources
            .SelectMany(source => source.Value.Split('\n').Select((line, index) => (File: source.Key, Line: index + 1, Text: line.Trim())))
            .Where(l => !l.Text.StartsWith("//", StringComparison.Ordinal) && culturalCall.IsMatch(l.Text) && !l.Text.Contains("Ordinal", StringComparison.Ordinal))
            .Select(l => $"{l.File}:{l.Line}: {l.Text}")
            .ToList();

        Compilation.Value.GeneratedSources.Values.Count(v => v.Contains("sortKey.StartsWith(", StringComparison.Ordinal)).Should().BeGreaterThan(0, "the composite parent is among the scanned files");
        offenders.Should().BeEmpty("generated code compares stored text ordinally");
    }

    private static Dictionary<string, DynamoDBEvent.AttributeValue> Image(string sk) =>
        new() { ["pk"] = new() { S = "p" }, ["sk"] = new() { S = sk } };
}
