#pragma warning disable DYNDB027 // each entity holds one of every complex shape on purpose: the stream mapper has to read all of them
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Entities of GitHub issue #341: the stream mapper reads a nested [DynamoDbMap] entity, a list of nested entities, a
// Dictionary<string, T>, a [JsonBlob], a GeoLocation and the dynamic fields (the shapes that the entity mapper reads with
// the SDK attribute value).

/// <summary>Nested entity of <see cref="StreamSdkItem"/>.</summary>
[DynamoDbEntity]
public partial class StreamSdkAddress
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;

    [DynamoDbAttribute("floor")]
    public int Floor { get; set; }

    [DynamoDbAttribute("opened")]
    public DateTime Opened { get; set; }

    [DynamoDbAttribute("aliases")]
    public List<string> Aliases { get; set; } = new();
}

/// <summary>Nested entity with a <c>[Sensitive]</c> member of a number type.</summary>
[DynamoDbEntity]
public partial class StreamSdkWallet
{
    [DynamoDbAttribute("label")]
    public string Label { get; set; } = string.Empty;

    [Sensitive]
    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }
}

/// <summary>Type of a <c>[JsonBlob]</c> property.</summary>
public class StreamSdkMeta
{
    public string Title { get; set; } = string.Empty;

    public int Revision { get; set; }
}

/// <summary>Generated table class of <see cref="StreamSdkItem"/>.</summary>
public partial class StreamSdkTable;

/// <summary>An entity whose stream mapper reads every shape that needs the SDK attribute value.</summary>
[DynamoDbTable(typeof(StreamSdkTable), DiscriminatorProperty = "entity_type", DiscriminatorValue = "SDK_ITEM")]
[GenerateStreamConversion]
public partial class StreamSdkItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("entity_type")]
    public string EntityType { get; set; } = "SDK_ITEM";

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public StreamSdkAddress Address { get; set; } = new();

    [DynamoDbMap]
    [DynamoDbAttribute("previous")]
    public StreamSdkAddress? Previous { get; set; }

    [DynamoDbMap]
    [DynamoDbAttribute("wallets")]
    public List<StreamSdkWallet> Wallets { get; set; } = new();

    [DynamoDbAttribute("counts")]
    public Dictionary<string, int> Counts { get; set; } = new();

    [JsonBlob]
    [DynamoDbAttribute("meta")]
    public StreamSdkMeta? Meta { get; set; }

    [DynamoDbAttribute("location")]
    public GeoLocation Location { get; set; }
}

/// <summary>Generated table class of <see cref="StreamLooseItem"/>.</summary>
public partial class StreamLooseTable;

/// <summary>An entity with dynamic fields and stream conversion.</summary>
[DynamoDbTable(typeof(StreamLooseTable))]
[GenerateStreamConversion]
[EnableDynamicFields]
public partial class StreamLooseItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

/// <summary>Generated table class of <see cref="StreamGuardedItem"/>.</summary>
public partial class StreamGuardedTable;

/// <summary>
/// An entity whose new stream read paths hold <c>[Sensitive]</c> values, and an <c>[Encrypted]</c> property that is decrypted
/// before the nested entities are read: no failure of the stream mapper may hold the stored or the decrypted value.
/// </summary>
[DynamoDbTable(typeof(StreamGuardedTable))]
[GenerateStreamConversion]
public partial class StreamGuardedItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("secret")]
    public string Secret { get; set; } = string.Empty;

    [Sensitive]
    [DynamoDbAttribute("counts")]
    public Dictionary<string, int> Counts { get; set; } = new();

    [Sensitive]
    [JsonBlob]
    [DynamoDbAttribute("meta")]
    public StreamSdkMeta? Meta { get; set; }

    [Sensitive]
    [DynamoDbMap]
    [DynamoDbAttribute("wallets")]
    public List<StreamSdkWallet> Wallets { get; set; } = new();

    [Sensitive]
    [DynamoDbAttribute("location")]
    public GeoLocation Location { get; set; }

    // A nested entity whose member is [Sensitive]; the property itself is not
    [DynamoDbMap]
    [DynamoDbAttribute("wallet")]
    public StreamSdkWallet? Wallet { get; set; }

    // A [Sensitive] single nested entity whose members are not: a failed member read must not name the stored value
    [Sensitive]
    [DynamoDbMap]
    [DynamoDbAttribute("home")]
    public StreamSdkAddress? Home { get; set; }

    // A [Sensitive] location stored as coordinates: a failed read of the coordinate text must not name it
    [Sensitive]
    [DynamoDbAttribute("place", SpatialIndexType = SpatialIndexType.H3, H3Resolution = 9)]
    [StoreCoordinates(LatitudeAttributeName = "place_lat", LongitudeAttributeName = "place_lon")]
    public GeoLocation Place { get; set; }
}
