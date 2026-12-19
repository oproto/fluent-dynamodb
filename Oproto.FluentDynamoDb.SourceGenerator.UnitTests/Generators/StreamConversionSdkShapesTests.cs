using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.SystemTextJson;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;
using SdkAttributeValue = Amazon.DynamoDBv2.Model.AttributeValue;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #341: the stream mapper reads the shapes that the entity mapper reads with the SDK attribute value: a
/// nested <c>[DynamoDbMap]</c> entity, a list of nested entities, a <c>Dictionary&lt;string, T&gt;</c> of another <c>T</c>
/// than <c>string</c>, a <c>[JsonBlob]</c>, a <c>GeoLocation</c> and the dynamic fields. The generated code converts the
/// attributes that these properties need to the SDK attribute value and runs the code of the entity mapper on them, so
/// the two mappers cannot differ. <c>[BlobStorage]</c> is still reported with DYNDB131.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class StreamConversionSdkShapesTests
{
    private static readonly string Namespace = "Sdk" + Guid.NewGuid().ToString("N")[..8];

    // The marker holds characters outside 0-9a-f, so no generated id contains it
    private const string Marker = "SECRET-QX7";

    private static readonly Lazy<StreamCompilation> Compilation = new(() => StreamCompilation.Compile($@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {Namespace}
{{
    public enum Level {{ Low, High }}

    [DynamoDbEntity]
    public partial class Address
    {{
        [DynamoDbAttribute(""street"")] public string Street {{ get; set; }} = """";
        [DynamoDbAttribute(""floor"")] public int Floor {{ get; set; }}
        [DynamoDbAttribute(""level"")] public Level Level {{ get; set; }}
        [DynamoDbAttribute(""opened"")] public DateTime Opened {{ get; set; }}
        [DynamoDbAttribute(""aliases"")] public List<string> Aliases {{ get; set; }} = new();
    }}

    [DynamoDbEntity]
    public partial class Tag
    {{
        [DynamoDbAttribute(""label"")] public string Label {{ get; set; }} = """";
        [DynamoDbAttribute(""weight"")] public decimal Weight {{ get; set; }}
    }}

    public class Meta
    {{
        public string A {{ get; set; }} = """";
        public int B {{ get; set; }}
    }}

    [DynamoDbTable(""shops"")]
    [GenerateStreamConversion]
    public partial class Shop
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
        [DynamoDbMap][DynamoDbAttribute(""address"")] public Address Address {{ get; set; }} = new();
        [DynamoDbMap][DynamoDbAttribute(""previous"")] public Address? Previous {{ get; set; }}
        [DynamoDbMap][DynamoDbAttribute(""tags"")] public List<Tag> Tags {{ get; set; }} = new();
        [DynamoDbAttribute(""counts"")] public Dictionary<string, int> Counts {{ get; set; }} = new();
        [DynamoDbAttribute(""levels"")] public Dictionary<string, Level> Levels {{ get; set; }} = new();
        [JsonBlob][DynamoDbAttribute(""meta"")] public Meta? Meta {{ get; set; }}
    }}

    // An entity without a shape that needs the SDK attribute value: its generated stream mapper is unchanged
    [DynamoDbTable(""plain"")]
    [GenerateStreamConversion]
    public partial class Plain
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
    }}

    // An [Encrypted] property and a nested entity in one entity: the asynchronous methods get the options
    [DynamoDbTable(""vaults"")]
    [GenerateStreamConversion]
    public partial class Vault
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [Encrypted][DynamoDbAttribute(""secret"")] public string Secret {{ get; set; }} = """";
        [DynamoDbMap][DynamoDbAttribute(""address"")] public Address Address {{ get; set; }} = new();
        [JsonBlob][DynamoDbAttribute(""meta"")] public Meta? Meta {{ get; set; }}
    }}

    [DynamoDbTable(""loose"")]
    [GenerateStreamConversion]
    [EnableDynamicFields]
    public partial class Loose
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
    }}

    // A [Sensitive] value of each new read path
    [DynamoDbTable(""guarded"")]
    [GenerateStreamConversion]
    public partial class Guarded
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [Sensitive][DynamoDbAttribute(""counts"")] public Dictionary<string, int> Counts {{ get; set; }} = new();
        [Sensitive][JsonBlob][DynamoDbAttribute(""meta"")] public Meta? Meta {{ get; set; }}
        [Sensitive][DynamoDbMap][DynamoDbAttribute(""tags"")] public List<Tag> Tags {{ get; set; }} = new();
    }}
}}",
        // [JsonBlob] needs a JSON serializer package to be referenced
        TestHelpers.DynamicCompilationHelper.CreateReferenceFromType(typeof(SystemTextJsonBlobSerializer))));

    private static Type Entity(string name) => TypeOf(Compilation.Value.RequireAssembly(), Namespace, name);

    private static FluentDynamoDbOptions JsonOptions() => new FluentDynamoDbOptions().WithSystemTextJson();

    // ---- The generated code ---------------------------------------------------------------------------------------

    [Fact]
    public void Compile_NoDyndb131ForAShapeThatIsReadNow_AndTheStreamMappersCompile()
    {
        var compilation = Compilation.Value;

        compilation.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        compilation.GeneratorDiagnostics.Where(d => d.Id == "DYNDB131").Select(d => d.GetMessage()).Should().BeEmpty(
            "a nested entity, a list of nested entities, a dictionary, a JSON blob and the dynamic fields are read by the stream mapper");
        compilation.CompileErrors.Select(d => d.ToString()).Should().BeEmpty();
        foreach (var name in new[] { "Shop", "Plain", "Vault", "Loose", "Guarded" })
        {
            compilation.GeneratedSources[name + "StreamMapper.g.cs"].Should().NotContain("is not read by the stream mapper");
        }
    }

    [Fact]
    public void Signatures_AnEntityWithASdkShape_KeepsTheOldMethodsAndGetsOptionsOverloads()
    {
        var shop = Entity("Shop");
        var image = typeof(Dictionary<string, DynamoDBEvent.AttributeValue>);

        shop.GetMethod("FromDynamoDbStream", new[] { image }).Should().NotBeNull("the 1.1.1 signature stays");
        shop.GetMethod("FromDynamoDbStream", new[] { image, typeof(FluentDynamoDbOptions) }).Should().NotBeNull();
        shop.GetMethod("FromStreamImage", new[] { typeof(DynamoDBEvent.StreamRecord), typeof(bool) }).Should().NotBeNull("the 1.1.1 signature stays");
        shop.GetMethod("FromStreamImage", new[] { typeof(DynamoDBEvent.StreamRecord), typeof(bool), typeof(FluentDynamoDbOptions) }).Should().NotBeNull();
    }

    [Fact]
    public void Signatures_AnEncryptedEntityWithASdkShape_KeepsTheAsyncMethodsAndGetsOptionsOverloads()
    {
        var vault = Entity("Vault");
        var image = typeof(Dictionary<string, DynamoDBEvent.AttributeValue>);
        var encryptor = typeof(Oproto.FluentDynamoDb.Providers.Encryption.IFieldEncryptor);

        vault.GetMethod("FromDynamoDbStreamAsync", new[] { image, encryptor, typeof(CancellationToken) }).Should().NotBeNull();
        vault.GetMethod("FromDynamoDbStreamAsync", new[] { image, encryptor, typeof(FluentDynamoDbOptions), typeof(CancellationToken) }).Should().NotBeNull();
        vault.GetMethod("FromStreamImageAsync", new[] { typeof(DynamoDBEvent.StreamRecord), typeof(bool), encryptor, typeof(CancellationToken) }).Should().NotBeNull();
        vault.GetMethod("FromStreamImageAsync", new[] { typeof(DynamoDBEvent.StreamRecord), typeof(bool), encryptor, typeof(FluentDynamoDbOptions), typeof(CancellationToken) }).Should().NotBeNull();
    }

    [Fact]
    public void Signatures_AnEntityWithoutASdkShape_HasNoOptionsOverload()
    {
        var plain = Entity("Plain");

        plain.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name.StartsWith("FromDynamoDbStream", StringComparison.Ordinal) || m.Name.StartsWith("FromStreamImage", StringComparison.Ordinal))
            .SelectMany(m => m.GetParameters())
            .Should().NotContain(p => p.ParameterType == typeof(FluentDynamoDbOptions));
        Compilation.Value.GeneratedSources["PlainStreamMapper.g.cs"].Should().NotContain("ConvertStreamAttributeValue");
    }

    // ---- Parity with the entity mapper ------------------------------------------------------------------------------

    private static object NewShop()
    {
        var shop = Activator.CreateInstance(Entity("Shop"))!;
        Set(shop, "Pk", "shop-1");
        Set(shop, "Name", "Corner Shop");
        var address = Activator.CreateInstance(Entity("Address"))!;
        Set(address, "Street", "1 Main Street");
        Set(address, "Floor", 3);
        Set(address, "Level", Enum.Parse(Entity("Level"), "High"));
        Set(address, "Opened", new DateTime(2024, 12, 28, 14, 30, 45, DateTimeKind.Unspecified).AddTicks(1234567));
        Set(address, "Aliases", new List<string> { "front", "store" });
        Set(shop, "Address", address);
        Set(shop, "Previous", null);

        var tags = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Entity("Tag")))!;
        foreach (var (label, weight) in new[] { ("first", 1.5m), ("second", 22.25m) })
        {
            var tag = Activator.CreateInstance(Entity("Tag"))!;
            Set(tag, "Label", label);
            Set(tag, "Weight", weight);
            tags.Add(tag);
        }

        Set(shop, "Tags", tags);
        Set(shop, "Counts", new Dictionary<string, int> { ["a"] = 1, ["b"] = -20 });
        var levels = (System.Collections.IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), Entity("Level")))!;
        levels["x"] = Enum.Parse(Entity("Level"), "Low");
        Set(shop, "Levels", levels);
        var meta = Activator.CreateInstance(Entity("Meta"))!;
        Set(meta, "A", "alpha");
        Set(meta, "B", 42);
        Set(shop, "Meta", meta);
        return shop;
    }

    private static void Set(object instance, string name, object? value) => instance.GetType().GetProperty(name)!.SetValue(instance, value);

    private static Dictionary<string, SdkAttributeValue> ToItemWith(Type type, object entity, FluentDynamoDbOptions? options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2)
            .MakeGenericMethod(type);
        return (Dictionary<string, SdkAttributeValue>)Invoke(method, entity, options)!;
    }

    private static object ReadEntityWith(Type type, Dictionary<string, SdkAttributeValue> item, FluentDynamoDbOptions? options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, SdkAttributeValue>))
            .MakeGenericMethod(type);
        return Invoke(method, item, options)!;
    }

    private static object? ReadStreamWith(Type type, Dictionary<string, DynamoDBEvent.AttributeValue>? image, FluentDynamoDbOptions? options)
    {
        var method = type.GetMethod("FromDynamoDbStream", new[] { typeof(Dictionary<string, DynamoDBEvent.AttributeValue>), typeof(FluentDynamoDbOptions) })!;
        return Invoke(method, image, options);
    }

    private static string Json(object? value) => JsonSerializer.Serialize(value, value?.GetType() ?? typeof(object));

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void FromDynamoDbStream_ReadsWhatTheEntityMapperWrites_ForEveryNewShape(string culture)
    {
        var type = Entity("Shop");
        var shop = NewShop();

        WithCulture(culture, () =>
        {
            var item = ToItemWith(type, shop, JsonOptions());
            var image = ToLambdaImage(item);
            var fromStreamMapper = ReadStreamWith(type, image, JsonOptions())!;
            var fromEntityMapper = ReadEntityWith(type, item, JsonOptions());

            foreach (var property in new[] { "Pk", "Name", "Address", "Previous", "Tags", "Counts", "Levels", "Meta" })
            {
                Json(Get(fromStreamMapper, property)).Should().Be(Json(Get(fromEntityMapper, property)), $"{property} under {culture}");
                Json(Get(fromStreamMapper, property)).Should().Be(Json(Get(shop, property)), $"{property} round-trips under {culture}");
            }

            ((System.Collections.IEnumerable)Get(fromStreamMapper, "Tags")!).Cast<object>().Should().HaveCount(2);
            ((Dictionary<string, int>)Get(fromStreamMapper, "Counts")!)["b"].Should().Be(-20);
        });
    }

    [Fact]
    public void FromDynamoDbStream_WithoutOptions_ReadsTheNestedShapesAndNeedsASerializerForTheJsonBlob()
    {
        var type = Entity("Shop");
        var item = ToItemWith(type, NewShop(), JsonOptions());
        var image = ToLambdaImage(item);

        Action withBlob = () => ReadStream(type, image);
        withBlob.Should().Throw<InvalidOperationException>().WithMessage("*Meta*JSON serializer*");

        image.Remove("meta");
        var entity = ReadStream(type, image)!;
        ((System.Collections.IEnumerable)Get(entity, "Tags")!).Cast<object>().Should().HaveCount(2);
        Get(Get(entity, "Address")!, "Street").Should().Be("1 Main Street");
        Get(entity, "Meta").Should().BeNull();
    }

    [Fact]
    public void FromDynamoDbStream_NullAndMissingAttributes_LeaveTheDefaults()
    {
        var type = Entity("Shop");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["previous"] = new() { NULL = true },
        };

        var entity = ReadStreamWith(type, image, JsonOptions())!;

        Get(entity, "Pk").Should().Be("p");
        Get(entity, "Previous").Should().BeNull();
        Get(Get(entity, "Address")!, "Street").Should().Be("");
        ((System.Collections.IEnumerable)Get(entity, "Tags")!).Cast<object>().Should().BeEmpty();
        ReadStreamWith(type, null, JsonOptions()).Should().BeNull();
    }

    [Fact]
    public void FromDynamoDbStream_ANestedValueThatDoesNotParse_ThrowsAMappingException()
    {
        var type = Entity("Shop");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["address"] = new() { M = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["floor"] = new() { N = "not-a-number" } } },
        };

        Action read = () => ReadStreamWith(type, image, null);

        read.Should().Throw<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>().Which.Message.Should().Contain("Address");
    }

    // ---- An [Encrypted] property and a nested entity -----------------------------------------------------------------

    [Fact]
    public async Task FromDynamoDbStreamAsync_ReadsTheNestedShapesNextToTheDecryptedProperty()
    {
        var type = Entity("Vault");
        var encryptor = new XorEncryptor();
        var vault = Activator.CreateInstance(type)!;
        Set(vault, "Pk", "v1");
        Set(vault, "Secret", "hidden");
        var address = Activator.CreateInstance(Entity("Address"))!;
        Set(address, "Street", "2 Side Street");
        Set(vault, "Address", address);
        var meta = Activator.CreateInstance(Entity("Meta"))!;
        Set(meta, "A", "beta");
        Set(vault, "Meta", meta);
        var item = ToItemAsync(type, vault, encryptor, JsonOptions());
        var image = ToLambdaImage(item);
        var method = type.GetMethod("FromDynamoDbStreamAsync", new[]
        {
            typeof(Dictionary<string, DynamoDBEvent.AttributeValue>), typeof(Oproto.FluentDynamoDb.Providers.Encryption.IFieldEncryptor),
            typeof(FluentDynamoDbOptions), typeof(CancellationToken),
        })!;

        var task = (Task)method.Invoke(null, new object?[] { image, encryptor, JsonOptions(), CancellationToken.None })!;
        await task;
        var entity = task.GetType().GetProperty("Result")!.GetValue(task)!;

        Get(entity, "Secret").Should().Be("hidden");
        Get(Get(entity, "Address")!, "Street").Should().Be("2 Side Street");
        Get(Get(entity, "Meta")!, "A").Should().Be("beta");
    }

    private static Dictionary<string, SdkAttributeValue> ToItemAsync(Type type, object entity, XorEncryptor encryptor, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDbAsync" && m.IsGenericMethod)
            .MakeGenericMethod(type);
        var task = method.Invoke(null, new object?[] { entity, null, encryptor, options, CancellationToken.None })!;
        return AwaitResult<Dictionary<string, SdkAttributeValue>>(task);
    }

    /// <summary>A reversible stand-in for an encryptor: it flips the bits and appends a byte.</summary>
    private sealed class XorEncryptor : Oproto.FluentDynamoDb.Providers.Encryption.IFieldEncryptor
    {
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, Oproto.FluentDynamoDb.Providers.Encryption.FieldEncryptionContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).Append((byte)0x7E).ToArray());

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, Oproto.FluentDynamoDb.Providers.Encryption.FieldEncryptionContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(ciphertext.Take(ciphertext.Length - 1).Select(b => (byte)(b ^ 0x5A)).ToArray());
    }

    // ---- Dynamic fields ------------------------------------------------------------------------------------------------

    [Fact]
    public void DynamicFields_AreCapturedFromTheStreamImage_WithEveryAttributeValueMember()
    {
        var type = Entity("Loose");
        var bytes = new byte[] { 1, 2, 3, 250 };
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "l1" },
            ["name"] = new() { S = "mapped" },
            ["extra_s"] = new() { S = "text" },
            ["extra_n"] = new() { N = "12.50" },
            ["extra_b"] = new() { B = new MemoryStream(bytes) },
            ["extra_true"] = new() { BOOL = true },
            ["extra_false"] = new() { BOOL = false },
            ["extra_null"] = new() { NULL = true },
            ["extra_ss"] = new() { SS = new List<string> { "a", "b" } },
            ["extra_ns"] = new() { NS = new List<string> { "1", "2.5" } },
            ["extra_bs"] = new() { BS = new List<MemoryStream> { new(new byte[] { 9 }), new(new byte[] { 8, 7 }) } },
            ["extra_l"] = new() { L = new List<DynamoDBEvent.AttributeValue> { new() { S = "x" }, new() { N = "5" }, new() { L = new List<DynamoDBEvent.AttributeValue>() } } },
            ["extra_m"] = new() { M = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["inner"] = new() { M = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["deep"] = new() { N = "7" } } } } },
            ["extra_empty_m"] = new() { M = new Dictionary<string, DynamoDBEvent.AttributeValue>() },
        };

        var entity = ReadStream(type, image)!;
        var fields = (Oproto.FluentDynamoDb.Entities.DynamicFieldCollection)Get(entity, "DynamicFields")!;

        Get(entity, "Name").Should().Be("mapped");
        fields.ContainsKey("pk").Should().BeFalse("a mapped attribute is not a dynamic field");
        fields.ContainsKey("name").Should().BeFalse();
        fields.GetRaw("extra_s")!.S.Should().Be("text");
        fields.GetRaw("extra_n")!.N.Should().Be("12.50");
        fields.GetRaw("extra_b")!.B.ToArray().Should().Equal(bytes);
        fields.GetRaw("extra_true")!.BOOL.Should().BeTrue();
        fields.GetRaw("extra_false")!.IsBOOLSet.Should().BeTrue();
        fields.GetRaw("extra_false")!.BOOL.Should().BeFalse();
        fields.GetRaw("extra_null")!.NULL.Should().BeTrue();
        fields.GetRaw("extra_ss")!.SS.Should().Equal("a", "b");
        fields.GetRaw("extra_ns")!.NS.Should().Equal("1", "2.5");
        fields.GetRaw("extra_bs")!.BS.Select(b => b.ToArray()).Should().SatisfyRespectively(
            first => first.Should().Equal(9), second => second.Should().Equal(8, 7));
        var list = fields.GetRaw("extra_l")!;
        list.IsLSet.Should().BeTrue();
        list.L.Should().HaveCount(3);
        list.L[0].S.Should().Be("x");
        list.L[1].N.Should().Be("5");
        list.L[2].IsLSet.Should().BeTrue();
        list.L[2].L.Should().BeEmpty();
        fields.GetRaw("extra_m")!.M["inner"].M["deep"].N.Should().Be("7");
        fields.GetRaw("extra_empty_m")!.IsMSet.Should().BeTrue();
        fields.GetRaw("extra_s")!.IsLSet.Should().BeFalse("a string is not also a list");
        fields.GetRaw("extra_s")!.IsMSet.Should().BeFalse();
        fields.GetRaw("extra_l")!.S.Should().BeNull();
        fields.HasChanges.Should().BeFalse("change tracking starts after the capture, as for the entity mapper");
    }

    [Fact]
    public void DynamicFields_ParityWithTheEntityMapper()
    {
        var type = Entity("Loose");
        var item = new Dictionary<string, SdkAttributeValue>
        {
            ["pk"] = new() { S = "l1" },
            ["extra_n"] = new() { N = "3" },
            ["extra_m"] = new() { M = new Dictionary<string, SdkAttributeValue> { ["k"] = new() { SS = new List<string> { "q" } } } },
        };

        var fromEntityMapper = (Oproto.FluentDynamoDb.Entities.DynamicFieldCollection)Get(ReadEntity(type, item), "DynamicFields")!;
        var fromStreamMapper = (Oproto.FluentDynamoDb.Entities.DynamicFieldCollection)Get(ReadStream(type, ToLambdaImage(item))!, "DynamicFields")!;

        fromStreamMapper.GetByPrefix("").Keys.OrderBy(k => k, StringComparer.Ordinal)
            .Should().Equal(fromEntityMapper.GetByPrefix("").Keys.OrderBy(k => k, StringComparer.Ordinal));
        fromStreamMapper.GetRaw("extra_m")!.M["k"].SS.Should().Equal("q");
        fromStreamMapper.GetRaw("extra_n")!.N.Should().Be(fromEntityMapper.GetRaw("extra_n")!.N);
    }

    // ---- A [Sensitive] value is not part of a failure ------------------------------------------------------------------

    private static IEnumerable<string> ChainText(Exception root)
    {
        var pending = new Stack<Exception>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var ex = pending.Pop();
            yield return ex.Message;
            yield return ex.ToString();
            foreach (System.Collections.DictionaryEntry entry in ex.Data)
            {
                yield return $"{entry.Key}={entry.Value}";
            }

            if (ex is Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException mapping)
            {
                foreach (var kvp in mapping.Context)
                {
                    yield return $"{kvp.Key}={kvp.Value}";
                }

                foreach (var kvp in mapping.DynamoDbItem ?? new Dictionary<string, SdkAttributeValue>())
                {
                    yield return $"{kvp.Key}={kvp.Value.S}{kvp.Value.N}";
                }
            }

            if (ex.InnerException != null)
            {
                pending.Push(ex.InnerException);
            }
        }
    }

    [Fact]
    public void Sensitive_DictionaryValueThatDoesNotParse_FailureHasNoStoredValue()
    {
        var type = Entity("Guarded");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "g1" },
            ["counts"] = new() { M = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["k"] = new() { N = Marker } } },
        };

        Action read = () => ReadStream(type, image);

        var thrown = read.Should().Throw<Exception>().Which;
        ChainText(thrown).Where(t => t.Contains(Marker, StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public void Sensitive_JsonBlobThatDoesNotDeserialize_FailureHasNoStoredValue()
    {
        var type = Entity("Guarded");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "g1" },
            ["meta"] = new() { S = "{\"A\":\"" + Marker + "\",\"B\":\"" + Marker + "\"}" },
        };

        Action read = () => ReadStreamWith(type, image, JsonOptions());

        var thrown = read.Should().Throw<Exception>().Which;
        ChainText(thrown).Where(t => t.Contains(Marker, StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public void Sensitive_ListOfNestedEntitiesThatDoesNotParse_FailureHasNoStoredValue()
    {
        var type = Entity("Guarded");
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "g1" },
            ["tags"] = new()
            {
                L = new List<DynamoDBEvent.AttributeValue>
                {
                    new() { M = new Dictionary<string, DynamoDBEvent.AttributeValue> { ["label"] = new() { S = Marker }, ["weight"] = new() { N = Marker } } },
                },
            },
        };

        Action read = () => ReadStream(type, image);

        var thrown = read.Should().Throw<Exception>().Which;
        ChainText(thrown).Where(t => t.Contains(Marker, StringComparison.Ordinal)).Should().BeEmpty();
    }
}

