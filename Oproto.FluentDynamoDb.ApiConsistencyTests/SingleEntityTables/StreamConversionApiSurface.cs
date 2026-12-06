using Amazon.DynamoDBv2;
using Amazon.Lambda.DynamoDBEvents;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Providers.Encryption;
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

        // === The synchronous methods of that entity exist for Process<T>() and throw NotSupportedException ===
        Func<StreamSecret?> sync = () => StreamSecret.FromDynamoDbStream(image);
        Func<StreamSecret?> syncImage = () => StreamSecret.FromStreamImage(record, true);

        // === Generated table routing, with a discriminator ===
        var table = new StreamOrdersTable(Substitute.For<IAmazonDynamoDB>(), "streamOrders", options: null);
        DiscriminatorStreamProcessorBuilder builder = table.OnStream(new DynamoDBEvent.DynamodbStreamRecord { Dynamodb = record });
        var strategies = new[] { DiscriminatorStrategy.ExactMatch, DiscriminatorStrategy.Complex };
        Assert.NotEmpty(strategies);
    }
}
