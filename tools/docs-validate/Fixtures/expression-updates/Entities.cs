// Fixture "expression-updates": the User and Product entities docs/core-features/ExpressionBasedUpdates.md
// builds its examples on. Each is its own single-entity table, so a usage block can write
// `usersTable.Update("user123")` without repeating the entity declaration shown at the top of the page.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("description")]
    public string? Description { get; set; }

    [DynamoDbAttribute("middle_name")]
    public string? MiddleName { get; set; }

    [DynamoDbAttribute("temp_data")]
    public string? TempData { get; set; }

    [DynamoDbAttribute("cached_value")]
    public string? CachedValue { get; set; }

    [DynamoDbAttribute("login_count")]
    public int LoginCount { get; set; }

    [DynamoDbAttribute("view_count")]
    public int ViewCount { get; set; }

    [DynamoDbAttribute("credits")]
    public int Credits { get; set; }

    [DynamoDbAttribute("count")]
    public int Count { get; set; }

    [DynamoDbAttribute("score")]
    public int Score { get; set; }

    [DynamoDbAttribute("base_score")]
    public int BaseScore { get; set; }

    [DynamoDbAttribute("bonus_score")]
    public int BonusScore { get; set; }

    [DynamoDbAttribute("total_score")]
    public int TotalScore { get; set; }

    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }

    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();

    [DynamoDbAttribute("history")]
    public List<string> History { get; set; } = new();

    [DynamoDbAttribute("recent_activity")]
    public List<string> RecentActivity { get; set; } = new();

    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("updated_at")]
    public DateTime UpdatedAt { get; set; }
}

[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("product_id")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("discount")]
    public decimal? Discount { get; set; }

    [DynamoDbAttribute("category_ids")]
    public HashSet<int> CategoryIds { get; set; } = new();
}
