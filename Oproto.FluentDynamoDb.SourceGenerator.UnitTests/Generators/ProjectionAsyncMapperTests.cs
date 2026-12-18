using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Providers.Encryption;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The async mapper the generator emits for projections with encrypted and blob storage properties
/// (projection stage 3a). The generated entity and projections are compiled through the real generator, read
/// through <c>FromDynamoDbAsync</c> with a fake <see cref="IFieldEncryptor"/> and an in-memory blob provider,
/// and compared with the entity read.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2072:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class ProjectionAsyncMapperTests
{
    private const string Plaintext = "hush";
    private static readonly byte[] Thumb = { 1, 2, 3 };
    private static readonly byte[] Big = { 9, 9 };

    private static string Source(string ns, string tableAttribute = "[DynamoDbTable(\"io\")]") => $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace {ns}
{{
    public class Payload {{ public string Text {{ get; set; }} = """"; }}
    {tableAttribute}
    public partial class Item
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
        [DynamoDbAttribute(""count"")] public int Count {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""secret"")] public string? Secret {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""age"")] public int? Age {{ get; set; }}
        [BlobStorage][DynamoDbAttribute(""thumb"")] public BlobData<byte[]>? Thumb {{ get; set; }}
        [BlobStorage(LazyLoad = true)][DynamoDbAttribute(""big"")] public BlobData<byte[]>? Big {{ get; set; }}
        [BlobStorage][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
    }}
    [DynamoDbProjection(typeof(Item))]
    public partial class FullView
    {{
        [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
        [DynamoDbAttribute(""secret"")] public string? Secret {{ get; set; }}
        [DynamoDbAttribute(""age"")] public int? Age {{ get; set; }}
        [DynamoDbAttribute(""thumb"")] public BlobData<byte[]>? Thumb {{ get; set; }}
        [DynamoDbAttribute(""big"")] public BlobData<byte[]>? Big {{ get; set; }}
        [DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
    }}
    [DynamoDbProjection(typeof(Item))]
    public partial class NoPkView
    {{
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
        [DynamoDbAttribute(""secret"")] public string? Secret {{ get; set; }}
    }}
    [DynamoDbProjection(typeof(Item))]
    public partial class GuardView
    {{
        [DynamoDbAttribute(""count"")] public int Count {{ get; set; }}
        [DynamoDbAttribute(""secret"")] public string? Secret {{ get; set; }}
    }}
    [DynamoDbProjection(typeof(Item))]
    public partial class PlainView
    {{
        [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
    }}
}}";

    private static readonly Lazy<(CompiledSample Sample, string Ns)> Shared = new(() =>
    {
        var ns = NextNamespace("Async");
        return (CompileTypes(Source(ns), $"{ns}.Item", $"{ns}.FullView", withSystemTextJson: true, withS3: true), ns);
    });

    private static Type TypeOf(string name) => Shared.Value.Sample.Assembly.GetType($"{Shared.Value.Ns}.{name}", throwOnError: true)!;

    private static Dictionary<string, AttributeValue> StoredItem(FakeFieldEncryptor encryptor)
    {
        return new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["name"] = new AttributeValue { S = "n1" },
            ["count"] = new AttributeValue { N = "5" },
            ["secret"] = new AttributeValue { B = new MemoryStream(encryptor.Protect(Plaintext)) },
            ["age"] = new AttributeValue { B = new MemoryStream(encryptor.Protect("42")) },
            ["thumb"] = new AttributeValue { S = "k-thumb" },
            ["big"] = new AttributeValue { S = "k-big" },
            ["body"] = new AttributeValue { S = "k-body" },
        };
    }

    private static (FluentDynamoDbOptions Options, FakeFieldEncryptor Encryptor, DictionaryBlobProvider Blobs) FullOptions()
    {
        var encryptor = new FakeFieldEncryptor();
        var blobs = new DictionaryBlobProvider();
        blobs.Data["k-thumb"] = Thumb;
        blobs.Data["k-big"] = Big;
        blobs.Data["k-body"] = Encoding.UTF8.GetBytes("{\"Text\":\"hello\"}");
        var options = new FluentDynamoDbOptions()
            .WithEncryption(encryptor)
            .WithBlobStorage(blobs)
            .WithJsonSerializer(new TextJsonBlobSerializer());
        return (options, encryptor, blobs);
    }

    [Fact]
    public async Task EncryptedProperties_ReadLikeTheEntity_WithTheSourcePropertyNameAndNoEntityId()
    {
        DynamoDbOperationContext.Clear();
        var (options, encryptor, _) = FullOptions();
        var item = StoredItem(encryptor);

        var entity = await ReadEntityAsync(TypeOf("Item"), item, options);
        encryptor.Decrypts.Clear();
        var view = await ReadProjectionAsync(TypeOf("FullView"), item, options);

        Get(view, "Secret").Should().Be(Plaintext).And.Be(Get(entity, "Secret"));
        Get(view, "Age").Should().Be(42).And.Be(Get(entity, "Age"));
        Get(view, "Pk").Should().Be("p1");
        Get(view, "Name").Should().Be("n1");
        encryptor.Decrypts.Select(d => d.FieldName).Should().BeEquivalentTo(new[] { "Secret", "Age" });
        encryptor.Decrypts.Should().OnlyContain(d => d.Context.EntityId == null);
    }

    [Fact]
    public async Task EncryptedProperty_ReadsWithoutThePartitionKey()
    {
        var (options, encryptor, _) = FullOptions();

        var view = await ReadProjectionAsync(TypeOf("NoPkView"), StoredItem(encryptor), options);

        Get(view, "Secret").Should().Be(Plaintext);
        encryptor.Decrypts.Should().ContainSingle().Which.Context.EntityId.Should().BeNull();
    }

    [Fact]
    public async Task EncryptedProperty_ReceivesTheAmbientEncryptionContextId()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        var (options, encryptor, _) = FullOptions();

        await ReadProjectionAsync(TypeOf("NoPkView"), StoredItem(encryptor), options);

        encryptor.Decrypts.Should().ContainSingle().Which.Context.ContextId.Should().Be("tenant-a");
        DynamoDbOperationContext.Clear();
    }

    [Fact]
    public async Task EagerBlob_IsLoaded_AndLazyBlobStaysLazyUntilLoadAsync()
    {
        var (options, encryptor, blobs) = FullOptions();
        var item = StoredItem(encryptor);

        var entity = await ReadEntityAsync(TypeOf("Item"), item, options);
        blobs.Retrieved.Clear();
        var view = await ReadProjectionAsync(TypeOf("FullView"), item, options);

        var thumb = (BlobData<byte[]>)Get(view, "Thumb")!;
        thumb.IsLoaded.Should().BeTrue("the source property is not lazy");
        thumb.Value.Should().Equal(Thumb).And.Equal(((BlobData<byte[]>)Get(entity, "Thumb")!).Value);
        var big = (BlobData<byte[]>)Get(view, "Big")!;
        big.IsLoaded.Should().BeFalse("LazyLoad = true on the source property");
        big.ReferenceKey.Should().Be("k-big");
        blobs.Retrieved.Should().NotContain("k-big");

        await big.LoadAsync();

        big.IsLoaded.Should().BeTrue();
        big.Value.Should().Equal(Big);
    }

    [Fact]
    public async Task JsonBlob_IsDeserializedWithTheOptionsSerializer()
    {
        var (_, encryptor, blobs) = FullOptions();
        var serializer = new TextJsonBlobSerializer();
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor).WithBlobStorage(blobs).WithJsonSerializer(serializer);

        var view = await ReadProjectionAsync(TypeOf("FullView"), StoredItem(encryptor), options);

        var body = Get(view, "Body")!;
        var value = body.GetType().GetProperty("Value")!.GetValue(body);
        Get(value!, "Text").Should().Be("hello");
        serializer.Calls.Should().Be(1, "the serializer comes from the options");
    }

    [Fact]
    public async Task MixedProjection_ReadsPlainAndEncryptedProperties()
    {
        var (options, encryptor, _) = FullOptions();

        var view = await ReadProjectionAsync(TypeOf("NoPkView"), StoredItem(encryptor), options);

        Get(view, "Name").Should().Be("n1");
        Get(view, "Secret").Should().Be(Plaintext);
    }

    [Fact]
    public async Task EncryptedProperty_WithoutAFieldEncryptor_ThrowsInvalidOperationException()
    {
        var (_, encryptor, _) = FullOptions();
        var options = new FluentDynamoDbOptions();

        var act = () => ReadProjectionAsync(TypeOf("NoPkView"), StoredItem(encryptor), options);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("IFieldEncryptor");
    }

    [Fact]
    public async Task BlobProperty_WithoutABlobProvider_ThrowsInvalidOperationException()
    {
        var (_, encryptor, _) = FullOptions();
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor).WithJsonSerializer(new TextJsonBlobSerializer());

        var act = () => ReadProjectionAsync(TypeOf("FullView"), StoredItem(encryptor), options);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task NullOptions_AreReplacedByDefaultOptions_SoAnEncryptedValueFailsClosed()
    {
        var (_, encryptor, _) = FullOptions();

        var act = () => ReadProjectionAsync(TypeOf("NoPkView"), StoredItem(encryptor), options: null);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task CancellationToken_ReachesTheEncryptorAndTheBlobProvider()
    {
        var (options, encryptor, blobs) = FullOptions();
        using var cts = new CancellationTokenSource();

        await ReadProjectionAsync(TypeOf("FullView"), StoredItem(encryptor), options, cts.Token);

        encryptor.Decrypts.Should().OnlyContain(d => d.Token == cts.Token);
        blobs.Tokens.Should().NotBeEmpty().And.OnlyContain(t => t == cts.Token);
    }

    [Fact]
    public async Task CancelledToken_FaultsTheMapperWithAnOperationCanceledExceptionInTheChain()
    {
        var (options, encryptor, _) = FullOptions();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Exception? caught = null;
        try { await ReadProjectionAsync(TypeOf("NoPkView"), StoredItem(encryptor), options, cts.Token); }
        catch (Exception ex) { caught = ex; }

        // The shared emitter wraps a decrypt failure, as it does for entities. The cancellation stays in the chain.
        caught.Should().NotBeNull();
        Chain(caught!).Should().Contain(e => e is OperationCanceledException);
    }

    [Fact]
    public async Task RequiredAttributeGuard_FiresInTheAsyncMapper()
    {
        var (options, encryptor, _) = FullOptions();
        var item = StoredItem(encryptor);
        item.Remove("count");

        var act = () => ReadProjectionAsync(TypeOf("GuardView"), item, options);

        (await act.Should().ThrowAsync<DynamoDbMappingException>()).Which.Message.Should().Contain("count");
    }

    [Fact]
    public async Task DiscriminatedIoProjection_ValidatesTheDiscriminatorInTheAsyncMapper()
    {
        var ns = NextNamespace("AsyncDisc");
        var source = Source(ns, "[DynamoDbTable(\"io\", DiscriminatorProperty = \"entity_type\", DiscriminatorValue = \"ORDER\")]");
        var sample = CompileTypes(source, $"{ns}.Item", $"{ns}.NoPkView", withSystemTextJson: true, withS3: true);
        var (options, encryptor, _) = FullOptions();
        var matching = StoredItem(encryptor);
        matching["entity_type"] = new AttributeValue { S = "ORDER" };
        var other = StoredItem(encryptor);
        other["entity_type"] = new AttributeValue { S = "CUSTOMER" };

        var view = await ReadProjectionAsync(sample.ProjectionType, matching, options);
        Exception? caught = null;
        try { await ReadProjectionAsync(sample.ProjectionType, other, options); }
        catch (Exception ex) { caught = ex; }

        Get(view, "Secret").Should().Be(Plaintext);
        caught.Should().NotBeNull();
        Chain(caught!).Should().Contain(e => e is DiscriminatorMismatchException);
    }

    [Fact]
    public async Task TypeParameterMismatch_IsRejected()
    {
        var (options, encryptor, _) = FullOptions();
        var method = AsyncMapper(TypeOf("NoPkView")).MakeGenericMethod(TypeOf("PlainView"));

        var act = async () => await AwaitResult(method.Invoke(null, new object?[] { StoredItem(encryptor), options, CancellationToken.None })!);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void SyncMapper_OfAnIoProjection_StillThrowsNotSupportedExceptionNamingTheAsyncMapper()
    {
        var method = TypeOf("FullView").GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod).MakeGenericMethod(TypeOf("FullView"));

        var act = () => method.Invoke(null, new object?[] { new Dictionary<string, AttributeValue>(), null });

        act.Should().Throw<TargetInvocationException>().Which.InnerException.Should().BeOfType<NotSupportedException>()
            .Which.Message.Should().Contain("FromDynamoDbAsync");
    }

    [Fact]
    public void PlainProjection_HasNoAsyncMapperOverride()
    {
        TypeOf("PlainView").GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Should().NotContain(m => m.Name == "FromDynamoDbAsync");
        var (generated, _) = Generate(Source(Shared.Value.Ns), withSystemTextJson: true, withS3: true);
        generated.Single(g => g.Contains("class PlainView")).Should().NotContain("FromDynamoDbAsync");
    }

    [Fact]
    public void IoProjection_GeneratesTheOverrideWithOptionsAndNoBlobProviderGuard()
    {
        var (generated, _) = Generate(Source(Shared.Value.Ns), withSystemTextJson: true, withS3: true);

        var text = generated.Single(g => g.Contains("class NoPkView"));

        text.Should().Contain("public static async Task<TSelf> FromDynamoDbAsync<TSelf>(Dictionary<string, AttributeValue> item, global::Oproto.FluentDynamoDb.FluentDynamoDbOptions? options, CancellationToken cancellationToken)");
        text.Should().Contain("options ??= new global::Oproto.FluentDynamoDb.FluentDynamoDbOptions();");
        text.Should().NotContain("Blob provider is required");
        text.Should().NotContain("ProjectionMappingFailed", "the async mapper has no wrapper of its own, the Query executor wraps failures once");
    }

    private static MethodInfo AsyncMapper(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters().Length == 3
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>));

    private static Task<object> ReadProjectionAsync(
        Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options, CancellationToken token = default)
        => AwaitResult(AsyncMapper(type).MakeGenericMethod(type).Invoke(null, new object?[] { item, options, token })!);

    private static Task<object> ReadEntityAsync(
        Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return AwaitResult(method.Invoke(null, new object?[] { item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None })!);
    }

    private static async Task<object> AwaitResult(object task)
    {
        await (Task)task;
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    private static IEnumerable<Exception> Chain(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException!)
        {
            yield return e;
            if (e.InnerException == null) yield break;
        }
    }

    private sealed class FakeFieldEncryptor : IFieldEncryptor
    {
        public List<(string FieldName, FieldEncryptionContext Context, CancellationToken Token)> Decrypts { get; } = new();

        public byte[] Protect(string plaintext) => Encoding.UTF8.GetBytes(plaintext).Select(b => (byte)(b ^ 0x5A)).ToArray();

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        {
            Decrypts.Add((fieldName, context, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
        }
    }

    private sealed class DictionaryBlobProvider : IBlobStorageProvider
    {
        public Dictionary<string, byte[]> Data { get; } = new();
        public List<string> Retrieved { get; } = new();
        public List<CancellationToken> Tokens { get; } = new();

        public Task<string> StoreAsync(Stream data, string? suggestedKey = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<string> StoreAsync(Stream data, BlobStoreOptions options, string? suggestedKey = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<Stream> RetrieveAsync(string referenceKey, CancellationToken cancellationToken = default)
        {
            Retrieved.Add(referenceKey);
            Tokens.Add(cancellationToken);
            return Task.FromResult<Stream>(new MemoryStream(Data[referenceKey]));
        }

        public Task DeleteAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> ExistsAsync(string referenceKey, CancellationToken cancellationToken = default)
            => Task.FromResult(Data.ContainsKey(referenceKey));
    }

    private sealed class TextJsonBlobSerializer : IJsonBlobSerializer
    {
        public int Calls { get; private set; }

        public string Serialize<T>(T value) => JsonSerializer.Serialize(value);

        public T? Deserialize<T>(string json)
        {
            Calls++;
            return JsonSerializer.Deserialize<T>(json);
        }
    }
}
