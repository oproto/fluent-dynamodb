using Oproto.FluentDynamoDb.Attributes;

#pragma warning disable SEC001 // [Encrypted] is exercised with a fake encryptor, no KMS package

namespace Oproto.FluentDynamoDb.AotTests;

public enum AotStreamColor
{
    Red,
    Blue
}

/// <summary>
/// Entity with <c>[GenerateStreamConversion]</c> and the property shapes that the stream mapper reads (GitHub issue
/// #292). <see cref="AotStreamTests"/> reads a Lambda stream image into it in the native binary. The stream mapper
/// uses no reflection and no JSON serializer.
/// </summary>
[DynamoDbTable("aot-stream")]
[GenerateStreamConversion]
public partial class AotStreamItem
{
    [PartitionKey(Prefix = "ITEM")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("cnt")]
    public int Qty { get; set; }

    [DynamoDbAttribute("wide")]
    public ulong Wide { get; set; }

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("stamp")]
    public DateTime Stamp { get; set; }

    [DynamoDbAttribute("zoned")]
    public DateTimeOffset Zoned { get; set; }

    [DynamoDbAttribute("dayval")]
    public DateOnly Dayval { get; set; }

    [DynamoDbAttribute("id")]
    public Guid Id { get; set; }

    [DynamoDbAttribute("color")]
    public AotStreamColor Color { get; set; }

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();

    [DynamoDbAttribute("moments")]
    public List<DateTime> Moments { get; set; } = new();

    [DynamoDbAttribute("scores")]
    public HashSet<int> Scores { get; set; } = new();
}

/// <summary>An entity with an encrypted property: the stream mapper decrypts it with the asynchronous methods.</summary>
[DynamoDbTable("aot-stream-secret")]
[GenerateStreamConversion]
public partial class AotStreamSecret
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("secret")]
    public string Secret { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
