using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;

// Namespace is outside Oproto.FluentDynamoDb, and this project has no global usings, so the
// generated code only compiles if it refers to every library type by a fully qualified name.
namespace ConsumerApp;

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    // KeysOnly generates a StatusIndexKeysProjection record into the table file.
    [GsiPartitionKey("status-index", ProjectionType = ProjectionType.KeysOnly)]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

[DynamoDbTable("shop", DiscriminatorProperty = "entity_type", DiscriminatorValue = "CUSTOMER")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

// Projection of an entity with a discriminator: the generated FromDynamoDb validates it.
[DynamoDbProjection(typeof(Customer))]
public partial class CustomerSummary
{
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
[DynamoDbEntity]
public partial class ShippingAddress
{
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
}
[DynamoDbTable("vault")]
public partial class VaultItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("label")]
    public string Label { get; set; } = string.Empty;
#pragma warning disable DYNDB023 // The nested map is the point of this sample.
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public ShippingAddress Address { get; set; } = new ShippingAddress();
#pragma warning restore DYNDB023
#pragma warning disable SEC001 // The Kms package is deliberately not referenced: the sample only needs the attribute.
    [Encrypted]
    [DynamoDbAttribute("secret")]
    public string? Secret { get; set; }
#pragma warning restore SEC001
}
// Reads a nested map: the projection mapper uses the entity's map reading code.
[DynamoDbProjection(typeof(VaultItem))]
public partial class VaultLabel
{
    [DynamoDbAttribute("label")]
    public string Label { get; set; } = string.Empty;
    [DynamoDbAttribute("address")]
    public ShippingAddress Address { get; set; } = new ShippingAddress();
}
// Includes an [Encrypted] property: the sync mapper is a NotSupportedException stub and FromDynamoDbAsync reads it.
[DynamoDbProjection(typeof(VaultItem))]
public partial class VaultSecret
{
    [DynamoDbAttribute("label")]
    public string Label { get; set; } = string.Empty;
    [DynamoDbAttribute("secret")]
    public string? Secret { get; set; }
}

// Issue #285: char and TimeSpan in every shape and a keys-only index with a TimeSpan sort key.
// The project has no usings for System, so the generated code must name System types in full.
[DynamoDbTable("timing")]
public partial class TimingItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("c")]
    public char C { get; set; }

    [DynamoDbAttribute("cN")]
    public char? CN { get; set; }

    [DynamoDbAttribute("ts")]
    public System.TimeSpan Ts { get; set; }

    [DynamoDbAttribute("tsN")]
    public System.TimeSpan? TsN { get; set; }

    [DynamoDbAttribute("cList")]
    public System.Collections.Generic.List<char> CList { get; set; } = new System.Collections.Generic.List<char>();

    [DynamoDbAttribute("tsList")]
    public System.Collections.Generic.List<System.TimeSpan> TsList { get; set; } = new System.Collections.Generic.List<System.TimeSpan>();

    [GsiPartitionKey("by-group", ProjectionType = ProjectionType.KeysOnly)]
    [DynamoDbAttribute("grp")]
    public string Group { get; set; } = string.Empty;

    [GsiSortKey("by-group")]
    [DynamoDbAttribute("len")]
    public System.TimeSpan Length { get; set; }
}

[DynamoDbProjection(typeof(TimingItem))]
public partial class TimingView
{
    [DynamoDbAttribute("c")]
    public char C { get; set; }

    [DynamoDbAttribute("ts")]
    public System.TimeSpan Ts { get; set; }

    [DynamoDbAttribute("tsN")]
    public System.TimeSpan? TsN { get; set; }

    [DynamoDbAttribute("cList")]
    public System.Collections.Generic.List<char> CList { get; set; } = new System.Collections.Generic.List<char>();
}

// Issue #293: a keys-only record of a table whose own keys are not strings. The record returns the canonical key text
// of the Guid and the DateTimeOffset from GetPartitionKey() and GetSortKey().
[DynamoDbTable("typed-keys")]
public partial class TypedKeysItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public System.Guid Pk { get; set; }
    [SortKey]
    [DynamoDbAttribute("sk")]
    public System.DateTimeOffset Sk { get; set; }
    [GsiPartitionKey("by-day", ProjectionType = ProjectionType.KeysOnly)]
    [DynamoDbAttribute("reading_day")]
    public System.DateTime Day { get; set; }
}

// Issue #247: a byte[] is a Binary (B) attribute. The project has no usings for System, so the generated code must name
// System types in full. (An [Encrypted] byte[] is covered by the generator and integration tests: this project does not
// reference the KMS package, and an encrypted property would add the warning SEC001.)
[DynamoDbTable("binary-items")]
public partial class BinaryItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("payload")]
    public byte[] Payload { get; set; } = System.Array.Empty<byte>();
    [DynamoDbAttribute("thumb")]
    public byte[]? Thumbnail { get; set; }
}

// Issue #248: maps of scalars and of AttributeValue, a list of enums and an enum with a Format. The project has no usings
// for System, so the generated code must name System types in full.
public enum Shade { Red = 1, Green = 2 }

[DynamoDbTable("maps-and-enums")]
public partial class MapsAndEnumsItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("prices")]
    public System.Collections.Generic.Dictionary<string, decimal> Prices { get; set; } = new System.Collections.Generic.Dictionary<string, decimal>();
    [DynamoDbAttribute("raw_values")]
    public System.Collections.Generic.Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> RawValues { get; set; } = new System.Collections.Generic.Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>();
    [DynamoDbAttribute("shades")]
    public System.Collections.Generic.List<Shade> Shades { get; set; } = new System.Collections.Generic.List<Shade>();
    [DynamoDbAttribute("shade_number", Format = "D")]
    public Shade ShadeNumber { get; set; }
}
