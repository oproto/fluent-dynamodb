using Oproto.FluentDynamoDb.Attributes;

namespace ConsumerApp;

// Issue #383: a Format or key specifier with a backslash, a double quote or a verbatim string literal is written into
// the generated code as an escaped string literal. This project compiles only if every generated literal is valid C#.
[DynamoDbTable("format_escaping")]
public partial class FormatEscapingItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // The repro of the issue: the pattern is yyyy-MM-ddTHH:mm:ss\Z
    [DynamoDbAttribute("seen_at", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:ss\\Z")]
    public System.DateTime When { get; set; }

    [DynamoDbAttribute("seen_verbatim", DateTimeKind = System.DateTimeKind.Utc, Format = @"yyyy-MM-ddTHH:mm:ss\Z")]
    public System.DateTime? WhenVerbatim { get; set; }

    [DynamoDbAttribute("seen_offset", Format = "yyyy-MM-ddTHH:mm:ss\\Z")]
    public System.DateTimeOffset Offset { get; set; }

    [DynamoDbAttribute("seen_day", Format = "yyyy\\-MM\\-dd")]
    public System.DateOnly Day { get; set; }

    [DynamoDbAttribute("amount", Format = "0.00\\0")]
    public decimal Amount { get; set; }
}

[DynamoDbTable("format_escaping_time")]
public partial class FormatEscapingTimeItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("quoted", Format = "HH\"h\"mm")]
    public System.TimeOnly Quoted { get; set; }

    [DynamoDbAttribute("quotedVerbatim", Format = @"HH""h""mm")]
    public System.TimeOnly QuotedVerbatim { get; set; }
}

[DynamoDbTable("format_escaping_key")]
public partial class FormatEscapingKeyItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("G#{Day:yyyy-MM-ddTHH:mm:ss\\Z}#M#{Marker}")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public System.DateTime Day { get; set; }

    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed(@"T#{Time:HH\:mm}#N#{Name}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public System.TimeOnly Time { get; set; }

    [Extracted("Sk", 1)]
    public string Name { get; set; } = string.Empty;
}
