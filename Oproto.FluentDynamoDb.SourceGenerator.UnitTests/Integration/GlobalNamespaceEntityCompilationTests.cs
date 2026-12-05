using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;
/// <summary>
/// Regression tests for GitHub issue #294: an entity declared in the global namespace generated
/// <c>namespace ;</c> and the generated code did not compile. Every generated file kind must compile for
/// an entity (and projection) that is declared outside any namespace.
/// </summary>
[Trait("Category", "Unit")]
public class GlobalNamespaceEntityCompilationTests
{
    /// <summary>The exact sample from the issue.</summary>
    [Fact]
    public void MinimalEntity_InGlobalNamespace_Compiles()
    {
        var source = @"
using Oproto.FluentDynamoDb.Attributes;
[DynamoDbTable(""g"")]
public partial class G
{
    [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
    [DynamoDbAttribute(""n"")] public int N { get; set; }
}";
        var generated = AssertGeneratedCodeCompiles(source, "G.g.cs", "GUpdateModel.g.cs", "GUpdateExpressions.g.cs", "GUpdateBuilder.g.cs", "GTable.g.cs");
        generated.Should().NotContain(t => t.Contains("namespace ;") || t.Contains("namespace \n") || t.Contains("using ;"));
    }
    /// <summary>
    /// Global-namespace entities with every optional generated file: entity (mapper, keys,
    /// fields), update model and expressions, update builder, nested update model, security metadata, hydrator,
    /// stream mapper, table with typed index accessors and KeysOnly record, stream processor and projection.
    /// The stream conversion and the encrypted property sit on their own entities: the stream processor of a
    /// table with discriminators (#281) and the stream mapper of an encrypted property (#310) do not compile in
    /// any namespace.
    /// </summary>
    [Fact]
    public void EveryGeneratedFileKind_ForGlobalNamespaceEntities_Compiles()
    {
        var generated = AssertGeneratedCodeCompiles(
            RichGlobalNamespaceSource,
            "Order.g.cs",
            "OrderUpdateModel.g.cs",
            "OrderUpdateExpressions.g.cs",
            "OrderUpdateBuilder.g.cs",
            "SecretNoteSecurityMetadata.g.cs",
            "SecretNoteHydrator.g.cs",
            "VaultTable.g.cs",
            "Customer.g.cs",
            "EventLogStreamMapper.g.cs",
            "Address.g.cs",
            "ShopTable.g.cs",
            "EventsTableStreamProcessor.g.cs",
            "OrderSummary.g.cs");
        // Guard against vacuous success: the optional pieces must really be in the generated code.
        generated.Should().Contain(t => t.Contains("StatusIndexKeysProjection"));
        generated.Should().Contain(t => t.Contains("class OrderSummary"));
    }
    /// <summary>The table is generated in an explicit namespace while the entities stay in the global namespace.</summary>
    [Fact]
    public void GlobalNamespaceEntity_WithTableInExplicitNamespace_Compiles()
    {
        var source = @"
using Oproto.FluentDynamoDb.Attributes;
[DynamoDbTable(""g"", Namespace = ""MyApp.Tables"")]
public partial class G
{
    [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
    [DynamoDbAttribute(""n"")] public int N { get; set; }
}";
        var generated = AssertGeneratedCodeCompiles(source, "G.g.cs", "GTable.g.cs");
        generated.Should().NotContain(t => t.Contains("using ;"));
    }
    /// <summary>A table class that is declared by the user in the global namespace.</summary>
    [Fact]
    public void GlobalNamespaceEntity_WithTypeBasedTableInGlobalNamespace_Compiles()
    {
        var source = @"
using Oproto.FluentDynamoDb.Attributes;
public partial class MyCustomTable { }
[DynamoDbTable(typeof(MyCustomTable))]
public partial class G
{
    [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
    [DynamoDbAttribute(""n"")] public int N { get; set; }
}";
        AssertGeneratedCodeCompiles(source, "G.g.cs", "MyCustomTable.g.cs");
    }
    /// <summary>The first entity of the table is in the global namespace, the second one is in a namespace.</summary>
    [Fact]
    public void TableWithGlobalAndNamespacedEntities_GlobalFirst_Compiles()
    {
        AssertGeneratedCodeCompiles(MixedNamespaceSource(globalIsDefault: true), "Order.g.cs", "Customer.g.cs", "ShopTable.g.cs");
    }
    /// <summary>The first entity of the table is in a namespace, the second one is in the global namespace.</summary>
    [Fact]
    public void TableWithGlobalAndNamespacedEntities_NamespacedFirst_Compiles()
    {
        AssertGeneratedCodeCompiles(MixedNamespaceSource(globalIsDefault: false), "Order.g.cs", "Customer.g.cs", "ShopTable.g.cs");
    }
    private static string MixedNamespaceSource(bool globalIsDefault)
    {
        var globalDefault = globalIsDefault ? ", IsDefault = true" : string.Empty;
        var namespacedDefault = globalIsDefault ? string.Empty : ", IsDefault = true";
        return @"
using Oproto.FluentDynamoDb.Attributes;
[DynamoDbTable(""shop"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""ORDER""" + globalDefault + @")]
public partial class Order
{
    [PartitionKey(Prefix = ""ORDER"")] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
    [DynamoDbAttribute(""total"")] public decimal Total { get; set; }
}
namespace MyApp
{
    [DynamoDbTable(""shop"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""CUSTOMER""" + namespacedDefault + @")]
    public partial class Customer
    {
        [PartitionKey(Prefix = ""CUSTOMER"")] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [DynamoDbAttribute(""name"")] public string Name { get; set; } = """";
    }
}";
    }
    private const string RichGlobalNamespaceSource = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute(""city"")] public string City { get; set; } = """";
}
[DynamoDbTable(""shop"", IsDefault = true, DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""ORDER"")]
public partial class Order
{
    [PartitionKey(Prefix = ""ORDER"")] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
    [SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = """";
    [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.KeysOnly)]
    [DynamoDbAttribute(""status"")] public string Status { get; set; } = """";
    [LsiSortKey(""created-index"")] [DynamoDbAttribute(""createdAt"")] public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute(""total"")] public decimal Total { get; set; }
    [DynamoDbMap] [DynamoDbAttribute(""address"")] public Address Address { get; set; } = new();
}
[DynamoDbTable(""shop"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""CUSTOMER"")]
public partial class Customer
{
    [PartitionKey(Prefix = ""CUSTOMER"")] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
    [SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = """";
    [DynamoDbAttribute(""name"")] public string Name { get; set; } = """";
}
[DynamoDbTable(""events"")]
[GenerateStreamConversion]
public partial class EventLog
{
    [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
    [DynamoDbAttribute(""message"")] public string Message { get; set; } = """";
}
[DynamoDbTable(""vault"")]
public partial class SecretNote
{
    [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
    [Encrypted] [Sensitive] [DynamoDbAttribute(""secret"")] public string? Secret { get; set; }
}
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Pk { get; set; } = string.Empty;
    public decimal Total { get; set; }
}";
    private static List<string> AssertGeneratedCodeCompiles(string source, params string[] expectedFiles)
    {
        // The generated stream processor calls the Process extension without importing its namespace (#281),
        // so the consumer provides it, in every test, with a global using.
        const string ambientUsings = "global using Oproto.FluentDynamoDb.Streams.Extensions;";
        var references = DynamicCompilationHelper.GetLambdaReferences().ToList();
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(
            typeof(Oproto.FluentDynamoDb.Streams.Exceptions.DiscriminatorMismatchException)));
        var compilation = CSharpCompilation.Create(
            $"GlobalNamespace_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText(ambientUsings) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        // The input must be clean before generation, otherwise errors cannot be blamed on generated code.
        compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Should().BeEmpty("the consumer source itself must be valid");
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);
        var generatedTrees = outputCompilation.SyntaxTrees.Where(t => !compilation.SyntaxTrees.Contains(t)).ToList();
        foreach (var expected in expectedFiles)
        {
            generatedTrees.Should().Contain(
                t => Path.GetFileName(t.FilePath) == expected,
                $"the generator must produce {expected}");
        }
        var errors = generatorDiagnostics
            .Concat(outputCompilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        Assert.True(errors.Count == 0,
            $"Generated code for global namespace entities must compile. Found {errors.Count} error(s):\n" +
            string.Join("\n", errors.Take(30).Select(e => e.ToString())));
        return generatedTrees.Select(t => t.ToString()).ToList();
    }
}
