using Amazon.DynamoDBv2;
using Amazon.Lambda.DynamoDBEvents;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Streams.Extensions;
using Oproto.FluentDynamoDb.Streams.Processing;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

/// <summary>
/// Compile-time check of the <c>[GenerateStreamConversion]</c> API documented in
/// <c>.kiro/steering/fluentdynamodb.md</c> ("Stream Conversion") and <c>docs/advanced-topics/StreamConversion.md</c>.
/// </summary>
public class StreamConversionApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task AllStreamConversionPatterns_ShouldCompile()
    {
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new DynamoDBEvent.AttributeValue { S = "ORDER#1" },
            ["entity_type"] = new DynamoDBEvent.AttributeValue { S = "ORDER" }
        };
        var record = new DynamoDBEvent.StreamRecord { NewImage = image, OldImage = image };

        // === Synchronous mapper (no [Encrypted] property) ===
        StreamOrder? fromImage = StreamOrder.FromDynamoDbStream(image);
        StreamOrder? fromNew = StreamOrder.FromStreamImage(record, useNewImage: true);
        StreamOrder? fromOld = StreamOrder.FromStreamImage(record, useNewImage: false);

        // === Entity with [Encrypted]: asynchronous mapper, the counterpart of FromDynamoDbAsync ===
        var encryptor = Substitute.For<IFieldEncryptor>();
        StreamSecret? secret = await StreamSecret.FromDynamoDbStreamAsync(image, encryptor);
        secret = await StreamSecret.FromDynamoDbStreamAsync(image, encryptor, CancellationToken.None);
        secret = await StreamSecret.FromStreamImageAsync(record, useNewImage: true, encryptor);
        secret = await StreamSecret.FromStreamImageAsync(record, useNewImage: false, fieldEncryptor: null, cancellationToken: CancellationToken.None);

        // === [Encrypted] byte[]: the stream mapper decrypts the raw bytes (#365), an update expression encrypts them ===
        StreamSignature? signature = await StreamSignature.FromDynamoDbStreamAsync(image, encryptor);
        signature = await StreamSignature.FromStreamImageAsync(record, useNewImage: true, encryptor);
        var signatureTable = new StreamSignaturesTable(Substitute.For<IAmazonDynamoDB>(), "streamSignatures", options: null);
        byte[] signatureBytes = { 0xFF, 0xFE };
        await signatureTable.StreamSignatures.Update("p1")
            .Set(x => new StreamSignatureUpdateModel { Signature = signatureBytes })
            .UpdateAsync();

        // === The synchronous methods of that entity throw NotSupportedException; Process<T>() prefers the asynchronous ones ===
        Func<StreamSecret?> sync = () => StreamSecret.FromDynamoDbStream(image);
        Func<StreamSecret?> syncImage = () => StreamSecret.FromStreamImage(record, true);

        // === The stream pipeline decrypts with WithFieldEncryptor ===
        var streamRecord = new DynamoDBEvent.DynamodbStreamRecord { EventName = "INSERT", Dynamodb = record };
        TypedStreamProcessor<StreamSecret> processor = new TypedStreamProcessor<StreamSecret>(streamRecord).WithFieldEncryptor(encryptor);
        await streamRecord.Process<StreamSecret>()
            .WithFieldEncryptor(encryptor)
            .OnInsert((_, entity) => Task.CompletedTask)
            .ProcessAsync();
        DiscriminatorStreamProcessorBuilder discriminated = streamRecord.Process().WithDiscriminator("entity_type").WithFieldEncryptor(encryptor);
        TypeHandlerRegistration<StreamSecret> registration = discriminated.For<StreamSecret>("SECRET").WithFieldEncryptor(encryptor);
        DiscriminatorStreamProcessorBuilder registered = registration.OnInsert((_, entity) => Task.CompletedTask);

        // === Nested entities, lists of nested entities, dictionaries and a [JsonBlob] are read with the options of the table (#341) ===
        var options = new FluentDynamoDbOptions();
        StreamNestedItem? nested = StreamNestedItem.FromDynamoDbStream(image);
        nested = StreamNestedItem.FromDynamoDbStream(image, options);
        nested = StreamNestedItem.FromStreamImage(record, useNewImage: true);
        nested = StreamNestedItem.FromStreamImage(record, useNewImage: false, options);
        await streamRecord.Process<StreamNestedItem>()
            .WithOptions(options)
            .OnInsert((_, entity) => Task.CompletedTask)
            .ProcessAsync();
        TypedStreamProcessor<StreamNestedItem> optionsProcessor = new TypedStreamProcessor<StreamNestedItem>(streamRecord).WithOptions(options);
        DiscriminatorStreamProcessorBuilder optionsBuilder = streamRecord.Process().WithDiscriminator("entity_type").WithOptions(options);
        TypeHandlerRegistration<StreamNestedItem> optionsRegistration = optionsBuilder.For<StreamNestedItem>("NESTED").WithOptions(options);
        // === Generated table routing, with a discriminator ===
        var table = new StreamOrdersTable(Substitute.For<IAmazonDynamoDB>(), "streamOrders", options: null);
        DiscriminatorStreamProcessorBuilder builder = table.OnStream(new DynamoDBEvent.DynamodbStreamRecord { Dynamodb = record });
        var strategies = new[] { DiscriminatorStrategy.ExactMatch, DiscriminatorStrategy.Complex };
        Assert.NotEmpty(strategies);
    }
}
