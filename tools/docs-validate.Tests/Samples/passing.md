# Snippets that must compile

A statement snippet:

```csharp
var user = await table.Users.Get(userId).GetItemAsync();
Console.WriteLine(user?.Name);
```

An `await` fragment that uses a builder chain:

```csharp
var users = await table.Users.Query(x => x.UserId == userId).ToListAsync();
```

An entity-only block:

```csharp
[DynamoDbTable("widgets")]
public partial class Widget
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string WidgetId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

A members-only block:

```csharp
[DynamoDbAttribute("nickname")]
public string Nickname { get; set; } = string.Empty;

public int Score() => 42;
```

A block that declares its own `User` entity and uses it (must not collide with the harness `User`):

```csharp
[DynamoDbTable("people")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PersonId { get; set; } = string.Empty;
}

var person = new User { PersonId = "p-1" };
```

A builder chain without its closing semicolon is accepted:

```csharp
table.Users.Get(userId)
```

Valid JSON, with a comment and a trailing comma:

```json
{
    // comment
    "name": "value",
}
```
