using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Streams.Exceptions;
using Oproto.FluentDynamoDb.Streams.Extensions;
using Oproto.FluentDynamoDb.Streams.Processing;
using LambdaAttributeValue = Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue;

namespace Oproto.FluentDynamoDb.Streams.UnitTests.Processing;

/// <summary>
/// GitHub issue #341: an entity whose stream mapper needs the table options (a <c>[JsonBlob]</c> needs the JSON serializer,
/// a nested entity can log through the options logger) has mapper overloads that take <see cref="FluentDynamoDbOptions"/>.
/// The stream pipeline passes the options of <c>WithOptions</c> to them: on the processor of <c>Process&lt;T&gt;()</c>, on the
/// <see cref="DiscriminatorStreamProcessorBuilder"/> (the default for every <c>For&lt;T&gt;()</c>) and on one
/// <c>For&lt;T&gt;()</c> registration (it wins over the builder).
/// </summary>
public class StreamOptionsProcessingTests
{
    // Simulates the generated mapper of an entity with a [JsonBlob]: the old signatures stay and delegate with null options
    public class OptionsEntity
    {
        public string Id { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public FluentDynamoDbOptions? ReceivedOptions { get; set; }
        public bool ReadWithOptionsOverload { get; set; }

        public static OptionsEntity? FromDynamoDbStream(Dictionary<string, LambdaAttributeValue>? item) => FromDynamoDbStream(item, null);

        public static OptionsEntity? FromDynamoDbStream(Dictionary<string, LambdaAttributeValue>? item, FluentDynamoDbOptions? options)
        {
            if (item == null) return null;
            return new OptionsEntity
            {
                Id = item["Id"].S,
                EntityType = item.TryGetValue("EntityType", out var type) ? type.S : string.Empty,
                ReceivedOptions = options,
                ReadWithOptionsOverload = true,
            };
        }

        public static OptionsEntity? FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage) =>
            FromStreamImage(streamRecord, useNewImage, null);

