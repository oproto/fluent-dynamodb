using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof of GitHub issues #267 and #268: a projection with encrypted, blob and JSON blob
/// properties reads through the typed query path (the async mapper) exactly what the entity wrote.
/// Runs against DynamoDB Local. The encryptor and the blob provider are in memory, no AWS call is made.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class ProjectionIoE2eTests : ProjectionE2eTestBase
{
    private const string SecretText = "123-45-6789";
    private static readonly byte[] DocumentBytes = { 1, 2, 3, 4 };
    private static readonly byte[] LargeBytes = { 9, 8, 7 };

    public ProjectionIoE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    protected override async Task CreateAndSeedAsync()
    {
        await ProjectionE2eIoTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        DynamoDbOperationContext.Clear();
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        await base.DisposeAsync();
    }

    private ProjectionE2eIoTable TableWith(FluentDynamoDbOptions options) => new(DynamoDb, TableName, options);

    private static FluentDynamoDbOptions FullOptions(MockFieldEncryptor encryptor, InMemoryBlobProvider blobs)
        => new FluentDynamoDbOptions()
            .WithEncryption(encryptor)
            .WithBlobStorage(blobs)
            .WithSystemTextJson();

    private static ProjectionE2eIoItem Entity(string pk) => new()
    {
        Pk = pk,
        Label = "label-" + pk,
        Secret = SecretText,
        Pin = 4321,
        Document = BlobData<byte[]>.Create(DocumentBytes),
        Large = BlobData<byte[]>.Create(LargeBytes),
        Body = BlobData<ProjectionE2ePayload>.Create(new ProjectionE2ePayload { Text = "hello", Number = 7 }),
    };

    private async Task PutAsync(ProjectionE2eIoTable table, ProjectionE2eIoItem entity)
        => await table.ProjectionE2eIoItems.Put(entity).PutAsync();

    // Proves #267: an encrypted string comes back as plaintext through the projection, and equals the entity read.
    [Fact]
    public async Task Projection_EncryptedString_IsDecrypted()
    {
        var table = TableWith(FullOptions(new MockFieldEncryptor(), new InMemoryBlobProvider()));
        await PutAsync(table, Entity("a"));

        var entity = (await table.ProjectionE2eIoItems.Query(x => x.Pk == "a").ToListAsync()).Single();
        var summary = (await table.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoSummary>()).Single();

        summary.Secret.Should().Be(SecretText).And.Be(entity.Secret);
        summary.Label.Should().Be("label-a");
        summary.Pk.Should().Be("a");
    }

    // Proves #267 for a non-string type: an encrypted int? is parsed back after decrypt.
    [Fact]
    public async Task Projection_EncryptedInt_IsDecrypted()
    {
        var table = TableWith(FullOptions(new MockFieldEncryptor(), new InMemoryBlobProvider()));
        await PutAsync(table, Entity("a"));

        var summary = (await table.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoSummary>()).Single();

        summary.Pin.Should().Be(4321);
    }

    // Proves the decrypt does not need the partition key: the projection omits pk and the encryptor receives no EntityId.
    [Fact]
    public async Task Projection_EncryptedWithoutPartitionKey_IsDecrypted()
    {
        var encryptor = new MockFieldEncryptor();
        var table = TableWith(FullOptions(encryptor, new InMemoryBlobProvider()));
        await PutAsync(table, Entity("a"));

        var view = (await table.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoNoKey>()).Single();

        view.Secret.Should().Be(SecretText);
        encryptor.DecryptCalls.Should().ContainSingle();
        encryptor.DecryptCalls[0].FieldName.Should().Be("Secret");
        encryptor.DecryptCalls[0].Context.EntityId.Should().BeNull();
    }

    // Proves the failure mode: no encryptor configured fails closed with DynamoDbMappingException, never a null value.
    [Fact]
    public async Task Projection_EncryptedWithoutEncryptor_Throws()
    {
        var writer = TableWith(FullOptions(new MockFieldEncryptor(), new InMemoryBlobProvider()));
        await PutAsync(writer, Entity("a"));
        var reader = TableWith(new FluentDynamoDbOptions());

        var act = () => reader.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoNoKey>();

        var error = (await act.Should().ThrowAsync<DynamoDbMappingException>()).Which;
        error.InnerException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("IFieldEncryptor");
    }

    // Proves the ambient EncryptionContextId set before the terminal reaches DecryptAsync. The encryptor uses a
    // different key per context, so a lost id (null context) would also fail the decrypt.
    [Fact]
    public async Task Projection_Encrypted_AmbientContextIdReachesDecrypt()
    {
        var encryptor = MockFieldEncryptor.CreateWithContextKeys("tenant-a");
        var table = TableWith(FullOptions(encryptor, new InMemoryBlobProvider()));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await PutAsync(table, Entity("a"));
        encryptor.EncryptCalls.Should().OnlyContain(c => c.Context.ContextId == "tenant-a");

        var view = (await table.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoNoKey>()).Single();

        view.Secret.Should().Be(SecretText);
        encryptor.DecryptCalls.Should().NotBeEmpty().And.OnlyContain(c => c.Context.ContextId == "tenant-a");
    }

    // Proves #268: an eager blob is loaded with the options' provider and equals the entity's blob.
    [Fact]
    public async Task Projection_Blob_LoadedEagerly()
    {
        var blobs = new InMemoryBlobProvider();
        var table = TableWith(FullOptions(new MockFieldEncryptor(), blobs));
        await PutAsync(table, Entity("a"));
        blobs.RetrievedKeys.Clear();

        var summary = (await table.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoSummary>()).Single();

        summary.Document.Should().NotBeNull();
        summary.Document!.IsLoaded.Should().BeTrue();
        summary.Document.Value.Should().Equal(DocumentBytes);
        blobs.RetrievedKeys.Should().Contain(summary.Document.ReferenceKey!);
    }

    // Proves laziness follows the source property: [BlobStorage(LazyLoad = true)] stays unloaded until LoadAsync.
    [Fact]
    public async Task Projection_Blob_LazyLoad()
    {
        var blobs = new InMemoryBlobProvider();
        var table = TableWith(FullOptions(new MockFieldEncryptor(), blobs));
        await PutAsync(table, Entity("a"));
        blobs.RetrievedKeys.Clear();

        var summary = (await table.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoSummary>()).Single();

        var large = summary.Large!;
        large.IsLoaded.Should().BeFalse();
        blobs.RetrievedKeys.Should().NotContain(large.ReferenceKey!);
        await large.LoadAsync();
        large.Value.Should().Equal(LargeBytes);
    }

    // Proves #268 for [BlobStorage][JsonBlob]: the payload is deserialized with the serializer of the options.
    [Fact]
    public async Task Projection_JsonBlob_Deserialized()
    {
        var table = TableWith(FullOptions(new MockFieldEncryptor(), new InMemoryBlobProvider()));
        await PutAsync(table, Entity("a"));

        var view = (await table.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoBody>()).Single();

        view.Body!.IsLoaded.Should().BeTrue();
        view.Body.Value.Text.Should().Be("hello");
        view.Body.Value.Number.Should().Be(7);
    }

    // Proves a projection without encrypted or blob properties does not need, and never touches, the encryptor or the provider.
    [Fact]
    public async Task Projection_WithoutIoProperties_NeverTouchesEncryptorOrProvider()
    {
        var writerEncryptor = new MockFieldEncryptor();
        var writer = TableWith(FullOptions(writerEncryptor, new InMemoryBlobProvider()));
        await PutAsync(writer, Entity("a"));
        var encryptor = new MockFieldEncryptor();
        var blobs = new InMemoryBlobProvider();
        var reader = TableWith(FullOptions(encryptor, blobs));

        var view = (await reader.ProjectionE2eIoItems.Query(x => x.Pk == "a")
            .ToListAsync<ProjectionE2eIoItem, ProjectionE2eIoPlain>()).Single();

        view.Label.Should().Be("label-a");
        encryptor.DecryptCalls.Should().BeEmpty();
        blobs.RetrievedKeys.Should().BeEmpty();
    }

    // Proves #258 with encryption: a [UseProjection] index returns the projection with the encrypted property
    // decrypted and the eager blob loaded (the typed index class sends no projection of its own).
    [Fact]
    public async Task UseProjectionIndex_EncryptedProperty_IsDecrypted()
    {
        var table = TableWith(FullOptions(new MockFieldEncryptor(), new InMemoryBlobProvider()));
        await PutAsync(table, Entity("a"));

        var summary = (await table.LabelIndex
            .Query<ProjectionE2eIoSummary>("m_label = {0}", "label-a")
            .ToListAsync()).Single();

        summary.Secret.Should().Be(SecretText);
        summary.Pin.Should().Be(4321);
        summary.Label.Should().Be("label-a");
        summary.Document!.Value.Should().Equal(DocumentBytes);
    }
}
