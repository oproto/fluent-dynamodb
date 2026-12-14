using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>Generated table class for the <c>DateTimeEnforcement.Strict</c> tests (GitHub issue #330).</summary>
public partial class DateTimeStrictE2eTable;

/// <summary>A <c>Strict</c> entity with a <c>DateTime</c> of each declared kind, a nullable, a list, a map and an encrypted value.</summary>
[DynamoDbTable(typeof(DateTimeStrictE2eTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class DateTimeStrictE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("at_utc", DateTimeKind = DateTimeKind.Utc)] public DateTime AtUtc { get; set; }
    [DynamoDbAttribute("at_utc_nullable", DateTimeKind = DateTimeKind.Utc)] public DateTime? AtUtcNullable { get; set; }
    [DynamoDbAttribute("at_local", DateTimeKind = DateTimeKind.Local)] public DateTime AtLocal { get; set; }
    [DynamoDbAttribute("at_wall", DateTimeKind = DateTimeKind.Unspecified)] public DateTime AtWall { get; set; }
    [DynamoDbAttribute("dates", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Dates { get; set; } = new();
    [DynamoDbAttribute("meta", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> Meta { get; set; } = new();
    [Encrypted] [DynamoDbAttribute("secret_utc", DateTimeKind = DateTimeKind.Utc)] public DateTime SecretUtc { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

/// <summary>Generated table class for the <c>Strict</c> key component tests (GitHub issue #330, PR 6).</summary>
public partial class DateTimeStrictKeyE2eTable;

/// <summary>
/// A <c>Strict</c> entity whose partition key has a <c>Utc</c> component without a specifier and whose sort key has a <c>Local</c>
/// component with a specifier (the declared kind of a key component asserts and never converts).
/// </summary>
[DynamoDbTable(typeof(DateTimeStrictKeyE2eTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class DateTimeStrictKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Day", "Marker", Separator = "#")] public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [Extracted("Pk", 1)] public string Marker { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("S#{Stamp:yyyy-MM-ddTHH:mm:ssK}#{Zone}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Stamp { get; set; }
    [Extracted("Sk", 1)] public string Zone { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

/// <summary>Generated table class of the Lenient twin of <see cref="DateTimeStrictKeyE2eItem"/>, which shares its table.</summary>
public partial class DateTimeLenientKeyE2eTable;

/// <summary>The Lenient twin: the same keys and the same stored text, with no check. It writes the items that a pre-<c>Strict</c> application wrote.</summary>
[DynamoDbTable(typeof(DateTimeLenientKeyE2eTable))]
public partial class DateTimeLenientKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Day", "Marker", Separator = "#")] public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [Extracted("Pk", 1)] public string Marker { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("S#{Stamp:yyyy-MM-ddTHH:mm:ssK}#{Zone}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Stamp { get; set; }
    [Extracted("Sk", 1)] public string Zone { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
