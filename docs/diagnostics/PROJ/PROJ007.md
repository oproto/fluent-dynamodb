# PROJ007: Projection property cannot be mapped

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ007` |
| Severity | Error |

## Message

`Property '{0}' on projection '{1}' cannot be mapped: {2}.`

## Description

A projection property is mapped to the source entity property with the same C# name (the match is case-sensitive). The generated mapper reads the stored attribute of that source property and assigns the value to the projection property. This diagnostic is emitted when a projection property has a matching source property but the generated code cannot map it, or when the projection is declared in a form the generator cannot map.

The reason in the message is one of:

| Reason | Fix |
|--------|-----|
| The source property is a related entity (`[RelatedEntity]`) | Remove the property from the projection. Related entities are loaded with a composite entity query, not a projection. |
| The source property has no `[DynamoDbAttribute]`, so nothing is stored for it | Remove the property from the projection, or give the source property an attribute name. |
| The property has no setter, or an `init` setter | Declare it with `{ get; set; }`. A `private set` on the projection class is enough. A source property with a constant key (`public string Sk => "PROFILE";`) may be declared get-only. |
| The setter is inherited from a base class and is not accessible from the projection | Declare the property on the projection class, or make the setter accessible. |
| An `[Extracted]` property is projected without the property it is extracted from | Add the stored source property (for example the computed `Pk`) to the projection. |
| The projection is a record | Declare the projection as a `partial class`. |

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    // PROJ007: the generated mapper cannot call an 'init' setter
    public string Status { get; init; } = string.Empty;
}
```

## Fix

The corrected version:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Status { get; set; } = string.Empty;
}
```
