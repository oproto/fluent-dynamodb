// Fixture "manual-patterns": the User entity docs/advanced-topics/ManualPatterns.md builds its examples on, in a
// single-entity table (generated class UsersTable: table.Users). Attribute names are the ones the page writes by
// hand in its manual expressions ("status", "name", "age", "email", ...), including the reserved words.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("age")]
    public int Age { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("updatedAt")]
    public DateTime UpdatedAt { get; set; }

    [DynamoDbAttribute("version")]
    public int Version { get; set; }

    [DynamoDbAttribute("isActive")]
    public bool IsActive { get; set; }
}
