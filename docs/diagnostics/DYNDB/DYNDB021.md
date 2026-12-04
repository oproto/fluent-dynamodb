# DYNDB021: Reserved word usage

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB021` |
| Severity | Warning |

## Message

`Property '{0}' uses DynamoDB reserved word '{1}' as attribute name`

## Description

DynamoDB rejects an expression that names an attribute with a reserved word such as `status`, `name`, `total` or `date`, unless the name is replaced by a `#` placeholder. This warning is emitted for each entity property whose attribute name in `[DynamoDbAttribute]` is a reserved word. The check ignores case and looks at the attribute name, not at the C# property name. The second placeholder is the attribute name as written.

The library creates the placeholders for the expressions it builds. Lambda conditions, filters and update expressions use `#attrN`, and the generated projection of a projection class uses `#projN` for every attribute name, so a reserved word works there. A string that you write yourself is sent unchanged: `WithProjection("status")` or a filter string such as `"status = {0}"` fails in DynamoDB. Alias the name instead, for example `WithProjection("#s")` with `WithAttribute("#s", "status")`. See [Reserved Word Handling](../../core-features/ExpressionFormatting.md#reserved-word-handling).

Renaming an attribute changes the stored data, so on an existing table keep the name and alias it in hand-written strings. For a new entity, choose a name that is not on the [list of reserved words](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/ReservedWords.html).

## Example

The following code triggers this diagnostic:

```csharp
[DynamoDbTable("Users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // DYNDB021: 'status' and 'name' are reserved words
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

## Fix

The corrected version:

```csharp
[DynamoDbTable("Users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("userStatus")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("userName")]
    public string Name { get; set; } = string.Empty;
}
```
