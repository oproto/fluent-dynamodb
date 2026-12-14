using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.Requests;
namespace Oproto.FluentDynamoDb.UnitTests.Requests.Extensions;

/// <summary>
/// Executor tests for the projection Query terminals. They prove that the ambient
/// <see cref="DynamoDbOperationContext.EncryptionContextId"/> set before the terminal call reaches the
/// mapper on every projection terminal (projection stage 3a).
/// </summary>
[Collection("OperationContext")]
public class ProjectionAsyncExecutionTests
{
    private const string ContextId = "tenant-a";

    private static IAmazonDynamoDB ClientReturning(params Dictionary<string, AttributeValue>[] items)
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(new QueryResponse { Items = items.ToList(), Count = items.Length, ScannedCount = items.Length });
        return client;
    }

    private static Dictionary<string, AttributeValue> Item(string pk = "p1") => new()
    {
        ["pk"] = new AttributeValue { S = pk },
        ["kind"] = new AttributeValue { S = "probe" },
    };

    private static QueryRequestBuilder<TEntity> BuilderFor<TEntity>(IAmazonDynamoDB client, FluentDynamoDbOptions? options = null)
        where TEntity : class, IReadOnlyEntity
        => new QueryRequestBuilder<TEntity>(client, options)
            .ForTable("t")
            .SetConditionExpression("pk = :pk");

    [Fact]
    public async Task ToListAsync_OfProjection_DeliversAmbientEncryptionContextIdToTheMapper()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
        var builder = BuilderFor<ProbeProjection>(ClientReturning(Item()));

        var result = await builder.ToListAsync();

        result.Should().ContainSingle().Which.SeenContextId.Should().Be(ContextId);
    }

    [Fact]
    public async Task ToListAsync_OfEntityAndProjection_DeliversAmbientEncryptionContextIdToTheMapper()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
        var builder = BuilderFor<ProbeEntity>(ClientReturning(Item()));

        var result = await builder.ToListAsync<ProbeEntity, ProbeProjection>();

        result.Should().ContainSingle().Which.SeenContextId.Should().Be(ContextId);
    }

    [Fact]
    public async Task ToDiscriminatedListAsync_DeliversAmbientEncryptionContextIdToTheMapper()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
        var builder = BuilderFor<ProbeEntity>(ClientReturning(Item()));

        var result = await builder.ToDiscriminatedListAsync<ProbeEntity, ProbeDiscriminatedProjection>();

        result.Should().ContainSingle().Which.SeenContextId.Should().Be(ContextId);
    }

    /// <summary>
    /// The entity terminal carries the ambient context id into the context data it assigns, like the projection
    /// terminal does (#276), so the entity mapper's decrypt sees it.
    /// </summary>
    [Fact]
    public async Task EntityToListAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
        var encryptor = new RecordingEncryptor();
        var registry = new Oproto.FluentDynamoDb.Hydration.DefaultEntityHydratorRegistry();
        registry.RegisterEncryptionOnlyTestEntityHydrator();
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor).WithHydratorRegistry(registry);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        };
        var builder = new QueryRequestBuilder<EncryptionOnlyTestEntity>(ClientReturning(item), options)
            .ForTable("t")
            .SetConditionExpression("pk = :pk");

        await builder.ToListAsync();

        encryptor.Calls.Should().ContainSingle();
        encryptor.Calls[0].Context.ContextId.Should().Be(ContextId);
    }

    public enum Terminal { ListOfProjection, ListOfEntityAndProjection, Discriminated }

    private static async Task<(List<AsyncProbe> Results, Func<QueryOperationResponse?> Response)> RunAsync(
        Terminal terminal, IAmazonDynamoDB client, FluentDynamoDbOptions? options, CancellationToken ct = default)
    {
        switch (terminal)
        {
            case Terminal.ListOfProjection:
            {
                var builder = BuilderFor<AsyncProbe>(client, options);
                var results = await builder.ToListAsync(ct);
                return (results, () => builder.Response);
            }
            case Terminal.ListOfEntityAndProjection:
            {
                var builder = BuilderFor<ProbeEntity>(client, options);
                var results = await builder.ToListAsync<ProbeEntity, AsyncProbe>(ct);
                return (results, () => builder.Response);
            }
            default:
            {
                var builder = BuilderFor<ProbeEntity>(client, options);
                var results = await builder.ToDiscriminatedListAsync<ProbeEntity, AsyncProbe>(ct);
                return (results, () => builder.Response);
            }
        }
    }

    [Theory]
    [InlineData(Terminal.ListOfProjection)]
    [InlineData(Terminal.ListOfEntityAndProjection)]
    [InlineData(Terminal.Discriminated)]
    public async Task Terminals_MapEachItemOnce_InResponseOrder_WithTheTableOptionsAndTheToken(Terminal terminal)
    {
        DynamoDbOperationContext.Clear();
        AsyncProbe.Calls = 0;
        var options = new FluentDynamoDbOptions();
        using var cts = new CancellationTokenSource();
        var client = ClientReturning(Item("a"), Item("b"), Item("c"));

        var (results, _) = await RunAsync(terminal, client, options, cts.Token);

        results.Select(r => r.Pk).Should().Equal("a", "b", "c");
        results.Select(r => r.Order).Should().Equal(1, 2, 3);
        AsyncProbe.Calls.Should().Be(3);
        results.Should().OnlyContain(r => ReferenceEquals(r.Options, options) && r.Token == cts.Token);
        await client.Received(1).QueryAsync(Arg.Any<QueryRequest>(), cts.Token);
    }

    [Theory]
    [InlineData(Terminal.ListOfProjection)]
    [InlineData(Terminal.ListOfEntityAndProjection)]
    [InlineData(Terminal.Discriminated)]
    public async Task Terminals_DoNotWrapOperationCanceledException(Terminal terminal)
    {
        DynamoDbOperationContext.Clear();
        var client = ClientReturning(Item("cancel"));

        var act = () => RunAsync(terminal, client, new FluentDynamoDbOptions());

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(Terminal.ListOfProjection)]
    [InlineData(Terminal.ListOfEntityAndProjection)]
    [InlineData(Terminal.Discriminated)]
    public async Task Terminals_WrapOtherMapperFailures_InADynamoDbMappingException(Terminal terminal)
    {
        DynamoDbOperationContext.Clear();
        var client = ClientReturning(Item("bad"));

        var act = () => RunAsync(terminal, client, new FluentDynamoDbOptions());

        var error = (await act.Should().ThrowAsync<Mapping.DynamoDbMappingException>()).Which;
        error.Message.Should().Be("Failed to execute Query operation and map to AsyncProbe. Error: boom");
        error.InnerException.Should().BeOfType<InvalidOperationException>();
    }

    [Theory]
    [InlineData(Terminal.ListOfProjection)]
    [InlineData(Terminal.ListOfEntityAndProjection)]
    [InlineData(Terminal.Discriminated)]
    public async Task Terminals_FillTheBuilderResponseAndTheOperationContext(Terminal terminal)
    {
        DynamoDbOperationContext.Clear();
        var client = ClientReturning(Item("a"), Item("b"));

        var (results, response) = await RunAsync(terminal, client, new FluentDynamoDbOptions());

        response().Should().NotBeNull();
        response()!.ResultCount.Should().Be(2);
        // The mapper runs inside the terminal after the context is completed, so it can observe it there.
        var context = results[0].SeenContext;
        context.Should().NotBeNull();
        context!.OperationType.Should().Be("Query");
        context.TableName.Should().Be("t");
        context.ItemCount.Should().Be(2);
        context.RawItems.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(Terminal.ListOfProjection)]
    [InlineData(Terminal.ListOfEntityAndProjection)]
    [InlineData(Terminal.Discriminated)]
    public async Task Terminals_DeliverTheAmbientEncryptionContextIdToTheMapper(Terminal terminal)
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
        var client = ClientReturning(Item("a"));

        var (results, _) = await RunAsync(terminal, client, new FluentDynamoDbOptions());

        results.Should().ContainSingle().Which.SeenContextId.Should().Be(ContextId);
    }

    [Fact]
    public async Task ToDiscriminatedListAsync_SkipsItemsWithADifferentDiscriminatorValue()
    {
        DynamoDbOperationContext.Clear();
        AsyncProbe.Calls = 0;
        var other = Item("other");
        other["kind"] = new AttributeValue { S = "something-else" };
        var missing = Item("missing");
        missing.Remove("kind");
        var client = ClientReturning(Item("a"), other, missing, Item("b"));

        var (results, _) = await RunAsync(Terminal.Discriminated, client, new FluentDynamoDbOptions());

        results.Select(r => r.Pk).Should().Equal("a", "b");
        AsyncProbe.Calls.Should().Be(2);
    }

    [Theory]
    [InlineData(Terminal.ListOfProjection)]
    [InlineData(Terminal.ListOfEntityAndProjection)]
    public async Task GeneratedEncryptedProjection_DecryptsWithTheOptionsEncryptor_AndTheAmbientContextId(Terminal terminal)
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
        var encryptor = new RecordingEncryptor();
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        };
        var client = ClientReturning(item);

        List<EncryptedProbeView> results;
        if (terminal == Terminal.ListOfProjection)
        {
            results = await BuilderFor<EncryptedProbeView>(client, options).ToListAsync();
        }
        else
        {
            results = await BuilderFor<EncryptionOnlyTestEntity>(client, options).ToListAsync<EncryptionOnlyTestEntity, EncryptedProbeView>();
        }

        results.Should().ContainSingle().Which.SocialSecurityNumber.Should().Be("plain");
        encryptor.Calls.Should().ContainSingle();
        encryptor.Calls[0].FieldName.Should().Be("SocialSecurityNumber");
        encryptor.Calls[0].Context.ContextId.Should().Be(ContextId);
        encryptor.Calls[0].Context.EntityId.Should().BeNull();
    }

    [Fact]
    public async Task BlobProjection_LoadsFromTheOptionsProvider_AndLazyBlobStaysLazy()
    {
        DynamoDbOperationContext.Clear();
        var provider = Substitute.For<Providers.BlobStorage.IBlobStorageProvider>();
        provider.RetrieveAsync("k-eager", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(new byte[] { 7 })));
        provider.RetrieveAsync("k-lazy", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(new byte[] { 8 })));
        var options = new FluentDynamoDbOptions().WithBlobStorage(provider);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["eager"] = new AttributeValue { S = "k-eager" },
            ["lazy"] = new AttributeValue { S = "k-lazy" },
        };

        var results = await BuilderFor<BlobProbe>(ClientReturning(item), options).ToListAsync();

        var view = results.Should().ContainSingle().Subject;
        view.Eager!.IsLoaded.Should().BeTrue();
        view.Eager.Value.Should().Equal(7);
        view.Lazy!.IsLoaded.Should().BeFalse();
        await provider.DidNotReceive().RetrieveAsync("k-lazy", Arg.Any<CancellationToken>());
        await view.Lazy.LoadAsync();
        view.Lazy.Value.Should().Equal(8);
    }

    [Fact]
    public async Task NonIoProjection_NeverTouchesTheEncryptorOrTheBlobProvider()
    {
        DynamoDbOperationContext.Clear();
        var encryptor = Substitute.For<IFieldEncryptor>();
        var provider = Substitute.For<Providers.BlobStorage.IBlobStorageProvider>();
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor).WithBlobStorage(provider);

        var results = await BuilderFor<TestProjection>(ClientReturning(Item("a")), options).ToListAsync();

        results.Should().ContainSingle().Which.Id.Should().Be("a");
        encryptor.ReceivedCalls().Should().BeEmpty();
        provider.ReceivedCalls().Should().BeEmpty();
    }

    private sealed class RecordingEncryptor : IFieldEncryptor
    {
        public List<(string FieldName, FieldEncryptionContext Context)> Calls { get; } = new();

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(plaintext);

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        {
            Calls.Add((fieldName, context));
            return Task.FromResult(System.Text.Encoding.UTF8.GetBytes("plain"));
        }
    }

    /// <summary>
    /// Hand-written projection whose mapper records the ambient context id the way a generated decrypt reads it.
    /// </summary>
    internal class ProbeProjection : IReadOnlyEntity, IProjectionModel<ProbeProjection>
    {
        public string? SeenContextId { get; set; }

        public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "kind" };

        public static ProbeProjection FromDynamoDb(Dictionary<string, AttributeValue> item)
            => new() { SeenContextId = DynamoDbOperationContext.EncryptionContextId };

        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity
            => (TSelf)(object)FromDynamoDb(item);

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;

        public static Metadata.EntityMetadata GetEntityMetadata() => ProbeEntity.GetEntityMetadata();
    }

    internal class ProbeDiscriminatedProjection : IReadOnlyEntity, IDiscriminatedProjection<ProbeDiscriminatedProjection>
    {
        public string? SeenContextId { get; set; }

        public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "kind" };
        public static string? DiscriminatorProperty => "kind";
        public static string? DiscriminatorValue => "probe";

        public static ProbeDiscriminatedProjection FromDynamoDb(Dictionary<string, AttributeValue> item)
            => new() { SeenContextId = DynamoDbOperationContext.EncryptionContextId };

        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity
            => (TSelf)(object)FromDynamoDb(item);

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;

        public static Metadata.EntityMetadata GetEntityMetadata() => ProbeEntity.GetEntityMetadata();
    }

    /// <summary>
    /// Projection with a real <c>FromDynamoDbAsync</c> override that records how the executor called it.
    /// It is discriminated so that every terminal accepts it.
    /// </summary>
    internal class AsyncProbe : IReadOnlyEntity, IDiscriminatedProjection<AsyncProbe>
    {
        public static int Calls;
        /// <summary>When set, an item with pk "pause" completes <see cref="PauseReached"/> and waits for this gate.</summary>
        public static TaskCompletionSource? PauseGate;
        public static TaskCompletionSource? PauseReached;
        public string Pk { get; set; } = string.Empty;
        public int Order { get; set; }
        public FluentDynamoDbOptions? Options { get; set; }
        public CancellationToken Token { get; set; }
        public string? SeenContextId { get; set; }
        public OperationContextData? SeenContext { get; set; }

        public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "kind" };
        public static string? DiscriminatorProperty => "kind";
        public static string? DiscriminatorValue => "probe";

        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity
            => throw new NotSupportedException("Use FromDynamoDbAsync");

        public static async Task<TSelf> FromDynamoDbAsync<TSelf>(
            Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options, CancellationToken cancellationToken)
            where TSelf : IReadOnlyEntity
        {
            await Task.Yield();
            var pk = item["pk"].S;
            if (pk == "cancel") throw new OperationCanceledException();
            if (pk == "bad") throw new InvalidOperationException("boom");
            if (pk == "pause" && PauseGate != null)
            {
                PauseReached?.TrySetResult();
                await PauseGate.Task.ConfigureAwait(false);
            }
            return (TSelf)(object)new AsyncProbe
            {
                Pk = pk,
                Order = Interlocked.Increment(ref Calls),
                Options = options,
                Token = cancellationToken,
                SeenContextId = DynamoDbOperationContext.EncryptionContextId,
                SeenContext = DynamoDbOperationContext.Current,
            };
        }

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;

        public static Metadata.EntityMetadata GetEntityMetadata() => ProbeEntity.GetEntityMetadata();
    }

    /// <summary>
    /// Projection whose async mapper loads blobs the way the generated mapper does: through the provider of the options.
    /// </summary>
    internal class BlobProbe : IReadOnlyEntity, IProjectionModel<BlobProbe>
    {
        public string Pk { get; set; } = string.Empty;
        public Providers.BlobStorage.BlobData<byte[]>? Eager { get; set; }
        public Providers.BlobStorage.BlobData<byte[]>? Lazy { get; set; }

        public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "eager", "lazy" };

        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity
            => throw new NotSupportedException("Use FromDynamoDbAsync");

        public static async Task<TSelf> FromDynamoDbAsync<TSelf>(
            Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options, CancellationToken cancellationToken)
            where TSelf : IReadOnlyEntity
        {
            options ??= new FluentDynamoDbOptions();
            var provider = options.GetBlobProvider(null);
            var view = new BlobProbe { Pk = item["pk"].S };
            Func<Stream, CancellationToken, Task<byte[]>> deserializer = async (stream, ct) =>
            {
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct).ConfigureAwait(false);
                return buffer.ToArray();
            };
            view.Eager = Providers.BlobStorage.BlobDataOperations.CreateFromReferenceKey<byte[]>(item["eager"].S, provider, deserializer);
            await view.Eager.LoadAsync(cancellationToken).ConfigureAwait(false);
            view.Lazy = Providers.BlobStorage.BlobDataOperations.CreateFromReferenceKey<byte[]>(item["lazy"].S, provider, deserializer);
            return (TSelf)(object)view;
        }

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;

        public static Metadata.EntityMetadata GetEntityMetadata() => ProbeEntity.GetEntityMetadata();
    }

    internal class ProbeEntity : IReadOnlyEntity
    {
        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity
            => (TSelf)(object)new ProbeEntity();

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;

        public static Metadata.EntityMetadata GetEntityMetadata() => new()
        {
            TableName = "t",
            PartitionKeyAttributeName = "pk",
            PartitionKeyAttributeType = "S",
            Properties = Array.Empty<Metadata.PropertyMetadata>(),
            Indexes = Array.Empty<Metadata.IndexMetadata>(),
            Relationships = Array.Empty<Metadata.RelationshipMetadata>(),
        };
    }
}

/// <summary>
/// Generated projection with an encrypted property. The generator emits its async mapper, which the
/// Query terminals call through <c>FromDynamoDbAsync</c>.
/// </summary>
[DynamoDbProjection(typeof(EncryptionOnlyTestEntity))]
public partial class EncryptedProbeView
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("ssn")]
    public string? SocialSecurityNumber { get; set; }
}
