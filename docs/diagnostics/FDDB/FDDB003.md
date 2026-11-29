# FDDB003: Conflicting accessor configuration

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `FDDB003` |
| Severity | Error |

## Message

`Entity '{0}' has multiple [GenerateAccessors] attributes targeting the same operation '{1}', but each operation can only be configured once`

## Description

Multiple [GenerateAccessors] attributes cannot target the same DynamoDB operation. Combine the configuration into a single attribute or use different operations.

Each DynamoDB operation (Get, Query, Scan, Put, Delete, Update) can only have one accessor configuration per entity. `[GenerateAccessors]` takes its settings as named properties (`Operations`, `Generate`, `Modifier`), and `Operations = TableOperation.All` already covers every operation, so combining it with a second attribute triggers this error. Having multiple configurations for the same operation creates ambiguity in how the accessor should be generated.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("orders")]
[GenerateAccessors(Operations = TableOperation.Get, Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.Get, Modifier = AccessModifier.Public)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
```

## Fix

The corrected version configures each operation once. Put the operations that share a modifier into one attribute, and give every other operation its own attribute:

```csharp
[DynamoDbTable("orders")]
[GenerateAccessors(Operations = TableOperation.Get | TableOperation.Put, Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.Query, Modifier = AccessModifier.Public)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
```