/// <summary>
/// GitHub issue #341: what the stream mapper still reports with DYNDB131 after the SDK-backed shapes are read, and the
/// reasons that name what to do instead.
/// </summary>
[Trait("Category", "Unit")]
public class StreamConversionRemainingUnsupportedTests
{
    [Fact]
    public void GeoLocation_WithTheGeospatialPackage_IsReadWithTheCodeOfTheEntityMapper()
    {
        var entity = new Oproto.FluentDynamoDb.SourceGenerator.Models.EntityModel
        {
            ClassName = "GeoEntity",
            Namespace = "TestNamespace",
            TableName = "geo",
            GenerateStreamConversion = true,
            HasGeospatialPackage = true,
            Properties = new[]
            {
                new Oproto.FluentDynamoDb.SourceGenerator.Models.PropertyModel { PropertyName = "Id", AttributeName = "pk", PropertyType = "string", IsPartitionKey = true },
                new Oproto.FluentDynamoDb.SourceGenerator.Models.PropertyModel { PropertyName = "Probe", AttributeName = "probe", PropertyType = "GeoLocation" },
            },
        };
        var diagnostics = new List<Diagnostic>();

        var result = Oproto.FluentDynamoDb.SourceGenerator.Generators.StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);

        diagnostics.Should().BeEmpty();
        result.Should().Contain("GeoHashExtensions.FromGeoHash").And.Contain("entity.Probe = new Oproto.FluentDynamoDb.Geospatial.GeoLocation(");
        result.Should().Contain("using Oproto.FluentDynamoDb.Geospatial.GeoHash;");
    }

    [Fact]
    public void BlobStorage_IsStillReported_WithAReasonThatNamesTheBlobProvider()
    {
        var entity = new Oproto.FluentDynamoDb.SourceGenerator.Models.EntityModel
        {
            ClassName = "BlobEntity",
            Namespace = "TestNamespace",
            TableName = "blobs",
            GenerateStreamConversion = true,
            Properties = new[]
            {
                new Oproto.FluentDynamoDb.SourceGenerator.Models.PropertyModel { PropertyName = "Id", AttributeName = "pk", PropertyType = "string", IsPartitionKey = true },
                new Oproto.FluentDynamoDb.SourceGenerator.Models.PropertyModel
                {
                    PropertyName = "Probe", AttributeName = "probe", PropertyType = "BlobData<string>",
                    ComplexType = new Oproto.FluentDynamoDb.SourceGenerator.Models.ComplexTypeInfo { IsBlobStorage = true },
                },
            },
        };
        var diagnostics = new List<Diagnostic>();

        var result = Oproto.FluentDynamoDb.SourceGenerator.Generators.StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);

        var diagnostic = diagnostics.Should().ContainSingle().Which;
        diagnostic.Id.Should().Be("DYNDB131");
        diagnostic.GetMessage().Should().Contain("'Probe'").And.Contain("blob provider").And.Contain("FromDynamoDbAsync");
        result.Should().Contain("// Probe is not read by the stream mapper").And.NotContain("entity.Probe =");
    }
}
