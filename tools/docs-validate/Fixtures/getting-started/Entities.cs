// Fixture "getting-started": the single-entity tables the getting-started pages build up step by step
// (users, orders, products and the three blog tables). A usage block can compile against the generated
// UsersTable/OrdersTable/ProductsTable/Blog*Table classes without repeating the entity declaration that
// the page shows a few lines above it. Entities follow .kiro/steering/entity-patterns.md.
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
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "active";
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [DynamoDbAttribute("updatedAt")]
    public DateTime? UpdatedAt { get; set; }
}
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    [GsiSortKey("CategoryIndex")]
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
    [GsiPartitionKey("CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}
[DynamoDbTable("blog_users")]
public partial class BlogUser
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("username")]
    public string Username { get; set; } = string.Empty;
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    [GsiPartitionKey("EmailIndex")]
    [DynamoDbAttribute("email_lower")]
    public string EmailLower { get; set; } = string.Empty;
}
[DynamoDbTable("blog_posts")]
public partial class BlogPost
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PostId { get; set; } = string.Empty;
    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
    [DynamoDbAttribute("content")]
    public string Content { get; set; } = string.Empty;
    [GsiPartitionKey("AuthorIndex")]
    [DynamoDbAttribute("authorId")]
    public string AuthorId { get; set; } = string.Empty;
    [GsiSortKey("AuthorIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
[DynamoDbTable("blog_comments")]
public partial class BlogComment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PostId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string CommentId { get; set; } = string.Empty;
    [DynamoDbAttribute("content")]
    public string Content { get; set; } = string.Empty;
    [DynamoDbAttribute("authorId")]
    public string AuthorId { get; set; } = string.Empty;
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
