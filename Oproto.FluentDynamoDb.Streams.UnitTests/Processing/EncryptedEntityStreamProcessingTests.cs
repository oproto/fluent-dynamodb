using System.Text;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Streams.Exceptions;
using Oproto.FluentDynamoDb.Streams.Extensions;
using Oproto.FluentDynamoDb.Streams.Processing;
using LambdaAttributeValue = Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue;

namespace Oproto.FluentDynamoDb.Streams.UnitTests.Processing;

/// <summary>
/// The stream pipeline reads an entity with [Encrypted] properties through its asynchronous methods
/// (FromStreamImageAsync, FromDynamoDbStreamAsync) with the encryptor given to WithFieldEncryptor (#338).
/// </summary>
public class EncryptedEntityStreamProcessingTests
{
    private const string MissingEncryptorMessage =
        "Cannot deserialize the stream record to EncryptedEntity. The entity has [Encrypted] properties and no IFieldEncryptor is configured. " +
        "Call WithFieldEncryptor(IFieldEncryptor) on the stream processor or on the DiscriminatorStreamProcessorBuilder.";

    // Simulates the generated mapper of an entity with an [Encrypted] property: the sync methods throw,
    // the async methods decrypt the "Secret" attribute with the field encryptor.
    public class EncryptedEntity
    {
        public string Id { get; set; } = string.Empty;
        public string Secret { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;

        public static EncryptedEntity? FromDynamoDbStream(Dictionary<string, LambdaAttributeValue>? item)
        {
            throw new NotSupportedException(
                "FromDynamoDbStream cannot decrypt the encrypted properties of EncryptedEntity. Use FromDynamoDbStreamAsync with an IFieldEncryptor instead.");
        }

        public static EncryptedEntity? FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage)
        {
            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;
            return FromDynamoDbStream(image);
        }

        public static async Task<EncryptedEntity?> FromDynamoDbStreamAsync(
            Dictionary<string, LambdaAttributeValue>? item,
            IFieldEncryptor? fieldEncryptor = null,
            CancellationToken cancellationToken = default)
        {
            if (item == null) return null;
            var entity = new EncryptedEntity
            {
                Id = item.TryGetValue("Id", out var id) ? id.S : string.Empty,
                EntityType = item.TryGetValue("EntityType", out var type) ? type.S : string.Empty
            };
            if (item.TryGetValue("Secret", out var secret) && secret.B != null)
            {
                if (fieldEncryptor == null)
                {
                    throw new InvalidOperationException("An IFieldEncryptor is required to decrypt Secret.");
                }
                var plaintext = await fieldEncryptor
                    .DecryptAsync(secret.B.ToArray(), "Secret", new FieldEncryptionContext(), cancellationToken)
                    .ConfigureAwait(false);
                entity.Secret = Encoding.UTF8.GetString(plaintext);
            }
            return entity;
        }

        public static Task<EncryptedEntity?> FromStreamImageAsync(
            DynamoDBEvent.StreamRecord streamRecord,
            bool useNewImage,
            IFieldEncryptor? fieldEncryptor = null,
            CancellationToken cancellationToken = default)
        {
            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;
            return FromDynamoDbStreamAsync(image, fieldEncryptor, cancellationToken);
        }
    }

    // Only FromDynamoDbStreamAsync exists, so the pipeline has to find it by itself.
    public class AsyncImageOnlyEntity
    {
        public string Id { get; set; } = string.Empty;
        public string Secret { get; set; } = string.Empty;

        public static async Task<AsyncImageOnlyEntity?> FromDynamoDbStreamAsync(
            Dictionary<string, LambdaAttributeValue>? item,
            IFieldEncryptor? fieldEncryptor = null,
            CancellationToken cancellationToken = default)
        {
            if (item == null) return null;
            var plaintext = await fieldEncryptor!
                .DecryptAsync(item["Secret"].B.ToArray(), "Secret", new FieldEncryptionContext(), cancellationToken)
                .ConfigureAwait(false);
            return new AsyncImageOnlyEntity { Id = item["Id"].S, Secret = Encoding.UTF8.GetString(plaintext) };
        }
    }

    // A plain entity: only the synchronous methods, as the generator emits them without [Encrypted].
    public class PlainEntity
    {
        public string Id { get; set; } = string.Empty;

