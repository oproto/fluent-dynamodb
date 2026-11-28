# Fixture flag

```csharp fixture=computed-keys
var evt = await table.Events.GetAsync(2024, 12, 25, "sk");
```

The same block against the default fixture does not compile, because there is no Events accessor:

```csharp
var evt = await table.Events.GetAsync(2024, 12, 25, "sk");
```
