using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>Generated table class for the DateTime condition and update tests (GitHub issues #378 and #382).</summary>
public partial class DateTimeConditionE2eTable;

/// <summary>
/// An entity with a <c>DateTime</c> column for each declared kind, with and without a <c>Format</c>, and a <c>DateTime</c>
/// sort key declared <c>Utc</c>: the property a lambda condition, filter, key condition or update value refers to.
/// It has no index, because every generated index class adds two CS0108 warnings; the index sort keys are covered by
/// <c>DeclaredDateTimeKindTests</c> with hand-written index metadata.
/// </summary>
[DynamoDbTable(typeof(DateTimeConditionE2eTable))]
public partial class DateTimeConditionE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk", DateTimeKind = DateTimeKind.Utc)] public DateTime Sk { get; set; }
    [DynamoDbAttribute("at_utc", DateTimeKind = DateTimeKind.Utc)] public DateTime AtUtc { get; set; }
    [DynamoDbAttribute("at_utc_nullable", DateTimeKind = DateTimeKind.Utc)] public DateTime? AtUtcNullable { get; set; }
    [DynamoDbAttribute("at_utc_date", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd")] public DateTime AtUtcDate { get; set; }
    [DynamoDbAttribute("at_utc_seconds", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:ss")] public DateTime AtUtcSeconds { get; set; }
    [DynamoDbAttribute("at_local", DateTimeKind = DateTimeKind.Local)] public DateTime AtLocal { get; set; }
    [DynamoDbAttribute("at_unspecified", DateTimeKind = DateTimeKind.Unspecified)] public DateTime AtUnspecified { get; set; }
    [DynamoDbAttribute("at_none")] public DateTime AtNone { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
