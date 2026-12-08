using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Amazon.Lambda.DynamoDBEvents;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issues #292 and #281: the shapes of a stream mapper that are not plain scalars. A computed key and its
/// extracted properties are read as the entity mapper reads them, a constant key is not assigned, and a shape that the
/// stream mapper cannot read (a JSON blob, a blob reference, a nested map, a list of maps, a map or a set of another
/// element type, dynamic fields) generates compilable code and a warning DYNDB131 that names the property, instead of
/// code that does not compile or a silent skip.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class StreamConversionShapesTests
{
    private static readonly string Namespace = "Shp" + Guid.NewGuid().ToString("N")[..8];

    // ---- Shapes the stream mapper cannot read: a warning and no code --------------------------------------------

    private const string MetaType = "    public class Meta { public string A { get; set; } = \"\"; }\n";

    private static readonly IReadOnlyList<StreamCase> UnsupportedCases = new[]
    {
        new StreamCase("JsonBlob", "Meta", "new Meta()", Attributes: "[JsonBlob]"),
        new StreamCase("BlobStorage", "BlobData<string>", "null!", Attributes: "[BlobStorage]"),
        new StreamCase("Nested map", "Address", "new Address { Street = \"s\" }", Attributes: "[DynamoDbMap]", Initializer: " = new();"),
        new StreamCase("List of maps", "List<Address>", "new List<Address> { new Address { Street = \"s\" } }", Attributes: "[DynamoDbMap]", Initializer: " = new();"),
        new StreamCase("Dictionary<string, int>", "Dictionary<string, int>", "new Dictionary<string, int> { [\"a\"] = 1 }"),
        new StreamCase("HashSet<Guid>", "HashSet<Guid>", "new HashSet<Guid>()"),
        // The entity mapper writes an enum with a format as the formatted text and reads it with Enum.Parse (D, G and F, issue #248;
        // any other format is DYNDB138). The stream mapper cannot reverse every format, so it reports the property for all of them.
        new StreamCase("Enum format G", "Color", "Color.Blue", AttributeArgs: ", Format = \"G\""),
        new StreamCase("Enum format D", "Color", "Color.Blue", AttributeArgs: ", Format = \"D\""),
        new StreamCase("Enum? format D", "Color?", "Color.Blue", AttributeArgs: ", Format = \"D\""),
        new StreamCase("Dynamic fields", "string", "\"x\"", ClassAttributes: "[EnableDynamicFields]"),
    };

    private static readonly Lazy<StreamCompilation> UnsupportedCompilation = new(() =>
        StreamCompilation.Compile(
            StreamCompilation.BuildSource(Namespace + "U", UnsupportedCases, MetaType),
            // [JsonBlob] needs a JSON serializer package to be referenced and [BlobStorage] a blob provider package
            TestHelpers.DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.SystemTextJson.SystemTextJsonBlobSerializer)),
            EmptyAssembly("Oproto.FluentDynamoDb.BlobStorage.S3")));

    private static MetadataReference EmptyAssembly(string name) =>
        CSharpCompilation.Create(name, new[] { CSharpSyntaxTree.ParseText("namespace Stub { }") },
            TestHelpers.DynamicCompilationHelper.GetStandardReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).ToMetadataReference();

    public static IEnumerable<object[]> UnsupportedNames() => UnsupportedCases.Select(c => new object[] { c.Name });

    [Theory]
    [MemberData(nameof(UnsupportedNames))]
    public void UnsupportedShape_GeneratesCompilableCodeAndWarnsAboutTheProperty(string name)
    {
        var compilation = UnsupportedCompilation.Value;
        var index = UnsupportedCases.ToList().FindIndex(c => c.Name == name);
        var cls = StreamCompilation.ClassName(index);
        var expectedProperty = name == "Dynamic fields" ? "DynamicFields" : "V";

        compilation.GeneratedSources.Should().ContainKey(cls + "StreamMapper.g.cs");
        // The entity mapper of every case compiles (a Dictionary<string, int> since issue #248); the stream mapper is checked here
        compilation.CompileErrors
            .Where(d => d.Location.SourceTree?.FilePath.EndsWith(cls + "StreamMapper.g.cs", StringComparison.Ordinal) == true)
            .Select(d => d.ToString()).Should().BeEmpty($"the stream mapper of {name} must compile");

        var warnings = compilation.DiagnosticsFor("DYNDB131", cls).ToList();
        warnings.Should().ContainSingle($"{name} is not read by the stream mapper, which the generator reports once");
        warnings[0].Severity.Should().Be(DiagnosticSeverity.Warning);
        warnings[0].GetMessage().Should().Contain($"'{expectedProperty}'");

        compilation.GeneratedSources[cls + "StreamMapper.g.cs"].Should().Contain("is not read by the stream mapper",
            "a skipped property is noted in the generated code too");
    }

    [Fact]
    public void UnsupportedShapes_GenerateNoErrorDiagnostic()
    {
        // The entity analyzer itself rejects a HashSet<Guid> (DYNDB106). The stream mapper adds no error.
        UnsupportedCompilation.Value.GeneratorDiagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Error && d.Id != "DYNDB106")
            .Should().BeEmpty();
    }

    // ---- Computed key, extracted properties and constant keys -------------------------------------------------

    private static readonly Lazy<StreamCompilation> KeyCompilation = new(() => StreamCompilation.Compile($@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {Namespace}K
{{
    [DynamoDbTable(""lines"")]
    [GenerateStreamConversion]
    public partial class Line
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey][DynamoDbAttribute(""sk"")][Computed(""INVOICE#{{InvoiceId}}#LINE#{{LineNumber}}"")] public string Sk {{ get; set; }} = string.Empty;
        [Extracted(""Sk"", 0)] public string InvoiceId {{ get; set; }} = string.Empty;
        [Extracted(""Sk"", 1)] public int LineNumber {{ get; set; }}
        [DynamoDbAttribute(""amount"")] public decimal Amount {{ get; set; }}
    }}

    [DynamoDbTable(""config"")]
    [GenerateStreamConversion]
    public partial class AppConfig
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; }} = ""APP_CONFIG"";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk => ""SETTINGS"";
        [DynamoDbAttribute(""theme"")] public string Theme {{ get; set; }} = string.Empty;
    }}
}}"));

    [Fact]
    public void ComputedAndConstantKeys_GenerateNoErrorAndCompile()
    {
        KeyCompilation.Value.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        KeyCompilation.Value.CompileErrors.Should().BeEmpty();
    }

    [Fact]
    public void ComputedKey_ReadsTheKeyAndTheExtractedProperties()
    {
        var line = TypeOf(KeyCompilation.Value.RequireAssembly(), Namespace + "K", "Line");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "customer-1" },
            ["sk"] = new() { S = "INVOICE#INV-001#LINE#7" },
            ["amount"] = new() { N = "12.5" },
        };

        var entity = ReadStream(line, image)!;

        Get(entity, "Pk").Should().Be("customer-1");
        Get(entity, "Sk").Should().Be("INVOICE#INV-001#LINE#7", "the computed key is stored in the item");
        Get(entity, "InvoiceId").Should().Be("INV-001", "an extracted property is read from the key as the entity mapper reads it");
        Get(entity, "LineNumber").Should().Be(7);
        Get(entity, "Amount").Should().Be(12.5m);
    }

    [Fact]
    public void ComputedKey_ParityWithTheEntityMapper()
    {
        var line = TypeOf(KeyCompilation.Value.RequireAssembly(), Namespace + "K", "Line");
        var item = new Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>
        {
            ["pk"] = new() { S = "customer-1" },
            ["sk"] = new() { S = "INVOICE#INV-001#LINE#7" },
            ["amount"] = new() { N = "12.5" },
        };

        var fromEntityMapper = ReadEntity(line, item);
        var fromStreamMapper = ReadStream(line, ToLambdaImage(item))!;

        foreach (var property in new[] { "Pk", "Sk", "InvoiceId", "LineNumber", "Amount" })
        {
            Describe(Get(fromStreamMapper, property)).Should().Be(Describe(Get(fromEntityMapper, property)), property);
        }
    }

    [Fact]
    public void ConstantKey_IsNotAssignedAndTheOtherPropertiesAreRead()
    {
        var config = TypeOf(KeyCompilation.Value.RequireAssembly(), Namespace + "K", "AppConfig");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "APP_CONFIG" },
            ["sk"] = new() { S = "SETTINGS" },
            ["theme"] = new() { S = "dark" },
        };

        var entity = ReadStream(config, image)!;

        Get(entity, "Theme").Should().Be("dark");
        Get(entity, "Pk").Should().Be("APP_CONFIG");
        Get(entity, "Sk").Should().Be("SETTINGS");
    }
}

