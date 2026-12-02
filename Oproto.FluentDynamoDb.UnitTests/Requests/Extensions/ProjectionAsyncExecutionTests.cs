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

    [Fact(Skip = "Fails on the base: ToListAsync<T> replaces DynamoDbOperationContext.Current without the context id. Un-skipped by the executor commit.")]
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
    /// Probe for #276. The entity terminal replaces <see cref="DynamoDbOperationContext.Current"/> in the same way as the
    /// projection terminal did, so a decrypt in the entity mapper may see a null context id. The test records
    /// the outcome and does not change the entity terminal.
    /// </summary>
    [Fact(Skip = "#276: entity terminals drop EncryptionContextId (confirmed by this probe, not fixed in #264 stage 3a)")]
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

        public static string ProjectionExpression => "pk, kind";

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

        public static string ProjectionExpression => "pk, kind";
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
