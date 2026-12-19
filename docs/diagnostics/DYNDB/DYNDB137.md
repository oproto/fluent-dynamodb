# DYNDB137: Entity cannot be created by the generated mapper

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB137` |
| Severity | Error |

## Message

`Entity '{0}' cannot be created by the generated mapper because {1}`

`{1}` is one of `it is a struct`, `it is abstract` or `it has no parameterless constructor`.

## Description

The generated mapper creates the entity with `new T()`. A `struct` or `record struct`, an `abstract` class and a type whose constructors all need arguments cannot be created that way, and the generated code did not compile (`CS1729`, `CS7036`, `CS0144`). A positional record (`record Event(string EventId)`) and a class with a primary constructor have a constructor with required parameters. The generator now reports this diagnostic on the type and does not generate code for it. For a positional record the error [DYNDB001](DYNDB001.md) (no `[PartitionKey]` property) follows, because the generator does not read `[property: ...]` attributes of positional parameters.

These types are valid: a class or record class with the implicit constructor, with a declared constructor that has no parameters (it can be private), and with a constructor whose parameters are all optional.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Events")]
public partial record Event(
    [property: PartitionKey]
    [property: DynamoDbAttribute("pk")]
    string EventId);
```

## Fix

Declare the properties in the body of the record:

```csharp
[DynamoDbTable("Events")]
public partial record Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
}
```

## See Also

- [Entity Definition: Requirements for Entities](../../core-features/EntityDefinition.md#requirements-for-entities)
- [DYNDB136](DYNDB136.md): Property cannot be assigned by the generated mapper
