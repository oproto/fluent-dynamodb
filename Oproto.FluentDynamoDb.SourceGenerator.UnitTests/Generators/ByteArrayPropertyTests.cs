using System.Diagnostics.CodeAnalysis;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Providers.Encryption;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issues #247 and #279: a <c>byte[]</c> property is stored as DynamoDB Binary (B), plain and with
/// <c>[Encrypted]</c>. The array is no longer a collection (it generated <c>.Count</c> and a <c>List&lt;object&gt;</c>),
/// and the encrypted path hands the raw bytes to the encryptor instead of a UTF-8 text round trip.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class ByteArrayPropertyTests
{
    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    private const string Bytes = "new byte[] { 0, 1, 127, 128, 255 }";
    // Not valid UTF-8: a text round trip would corrupt them
    private const string InvalidUtf8 = "new byte[] { 0xFF, 0xFE, 0x00, 0x80 }";

    private static string Issue247Source(string ns) => $@"
#nullable enable
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""blobs"")]
    public partial class Doc
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""data"")] public byte[]? Data {{ get; set; }}
    }}
}}";

    private static string Issue279Source(string ns) => $@"
#nullable enable
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""doc"")]
    public partial class Doc
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [Encrypted][DynamoDbAttribute(""secret"")] public byte[]? Secret {{ get; set; }}
    }}
}}";

    [Fact]
    public void Issue247Reproduction_GeneratesCompilableCodeWithoutDiagnostics()
    {
        var (generated, diagnostics) = Generate(Issue247Source(NextNamespace("Ba247")));
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        diagnostics.Should().NotContain(d => d.Id == "DYNDB009" || d.Id == "DYNDB023");
        var mapper = generated.Single(g => g.Contains("class Doc") && g.Contains("ToDynamoDb"));
        mapper.Should().Contain("B = new System.IO.MemoryStream(").And.Contain(".B.ToArray()");
        mapper.Should().NotContain("List<object>");
    }

    [Fact]
    public void Issue279Reproduction_GeneratesCompilableCodeWithoutParse()
    {
        var (generated, diagnostics) = Generate(Issue279Source(NextNamespace("Ba279")));
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        var text = string.Join("\n", generated);
        text.Should().NotContain("byte[].Parse").And.NotContain("Byte[].Parse");
        text.Should().Contain(".Clone()", "the encryptor receives a copy of the bytes");
        text.Should().NotContain("SecretString", "the bytes are not turned into text");
    }

    [Fact]
    public void PlainAndEncryptedByteArrays_OfEntityAndProjection_Compile()
    {
        var ns = NextNamespace("BaProj");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("byte[]", "Raw", Bytes, Initializer: " = Array.Empty<byte>();"),
            new("byte[]?", "RawNullable", Bytes),
            new("byte[]", "Secret", Bytes, "[Encrypted]", Initializer: " = Array.Empty<byte>();"),
            new("byte[]?", "SecretNullable", Bytes, "[Encrypted]"),
        });
        var sample = Compile(source, ns);
        sample.EmitDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
    }

    [Fact]
    public async Task PlainByteArray_IsStoredAsBinary_AndReadBackEqual_ByEntityAndProjection()
    {
        var ns = NextNamespace("BaPlain");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("byte[]", "Raw", Bytes, Initializer: " = Array.Empty<byte>();"),
            new("byte[]?", "RawNullable", Bytes),
        });
        var sample = Compile(source, ns);
        var entity = sample.CreateEntity();
        var item = sample.ToItem(entity);
        item["m_raw"].B.ToArray().Should().Equal(0, 1, 127, 128, 255);
        item["m_rawnullable"].B.ToArray().Should().Equal(0, 1, 127, 128, 255);
        Get(sample.ReadEntity(item), "Raw").Should().BeEquivalentTo(new byte[] { 0, 1, 127, 128, 255 });
        Get(sample.ReadEntity(item), "RawNullable").Should().BeEquivalentTo(new byte[] { 0, 1, 127, 128, 255 });
        Get(sample.ReadProjection(item), "Raw").Should().BeEquivalentTo(new byte[] { 0, 1, 127, 128, 255 });
        // A null byte array is not written and reads back as null
        var sparse = sample.ToItem(sample.CreateEntity("CreateSparse"));
        sparse.Should().NotContainKey("m_rawnullable");
        Get(sample.ReadEntity(sparse), "RawNullable").Should().BeNull();
        await Task.CompletedTask;
    }

    [Fact]
    public async Task EncryptedByteArray_EncryptsTheRawBytes_AndReadsThemBackUnchanged()
    {
        var ns = NextNamespace("BaEnc");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("byte[]", "Secret", InvalidUtf8, "[Encrypted]", Initializer: " = Array.Empty<byte>();"),
            new("byte[]?", "SecretNullable", InvalidUtf8, "[Encrypted]"),
        });
        var sample = Compile(source, ns);
        var encryptor = new RecordingEncryptor();
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var entity = sample.CreateEntity();

        var item = await ToItemAsync(sample.EntityType, entity, options);

        encryptor.Plaintexts.Should().HaveCount(2);
        encryptor.Plaintexts.Should().OnlyContain(p => p.SequenceEqual(new byte[] { 0xFF, 0xFE, 0x00, 0x80 }),
            "the encryptor gets the property's own bytes, not UTF-8 text");
        item["m_secret"].B.ToArray().Should().NotEqual(new byte[] { 0xFF, 0xFE, 0x00, 0x80 });
        var read = await ReadEntityAsync(sample.EntityType, item, options);
        Get(read, "Secret").Should().BeEquivalentTo(new byte[] { 0xFF, 0xFE, 0x00, 0x80 });
        Get(read, "SecretNullable").Should().BeEquivalentTo(new byte[] { 0xFF, 0xFE, 0x00, 0x80 });
        var projectionRead = await ReadProjectionAsync(sample.ProjectionType, item, options);
        Get(projectionRead, "Secret").Should().BeEquivalentTo(new byte[] { 0xFF, 0xFE, 0x00, 0x80 });
    }

    [Fact]
    public async Task EncryptedByteArray_EncryptorCannotChangeTheEntity_AndEmptyAndNullRoundTrip()
    {
        var ns = NextNamespace("BaEnc2");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("byte[]?", "SecretNullable", Bytes, "[Encrypted]"),
        });
        var sample = Compile(source, ns);
        var encryptor = new RecordingEncryptor { ClearsInput = true };
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var entity = sample.CreateEntity();

        await ToItemAsync(sample.EntityType, entity, options);

        Get(entity, "SecretNullable").Should().BeEquivalentTo(new byte[] { 0, 1, 127, 128, 255 },
            "an encryptor that clears its input must not change the entity");

        var sparse = await ToItemAsync(sample.EntityType, sample.CreateEntity("CreateSparse"), options);
        sparse.Should().NotContainKey("m_secretnullable");
        Get(await ReadEntityAsync(sample.EntityType, sparse, options), "SecretNullable").Should().BeNull();

        sparse["m_secretnullable"] = new AttributeValue { B = new MemoryStream(encryptor.Encrypt(Array.Empty<byte>())) };
        ((byte[])Get(await ReadEntityAsync(sample.EntityType, sparse, options), "SecretNullable")!).Should().BeEmpty();
    }

    [Fact]
    public void ByteArrayInANestedEntity_Compiles_AndRoundTrips()
    {
        var ns = NextNamespace("BaNested");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("Holder", "Held", "new Holder { Payload = " + Bytes + " }", "[DynamoDbMap]", Initializer: " = new();"),
        }, entityTypes: @"
    [DynamoDbEntity]
    public partial class Holder
    {
        [DynamoDbAttribute(""payload"")] public byte[] Payload { get; set; } = Array.Empty<byte>();
        [DynamoDbAttribute(""maybe"")] public byte[]? Maybe { get; set; }
    }");
        var sample = Compile(source, ns);
        var item = sample.ToItem(sample.CreateEntity());
        item["m_held"].M["payload"].B.ToArray().Should().Equal(0, 1, 127, 128, 255);
        var held = Get(sample.ReadEntity(item), "Held")!;
        Get(held, "Payload").Should().BeEquivalentTo(new byte[] { 0, 1, 127, 128, 255 });
    }

    [Fact]
    public void ByteArrayInAMultiItemEntity_IsMappedAsBinary_AndNotAsACollection()
    {
        var ns = NextNamespace("BaMulti");
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""multi"", IsDefault = true)]
    public partial class Header
    {{
        [PartitionKey(Prefix = ""H"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""stamp"")] public byte[] Stamp {{ get; set; }} = Array.Empty<byte>();
        [RelatedEntity(""LINE#*"", EntityType = typeof(Line))]
        public List<Line> Lines {{ get; set; }} = new();
    }}
    [DynamoDbTable(""multi"")]
    public partial class Line
    {{
        [PartitionKey(Prefix = ""H"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""blob"")] public byte[]? Blob {{ get; set; }}
    }}
}}";
        var (generated, diagnostics) = Generate(source);
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        var header = string.Join("\n", generated.Where(g => g.Contains("partial class Header")));
        header.Should().Contain("B = new System.IO.MemoryStream(").And.Contain(".B.ToArray()");
    }

    [Theory]
    [InlineData("[PartitionKey]", "DYNDB013")]
    [InlineData("[PartitionKey(Prefix = \"K\")]", "DYNDB129")]
    public void ByteArrayAsAKey_IsStillRejected(string keyAttribute, string expectedId)
    {
        var source = $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("BaKey")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{
        {keyAttribute} [DynamoDbAttribute(""pk"")] public byte[] Pk {{ get; set; }} = System.Array.Empty<byte>();
    }}
}}";
        var (_, diagnostics) = Generate(source);
        diagnostics.Select(d => d.Id).Should().Contain(expectedId);
    }

    [Fact]
    public void StreamMapper_ReadsAPlainByteArray_AndDecryptsAnEncryptedOne()
    {
        var cases = new[]
        {
            new StreamCase("Plain", "byte[]", "new byte[] { 1, 2, 3 }"),
            new StreamCase("Encrypted", "byte[]", "new byte[] { 1, 2, 3 }", Attributes: "[Encrypted]"),
        };
        var compilation = StreamCompilation.Compile(StreamCompilation.BuildSource(NextNamespace("BaStream"), cases));
        compilation.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        compilation.CompileErrors.Select(d => d.ToString()).Should().BeEmpty();
        compilation.DiagnosticsFor("DYNDB131", StreamCompilation.ClassName(1)).Should().BeEmpty("an [Encrypted] byte[] is decrypted as its raw bytes (#365)");
        compilation.DiagnosticsFor("DYNDB131", StreamCompilation.ClassName(0)).Should().BeEmpty();
        compilation.GeneratedSources[StreamCompilation.ClassName(1) + "StreamMapper.g.cs"]
            .Should().Contain("FromDynamoDbStreamAsync");
    }

    private const System.Reflection.BindingFlags PublicStatic = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;

    private static async Task<Dictionary<string, AttributeValue>> ToItemAsync(Type entityType, object entity, FluentDynamoDbOptions options)
    {
        var method = entityType.GetMethods(PublicStatic)
            .Single(m => m.Name == "ToDynamoDbAsync" && m.IsGenericMethod)
            .MakeGenericMethod(entityType);
        return (Dictionary<string, AttributeValue>)await AwaitResult(
            method.Invoke(null, new object?[] { entity, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None })!);
    }

    private static async Task<object> ReadEntityAsync(Type entityType, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = entityType.GetMethods(PublicStatic)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters().Length == 5
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(entityType);
        return await AwaitResult(
            method.Invoke(null, new object?[] { item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None })!);
    }

    private static async Task<object> ReadProjectionAsync(Type projectionType, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = projectionType.GetMethods(PublicStatic)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters().Length == 3
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(projectionType);
        return await AwaitResult(method.Invoke(null, new object?[] { item, options, CancellationToken.None })!);
    }

    private static async Task<object> AwaitResult(object task)
    {
        await ((Task)task).ConfigureAwait(false);
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    /// <summary>Records the plaintext it receives and reverses the bytes as its "ciphertext".</summary>
    private sealed class RecordingEncryptor : IFieldEncryptor
    {
        public List<byte[]> Plaintexts { get; } = new();
        public bool ClearsInput { get; init; }

        public byte[] Encrypt(byte[] plaintext) => plaintext.Select(b => (byte)(b ^ 0x5A)).Append((byte)0x7E).ToArray();

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        {
            Plaintexts.Add((byte[])plaintext.Clone());
            var cipher = Encrypt(plaintext);
            if (ClearsInput)
                Array.Clear(plaintext);
            return Task.FromResult(cipher);
        }

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(ciphertext.Take(ciphertext.Length - 1).Select(b => (byte)(b ^ 0x5A)).ToArray());
    }
}
