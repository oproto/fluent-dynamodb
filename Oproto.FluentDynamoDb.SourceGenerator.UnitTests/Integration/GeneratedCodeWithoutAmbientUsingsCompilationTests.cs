using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// Regression tests for GitHub issue #245: generated projection, discriminator and
/// KeysOnly record code must compile in a consumer project that has no global usings
/// for Oproto.FluentDynamoDb namespaces and whose namespace is outside Oproto.FluentDynamoDb.
///
/// The consumer sources below contain no using directives. Every library type is written
/// fully qualified, and the test compilation has no implicit or global usings.
/// </summary>
[Trait("Category", "Unit")]
public class GeneratedCodeWithoutAmbientUsingsCompilationTests
{
    [Fact]
    public void PlainProjection_CompilesWithoutAmbientUsings()
    {
        var source = @"
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""orders"")]
    public partial class Order
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Id { get; set; } = """";

        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""total"")]
        public decimal Total { get; set; }
    }

    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""total"")]
        public decimal Total { get; set; }
    }
}";

        AssertGeneratedCodeCompiles(source, expectedFileFragment: "OrderSummary");
    }

    [Fact]
    public void DiscriminatedProjection_CompilesWithoutAmbientUsings()
    {
        var source = @"
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""shop"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""ORDER"")]
    public partial class Order
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Id { get; set; } = """";

        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""total"")]
        public decimal Total { get; set; }
    }

    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""total"")]
        public decimal Total { get; set; }
    }
}";

        var generated = AssertGeneratedCodeCompiles(source, expectedFileFragment: "OrderSummary");

        // Guard against the test passing vacuously: the projection must actually carry discriminator code.
        generated.Should().Contain(t => t.Contains("DiscriminatorMismatchException"));
    }

    /// <summary>
    /// Oproto.FluentDynamoDb.Mapping and Oproto.FluentDynamoDb.Streams.Exceptions both declare a
    /// DiscriminatorMismatchException. A consumer that imports both namespaces globally must still get
    /// compiling generated code (no CS0104), which requires fully qualified names in the generated file.
    /// </summary>
    [Fact]
    public void DiscriminatedProjection_CompilesWhenMappingAndStreamsExceptionsAreImportedGlobally()
    {
        var globalUsings = @"
global using Oproto.FluentDynamoDb;
global using Oproto.FluentDynamoDb.Attributes;
global using Oproto.FluentDynamoDb.Entities;
global using Oproto.FluentDynamoDb.Mapping;
global using Oproto.FluentDynamoDb.Metadata;
global using Oproto.FluentDynamoDb.Streams.Exceptions;
";
        var source = @"
namespace MyApp
{
    [DynamoDbTable(""shop"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""ORDER"")]
    public partial class Order
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Id { get; set; } = """";

        [DynamoDbAttribute(""total"")]
        public decimal Total { get; set; }
    }

    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [DynamoDbAttribute(""total"")]
        public decimal Total { get; set; }
    }
}";

        // Guard: the ambiguity must exist in the consumer compilation, otherwise the test proves nothing.
        var probe = CSharpCompilation.Create(
            $"AmbiguityProbe_{Guid.NewGuid():N}",
            new[]
            {
                CSharpSyntaxTree.ParseText(globalUsings),
                CSharpSyntaxTree.ParseText("namespace MyApp { public class Probe { public object M() => DiscriminatorMismatchException.Create(typeof(Probe), \"a\", null); } }")
            },
            ReferencesWithStreams(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        probe.GetDiagnostics().Should().Contain(d => d.Id == "CS0104",
            "importing both namespaces globally makes the bare name ambiguous");

        AssertGeneratedCodeCompiles(
            source,
            expectedFileFragment: "OrderSummary",
            extraTrees: new[] { CSharpSyntaxTree.ParseText(globalUsings) },
            references: ReferencesWithStreams());
    }

    /// <summary>
    /// A projection with a nested map, an encrypted property and a blob storage property: the sync mapper is a
    /// stub, the async mapper reads the properties, and the file still has to compile with every library type
    /// fully qualified.
    /// </summary>
    [Fact]
    public void IoProjectionWithMap_CompilesWithoutAmbientUsings()
    {
        var source = @"
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbEntity]
    public partial class Address
    {
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""city"")]
        public string City { get; set; } = """";
    }
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""media"")]
    public partial class MediaItem
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Id { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbMap]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""address"")]
        public Address Address { get; set; } = new();
        [global::Oproto.FluentDynamoDb.Attributes.Encrypted]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""secret"")]
        public string? Secret { get; set; }
        [global::Oproto.FluentDynamoDb.Attributes.BlobStorage]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""thumb"")]
        public global::Oproto.FluentDynamoDb.Providers.BlobStorage.BlobData<byte[]>? Thumb { get; set; }
    }
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbProjection(typeof(MediaItem))]
    public partial class MediaSummary
    {
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""address"")]
        public Address Address { get; set; } = new();
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""secret"")]
        public string? Secret { get; set; }
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""thumb"")]
        public global::Oproto.FluentDynamoDb.Providers.BlobStorage.BlobData<byte[]>? Thumb { get; set; }
    }
}";
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        references.Add(Generators.ProjectionSharedEmitterTestSupport.CreateMockAssembly("Oproto.FluentDynamoDb.BlobStorage.S3"));

        var generated = AssertGeneratedCodeCompiles(source, expectedFileFragment: "MediaSummary", references: references);

        // Guard against the test passing vacuously: the I/O projection must carry the sync stub and the async mapper.
        generated.Should().Contain(t => t.Contains("NotSupportedException") && t.Contains("MediaSummary"));
        generated.Should().Contain(t => t.Contains("MediaSummary") && t.Contains("static async Task<TSelf> FromDynamoDbAsync<TSelf>"));
    }

    [Fact]
    public void KeysOnlyIndexRecord_CompilesWithoutAmbientUsings()
    {
        var source = @"
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""orders"")]
    public partial class Order
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = """";

        [global::Oproto.FluentDynamoDb.Attributes.SortKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = """";

        [global::Oproto.FluentDynamoDb.Attributes.GsiPartitionKey(""status-index"", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""status"")]
        public string Status { get; set; } = """";
    }
}";

        var generated = AssertGeneratedCodeCompiles(source, expectedFileFragment: "OrdersTable");

        generated.Should().Contain(t => t.Contains("StatusIndexKeysProjection"));
    }

    private static List<MetadataReference> ReferencesWithStreams()
    {
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(
            typeof(Oproto.FluentDynamoDb.Streams.Exceptions.DiscriminatorMismatchException)));
        return references;
    }

    private static List<string> AssertGeneratedCodeCompiles(
        string source,
        string expectedFileFragment,
        IEnumerable<SyntaxTree>? extraTrees = null,
        IEnumerable<MetadataReference>? references = null)
    {
        var inputTrees = new List<SyntaxTree> { CSharpSyntaxTree.ParseText(source) };
        inputTrees.AddRange(extraTrees ?? Enumerable.Empty<SyntaxTree>());

        var compilation = CSharpCompilation.Create(
            $"NoAmbientUsings_{Guid.NewGuid():N}",
            inputTrees,
            references ?? DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        // The input must be clean before generation, otherwise errors cannot be blamed on generated code.
        var inputErrors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        inputErrors.Should().BeEmpty("the consumer source itself must be valid");

        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

        var generatedTrees = outputCompilation.SyntaxTrees.Where(t => !compilation.SyntaxTrees.Contains(t)).ToList();
        generatedTrees.Should().Contain(t => t.FilePath.Contains(expectedFileFragment),
            "the generator must have produced a file for the sample");

        var generatorErrors = generatorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        var errors = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();

        Assert.True(generatorErrors.Count == 0 && errors.Count == 0,
            "Generated code must compile without any ambient usings. " +
            $"Found {generatorErrors.Count + errors.Count} error(s):\n" +
            string.Join("\n", generatorErrors.Concat(errors).Select(e => e.ToString())));

        return generatedTrees.Select(t => t.ToString()).ToList();
    }
}
