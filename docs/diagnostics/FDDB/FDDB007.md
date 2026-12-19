# FDDB007: Unsupported accessor modifier

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `FDDB007` |
| Severity | Error |

## Message

`Entity '{0}' sets Modifier = AccessModifier.{1} in [GenerateAccessors], but the table class cannot call private or protected members of the nested accessor class; use Internal, or hide the accessor property with [GenerateEntityProperty(Modifier = ...)]`

## Description

`[GenerateAccessors]` accepts only `AccessModifier.Public` and `AccessModifier.Internal`. `Private` and `Protected` are rejected.

The operation methods (`Get`, `Query`, `Scan`, `Put`, `Delete`, `Update`) belong to an accessor class that the generator nests inside the generated table class. C# does not let the containing class call private or protected members of a nested class. The table class itself calls those members for the default entity's table-level shortcuts, and so would your own partial class, so code generated with `Private` or `Protected` fails with `CS0122` ("inaccessible due to its protection level").

The generator reads the value of `Modifier` as a constant, so `Modifier = AccessModifier.Private`, a static import (`Modifier = Private`) and a named `const AccessModifier` are all rejected. The diagnostic is reported on the `[GenerateAccessors]` attribute. A `[GenerateAccessors]` attribute with `Generate = false` is not reported, because no operation is generated for it. When the diagnostic is reported, the generator keeps the operations public, so you see this error and not a second set of `CS0122` errors.

To keep an entity's operations out of the public API, use one of these:

- `AccessModifier.Internal` on `[GenerateAccessors]`. The operations are visible inside the assembly, so a partial class of the table can wrap them in public methods. This does not hide the default entity's table-level shortcuts (`table.PutAsync(...)`, `table.DeleteAsync(...)`), which stay public. Use `Generate = false` on an operation to remove both the accessor method and its shortcut.
- `[GenerateEntityProperty(Modifier = AccessModifier.Private)]` (or `Protected` or `Internal`). It sets the visibility of the accessor property (`table.Users`), not of its methods, accepts all four modifiers, and the table's partial class can still call the accessor.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("users")]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Private)]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

## Fix

The corrected version makes the operations internal. A partial class of the generated table class exposes the methods you want to be public:

```csharp
[DynamoDbTable("users")]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

public partial class UsersTable
{
    public Task<User?> GetUserAsync(string userId) => Users.GetAsync(userId);
}
```

To hide the accessor property from other code instead, put the modifier on `[GenerateEntityProperty]`:

```csharp
[DynamoDbTable("users")]
[GenerateEntityProperty(Modifier = AccessModifier.Private)]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

public partial class UsersTable
{
    public Task<User?> GetUserAsync(string userId) => Users.GetAsync(userId);
}
```