        public static PlainEntity? FromDynamoDbStream(Dictionary<string, LambdaAttributeValue>? item)
        {
            return item == null ? null : new PlainEntity { Id = item["Id"].S };
        }

        public static PlainEntity? FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage)
        {
            return FromDynamoDbStream(useNewImage ? streamRecord.NewImage : streamRecord.OldImage);
        }
    }

    // Ciphertext is the plaintext bytes reversed, so a test sees that the value went through the encryptor.
    private static byte[] Reverse(byte[] bytes) => bytes.Reverse().ToArray();

    private static IFieldEncryptor CreateEncryptor()
    {
        var encryptor = Substitute.For<IFieldEncryptor>();
        encryptor
            .DecryptAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<FieldEncryptionContext>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Reverse(call.Arg<byte[]>())));
        return encryptor;
    }

    private static Dictionary<string, LambdaAttributeValue> Image(string id, string secretPlaintext, string entityType = "ENC")
    {
        return new Dictionary<string, LambdaAttributeValue>
        {
            ["Id"] = new LambdaAttributeValue { S = id },
            ["EntityType"] = new LambdaAttributeValue { S = entityType },
            ["Secret"] = new LambdaAttributeValue { B = new MemoryStream(Reverse(Encoding.UTF8.GetBytes(secretPlaintext))) }
        };
    }

    private static DynamoDBEvent.DynamodbStreamRecord Record(
        string eventName,
        Dictionary<string, LambdaAttributeValue>? newImage = null,
        Dictionary<string, LambdaAttributeValue>? oldImage = null)
    {
        return new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = eventName,
            Dynamodb = new DynamoDBEvent.StreamRecord
            {
                NewImage = newImage,
                OldImage = oldImage,
                Keys = new Dictionary<string, LambdaAttributeValue>()
            }
        };
    }

    // ---- TypedStreamProcessor ----------------------------------------------------------------------------------

    [Fact]
    public async Task TypedStreamProcessor_WithFieldEncryptor_InsertModifyRemove_PassDecryptedEntities()
    {
        var encryptor = CreateEncryptor();
        EncryptedEntity? inserted = null, modifiedOld = null, modifiedNew = null, removed = null;

        await Record("INSERT", newImage: Image("1", "inserted-secret"))
            .Process<EncryptedEntity>()
            .WithFieldEncryptor(encryptor)
            .OnInsert((_, entity) => { inserted = entity; return Task.CompletedTask; })
            .ProcessAsync();

        await Record("MODIFY", newImage: Image("2", "new-secret"), oldImage: Image("2", "old-secret"))
            .Process<EncryptedEntity>()
            .WithFieldEncryptor(encryptor)
            .OnUpdate((oldEntity, newEntity) => { modifiedOld = oldEntity; modifiedNew = newEntity; return Task.CompletedTask; })
            .ProcessAsync();

        await Record("REMOVE", oldImage: Image("3", "removed-secret"))
            .Process<EncryptedEntity>()
            .WithFieldEncryptor(encryptor)
            .OnDelete((oldEntity, _) => { removed = oldEntity; return Task.CompletedTask; })
            .ProcessAsync();

        inserted!.Secret.Should().Be("inserted-secret");
        modifiedOld!.Secret.Should().Be("old-secret");
        modifiedNew!.Secret.Should().Be("new-secret");
        removed!.Secret.Should().Be("removed-secret");

        await encryptor.Received(1).DecryptAsync(
            Arg.Is<byte[]>(b => b.SequenceEqual(Reverse(Encoding.UTF8.GetBytes("inserted-secret")))),
            "Secret", Arg.Any<FieldEncryptionContext>(), Arg.Any<CancellationToken>());
        await encryptor.Received(4).DecryptAsync(
            Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<FieldEncryptionContext>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TypedStreamProcessor_WithoutEncryptor_ThrowsAStreamDeserializationExceptionThatSaysToCallWithFieldEncryptor()
    {
        var called = false;
        var processor = Record("INSERT", newImage: Image("1", "secret"))
            .Process<EncryptedEntity>()
            .OnInsert((_, _) => { called = true; return Task.CompletedTask; });

        var act = async () => await processor.ProcessAsync();

        var exception = (await act.Should().ThrowAsync<StreamDeserializationException>()).Which;
        exception.Message.Should().Be(MissingEncryptorMessage);
        exception.EntityType.Should().Be(typeof(EncryptedEntity));
        exception.InnerException.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(MissingEncryptorMessage);
        called.Should().BeFalse();
    }

    [Fact]
    public async Task TypedStreamProcessor_WithoutEncryptor_FailsEvenWhenTheImageHasNoEncryptedAttribute()
    {
        var image = new Dictionary<string, LambdaAttributeValue> { ["Id"] = new LambdaAttributeValue { S = "1" } };
        var processor = Record("INSERT", newImage: image)
            .Process<EncryptedEntity>()
            .OnInsert((_, _) => Task.CompletedTask);

        var act = async () => await processor.ProcessAsync();

        (await act.Should().ThrowAsync<StreamDeserializationException>()).Which.Message.Should().Be(MissingEncryptorMessage);
    }

    [Fact]
    public async Task WithFieldEncryptor_KeepsEarlierFiltersAndHandlers_WhateverTheCallOrder()
    {
        var encryptor = CreateEncryptor();
        var seen = new List<string>();

        // Before the filter and the handler
        await Record("INSERT", newImage: Image("1", "first"))
            .Process<EncryptedEntity>()
            .WithFieldEncryptor(encryptor)
            .Where(e => e.Secret == "first")
            .OnInsert((_, e) => { seen.Add("a:" + e.Secret); return Task.CompletedTask; })
            .ProcessAsync();

        // After the filter and the handler
        await Record("INSERT", newImage: Image("2", "second"))
            .Process<EncryptedEntity>()
            .Where(e => e.Secret == "second")
            .WhereKey(_ => true)
            .OnInsert((_, e) => { seen.Add("b:" + e.Secret); return Task.CompletedTask; })
            .WithFieldEncryptor(encryptor)
            .ProcessAsync();

        // The filter still applies: nothing runs for a record it rejects
        await Record("INSERT", newImage: Image("3", "other"))
            .Process<EncryptedEntity>()
            .Where(e => e.Secret == "second")
            .OnInsert((_, e) => { seen.Add("c:" + e.Secret); return Task.CompletedTask; })
            .WithFieldEncryptor(encryptor)
            .ProcessAsync();

        seen.Should().Equal("a:first", "b:second");
    }

    [Fact]
    public async Task TypedStreamProcessor_WithFieldEncryptor_ReturnsANewInstance_AndLeavesTheOriginalWithoutEncryptor()
    {
        var original = Record("INSERT", newImage: Image("1", "secret")).Process<EncryptedEntity>().OnInsert((_, _) => Task.CompletedTask);
        var configured = original.WithFieldEncryptor(CreateEncryptor());

        configured.Should().NotBeSameAs(original);
        var act = async () => await original.ProcessAsync();
        await act.Should().ThrowAsync<StreamDeserializationException>();
        await configured.ProcessAsync();
    }

    [Fact]
    public async Task AsyncImageOnlyEntity_IsReadThroughFromDynamoDbStreamAsync()
    {
        AsyncImageOnlyEntity? result = null;

        await Record("INSERT", newImage: Image("1", "async-only"))
            .Process<AsyncImageOnlyEntity>()
            .WithFieldEncryptor(CreateEncryptor())
            .OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Id.Should().Be("1");
        result.Secret.Should().Be("async-only");
    }

    [Fact]
    public async Task SyncEntity_WithAnEncryptorConfigured_IsReadWithTheSyncMethodAndTheEncryptorIsNotCalled()
    {
        var encryptor = CreateEncryptor();
        PlainEntity? result = null;
        var image = new Dictionary<string, LambdaAttributeValue> { ["Id"] = new LambdaAttributeValue { S = "plain" } };

        await Record("INSERT", newImage: image)
            .Process<PlainEntity>()
            .WithFieldEncryptor(encryptor)
            .OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Id.Should().Be("plain");
        encryptor.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task SyncEntity_WithoutEncryptor_IsReadAsBefore()
    {
        PlainEntity? result = null;
        var image = new Dictionary<string, LambdaAttributeValue> { ["Id"] = new LambdaAttributeValue { S = "plain" } };

        await Record("INSERT", newImage: image)
            .Process<PlainEntity>()
            .OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Id.Should().Be("plain");
    }

    // ---- DiscriminatorStreamProcessorBuilder and TypeHandlerRegistration ------------------------------------

    [Fact]
    public async Task DiscriminatorBuilder_WithFieldEncryptor_AppliesToEveryRegistration()
    {
        var encryptor = CreateEncryptor();
        EncryptedEntity? first = null;
        AsyncImageOnlyEntity? second = null;

        await Record("INSERT", newImage: Image("1", "first-secret", "ENC"))
            .Process()
            .WithDiscriminator("EntityType")
            .WithFieldEncryptor(encryptor)
            .For<EncryptedEntity>("ENC").OnInsert((_, e) => { first = e; return Task.CompletedTask; })
            .For<AsyncImageOnlyEntity>("ASYNC").OnInsert((_, e) => { second = e; return Task.CompletedTask; })
            .ProcessAsync();

        await Record("INSERT", newImage: Image("2", "second-secret", "ASYNC"))
            .Process()
            .WithDiscriminator("EntityType")
            .For<EncryptedEntity>("ENC").OnInsert((_, e) => { first = e; return Task.CompletedTask; })
            .For<AsyncImageOnlyEntity>("ASYNC").OnInsert((_, e) => { second = e; return Task.CompletedTask; })
            .WithFieldEncryptor(encryptor)
            .ProcessAsync();

        first!.Secret.Should().Be("first-secret");
        second!.Secret.Should().Be("second-secret");
    }

    [Fact]
    public async Task Registration_WithFieldEncryptor_OverridesTheBuilderEncryptor()
    {
        var builderEncryptor = CreateEncryptor();
        var registrationEncryptor = CreateEncryptor();
        EncryptedEntity? result = null;

        await Record("INSERT", newImage: Image("1", "secret"))
            .Process()
            .WithDiscriminator("EntityType")
            .WithFieldEncryptor(builderEncryptor)
            .For<EncryptedEntity>("ENC")
                .WithFieldEncryptor(registrationEncryptor)
                .OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Secret.Should().Be("secret");
        registrationEncryptor.ReceivedCalls().Should().NotBeEmpty();
        builderEncryptor.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Registration_WithFieldEncryptor_WorksWithoutABuilderEncryptor()
    {
        EncryptedEntity? result = null;

        await Record("INSERT", newImage: Image("1", "secret"))
            .Process()
            .WithDiscriminator("EntityType")
            .For<EncryptedEntity>("ENC")
                .WithFieldEncryptor(CreateEncryptor())
                .OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Secret.Should().Be("secret");
    }

    [Fact]
    public async Task DiscriminatorBuilder_WithoutEncryptor_ThrowsAStreamDeserializationExceptionThatSaysToCallWithFieldEncryptor()
    {
        var builder = Record("INSERT", newImage: Image("1", "secret"))
            .Process()
            .WithDiscriminator("EntityType")
            .For<EncryptedEntity>("ENC").OnInsert((_, _) => Task.CompletedTask);

        var act = async () => await builder.ProcessAsync();

        var exception = (await act.Should().ThrowAsync<StreamDeserializationException>()).Which;
        exception.Message.Should().Be(MissingEncryptorMessage);
        exception.EntityType.Should().Be(typeof(EncryptedEntity));
    }

    // ---- Arguments ----------------------------------------------------------------------------------------------

    [Fact]
    public void WithFieldEncryptor_Null_ThrowsArgumentNullException()
    {
        var record = Record("INSERT", newImage: Image("1", "secret"));
        var builder = record.Process().WithDiscriminator("EntityType");

        var processor = () => record.Process<EncryptedEntity>().WithFieldEncryptor(null!);
        var discriminator = () => builder.WithFieldEncryptor(null!);
        var registration = () => builder.For<EncryptedEntity>("ENC").WithFieldEncryptor(null!);

        processor.Should().Throw<ArgumentNullException>().WithParameterName("fieldEncryptor");
        discriminator.Should().Throw<ArgumentNullException>().WithParameterName("fieldEncryptor");
        registration.Should().Throw<ArgumentNullException>().WithParameterName("fieldEncryptor");
    }
}
