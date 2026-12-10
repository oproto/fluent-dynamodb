using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #382: the property metadata of a <c>[DynamoDbMap]</c> property of a nested entity type carries a provider of the
/// nested metadata, so that an update through a nested path resolves the attribute name, format and kind of the nested property.
/// </summary>
[Trait("Category", "Unit")]
public class NestedMetadataEmissionTests
{
    private const string Source = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbEntity]
    public partial class Inner
    {
        [DynamoDbAttribute(""at_utc"", DateTimeKind = DateTimeKind.Utc)] public DateTime AtUtc { get; set; }
        [DynamoDbMap] [DynamoDbAttribute(""child"")] public Inner? Child { get; set; }
    }

    [DynamoDbEntity]
    public partial class Item { [DynamoDbAttribute(""n"")] public string N { get; set; } = string.Empty; }

    [DynamoDbTable(""hosts"")]
    public partial class Host
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner { get; set; } = new();
        [DynamoDbMap] [DynamoDbAttribute(""maybe"")] public Inner? Maybe { get; set; }
        [DynamoDbMap] [DynamoDbAttribute(""items"")] public List<Item> Items { get; set; } = new();
        [DynamoDbMap] [DynamoDbAttribute(""dict"")] public Dictionary<string, string> Dict { get; set; } = new();
        [DynamoDbAttribute(""plain"")] public string Plain { get; set; } = string.Empty;
        [DynamoDbAttribute(""stamp"", DateTimeKind = DateTimeKind.Utc)] public DateTime Stamp { get; set; }
    }

    [DynamoDbProjection(typeof(Host))]
    public partial class HostView
    {
        public string Pk { get; set; } = string.Empty;
        public Inner Inner { get; set; } = new();
        public DateTime Stamp { get; set; }
    }
}";

    [Fact]
    public void NestedEntityMapProperty_CarriesTheNestedMetadataProvider()
    {
        var run = RunGenerator(Source);
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        var provider = "NestedMetadata = static () => global::TestNamespace.Inner.GetEntityMetadata(),";
        // Host.Inner and Host.Maybe, Inner.Child (a nested type that refers to itself), and the projection property
        CountOf(run.AllSource, provider).Should().BeGreaterThanOrEqualTo(4);
        run.AllSource.Should().NotContain("global::TestNamespace.Item.GetEntityMetadata()", "a list of nested entities is not a path through a map");
        run.AllSource.Should().NotContain("Dictionary<string, string>.GetEntityMetadata");
    }

    // The property metadata of a property with a declared kind stays valid when a member follows it.
    [Fact]
    public void MetadataOfADateTimeKindPropertyOfAComputedKey_Compiles()
    {
        var run = RunGenerator(@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""events"")]
    public partial class Event
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbAttribute(""day"", DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
        [DynamoDbAttribute(""gsi_pk"")] [Computed(""Day"", Separator = ""#"")] public string Gsi { get; set; } = string.Empty;
    }
}");
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
    }

    // The property metadata of an index sort key carries the declared kind, so the translators convert a key condition value.
    [Fact]
    public void IndexSortKeyMetadata_CarriesTheDeclaredKind()
    {
        var run = RunGenerator(@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""events"")]
    public partial class Event
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"", DateTimeKind = DateTimeKind.Utc)] public DateTime Sk { get; set; }
        [GsiPartitionKey(""g"")] [DynamoDbAttribute(""g_pk"")] public string G { get; set; } = string.Empty;
        [GsiSortKey(""g"")] [DynamoDbAttribute(""g_at"", DateTimeKind = DateTimeKind.Utc, Format = ""yyyy-MM-dd"")] public DateTime GAt { get; set; }
        [LsiSortKey(""l"")] [DynamoDbAttribute(""l_at"", DateTimeKind = DateTimeKind.Local)] public DateTime LAt { get; set; }
    }
}");
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        var source = run.AllSource;
        foreach (var name in new[] { "Sk", "GAt" })
        {
            var start = source.IndexOf($"PropertyName = \"{name}\"", StringComparison.Ordinal);
            start.Should().BeGreaterThan(0, name);
            source.Substring(start, 700).Should().Contain("DateTimeKind = DateTimeKind.Utc,");
        }
        source.Substring(source.IndexOf("PropertyName = \"GAt\"", StringComparison.Ordinal), 900).Should().Contain("Format = \"yyyy-MM-dd\"");
        source.Substring(source.IndexOf("PropertyName = \"LAt\"", StringComparison.Ordinal), 700).Should().Contain("DateTimeKind = DateTimeKind.Local,");
    }

    private static int CountOf(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }
        return count;
    }

    private sealed record GeneratorRun(ImmutableArray<Diagnostic> GeneratorDiagnostics, Diagnostic[] CompilationErrors, string AllSource);

    private static GeneratorRun RunGenerator(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[]
            {
                CSharpSyntaxTree.ParseText(source),
                CSharpSyntaxTree.ParseText("[assembly: Oproto.FluentDynamoDb.Attributes.FluentDynamoDbSchemaVersion(1, 0)]")
            },
            TestHelpers.DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        var driverResult = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);
        return new GeneratorRun(
            diagnostics,
            outputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray(),
            string.Join("\n", driverResult.GetRunResult().GeneratedTrees.Select(t => t.GetText().ToString())));
    }
}
