using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>Second-level map of <see cref="DateTimeNestedInner"/> (GitHub issue #382).</summary>
[DynamoDbEntity]
public partial class DateTimeNestedDeep
{
    [DynamoDbAttribute("seen_at", DateTimeKind = DateTimeKind.Utc)] public DateTime SeenAt { get; set; }
}

/// <summary>
/// A nested map whose attribute names are not the camel-case form of the property names, and whose <c>DateTime</c>
/// properties declare a kind and a format (GitHub issue #382): an update through a nested path must write the same
/// attribute name, kind and format as a Put.
/// </summary>
[DynamoDbEntity]
public partial class DateTimeNestedInner
{
    [DynamoDbAttribute("at_utc", DateTimeKind = DateTimeKind.Utc)] public DateTime AtUtc { get; set; }
    [DynamoDbAttribute("at_utc_nullable", DateTimeKind = DateTimeKind.Utc)] public DateTime? AtUtcNullable { get; set; }
    [DynamoDbAttribute("at_utc_date", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd")] public DateTime AtUtcDate { get; set; }
    [DynamoDbAttribute("at_local", DateTimeKind = DateTimeKind.Local)] public DateTime AtLocal { get; set; }
    [DynamoDbAttribute("at_none")] public DateTime AtNone { get; set; }
    [DynamoDbAttribute("display_name")] public string DisplayName { get; set; } = string.Empty;
    [DynamoDbAttribute("hit_count")] public int HitCount { get; set; }
    [DynamoDbAttribute("city")] public string City { get; set; } = string.Empty;
    [DynamoDbMap] [DynamoDbAttribute("deep_map")] public DateTimeNestedDeep Deep { get; set; } = new();
}

/// <summary>Generated table class of the nested DateTime tests (GitHub issue #382).</summary>
public partial class DateTimeNestedE2eTable;

/// <summary>Host of <see cref="DateTimeNestedInner"/>.</summary>
[DynamoDbTable(typeof(DateTimeNestedE2eTable))]
public partial class DateTimeNestedHost
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("host_name")] public string HostName { get; set; } = string.Empty;
    [DynamoDbMap] [DynamoDbAttribute("inner_map")] public DateTimeNestedInner Inner { get; set; } = new();
}