/// <summary>
/// GitHub issue #281: an entity with a discriminator generates a stream mapper and a table stream processor that compile,
/// the mapper rejects an item of another entity type with <c>DiscriminatorMismatchException</c>, and
/// <c>table.OnStream(record)</c> routes the record to the entity handler.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class StreamConversionDiscriminatorTests
{
    private static readonly string Namespace = "Dsc" + Guid.NewGuid().ToString("N")[..8];

    private static readonly Lazy<StreamCompilation> Compilation = new(() => StreamCompilation.Compile($@"
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Streams.Processing;
namespace {Namespace}
{{
    // The issue sample: a prefixed key derives a discriminator from the prefix. Two entities share the table.
    [DynamoDbTable(""doc"", IsDefault = true)]
    [GenerateStreamConversion]
    public partial class Doc
    {{
        [PartitionKey(Prefix = ""DOC"")][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""title"")] public string Title {{ get; set; }} = string.Empty;
    }}

    [DynamoDbTable(""doc"")]
    [GenerateStreamConversion]
    public partial class Note
    {{
        [PartitionKey(Prefix = ""NOTE"")][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""text"")] public string Text {{ get; set; }} = string.Empty;
    }}

    // An explicit pattern on the sort key.
    [DynamoDbTable(""orders"", DiscriminatorProperty = ""sk"", DiscriminatorPattern = ""ORDER#*"")]
    [GenerateStreamConversion]
    public partial class Order
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}

    // An exact value in a type attribute.
    [DynamoDbTable(""accounts"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""USER"")]
    [GenerateStreamConversion]
    public partial class User
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""entity_type"")] public string EntityType {{ get; set; }} = string.Empty;
    }}

    // A pattern with two wildcards.
    [DynamoDbTable(""lines"", DiscriminatorProperty = ""sk"", DiscriminatorPattern = ""INVOICE#*#LINE#*"")]
    [GenerateStreamConversion]
    public partial class Line
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}

    public static class Handlers
    {{
        public static async Task<List<object>> RouteLine(LinesTable table, DynamoDBEvent.DynamodbStreamRecord record)
        {{
            var seen = new List<object>();
            await table.OnStream(record)
                .For<Line>().OnInsert((_, line) => {{ seen.Add(line); return Task.CompletedTask; }})
                .ProcessAsync();
            return seen;
        }}
        public static async Task<List<object>> Route(DocTable table, DynamoDBEvent.DynamodbStreamRecord record)
        {{
            var seen = new List<object>();
            await table.OnStream(record)
                .For<Doc>().OnInsert((_, doc) => {{ seen.Add(doc); return Task.CompletedTask; }})
                .For<Note>().OnInsert((_, note) => {{ seen.Add(note); return Task.CompletedTask; }})
                .ProcessAsync();
            return seen;
        }}
    }}
}}"));

    [Fact]
    public void StreamMapperAndTableStreamProcessor_GenerateNoErrorDiagnosticAndCompile()
    {
        var compilation = Compilation.Value;
        compilation.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        compilation.CompileErrors.Select(d => d.ToString()).Should().BeEmpty();
        compilation.GeneratedSources.Keys.Should().Contain("DocTableStreamProcessor.g.cs");
    }

    [Theory]
    [InlineData("Doc", "DOC#1", "NOTE#1")]
    [InlineData("Note", "NOTE#1", "DOC#1")]
    public void PrefixDiscriminator_AcceptsItsOwnItemAndRejectsAnother(string entity, string own, string other)
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, entity);

        Get(ReadStream(type, Image(("pk", own)))!, "Pk").Should().Be(own);
        AssertMismatch(type, Image(("pk", other)), actual: other);
    }

    [Fact]
    public void ExplicitPattern_AcceptsItsOwnItemAndRejectsAnother()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Order");

        Get(ReadStream(type, Image(("pk", "c"), ("sk", "ORDER#9")))!, "Sk").Should().Be("ORDER#9");
        AssertMismatch(type, Image(("pk", "c"), ("sk", "INVOICE#9")), actual: "INVOICE#9");
    }

    [Fact]
    public void ExactValue_AcceptsItsOwnItemAndRejectsAnother()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "User");

        Get(ReadStream(type, Image(("pk", "u"), ("entity_type", "USER")))!, "EntityType").Should().Be("USER");
        AssertMismatch(type, Image(("pk", "u"), ("entity_type", "ADMIN")), actual: "ADMIN");
    }

    [Fact]
    public void PatternWithTwoWildcards_AcceptsItsOwnItemAndRejectsAnother()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Line");

        Get(ReadStream(type, Image(("pk", "c"), ("sk", "INVOICE#INV-1#LINE#2")))!, "Sk").Should().Be("INVOICE#INV-1#LINE#2");
        AssertMismatch(type, Image(("pk", "c"), ("sk", "ORDER#INV-1#LINE#2")), actual: "ORDER#INV-1#LINE#2");
        AssertMismatch(type, Image(("pk", "c"), ("sk", "INVOICE#INV-1")), actual: "INVOICE#INV-1");
    }

    [Fact]
    public async Task OnStream_RoutesTheRecordToTheHandlerOfItsEntity()
    {
        var assembly = Compilation.Value.RequireAssembly();
        var tableType = TypeOf(assembly, Namespace, "DocTable");
        var table = Activator.CreateInstance(tableType, NSubstitute.Substitute.For<Amazon.DynamoDBv2.IAmazonDynamoDB>(), "doc")!;
        var record = new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = "INSERT",
            Dynamodb = new DynamoDBEvent.StreamRecord
            {
                Keys = Image(("pk", "NOTE#7")),
                NewImage = Image(("pk", "NOTE#7"), ("text", "hello")),
            },
        };

        var route = TypeOf(assembly, Namespace, "Handlers").GetMethod("Route")!;
        var seen = await (Task<List<object>>)route.Invoke(null, new[] { table, record })!;

        seen.Should().ContainSingle();
        seen[0].GetType().Name.Should().Be("Note");
        Get(seen[0], "Text").Should().Be("hello");
    }

    [Theory]
    [InlineData("INVOICE#INV-1#LINE#2", true)]
    [InlineData("INVOICE#INV-1#LINE#", true)]
    [InlineData("ORDER#INV-1#LINE#2", false)]
    [InlineData("INVOICE#INV-1", false)]
    public async Task OnStream_RoutesAPatternWithTwoWildcardsLikeTheStreamMapperReadsIt(string sk, bool handled)
    {
        var assembly = Compilation.Value.RequireAssembly();
        var table = Activator.CreateInstance(TypeOf(assembly, Namespace, "LinesTable"), NSubstitute.Substitute.For<Amazon.DynamoDBv2.IAmazonDynamoDB>(), "lines")!;
        var record = new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = "INSERT",
            Dynamodb = new DynamoDBEvent.StreamRecord
            {
                Keys = Image(("pk", "c")),
                NewImage = Image(("pk", "c"), ("sk", sk)),
            },
        };
        var route = TypeOf(assembly, Namespace, "Handlers").GetMethod("RouteLine")!;
        var seen = await (Task<List<object>>)route.Invoke(null, new[] { table, record })!;
        seen.Count.Should().Be(handled ? 1 : 0, $"the pattern INVOICE#*#LINE#* {(handled ? "matches" : "does not match")} '{sk}'");
        // The table routing and the direct read of the stream mapper agree
        var type = TypeOf(assembly, Namespace, "Line");
        Action read = () => ReadStream(type, Image(("pk", "c"), ("sk", sk)));
        if (handled)
        {
            read.Should().NotThrow();
            Get(seen[0], "Sk").Should().Be(sk);
        }
        else
        {
            read.Should().Throw<Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException>();
        }
    }
    private static void AssertMismatch(Type type, Dictionary<string, DynamoDBEvent.AttributeValue> image, string actual)
    {
        Action read = () => ReadStream(type, image);
        var thrown = read.Should().Throw<Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException>().Which;
        thrown.ProjectionType.Should().Be(type, "the exception names the entity that was being read");
        thrown.ActualDiscriminator.Should().Be(actual);
    }

    private static Dictionary<string, DynamoDBEvent.AttributeValue> Image(params (string Name, string Value)[] attributes) =>
        attributes.ToDictionary(a => a.Name, a => new DynamoDBEvent.AttributeValue { S = a.Value });
}

