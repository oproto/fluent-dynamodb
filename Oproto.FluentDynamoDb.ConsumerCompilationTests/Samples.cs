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
