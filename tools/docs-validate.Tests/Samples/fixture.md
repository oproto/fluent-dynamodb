# Fixture flag

```csharp fixture=computed-keys
var evt = await table.Events.GetAsync(2024, 12, 25, "sk");
```

The computed-keys fixture has no Users accessor, so this block fails against it:

```csharp fixture=computed-keys
var user = await table.Users.GetAsync(userId);
```

The same block passes against the default fixture:

```csharp
var user = await table.Users.GetAsync(userId);
```
