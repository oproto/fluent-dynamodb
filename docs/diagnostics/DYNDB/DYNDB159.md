# DYNDB159: Attribute argument cannot be read as a constant

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB159` |
| Severity | Warning |

## Message

`Argument '{0}' of [{1}] could not be read as a constant {2} value, so the generator ignores it`

## Description

The source generator reads the arguments of its attributes (`[DynamoDbTable]`, `[DynamoDbAttribute]`, `[PartitionKey]`, `[SortKey]`, `[GsiPartitionKey]`, `[GsiSortKey]`, `[LsiSortKey]` (including `ProjectedProperties`), `[Computed]`, `[Extracted]`, `[StoreCoordinates]`, `[RelatedEntity]`, `[Encrypted]`, `[BlindIndex]`, `[BlobStorage]`, `[EnableDynamicFields]`, `[UseFluentResults]`, `[GenerateEntityProperty]` and `[GenerateAccessors]`) as compile-time constants. A literal, a `const` field, `nameof(...)`, a concatenation of constants, a `using static` import and a cast of a constant all work, and all give the same result as the literal.

An argument that is not a constant, a name that does not resolve (`Modifier = Missing.Private`), an element of `ProjectedProperties` that is not a constant string, or an enum value that the enum does not define (`(AccessModifier)99`), cannot be read. The generator used to skip such an argument without a message, so the entity was generated as if the argument were not set: a `[GenerateEntityProperty(Name = ...)]` kept the default accessor name, a `[DynamoDbTable(...)]` with a constant table name produced no code for the entity, and an `[Encrypted(KeyAlias = ...)]` was not applied. The generator now reports this warning on the argument.

The C# compiler rejects most of these arguments too (`CS0182`, an attribute argument must be a constant expression). The warning names the argument and the attribute, which the compiler error does not do for the generated code that follows.

`Format` and `DateTimeKind` of `[DynamoDbAttribute]` are read the same way: `DateTimeKind = Utc` (with `using static System.DateTimeKind`), a `const DateTimeKind` field, a cast such as `(DateTimeKind)1`, a `const string` format, a concatenation or an interpolation of constants all declare what the literal declares. Before, only `DateTimeKind.Utc` (a member access) and a string literal were read, and any other spelling was treated as not written without a message.

## Example

The following code triggers this diagnostic:

```csharp skip
public static class Names
{
    public static readonly string Plural = "People";
}

[DynamoDbTable("people")]
[GenerateEntityProperty(Name = Names.Plural)]
public partial class Person
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
```

`Names.Plural` is a `static readonly` field, not a constant.

## Fix

Declare the value as a `const`:

```csharp
public static class Names
{
    public const string Plural = "People";
}

[DynamoDbTable("people")]
[GenerateEntityProperty(Name = Names.Plural)]
public partial class Person
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
```

## See Also

- [Table Generation Customization](../../advanced-topics/TableGenerationCustomization.md)
