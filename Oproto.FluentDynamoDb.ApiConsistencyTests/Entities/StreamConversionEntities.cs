#pragma warning disable SEC001 // [Encrypted] is exercised with a substitute encryptor, no KMS package
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

public enum StreamPriority
{
    Low,
    High
}

/// <summary>
/// Entity with <c>[GenerateStreamConversion]</c>, scalar, collection and enum properties and an explicit
/// discriminator. The generator adds the synchronous stream mapper methods and the table class gets <c>OnStream</c>.
/// </summary>
[DynamoDbTable("streamOrders", IsDefault = true, DiscriminatorProperty = "entity_type", DiscriminatorValue = "ORDER")]
[GenerateStreamConversion]
public partial class StreamOrder
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("qty")]
    public int Quantity { get; set; }

    [DynamoDbAttribute("placed")]
    public DateTime Placed { get; set; }

    [DynamoDbAttribute("priority")]
    public StreamPriority Priority { get; set; }

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();

    [DynamoDbAttribute("scores")]
    public HashSet<int> Scores { get; set; } = new();
}

/// <summary>
/// Entity with an <c>[Encrypted]</c> property: the generator adds the asynchronous stream mapper methods, and the
/// synchronous ones throw <see cref="NotSupportedException"/>.
/// </summary>
[DynamoDbTable("streamSecrets")]
[GenerateStreamConversion]
public partial class StreamSecret
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("secret")]
    public string Secret { get; set; } = string.Empty;
}
/// <summary>
/// Entity with an <c>[Encrypted] byte[]</c> (issue #365): the stream mapper decrypts the raw bytes, and an update
/// expression assigns a byte array that is encrypted like Put does.
/// </summary>
[DynamoDbTable("streamSignatures")]
[GenerateStreamConversion]
public partial class StreamSignature
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("signature")]
    public byte[]? Signature { get; set; }
}

/// <summary>Nested entity of <see cref="StreamNestedItem"/> (issue #341).</summary>
[DynamoDbEntity]
public partial class StreamNestedAddress
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;
}

/// <summary>
/// Entity with a nested <c>[DynamoDbMap]</c> entity and a <c>Dictionary&lt;string, int&gt;</c> (issue #341): the stream mapper reads them, and has overloads that take the options of the table.
/// </summary>
[DynamoDbTable("streamNested")]
[GenerateStreamConversion]
public partial class StreamNestedItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public StreamNestedAddress Address { get; set; } = new();
    [DynamoDbAttribute("counts")]
    public Dictionary<string, int> Counts { get; set; } = new();
}