/// <summary>
/// GitHub issue #310: an entity with an <c>[Encrypted]</c> property generates a stream mapper that compiles and decrypts
/// with the current async <c>IFieldEncryptor</c> API (<c>FromDynamoDbStreamAsync</c>, the stream counterpart of
/// <c>FromDynamoDbAsync</c>). The sync <c>FromDynamoDbStream</c> cannot decrypt and says so.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class StreamConversionEncryptionTests
{
    private static readonly string Namespace = "Enc" + Guid.NewGuid().ToString("N")[..8];

    private static readonly Lazy<StreamCompilation> Compilation = new(() => StreamCompilation.Compile($@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {Namespace}
{{
    // The sample of issue #310
    [DynamoDbTable(""shop"")]
    [GenerateStreamConversion]
    public partial class Order
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [Encrypted][Sensitive][DynamoDbAttribute(""secret"")] public string? Secret {{ get; set; }}
    }}

    [DynamoDbTable(""vault"")]
    [GenerateStreamConversion]
    public partial class Vault
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = string.Empty;
        [Encrypted(KeyAlias = ""alias/vault"", CacheTtlSeconds = 120)][DynamoDbAttribute(""secret"")] public string Secret {{ get; set; }} = string.Empty;
        [Encrypted][DynamoDbAttribute(""amount"")] public decimal Amount {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""rate"")] public double Rate {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""count"")] public int? Count {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""born"")] public DateOnly Born {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""at"")] public DateTime At {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""whenutc"", DateTimeKind = DateTimeKind.Utc)] public DateTime WhenUtc {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""offset"")] public DateTimeOffset Offset {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""id"")] public Guid Id {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""flag"")] public bool Flag {{ get; set; }}
    }}
    // Issue #365: an encrypted byte[] is read as the decrypted bytes
    [DynamoDbTable(""signed"")]
    [GenerateStreamConversion]
    public partial class Signed
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [Encrypted][DynamoDbAttribute(""sig"")] public byte[]? Sig {{ get; set; }}
    }}
}}"));

    [Fact]
    public void EncryptedEntity_GeneratesNoErrorDiagnosticAndCompiles()
    {
        var compilation = Compilation.Value;
        compilation.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        compilation.CompileErrors.Select(d => d.ToString()).Should().BeEmpty();
        compilation.GeneratedSources["OrderStreamMapper.g.cs"].Should().NotContain("EntityType =", "the removed context members are not used");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void FromDynamoDbStreamAsync_ReadsWhatTheEntityMapperWritesAndDecrypts(string culture)
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Vault");
        var encryptor = new RecordingEncryptor();
        var vault = Activator.CreateInstance(type)!;
        Set(vault, "Pk", "p");
        Set(vault, "Name", "plain");
        Set(vault, "Secret", "s3cret");
        Set(vault, "Amount", 1234567.891m);
        Set(vault, "Rate", 0.1d);
        Set(vault, "Count", 7);
        Set(vault, "Born", new DateOnly(1990, 5, 17));
        Set(vault, "At", new DateTime(2024, 12, 28, 14, 30, 45, 123, DateTimeKind.Unspecified).AddTicks(4567));
        Set(vault, "WhenUtc", new DateTime(2024, 12, 28, 14, 30, 45, 123, DateTimeKind.Utc).AddTicks(4567));
        Set(vault, "Offset", new DateTimeOffset(2024, 12, 28, 14, 30, 45, 123, TimeSpan.FromHours(2)));
        Set(vault, "Id", Guid.Parse("11111111-2222-3333-4444-555555555555"));
        Set(vault, "Flag", true);

        WithCulture(culture, () =>
        {
            var item = ToItemAsync(type, vault, encryptor);
            var image = ToLambdaImage(item);
            var fromEntityMapper = ReadEntityAsync(type, item, encryptor);
            var fromStreamMapper = ReadStreamAsync(type, image, encryptor)!;

            foreach (var property in new[] { "Pk", "Name", "Secret", "Amount", "Rate", "Count", "Born", "At", "WhenUtc", "Offset", "Id", "Flag" })
            {
                Describe(Get(fromStreamMapper, property)).Should().Be(Describe(Get(fromEntityMapper, property)), $"{property} under {culture}");
                Describe(Get(fromStreamMapper, property)).Should().Be(Describe(Get(vault, property)), $"{property} round-trips under {culture}");
            }

            image["secret"].S.Should().BeNull("an encrypted property is stored as binary ciphertext");
        });
    }

    [Fact]
    public void FromDynamoDbStreamAsync_PassesTheContextOfTheEncryptedProperty()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Vault");
        var encryptor = new RecordingEncryptor();
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["secret"] = new() { B = new MemoryStream(encryptor.Encrypt("hidden")) },
        };

        try
        {
            Oproto.FluentDynamoDb.Context.DynamoDbOperationContext.EncryptionContextId = "tenant-42";
            var entity = ReadStreamAsync(type, image, encryptor)!;

            Get(entity, "Secret").Should().Be("hidden");
            var call = encryptor.Decrypts.Should().ContainSingle().Which;
            call.FieldName.Should().Be("Secret");
            call.Context.ContextId.Should().Be("tenant-42", "the ambient DynamoDbOperationContext.EncryptionContextId is passed as it is for the entity mapper");
            call.Context.KeyAlias.Should().Be("alias/vault");
            call.Context.CacheTtlSeconds.Should().Be(120);
        }
        finally
        {
            Oproto.FluentDynamoDb.Context.DynamoDbOperationContext.Clear();
        }
    }

    [Fact]
    public void FromDynamoDbStreamAsync_WithoutAnEncryptor_ThrowsWhenTheAttributeIsPresent()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Order");
        var withSecret = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["secret"] = new() { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        };
        var withoutSecret = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["pk"] = new() { S = "p" } };

        Action read = () => ReadStreamAsync(type, withSecret, null);
        read.Should().Throw<InvalidOperationException>().WithMessage("*Secret*IFieldEncryptor*");
        Get(ReadStreamAsync(type, withoutSecret, null)!, "Pk").Should().Be("p", "an image without the encrypted attribute needs no encryptor");
        ReadStreamAsync(type, null, null).Should().BeNull();
    }

    [Fact]
    public void FromDynamoDbStream_OfAnEncryptedEntity_SaysThatItNeedsTheAsyncMethod()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Order");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["pk"] = new() { S = "p" } };

        Action read = () => ReadStream(type, image);

        read.Should().Throw<NotSupportedException>().WithMessage("*FromDynamoDbStreamAsync*IFieldEncryptor*");
    }

    // ---- Issue #365: [Encrypted] byte[] ----------------------------------------------------------------------
    private static readonly byte[] InvalidUtf8 = { 0xFF, 0xFE, 0x00, 0x80 };
    [Fact]
    public void Compile_AnEncryptedByteArray_IsNotReportedWithDyndb131()
    {
        Compilation.Value.GeneratorDiagnostics.Where(d => d.Id == "DYNDB131").Should().BeEmpty();
        Compilation.Value.GeneratedSources["SignedStreamMapper.g.cs"].Should().Contain("FromDynamoDbStreamAsync");
    }
    [Fact]
    public void FromDynamoDbStreamAsync_DecryptsAnEncryptedByteArray_AsRawBytes()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Signed");
        var encryptor = new RecordingEncryptor();
        var signed = Activator.CreateInstance(type)!;
        Set(signed, "Pk", "p");
        Set(signed, "Sig", InvalidUtf8);
        var item = ToItemAsync(type, signed, encryptor);
        item["sig"].B.Should().NotBeNull("an encrypted byte[] is stored as binary ciphertext");
        item["sig"].B.ToArray().Should().NotEqual(InvalidUtf8);
        encryptor.Decrypts.Clear();
        var entity = ReadStreamAsync(type, ToLambdaImage(item), encryptor)!;
        ((byte[])Get(entity, "Sig")!).Should().Equal(InvalidUtf8, "the decrypted bytes are not text");
        encryptor.Decrypts.Should().ContainSingle().Which.FieldName.Should().Be("Sig");
    }
    [Fact]
    public void FromDynamoDbStreamAsync_EncryptedByteArray_MissingOrNull_LeavesThePropertyNull()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Signed");
        var encryptor = new RecordingEncryptor();
        var missing = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["pk"] = new() { S = "p" } };
        var nulled = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["sig"] = new() { NULL = true },
        };
        Get(ReadStreamAsync(type, missing, encryptor)!, "Sig").Should().BeNull();
        Get(ReadStreamAsync(type, nulled, encryptor)!, "Sig").Should().BeNull();
        encryptor.Decrypts.Should().BeEmpty();
    }
    [Fact]
    public void FromDynamoDbStream_OfAnEntityWithEncryptedBytes_SaysThatItNeedsTheAsyncMethod()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Signed");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["pk"] = new() { S = "p" } };
        Action read = () => ReadStream(type, image);
        read.Should().Throw<NotSupportedException>().WithMessage("*FromDynamoDbStreamAsync*IFieldEncryptor*");
    }
    [Fact]
    public void FromStreamImageAsync_SelectsTheOldAndTheNewImage()
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Order");
        var encryptor = new RecordingEncryptor();
        var record = new DynamoDBEvent.StreamRecord
        {
            OldImage = new Dictionary<string, DynamoDBEvent.AttributeValue>
            {
                ["pk"] = new() { S = "old" },
                ["secret"] = new() { B = new MemoryStream(encryptor.Encrypt("before")) },
            },
            NewImage = new Dictionary<string, DynamoDBEvent.AttributeValue>
            {
                ["pk"] = new() { S = "new" },
                ["secret"] = new() { B = new MemoryStream(encryptor.Encrypt("after")) },
            },
        };
        var method = type.GetMethod("FromStreamImageAsync", BindingFlags.Public | BindingFlags.Static)!;

        var oldEntity = AwaitResult<object>(Invoke(method, record, false, encryptor, CancellationToken.None));
        var newEntity = AwaitResult<object>(Invoke(method, record, true, encryptor, CancellationToken.None));

        Get(oldEntity, "Secret").Should().Be("before");
        Get(newEntity, "Secret").Should().Be("after");
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------

    private static void Set(object instance, string name, object? value) => instance.GetType().GetProperty(name)!.SetValue(instance, value);

    private static Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> ToItemAsync(Type type, object entity, RecordingEncryptor encryptor)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDbAsync" && m.IsGenericMethod).MakeGenericMethod(type);
        return AwaitResult<Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>>(Invoke(method,
            entity, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None));
    }

    private static object ReadEntityAsync(Type type, Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> item, RecordingEncryptor encryptor)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>))
            .MakeGenericMethod(type);
        return AwaitResult<object>(Invoke(method, item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None));
    }

    private static object? ReadStreamAsync(Type type, Dictionary<string, DynamoDBEvent.AttributeValue>? image, RecordingEncryptor? encryptor)
    {
        var method = type.GetMethod("FromDynamoDbStreamAsync", BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"{type.Name} has no FromDynamoDbStreamAsync");
        var task = Invoke(method, image, encryptor, CancellationToken.None);
        ((Task)task!).GetAwaiter().GetResult();
        return task!.GetType().GetProperty("Result")!.GetValue(task);
    }

    private sealed class RecordingEncryptor : Oproto.FluentDynamoDb.Providers.Encryption.IFieldEncryptor
    {
        public List<(string FieldName, Oproto.FluentDynamoDb.Providers.Encryption.FieldEncryptionContext Context)> Decrypts { get; } = new();

        public byte[] Encrypt(string plaintext) => System.Text.Encoding.UTF8.GetBytes(plaintext).Select(b => (byte)(b ^ 0x5A)).ToArray();

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, Oproto.FluentDynamoDb.Providers.Encryption.FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, Oproto.FluentDynamoDb.Providers.Encryption.FieldEncryptionContext context, CancellationToken cancellationToken = default)
        {
            Decrypts.Add((fieldName, context));
            return Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
        }
    }
}
