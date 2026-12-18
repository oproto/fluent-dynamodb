namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>
/// The <c>DateTimeEnforcement</c> setting (GitHub issue #330): the entity default on <c>[DynamoDbTable]</c>, the override on a
/// property, a nested type with its own default and a key component with <c>[Extracted(DateTimeKind, DateTimeEnforcement)]</c>.
/// A <c>Strict</c> setting makes the generated code check the <c>Kind</c> of the value (a mapped property, a collection element, a
/// key component); <c>Declared</c> and <c>Lenient</c> add nothing at run time.
/// </summary>
[DynamoDbTable("enforcementEvents", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class EnforcementEvent
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public DateTime Day { get; set; }

    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    // The entity default applies
    [DynamoDbAttribute("created", DateTimeKind = DateTimeKind.Utc)]
    public DateTime CreatedAt { get; set; }

    // A property overrides the entity default, also with Lenient
    [DynamoDbAttribute("updated", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public DateTime? UpdatedAt { get; set; }

    [DynamoDbAttribute("seen", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Lenient)]
    public List<DateTime> SeenAt { get; set; } = new();

    [DynamoDbAttribute("marks", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public Dictionary<string, DateTime> Marks { get; set; } = new();

    // A nested type resolves its own setting
    [DynamoDbMap]
    [DynamoDbAttribute("window")]
    public EnforcementWindow Window { get; set; } = new();
}

/// <summary>A nested map type with its own <c>DateTimeEnforcement</c> default.</summary>
[DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class EnforcementWindow
{
    [DynamoDbAttribute("from", DateTimeKind = DateTimeKind.Utc)]
    public DateTime From { get; set; }

    [DynamoDbAttribute("to", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Declared)]
    public DateTime To { get; set; }
}

/// <summary>A <c>Strict</c> entity (GitHub issue #330): every <c>DateTime</c> declares its kind, and the mapper checks the <c>Kind</c> of each value.</summary>
[DynamoDbTable("strictOrders", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictOrder
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("created", DateTimeKind = DateTimeKind.Utc)]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("shipped", DateTimeKind = DateTimeKind.Local, Format = "o")]
    public DateTime? ShippedAt { get; set; }
    [DynamoDbAttribute("events", DateTimeKind = DateTimeKind.Utc)]
    public List<DateTime> Events { get; set; } = new();
    [DynamoDbAttribute("marks", DateTimeKind = DateTimeKind.Utc)]
    public Dictionary<string, DateTime> Marks { get; set; } = new();
}
