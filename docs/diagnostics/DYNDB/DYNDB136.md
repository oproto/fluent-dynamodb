# DYNDB136: Property cannot be assigned by the generated mapper

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB136` |
| Severity | Error |

## Message

`Property '{0}' of '{1}' cannot be assigned by the generated mapper because {2}`

`{2}` is one of `its setter is init-only`, `it has no setter` or `it is required`.

## Description

The generated mapper creates the entity with `new T()` and assigns each mapped property (`entity.Name = value`). A property with an `init` accessor, a property without a setter and a property with the `required` modifier cannot be handled that way, and the generated code did not compile (`CS8852`, `CS0200`, `CS9035`). The generator now reports this diagnostic on the property and does not generate code for the entity.

The rule applies to every property that has a `[DynamoDbAttribute]`, to an `[Extracted]` property and to a `[RelatedEntity]` property. A `required` property is reported whether it is mapped or not, because `new T()` does not compile for a type that has one, unless the constructor that `new T()` calls is marked `[SetsRequiredMembers]` (`System.Diagnostics.CodeAnalysis`). With that attribute a `required` property with `{ get; set; }` is valid. A `required` property with `init` is still reported. These shapes are valid:

- a `required` property with `{ get; set; }` on a type whose parameterless constructor has `[SetsRequiredMembers]`
- `{ get; set; }`, `{ get; private set; }` and `{ get; protected set; }` (the generated code is a part of the same type)
- a key with a constant value: `public string Sk => "PROFILE";` and `public string Pk { get; } = "APP_CONFIG";`
- a property without a `[DynamoDbAttribute]` and without a setter, such as a computed convenience property

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Products")]
public partial record Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; init; } = string.Empty;

    [DynamoDbAttribute("name")]
    public required string Name { get; set; }
}
```

## Fix

Declare the properties with `{ get; set; }` and without `required`:

```csharp
[DynamoDbTable("Products")]
public partial record Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

## See Also

- [Entity Definition: Requirements for Entities](../../core-features/EntityDefinition.md#requirements-for-entities)
- [DYNDB137](DYNDB137.md): Entity cannot be created by the generated mapper