        public static OptionsEntity? FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage, FluentDynamoDbOptions? options) =>
            FromDynamoDbStream(useNewImage ? streamRecord.NewImage : streamRecord.OldImage, options);
    }

    // The same for an entity that also has an [Encrypted] property: asynchronous methods, with and without the options
    public class OptionsAsyncEntity
    {
        public string Id { get; set; } = string.Empty;
        public FluentDynamoDbOptions? ReceivedOptions { get; set; }
        public IFieldEncryptor? ReceivedEncryptor { get; set; }

        public static Task<OptionsAsyncEntity?> FromDynamoDbStreamAsync(
            Dictionary<string, LambdaAttributeValue>? item,
            IFieldEncryptor? fieldEncryptor = null,
            CancellationToken cancellationToken = default) =>
            FromDynamoDbStreamAsync(item, fieldEncryptor, null, cancellationToken);

        public static Task<OptionsAsyncEntity?> FromDynamoDbStreamAsync(
            Dictionary<string, LambdaAttributeValue>? item,
            IFieldEncryptor? fieldEncryptor,
            FluentDynamoDbOptions? options,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<OptionsAsyncEntity?>(item == null
                ? null
                : new OptionsAsyncEntity { Id = item["Id"].S, ReceivedOptions = options, ReceivedEncryptor = fieldEncryptor });

        public static Task<OptionsAsyncEntity?> FromStreamImageAsync(
            DynamoDBEvent.StreamRecord streamRecord,
            bool useNewImage,
            IFieldEncryptor? fieldEncryptor = null,
            CancellationToken cancellationToken = default) =>
            FromStreamImageAsync(streamRecord, useNewImage, fieldEncryptor, null, cancellationToken);

        public static Task<OptionsAsyncEntity?> FromStreamImageAsync(
            DynamoDBEvent.StreamRecord streamRecord,
            bool useNewImage,
            IFieldEncryptor? fieldEncryptor,
            FluentDynamoDbOptions? options,
            CancellationToken cancellationToken = default) =>
            FromDynamoDbStreamAsync(useNewImage ? streamRecord.NewImage : streamRecord.OldImage, fieldEncryptor, options, cancellationToken);
    }

    // A plain entity: no options overload, as the generator emits it for an entity without an SDK-backed shape
    public class PlainEntity
    {
        public string Id { get; set; } = string.Empty;

        public static PlainEntity? FromDynamoDbStream(Dictionary<string, LambdaAttributeValue>? item) =>
            item == null ? null : new PlainEntity { Id = item["Id"].S };

        public static PlainEntity? FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage) =>
            FromDynamoDbStream(useNewImage ? streamRecord.NewImage : streamRecord.OldImage);
    }

    private static Dictionary<string, LambdaAttributeValue> Image(string id, string entityType = "OPT") => new()
    {
        ["Id"] = new LambdaAttributeValue { S = id },
        ["EntityType"] = new LambdaAttributeValue { S = entityType },
    };

    private static DynamoDBEvent.DynamodbStreamRecord Record(
        string eventName,
        Dictionary<string, LambdaAttributeValue>? newImage = null,
        Dictionary<string, LambdaAttributeValue>? oldImage = null) => new()
    {
        EventName = eventName,
        Dynamodb = new DynamoDBEvent.StreamRecord { NewImage = newImage, OldImage = oldImage, Keys = new Dictionary<string, LambdaAttributeValue>() },
    };

    // ---- TypedStreamProcessor ---------------------------------------------------------------------------------

    [Fact]
    public async Task TypedStreamProcessor_WithOptions_PassesTheOptionsToTheMapper()
    {
        var options = new FluentDynamoDbOptions();
        OptionsEntity? inserted = null, oldItem = null, newItem = null;

        await Record("INSERT", newImage: Image("1"))
            .Process<OptionsEntity>().WithOptions(options)
            .OnInsert((_, e) => { inserted = e; return Task.CompletedTask; })
            .ProcessAsync();
        await Record("MODIFY", newImage: Image("2"), oldImage: Image("2"))
            .Process<OptionsEntity>().WithOptions(options)
            .OnUpdate((o, n) => { oldItem = o; newItem = n; return Task.CompletedTask; })
            .ProcessAsync();

        inserted!.ReceivedOptions.Should().BeSameAs(options);
        oldItem!.ReceivedOptions.Should().BeSameAs(options);
        newItem!.ReceivedOptions.Should().BeSameAs(options);
    }

    [Fact]
    public async Task TypedStreamProcessor_WithoutOptions_StillReadsTheEntity_WithNullOptions()
    {
        OptionsEntity? result = null;

        await Record("INSERT", newImage: Image("1"))
            .Process<OptionsEntity>()
            .OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Id.Should().Be("1");
        result.ReceivedOptions.Should().BeNull();
    }

    [Fact]
    public async Task WithOptions_KeepsEarlierFiltersHandlersAndEncryptor_WhateverTheCallOrder()
    {
        var options = new FluentDynamoDbOptions();
        var encryptor = Substitute.For<IFieldEncryptor>();
        var seen = new List<string>();

        await Record("INSERT", newImage: Image("1"))
            .Process<OptionsAsyncEntity>()
            .WithFieldEncryptor(encryptor)
            .Where(e => e.Id == "1")
            .OnInsert((_, e) => { seen.Add("a:" + e.Id); return Task.CompletedTask; })
            .WithOptions(options)
            .ProcessAsync();
        await Record("INSERT", newImage: Image("2"))
            .Process<OptionsAsyncEntity>()
            .WithOptions(options)
            .Where(e => e.Id == "2")
            .OnInsert((_, e) =>
            {
                seen.Add("b:" + e.Id + ":" + ReferenceEquals(e.ReceivedOptions, options) + ":" + ReferenceEquals(e.ReceivedEncryptor, encryptor));
                return Task.CompletedTask;
            })
            .WithFieldEncryptor(encryptor)
            .ProcessAsync();
        await Record("INSERT", newImage: Image("3"))
            .Process<OptionsAsyncEntity>()
            .WithFieldEncryptor(encryptor)
            .Where(e => e.Id == "2")
            .OnInsert((_, e) => { seen.Add("c:" + e.Id); return Task.CompletedTask; })
            .WithOptions(options)
            .ProcessAsync();

        seen.Should().Equal("a:1", "b:2:True:True");
    }

    [Fact]
    public async Task TypedStreamProcessor_WithOptions_ReturnsANewInstance_AndLeavesTheOriginalWithoutOptions()
    {
        var options = new FluentDynamoDbOptions();
        var original = Record("INSERT", newImage: Image("1")).Process<OptionsEntity>();
        OptionsEntity? fromOriginal = null, fromConfigured = null;

        var configured = original.WithOptions(options);
        await original.OnInsert((_, e) => { fromOriginal = e; return Task.CompletedTask; }).ProcessAsync();
        await configured.OnInsert((_, e) => { fromConfigured = e; return Task.CompletedTask; }).ProcessAsync();

        configured.Should().NotBeSameAs(original);
        fromOriginal!.ReceivedOptions.Should().BeNull();
        fromConfigured!.ReceivedOptions.Should().BeSameAs(options);
    }

    [Fact]
    public void WithOptions_Null_ThrowsArgumentNullException()
    {
        var processor = Record("INSERT", newImage: Image("1")).Process<OptionsEntity>();
        var registration = Record("INSERT", newImage: Image("1")).Process().WithDiscriminator("EntityType");

        ((Action)(() => processor.WithOptions(null!))).Should().Throw<ArgumentNullException>().WithParameterName("options");
        ((Action)(() => registration.WithOptions(null!))).Should().Throw<ArgumentNullException>().WithParameterName("options");
        ((Action)(() => registration.For<OptionsEntity>("OPT").WithOptions(null!))).Should().Throw<ArgumentNullException>().WithParameterName("options");
    }

    [Fact]
    public async Task EntityWithoutAnOptionsOverload_IsReadAsBefore_WhenOptionsAreConfigured()
    {
        PlainEntity? result = null;

        await Record("INSERT", newImage: Image("plain"))
            .Process<PlainEntity>().WithOptions(new FluentDynamoDbOptions())
            .OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Id.Should().Be("plain");
    }

    [Fact]
    public async Task AsyncEntity_ReceivesTheOptionsAndTheEncryptor()
    {
        var options = new FluentDynamoDbOptions();
        var encryptor = Substitute.For<IFieldEncryptor>();
        OptionsAsyncEntity? result = null;

        await Record("INSERT", newImage: Image("1"))
            .Process<OptionsAsyncEntity>().WithFieldEncryptor(encryptor).WithOptions(options)
            .OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.ReceivedOptions.Should().BeSameAs(options);
        result.ReceivedEncryptor.Should().BeSameAs(encryptor);
    }

    // ---- DiscriminatorStreamProcessorBuilder and TypeHandlerRegistration ------------------------------------

    [Fact]
    public async Task DiscriminatorBuilder_WithOptions_AppliesToEveryRegistration_AndARegistrationWins()
    {
        var builderOptions = new FluentDynamoDbOptions();
        var registrationOptions = new FluentDynamoDbOptions();
        OptionsEntity? first = null, second = null;

        await Record("INSERT", newImage: Image("1", "FIRST"))
            .Process()
            .WithDiscriminator("EntityType")
            .WithOptions(builderOptions)
            .For<OptionsEntity>("FIRST").OnInsert((_, e) => { first = e; return Task.CompletedTask; })
            .ProcessAsync();
        await Record("INSERT", newImage: Image("2", "SECOND"))
            .Process()
            .WithDiscriminator("EntityType")
            .WithOptions(builderOptions)
            .For<OptionsEntity>("SECOND").WithOptions(registrationOptions).OnInsert((_, e) => { second = e; return Task.CompletedTask; })
            .ProcessAsync();

        first!.ReceivedOptions.Should().BeSameAs(builderOptions);
        second!.ReceivedOptions.Should().BeSameAs(registrationOptions);
    }

    [Fact]
    public async Task DiscriminatorBuilder_WithOptions_AfterTheRegistrations_StillApplies()
    {
        var options = new FluentDynamoDbOptions();
        OptionsEntity? result = null;

        await Record("INSERT", newImage: Image("1", "FIRST"))
            .Process()
            .WithDiscriminator("EntityType")
            .For<OptionsEntity>("FIRST").OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .WithOptions(options)
            .ProcessAsync();

        result!.ReceivedOptions.Should().BeSameAs(options);
    }

    [Fact]
    public async Task DiscriminatorBuilder_AsyncEntity_ReceivesOptionsAndEncryptorFromTheBuilder()
    {
        var options = new FluentDynamoDbOptions();
        var encryptor = Substitute.For<IFieldEncryptor>();
        OptionsAsyncEntity? result = null;

        await Record("INSERT", newImage: Image("1", "ASYNC"))
            .Process()
            .WithDiscriminator("EntityType")
            .WithFieldEncryptor(encryptor)
            .WithOptions(options)
            .For<OptionsAsyncEntity>("ASYNC").OnInsert((_, e) => { result = e; return Task.CompletedTask; })
            .ProcessAsync();

        result!.ReceivedOptions.Should().BeSameAs(options);
        result.ReceivedEncryptor.Should().BeSameAs(encryptor);
    }
}
