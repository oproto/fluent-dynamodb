using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #280: <c>[BlobStorage]</c> together with <c>[Encrypted]</c> on one property generated
/// <c>BlobData&lt;T&gt;.Parse(...)</c> (CS0117) on read and stored the text of the <c>BlobData</c> object on write.
/// Encrypting the blob content before the upload is not implemented, so the combination is the error DYNDB140, which
/// names the property and stops generation for the entity.
/// </summary>
[Trait("Category", "Unit")]
public class BlobStorageEncryptedTests
{
    private static string Source(string ns, string members) => $@"
#nullable enable
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace {ns}
{{
    public class Addr {{ public string Street {{ get; set; }} = string.Empty; }}

    [DynamoDbTable(""doc"")]
    public partial class Doc
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        {members}
    }}
}}";

    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    public static TheoryData<string, string> RejectedShapes => new()
    {
        { "BlobData<byte[]>? (the #280 reproduction)", "[BlobStorage][Encrypted][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }" },
        { "BlobData<byte[]>", "[BlobStorage][Encrypted][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]> Body { get; set; } = default!;" },
        { "BlobData<string>", "[BlobStorage][Encrypted][DynamoDbAttribute(\"blobRef\")] public BlobData<string>? Body { get; set; }" },
        { "JSON BlobData<Addr>", "[BlobStorage][JsonBlob][Encrypted][DynamoDbAttribute(\"blobRef\")] public BlobData<Addr>? Body { get; set; }" },
        { "named provider", "[BlobStorage(Provider = \"images\")][Encrypted][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }" },
        { "lazy load", "[BlobStorage(LazyLoad = true)][Encrypted][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }" },
        { "with Sensitive", "[BlobStorage][Encrypted][Sensitive][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }" },
        { "attribute order reversed", "[Encrypted][BlobStorage][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }" },
    };

    [Theory]
    [MemberData(nameof(RejectedShapes))]
    public void BlobStorageWithEncrypted_IsReportedAsDyndb140_AndGeneratesNoEntityCode(string label, string members)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Blob280"), members), withSystemTextJson: true, withS3: true);

        var errors = Errors(diagnostics).ToList();
        errors.Should().ContainSingle($"{label} is reported once and nothing else fails").Which.Id.Should().Be("DYNDB140");
        var message = errors[0].GetMessage();
        message.Should().Contain("'Body'").And.Contain("[BlobStorage]").And.Contain("[Encrypted]");
        message.Should().NotEndWith(".", "RS1032: a message is one sentence without a trailing period");
        generated.Should().NotContain(g => g.Contains("class Doc"), $"{label} generates no code for the entity");
    }

    [Fact]
    public void BlobStorageWithEncrypted_IsReportedOnThePropertyDeclaration()
    {
        var source = Source(NextNamespace("Blob280Loc"),
            "[BlobStorage][Encrypted][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }");

        var (_, diagnostics) = Generate(source, withSystemTextJson: true, withS3: true);

        var error = diagnostics.Single(d => d.Id == "DYNDB140");
        error.Location.IsInSource.Should().BeTrue();
        source.Substring(error.Location.SourceSpan.Start, error.Location.SourceSpan.Length).Should().Be("Body");
    }

    public static TheoryData<string, string> AcceptedShapes => new()
    {
        { "[BlobStorage] alone", "[BlobStorage][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }" },
        { "[BlobStorage] with [Sensitive]", "[BlobStorage][Sensitive][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }" },
        { "[BlobStorage] with [JsonBlob]", "[BlobStorage][JsonBlob][DynamoDbAttribute(\"blobRef\")] public BlobData<Addr>? Body { get; set; }" },
        { "[Encrypted] on a string", "[Encrypted][DynamoDbAttribute(\"secret_note\")] public string Note { get; set; } = \"\";" },
        { "[Encrypted] string next to a [BlobStorage] property", "[Encrypted][DynamoDbAttribute(\"secret_note\")] public string Note { get; set; } = \"\";\n        [BlobStorage][DynamoDbAttribute(\"blobRef\")] public BlobData<byte[]>? Body { get; set; }" },
        { "both attributes on a property that has no attribute name (the mapper never touches it)", "[BlobStorage][Encrypted] public BlobData<byte[]>? Body { get; set; }" },
    };

    [Theory]
    [MemberData(nameof(AcceptedShapes))]
    public void OtherShapes_AreNotReported(string label, string members)
    {
        var (_, diagnostics) = Generate(Source(NextNamespace("Blob280Ok"), members), withSystemTextJson: true, withS3: true);

        diagnostics.Should().NotContain(d => d.Id == "DYNDB140", label);
        diagnostics.Should().NotContain(d => d.Id == "DYNDB133", label);
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty($"{label} compiles");
    }

    [Fact]
    public void DescriptorHasTheDocumentedIdSeverityAndHelpLink()
    {
        var descriptor = Oproto.FluentDynamoDb.SourceGenerator.Diagnostics.DiagnosticDescriptors.BlobStorageWithEncrypted;

        descriptor.Id.Should().Be("DYNDB140");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
        descriptor.Title.ToString().Should().Be("[BlobStorage] cannot be combined with [Encrypted]");
        descriptor.MessageFormat.ToString().Should().Be("Property '{0}' combines [BlobStorage] and [Encrypted], which is not supported");
        descriptor.HelpLinkUri.Should().EndWith("DYNDB140");
    }
}
