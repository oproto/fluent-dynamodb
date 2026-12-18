# Skipped blocks are not compiled

```csharp skip
var users = await table.Users.Query(x => x.UserId == userId)
    .UseConsistentRead(false)
    .ToListAsync();
```

<!-- docs-test: skip -->
```csharp
this is not even C#
```

```json skip
{ "name": }
```
