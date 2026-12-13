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
