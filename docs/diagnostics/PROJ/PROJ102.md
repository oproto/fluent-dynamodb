# PROJ102: Projection has many properties

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ102` |
| Severity | Warning |

## Message

`Projection '{0}' has {1} properties which may impact performance. Consider reducing the number of projected properties.`

## Description

This warning is emitted when a projection declares more than 20 mapped properties. A projection that large is close to the entity it is taken from, and it requests most of the attributes. A projection does not lower the read capacity that a query consumes, because DynamoDB bills by the size of the items it reads (see [Projection expressions](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/Expressions.ProjectionExpressions.html)). What it saves is the data that is returned and mapped.

Check whether every property is needed for the use case, and split a large projection into smaller ones, one per use case. The first placeholder is the projection name and the second is the number of properties.

## Example

The following code triggers this diagnostic. The projection is abridged to keep the example short; PROJ102 needs 21 or more properties on the projection, so the source entity has at least that many:

```csharp skip
[DynamoDbProjection(typeof(Product))]
public partial class ProductListing
{
    // PROJ102: 21 properties
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public decimal Weight { get; set; }
    public string Color { get; set; } = string.Empty;
    public int Stock { get; set; }
    // ... 12 more properties, each with a matching property on Product
}
```

## Fix

The corrected version:

```csharp
[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("cat")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("stock")]
    public int Stock { get; set; }
}

// Only the properties a listing page needs
[DynamoDbProjection(typeof(Product))]
public partial class ProductListing
{
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Category { get; set; } = string.Empty;
}
```
