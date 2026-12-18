using Oproto.FluentDynamoDb.Attributes;
namespace ConsumerApp;

// GitHub issue #330, PR 4: a DateTimeEnforcement.Strict entity in a consumer project with no ambient usings. The generated code calls
// Oproto.FluentDynamoDb.Utility.DateTimeKindGuard by its full name, so this project compiles only if that class is public and the
// generated text needs no using. Every DateTime declares its kind (DYNDB149 is an error), and the nested type resolves its own mode.
public partial class StrictDateTimeTable;

[DynamoDbTable(typeof(StrictDateTimeTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictDateTimeItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("stamp_day", DateTimeKind = System.DateTimeKind.Utc)]
    public System.DateTime Day { get; set; }

    [DynamoDbAttribute("created", DateTimeKind = System.DateTimeKind.Utc)]
    public System.DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("updated", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:sszzz")]
    public System.DateTime? UpdatedAt { get; set; }

    [DynamoDbAttribute("opens", DateTimeKind = System.DateTimeKind.Unspecified)]
    public System.DateTime Opens { get; set; }

    [Sensitive]
    [DynamoDbAttribute("birth", DateTimeKind = System.DateTimeKind.Utc)]
    public System.DateTime Birth { get; set; }

    [DynamoDbAttribute("dates", DateTimeKind = System.DateTimeKind.Utc)]
    public System.Collections.Generic.List<System.DateTime> Dates { get; set; } = new System.Collections.Generic.List<System.DateTime>();

    [DynamoDbMap]
    [DynamoDbAttribute("nested_value")]
    public StrictDateTimeInner? Inner { get; set; }
}

[DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictDateTimeInner
{
    [DynamoDbAttribute("moment", DateTimeKind = System.DateTimeKind.Utc)]
    public System.DateTime Moment { get; set; }
}

public partial class StrictDateTimeExpiringTable;

[DynamoDbTable(typeof(StrictDateTimeExpiringTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictDateTimeExpiringItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [TimeToLive]
    [DynamoDbAttribute("expires")]
    public System.DateTime Expires { get; set; }
}
public partial class StrictDateTimeKeyedTable;
[DynamoDbTable(typeof(StrictDateTimeKeyedTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictDateTimeKeyedItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = System.DateTimeKind.Utc)]
    public System.DateTime Day { get; set; }
    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("S#{Stamp:yyyy-MM-ddTHH:mm:ssK}#{Zone}")]
    public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0, DateTimeKind = System.DateTimeKind.Local, DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public System.DateTime Stamp { get; set; }
    [Extracted("Sk", 1)]
    public string Zone { get; set; } = string.Empty;
}
