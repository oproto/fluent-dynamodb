// Fixture "expression-formatting": the entities docs/core-features/ExpressionFormatting.md builds its examples on,
// in one multi-entity table (generated class AppTable: table.Users, table.Orders, table.Events, table.Products,
// table.Sensors, table.Invoices, table.Accounts, table.Metrics). Partition keys carry a prefix, so every entity has
// a generated Keys.Pk(...) like the page's examples use.
// Attribute names avoid DynamoDB reserved words, so the format strings of the page work without aliases.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

public enum OrderStatus
{
    Pending,
    Processing,
    Shipped,
    Delivered,
    Cancelled
}

[DynamoDbTable("app", IsDefault = true)]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("user_name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("user_status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("user_type")]
    public string Type { get; set; } = string.Empty;

    [DynamoDbAttribute("user_level")]
    public string Level { get; set; } = string.Empty;

    [DynamoDbAttribute("user_data")]
    public string Data { get; set; } = string.Empty;

    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("updated_at")]
    public DateTime UpdatedAt { get; set; }

    [DynamoDbAttribute("last_seen")]
    public string LastSeen { get; set; } = string.Empty;

    [DynamoDbAttribute("is_active")]
    public bool IsActive { get; set; }

    [DynamoDbAttribute("is_verified")]
    public bool IsVerified { get; set; }

    [DynamoDbAttribute("version")]
    public int Version { get; set; }

    [DynamoDbAttribute("login_count")]
    public int LoginCount { get; set; }

    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();

    [DynamoDbAttribute("temp_data")]
    public string? TempData { get; set; }
}

[DynamoDbTable("app")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("order_status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("status_code")]
    public int StatusCode { get; set; }

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [DynamoDbAttribute("total_display")]
    public string TotalDisplay { get; set; } = string.Empty;

    [DynamoDbAttribute("display_date")]
    public string DisplayDate { get; set; } = string.Empty;

    [DynamoDbAttribute("sequence_key")]
    public string SequenceKey { get; set; } = string.Empty;

    [DynamoDbAttribute("items")]
    public List<string> Items { get; set; } = new();
}

[DynamoDbTable("app")]
public partial class Event
{
    [PartitionKey(Prefix = "EVENT")]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;

    [DynamoDbAttribute("event_timestamp")]
    public DateTime Timestamp { get; set; }

    [DynamoDbAttribute("date_key")]
    public string DateKey { get; set; } = string.Empty;

    [DynamoDbAttribute("month_key")]
    public string MonthKey { get; set; } = string.Empty;
}

[DynamoDbTable("app")]
public partial class Product
{
    [PartitionKey(Prefix = "PRODUCT")]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }

    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();
}

[DynamoDbTable("app")]
public partial class Sensor
{
    [PartitionKey(Prefix = "SENSOR")]
    [DynamoDbAttribute("pk")]
    public string SensorId { get; set; } = string.Empty;

    [DynamoDbAttribute("reading")]
    public decimal Reading { get; set; }
}

[DynamoDbTable("app")]
public partial class Invoice
{
    [PartitionKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("pk")]
    public string InvoiceId { get; set; } = string.Empty;

    [DynamoDbAttribute("invoice_number")]
    public string InvoiceNumber { get; set; } = string.Empty;
}

[DynamoDbTable("app")]
public partial class Account
{
    [PartitionKey(Prefix = "ACCOUNT")]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }

    [DynamoDbAttribute("balance_display")]
    public string BalanceDisplay { get; set; } = string.Empty;
}

[DynamoDbTable("app")]
public partial class Metric
{
    [PartitionKey(Prefix = "METRIC")]
    [DynamoDbAttribute("pk")]
    public string MetricId { get; set; } = string.Empty;

    [DynamoDbAttribute("success_rate")]
    public decimal SuccessRate { get; set; }

    [DynamoDbAttribute("success_rate_display")]
    public string SuccessRateDisplay { get; set; } = string.Empty;
}
