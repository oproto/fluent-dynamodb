// Fixture "format-specifiers": the entities docs/reference/FormatSpecifiers.md builds its examples on, in one
// multi-entity table (generated class AppTable: table.Users, table.Events, table.Schedules, table.Products,
// table.Orders, table.Metrics, table.Invoices, table.Accounts, table.Transactions).
// Attribute names avoid DynamoDB reserved words, so the format strings of the page work without aliases.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("app", IsDefault = true)]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("user_status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("last_login")]
    public DateTime LastLogin { get; set; }
    [DynamoDbAttribute("last_seen")]
    public string LastSeen { get; set; } = string.Empty;
    [DynamoDbAttribute("login_count")]
    public int LoginCount { get; set; }
    [DynamoDbAttribute("last_ip")]
    public string LastIp { get; set; } = string.Empty;
    [DynamoDbAttribute("is_active")]
    public bool IsActive { get; set; }
    [DynamoDbAttribute("last_seen_unix")]
    public long LastSeenUnix { get; set; }
}
[DynamoDbTable("app")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
    [DynamoDbAttribute("event_date")]
    public DateOnly EventDate { get; set; }
    [DynamoDbAttribute("display_date", Format = "MM/dd/yyyy")]
    public DateOnly DisplayDate { get; set; }
    [DynamoDbAttribute("year_month")]
    public string YearMonth { get; set; } = string.Empty;
}
[DynamoDbTable("app")]
public partial class Schedule
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ScheduleId { get; set; } = string.Empty;
    [DynamoDbAttribute("start_time")]
    public TimeOnly StartTime { get; set; }
    [DynamoDbAttribute("display_time", Format = "h:mm tt")]
    public TimeOnly DisplayTime { get; set; }
}
[DynamoDbTable("app")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
    [DynamoDbAttribute("weight")]
    public double Weight { get; set; }
}
[DynamoDbTable("app")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    [DynamoDbAttribute("order_status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("status_code")]
    public int StatusCode { get; set; }
    [DynamoDbAttribute("sequence_number")]
    public int SequenceNumber { get; set; }
    [DynamoDbAttribute("sequence_key")]
    public string SequenceKey { get; set; } = string.Empty;
    [DynamoDbAttribute("total_formatted")]
    public string TotalFormatted { get; set; } = string.Empty;
}
[DynamoDbTable("app")]
public partial class Metric
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string MetricId { get; set; } = string.Empty;
    [DynamoDbAttribute("success_rate")]
    public double SuccessRate { get; set; }
}
[DynamoDbTable("app")]
public partial class Invoice
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string InvoiceId { get; set; } = string.Empty;
    [DynamoDbAttribute("invoice_number")]
    public int InvoiceNumber { get; set; }
    [DynamoDbAttribute("formatted_number")]
    public string FormattedNumber { get; set; } = string.Empty;
}
[DynamoDbTable("app")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;
    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }
    [DynamoDbAttribute("balance_text")]
    public string BalanceText { get; set; } = string.Empty;
}
[DynamoDbTable("app")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;
    [DynamoDbAttribute("created_at", Format = "o")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("amount", Format = "F2")]
    public decimal Amount { get; set; }
    [DynamoDbAttribute("sequence", Format = "D10")]
    public int Sequence { get; set; }
}
