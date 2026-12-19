# DYNDB135: Nested entity property requires [DynamoDbMap]

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB135` |
| Severity | Error |

## Message

`Property '{0}' has the nested entity type '{1}' and must be marked [DynamoDbMap]`

## Description

A type marked `[DynamoDbEntity]` is stored as a DynamoDB map when the property that holds it is marked `[DynamoDbMap]`. The same applies to a `List<T>` of such a type, which is stored as a list of maps. Without the attribute the generated mapper converted the entity like a scalar value and did not compile (`CS1503`, `CS0453`). The generator now reports this diagnostic on the property and does not generate code for the entity.

## Example

The following code triggers this diagnostic:

```csharp skip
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
    public string CustomerId { get; set; } = string.Empty;

    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();
}
```

## Fix

Add `[DynamoDbMap]` to the property:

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
    public string CustomerId { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();

    [DynamoDbMap]
    [DynamoDbAttribute("previous_addresses")]
    public List<Address> PreviousAddresses { get; set; } = new();
}
```

## See Also

- [Advanced Types](../../advanced-topics/AdvancedTypes.md#maps)
- [DYNDB134](DYNDB134.md): Map or list element type is not supported
