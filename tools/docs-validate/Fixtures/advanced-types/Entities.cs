// Fixture "advanced-types": the Product, Session, Appointment and Document entities docs/advanced-topics/AdvancedTypes.md
// builds its usage examples on. Product, Session and Appointment share the multi-entity table "app" (generated class
// AppTable: table.Products, table.Sessions, table.Appointments); Document has its own table "documents" (generated
// class DocumentsTable: table.Documents), because the page configures a JSON serializer for that table only.
// The entities match the definition blocks of that page. Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("app", IsDefault = true)]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("tags")]
    public HashSet<string>? Tags { get; set; }

    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string>? Metadata { get; set; }
}

[DynamoDbTable("app")]
public partial class Session
{
    [PartitionKey]
    [DynamoDbAttribute("session_id")]
    public string SessionId { get; set; } = string.Empty;

    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

[DynamoDbTable("app")]
public partial class Appointment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AppointmentId { get; set; } = string.Empty;

    [DynamoDbAttribute("scheduled_time")]
    public DateTimeOffset ScheduledTime { get; set; }

    [DynamoDbAttribute("reminder_time")]
    public DateTimeOffset? ReminderTime { get; set; }
}

public class DocumentContent
{
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public Dictionary<string, string> Metadata { get; set; } = new();
    public List<string> Tags { get; set; } = new();
}

public class ComplexContent
{
    public string Summary { get; set; } = string.Empty;
}

public class SensitiveContent
{
    public string Notes { get; set; } = string.Empty;
}

[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("doc_id")]
    public string DocumentId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "DOC";

    [DynamoDbAttribute("content")]
    [JsonBlob]
    public DocumentContent Content { get; set; } = new();
}
