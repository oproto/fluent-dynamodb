# PROJ008: Attribute on projection property is ignored

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ008` |
| Severity | Warning |

## Message

`Attribute '{0}' on projection property '{1}' is ignored. Mapping settings come from source property '{2}'.`

## Description

A projection reads every property the way its source entity property is configured: the attribute name, the format, encryption, blob storage, JSON blob, map and key settings all come from the source property. A mapping attribute written on a projection property has no effect, and it can mislead a reader. For example, `[Encrypted]` on a projection property does not encrypt anything.

This diagnostic is emitted for these attributes on a projection property: `[Encrypted]`, `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]`, `[Sensitive]`, `[Computed]`, `[Extracted]`, and a `[DynamoDbAttribute]` whose name differs from the source property's attribute name. A `[DynamoDbAttribute]` that repeats the source attribute name is not reported.

## Example

The following code triggers this diagnostic:

```csharp
[DynamoDbTable("Customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Customer))]
public partial class CustomerSummary
{
    // PROJ008: the attribute name "name" comes from Customer.Name
    [DynamoDbAttribute("customer_name")]
    public string Name { get; set; } = string.Empty;
}
```

## Fix

Remove the attribute, or configure the source property instead. The corrected version:

```csharp
[DynamoDbTable("Customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Customer))]
public partial class CustomerSummary
{
    public string Name { get; set; } = string.Empty;
}
```
