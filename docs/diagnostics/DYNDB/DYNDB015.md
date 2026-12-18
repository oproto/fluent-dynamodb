# DYNDB015: Invalid related entity type

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB015` |
| Severity | Error |

## Message

`Related entity property '{0}' references unknown type '{1}'`

## Description

The type specified in the EntityType property of [RelatedEntity] must be a type of the compilation. The generator checks the resolved type, so a type named like a C# keyword (`@do`) or in lower case is accepted, and a misspelled or missing type is reported.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Invoices")]
public partial class Invoice
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(LineItem))]
    public List<LineItem> Lines { get; set; } = new();
}
// LineItem class does not exist
```

## Fix

The corrected version:

```csharp
[DynamoDbTable("Invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}

[DynamoDbTable("Invoices")]
public partial class Invoice
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
    public List<InvoiceLine> Lines { get; set; } = new();
}
```
