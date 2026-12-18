using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #361: a property without <c>[DynamoDbAttribute]</c> is never read or written by the generated mapper,
/// so its type is not validated. DYNDB009 (an unsupported property type, an error) was reported for such a property, and
/// DYNDB106 (an unsupported set element type) for an unmapped <c>HashSet&lt;T&gt;</c>, although the entity compiled and
/// worked. A mapped property of the same type still reports them, and no unmapped property starts to be mapped.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class UnmappedPropertyTests
{
    private static string Source(string ns, string type, string attribute) => $@"
#nullable enable
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    public class Plain {{ public string A {{ get; set; }} = """"; }}
    [DynamoDbTable(""holders"")]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = string.Empty;
        {attribute}public {type} V {{ get; set; }}
    }}
}}";
    public static TheoryData<string> UnsupportedTypes => new()
    {
        "Plain?", "Plain", "object", "Version", "string[]", "int[]", "Func<int>", "System.Threading.Tasks.Task",
        "HashSet<Guid>", "HashSet<Plain>", "HashSet<DateTime>", "IDictionary<string, string>", "List<Plain>",
        "Dictionary<int, string>", "Dictionary<string, Plain>", "List<List<string>>", "IList<Plain>", "int?[]",
    };
    [Theory]
    [MemberData(nameof(UnsupportedTypes))]
    public void UnmappedProperty_OfAnUnsupportedType_IsNotReported_AndTheEntityGenerates(string type)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Unm361"), type, ""));
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        generated.Should().Contain(g => g.Contains("partial class Holder"));
    }
    [Theory]
    [InlineData("Plain?", "DYNDB009")]
    [InlineData("Version", "DYNDB009")]
    [InlineData("HashSet<Guid>", "DYNDB106")]
    public void MappedProperty_OfTheSameType_IsStillReported(string type, string id)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Unm361M"), type, "[DynamoDbAttribute(\"v\")] "));
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id).Should().Contain(id);
    }
    [Fact]
    public void UnmappedProperty_IsNotMapped_ItIsNeitherWrittenNorRead()
    {
        var ns = NextNamespace("Unm361R");
        var result = DynamicCompilationHelper.CompileAndLoad(Source(ns, "Plain?", ""), DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator());
        var holder = result.Assembly.GetType($"{ns}.Holder", throwOnError: true)!;
        var plain = result.Assembly.GetType($"{ns}.Plain", throwOnError: true)!;
        var entity = Activator.CreateInstance(holder)!;
        holder.GetProperty("Pk")!.SetValue(entity, "p1");
        holder.GetProperty("Name")!.SetValue(entity, "n");
        holder.GetProperty("V")!.SetValue(entity, Activator.CreateInstance(plain));
        var toDynamoDb = holder.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2).MakeGenericMethod(holder);
        var item = (Dictionary<string, AttributeValue>)toDynamoDb.Invoke(null, new[] { entity, null })!;
        item.Keys.Should().BeEquivalentTo(new[] { "pk", "name" });
    }
    [Fact]
    public void ExtractedProperty_OfAnUnsupportedType_IsStillReported()
    {
        // An [Extracted] property has no attribute name but the mapper fills it from the key text, so its type matters
        var source = $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Unm361X")}
{{
    [DynamoDbTable(""holders"")]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""A#{{Part}}"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public System.Version Part {{ get; set; }} = new System.Version();
    }}
}}";
        var (_, diagnostics) = Generate(source);
        diagnostics.Should().Contain(d => d.Id == "DYNDB009");
    }
}
