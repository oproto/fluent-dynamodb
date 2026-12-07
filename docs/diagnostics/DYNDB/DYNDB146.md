# DYNDB146: Name collides with a member of the generated table class

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB146` |
| Severity | Error |

## Message

`{0} is named '{1}', which {2}; give it another name with {3}`

## Description

The generated table class declares fixed members (`Name`, `Options`, `Logger`, `DynamoDbClient`, `FieldEncryptor`, `Query`, `Get`, `Put`, `Update`, `Delete`, `Scan`, `ConditionCheck`, `ExecutePartiQL`, their `...Async` forms, `ValidateSchemaAsync`, `CreateTableAsync`, and the `...AsyncResult` methods of an entity with `[UseFluentResults]`), one accessor property for each entity and one property for each index. Two members cannot have the same name, so an accessor or index property named like one of them gave `CS0102` in the generated table file.

The accessor name is the name from `[GenerateEntityProperty(Name = "...")]`, or the entity class name with an `s` appended: an entity named `Option` has the accessor name `Options`, which is a fixed member. The index property name is the `Name` setting of the index attribute, or the PascalCase form of the index name: an index named `query` has the property `Query`.

The generator now reports this diagnostic on the entity (the `[GenerateEntityProperty]` attribute when the name comes from it) or on the property that defines the index, and it does not generate the table class. The entity classes are still generated. The same diagnostic is reported when two entities of a table have the same accessor name, and when an index property has the name of an entity accessor.

An accessor with `[GenerateEntityProperty(Generate = false)]` is not a member, so its name does not collide.

## Example

The following code triggers this diagnostic:

```csharp skip
public partial class OptionsTable { }

[DynamoDbTable(typeof(OptionsTable))]
public partial class Option
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

The accessor name of `Option` is `Options`, which is the options of the table class.

## Fix

Give the accessor another name:

```csharp
public partial class OptionsTable { }

[DynamoDbTable(typeof(OptionsTable))]
[GenerateEntityProperty(Name = "OptionItems")]
public partial class Option
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

For an index, set the `Name` of the index attribute, for example `[GsiPartitionKey("status-index", Name = "ByStatus")]`.

## See Also

- [Table Generation Customization](../../advanced-topics/TableGenerationCustomization.md)
