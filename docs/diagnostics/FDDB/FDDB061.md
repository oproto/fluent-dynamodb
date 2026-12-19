# FDDB061: Projection metadata inheritance failure

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `FDDB061` |
| Severity | Error |

## Message

`Projection '{0}' cannot inherit metadata from source entity '{1}'. Ensure the source entity has proper DynamoDB attributes and metadata including partition key configuration.`

## Description

A projection inherits the table name and the key definitions of its source entity, so that queries and `GetPartitionKey` work on it. This error is emitted when the source entity was found but has no table name or no partition key. In practice that is a type marked with `[DynamoDbEntity]`: a nested map type that is stored inside another entity and has no table of its own.

A `[DynamoDbTable]` entity without a partition key is not reported here. It gets [DYNDB001](../DYNDB/DYNDB001.md) and the projection gets [DYNDB160](../DYNDB/DYNDB160.md). The generator emits no code for the projection.

## Example

The following code triggers this diagnostic:

```csharp skip
// Address is stored as a map inside another entity. It has no table and no keys.
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
}

// FDDB061: Address has no table name and no partition key
[DynamoDbProjection(typeof(Address))]
public partial class AddressSummary
{
    public string City { get; set; } = string.Empty;
}
```

## Fix

Project from the entity that is stored in a table, and read the nested type through its property. The corrected version:

```csharp
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
}

[DynamoDbTable("Customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();
}

[DynamoDbProjection(typeof(Customer))]
public partial class CustomerShipping
{
    public Address ShippingAddress { get; set; } = new();
}
```
