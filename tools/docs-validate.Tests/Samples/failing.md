# Bad

```csharp
var users = await table.Users.Query(x => x.UserId == userId)
    .UseConsistentRead(false)
    .ToListAsync();
```

Unknown variable and broken syntax:

```csharp
var x = notDeclaredAnywhere + 1;
```

```csharp
var y = ;
```

```json
{ "name": }
```
