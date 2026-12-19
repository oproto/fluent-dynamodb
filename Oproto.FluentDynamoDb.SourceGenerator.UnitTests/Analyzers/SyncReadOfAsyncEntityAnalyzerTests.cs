using System.Collections.Immutable;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Analyzers;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Analyzers;

/// <summary>
/// DYNDB147 (GitHub issue #306): a call of a synchronous response accessor with an entity that has <c>[Encrypted]</c>
/// or <c>[BlobStorage]</c> properties is reported at build time. The tests run the real generator (the entities must
/// implement <c>IDynamoDbEntity</c>) and then the analyzer on the resulting compilation, which references the built
/// library the way a consumer project does.
/// </summary>
[Trait("Category", "Integration")]
public class SyncReadOfAsyncEntityAnalyzerTests
{
    private const string Header = @"
using System.Collections.Generic;
using System.Threading.Tasks;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests;
[assembly: FluentDynamoDbSchemaVersion(1, 0)]
namespace TestNs
{
    [DynamoDbTable(""secrets"")]
    public partial class SecretItem
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [Encrypted] [DynamoDbAttribute(""secret"")] public string? Secret { get; set; }
    }

    [DynamoDbTable(""blobs"")]
    public partial class BlobItem
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [BlobStorage] [DynamoDbAttribute(""doc"")] public BlobData<byte[]>? Document { get; set; }
    }

    [DynamoDbTable(""plain"")]
    public partial class PlainItem
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbAttribute(""name"")] public string Name { get; set; } = string.Empty;
    }

    // A table entity with a nested map: the encrypted property of the nested type is not a property of the entity
    [DynamoDbEntity]
    public partial class SecretNote
    {
        [Encrypted] [DynamoDbAttribute(""text"")] public string? Text { get; set; }
    }

    [DynamoDbTable(""plain-with-map"")]
    public partial class PlainWithMapItem
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""note"")] public SecretNote Note { get; set; } = new();
    }

    // Read only through the projection mapper, never registered with a hydrator: not a table entity
    [DynamoDbProjection(typeof(SecretItem))]
    public partial class SecretView
    {
        public string Pk { get; set; } = string.Empty;
    }

    public class Caller
    {
        public static T? Wrapped<T>(BatchGetResponse response) where T : class, IDynamoDbEntity
            => response.GetItem<T>(0);

        public void Calls(BatchGetResponse batch, TransactionGetResponse tx, BatchPartiQLResponse partiql,
            CompoundEntityResult compound, OperationContextData context)
        {
";
    private const string Footer = @"
        }
    }
}";

    private static string Source(string statements) => Header + "            " + statements + Footer;

    public static IEnumerable<object[]> Accessors()
    {
        // expression with {0} for the entity, owner, sync method, async method
        yield return new object[] { "batch.GetItem<{0}>(0);", "BatchGetResponse", "GetItem", "GetItemAsync" };
        yield return new object[] { "batch.GetItems<{0}>(0, 1);", "BatchGetResponse", "GetItems", "GetItemsAsync" };
        yield return new object[] { "batch.GetItemsRange<{0}>(0, 1);", "BatchGetResponse", "GetItemsRange", "GetItemsRangeAsync" };
        yield return new object[] { "tx.GetItem<{0}>(0);", "TransactionGetResponse", "GetItem", "GetItemAsync" };
        yield return new object[] { "tx.GetItems<{0}>(0, 1);", "TransactionGetResponse", "GetItems", "GetItemsAsync" };
        yield return new object[] { "tx.GetItemsRange<{0}>(0, 1);", "TransactionGetResponse", "GetItemsRange", "GetItemsRangeAsync" };
        yield return new object[] { "partiql.GetItem<{0}>(0);", "BatchPartiQLResponse", "GetItem", "GetItemAsync" };
        yield return new object[] { "partiql.GetItems<{0}>(0);", "BatchPartiQLResponse", "GetItems", "GetItemsAsync" };
        yield return new object[] { "compound.GetEntities<{0}>();", "CompoundEntityResult", "GetEntities", "GetEntitiesAsync" };
        yield return new object[] { "compound.GetFirstEntity<{0}>();", "CompoundEntityResult", "GetFirstEntity", "GetFirstEntityAsync" };
        yield return new object[] { "context.DeserializeRawItem<{0}>();", "OperationContextData", "DeserializeRawItem", "DeserializeRawItemAsync" };
        yield return new object[] { "context.DeserializeRawItems<{0}>();", "OperationContextData", "DeserializeRawItems", "DeserializeRawItemsAsync" };
        yield return new object[] { "context.DeserializePreOperationValue<{0}>();", "OperationContextData", "DeserializePreOperationValue", "DeserializePreOperationValueAsync" };
        yield return new object[] { "context.DeserializePostOperationValue<{0}>();", "OperationContextData", "DeserializePostOperationValue", "DeserializePostOperationValueAsync" };
    }

    public static IEnumerable<object[]> AccessorsForEveryEntityKind()
    {
        foreach (var accessor in Accessors())
        {
            foreach (var entity in new[] { "SecretItem", "BlobItem" })
            {
                yield return new object[] { entity, accessor[0], accessor[1], accessor[2], accessor[3] };
            }
        }
    }

    [Theory]
    [MemberData(nameof(AccessorsForEveryEntityKind))]
    public async Task SyncAccessor_WithAnEntityThatNeedsAsyncHydration_IsReported(
        string entity, string call, string owner, string syncMethod, string asyncMethod)
    {
        var diagnostics = await RunAsync(Source(string.Format(call, entity)));

        var reported = diagnostics.Where(d => d.Id == "DYNDB147").ToList();
        reported.Should().ContainSingle();
        reported[0].Severity.Should().Be(DiagnosticSeverity.Warning);
        reported[0].GetMessage().Should().Be(
            $"{entity} has [Encrypted] or [BlobStorage] properties and cannot be read with {owner}.{syncMethod}<{entity}>; " +
            $"use {owner}.{asyncMethod}<{entity}> instead");
    }

    [Theory]
    [MemberData(nameof(AccessorsForEveryEntityKind))]
    public async Task SyncAccessor_IsReportedOnTheMethodName(
        string entity, string call, string owner, string syncMethod, string asyncMethod)
    {
        var source = Source(string.Format(call, entity));
        var diagnostics = await RunAsync(source);

        var location = diagnostics.Single(d => d.Id == "DYNDB147").Location;
        location.SourceTree!.ToString().Substring(location.SourceSpan.Start, location.SourceSpan.Length)
            .Should().Be($"{syncMethod}<{entity}>", $"{owner}.{asyncMethod} is the twin of this call");
    }

    [Fact]
    public async Task SyncAccessor_ThroughAConditionalAccess_IsReported()
    {
        var diagnostics = await RunAsync(Source("var item = batch?.GetItem<SecretItem>(0);"));

        diagnostics.Where(d => d.Id == "DYNDB147").Should().ContainSingle();
    }

    [Fact]
    public async Task EveryCallInAMethod_IsReportedOnce()
    {
        var diagnostics = await RunAsync(Source(
            "batch.GetItem<SecretItem>(0); batch.GetItem<BlobItem>(1); batch.GetItem<PlainItem>(2); tx.GetItems<SecretItem>(0);"));

        diagnostics.Count(d => d.Id == "DYNDB147").Should().Be(3);
    }

    [Theory]
    [MemberData(nameof(PlainEntityCalls))]
    public async Task SyncAccessor_WithEntitiesWithoutSuchProperties_IsNotReported(string entity, string call)
    {
        var diagnostics = await RunAsync(Source(string.Format(call, entity)));

        diagnostics.Where(d => d.Id == "DYNDB147").Should().BeEmpty();
    }

    public static IEnumerable<object[]> PlainEntityCalls()
    {
        foreach (var accessor in Accessors())
        {
            // A plain entity, an entity whose nested map type has an [Encrypted] property, and an entity that is
            // only a nested type ([DynamoDbEntity]): none gets a hydrator registered by a generated table
            foreach (var entity in new[] { "PlainItem", "PlainWithMapItem", "SecretNote" })
            {
                yield return new object[] { entity, accessor[0] };
            }
        }
    }

    [Fact]
    public async Task ProjectionType_IsNotReported()
    {
        // A projection is not an IDynamoDbEntity (CS0311), and it is never a table entity with a hydrator
        var diagnostics = await RunAsync(Source("batch.GetItem<SecretView>(0);"));

        diagnostics.Where(d => d.Id == "DYNDB147").Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(AccessorsForEveryEntityKind))]
    public async Task AsyncTwin_IsNotReported(string entity, string call, string owner, string syncMethod, string asyncMethod)
    {
        var asyncCall = call.Replace(syncMethod + "<", asyncMethod + "<");
        if (syncMethod == "GetItems" && owner is "BatchGetResponse" or "TransactionGetResponse")
        {
            asyncCall = asyncCall.Replace("(0, 1)", "(new[] {{ 0, 1 }})");
        }
        if (owner == "OperationContextData")
        {
            // The async twins of the operation context take the options that carry the encryptor and blob provider
            asyncCall = asyncCall.Replace("()", "(new FluentDynamoDbOptions())");
        }
        var diagnostics = await RunAsync(Source("var task = " + string.Format(asyncCall, entity).Replace(";", "") + ";"));

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty(
            string.Join("\n", diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        diagnostics.Where(d => d.Id == "DYNDB147").Should().BeEmpty();
    }

    [Fact]
    public async Task OtherMembersOfTheResponseTypes_AreNotReported()
    {
        var diagnostics = await RunAsync(Source(
            "var count = compound.GetEntityCount<SecretItem>(); var raw = batch.RawResponse; var n = batch.Count;"));

        diagnostics.Where(d => d.Id == "DYNDB147").Should().BeEmpty();
    }

    [Fact]
    public async Task CallThroughAnUnconstrainedGenericWrapper_IsNotReported()
    {
        // The type argument of the call inside Wrapped<T> is a type parameter: the analyzer cannot know the entity,
        // so the run-time exception remains the check for this call.
        var diagnostics = await RunAsync(Source("var item = Wrapped<SecretItem>(batch);"));

        diagnostics.Where(d => d.Id == "DYNDB147").Should().BeEmpty();
    }

    [Fact]
    public void Descriptor_HasTheDocumentedIdSeverityAndMessage()
    {
        var descriptor = DiagnosticDescriptors.SyncReadOfAsyncEntity;

        descriptor.Id.Should().Be("DYNDB147");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Warning);
        descriptor.IsEnabledByDefault.Should().BeTrue();
        descriptor.Category.Should().Be("DynamoDb");
        descriptor.HelpLinkUri.Should().Be("https://fluentdynamodb.dev/diagnostics/DYNDB147");
        descriptor.MessageFormat.ToString().Should().NotEndWith(".");
    }

    [Fact]
    public async Task Severity_CanBeRaisedToErrorWithTheDiagnosticOption()
    {
        var diagnostics = await RunAsync(
            Source("batch.GetItem<SecretItem>(0);"),
            severityOverride: ReportDiagnostic.Error);

        diagnostics.Single(d => d.Id == "DYNDB147").Severity.Should().Be(DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData(ReferenceKind.Implementation)]
    [InlineData(ReferenceKind.ReferenceAssembly)]
    public async Task Marker_IsReadFromTheCompiledLibrary_InBothAssemblyForms(ReferenceKind kind)
    {
        // A consumer project that references the library by ProjectReference compiles against the reference assembly
        // (obj/.../ref); one that references the package compiles against the implementation assembly.
        var diagnostics = await RunAsync(Source("batch.GetItem<SecretItem>(0);"), libraryReference: kind);

        diagnostics.Where(d => d.Id == "DYNDB147").Should().ContainSingle();
    }

    public enum ReferenceKind
    {
        Implementation,
        ReferenceAssembly,
    }

    private static async Task<ImmutableArray<Diagnostic>> RunAsync(
        string source,
        ReportDiagnostic? severityOverride = null,
        ReferenceKind libraryReference = ReferenceKind.Implementation)
    {
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        if (libraryReference == ReferenceKind.ReferenceAssembly)
        {
            var libraryPath = typeof(Oproto.FluentDynamoDb.Entities.IDynamoDbEntity).Assembly.Location;
            references.RemoveAll(r => string.Equals(r.Display, libraryPath, StringComparison.OrdinalIgnoreCase));
            references.Add(MetadataReference.CreateFromFile(FindReferenceAssembly(libraryPath)));
        }

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable);
        if (severityOverride != null)
        {
            options = options.WithSpecificDiagnosticOptions(
                new Dictionary<string, ReportDiagnostic> { ["DYNDB147"] = severityOverride.Value });
        }

        var compilation = CSharpCompilation.Create(
            $"SyncReadAnalyzerTest_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)) },
            references,
            options);

        CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var withGenerated, out _);

        var withAnalyzers = withGenerated.WithAnalyzers(
            ImmutableArray.Create<DiagnosticAnalyzer>(new SyncReadOfAsyncEntityAnalyzer()));
        var analyzerDiagnostics = await withAnalyzers.GetAnalyzerDiagnosticsAsync();
        // Compiler diagnostics (an error means the call did not bind the way the test expects)
        var compilerErrors = withGenerated.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        return analyzerDiagnostics.AddRange(compilerErrors);
    }

    private static string FindReferenceAssembly(string implementationAssemblyPath)
    {
        // <repo>/Oproto.FluentDynamoDb/bin/<cfg>/net8.0/Oproto.FluentDynamoDb.dll is the implementation copied to the
        // test output; the reference assembly is <repo>/Oproto.FluentDynamoDb/obj/<cfg>/net8.0/ref/Oproto.FluentDynamoDb.dll
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            var candidates = Directory.Exists(Path.Combine(directory.FullName, "Oproto.FluentDynamoDb", "obj"))
                ? Directory.GetFiles(
                    Path.Combine(directory.FullName, "Oproto.FluentDynamoDb", "obj"),
                    "Oproto.FluentDynamoDb.dll",
                    SearchOption.AllDirectories).Where(f => f.Contains(Path.DirectorySeparatorChar + "ref" + Path.DirectorySeparatorChar)).ToList()
                : new List<string>();
            if (candidates.Count > 0)
            {
                return candidates.OrderByDescending(File.GetLastWriteTimeUtc).First();
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The reference assembly of Oproto.FluentDynamoDb was not found under obj/.../ref.");
    }
}
