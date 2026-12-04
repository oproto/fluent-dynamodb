using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>
/// Generated table class for the DateTime kind and format round-trip tests (GitHub issue #299).
/// </summary>
public partial class DateTimeKindFormatE2eTable;
/// <summary>
/// Entity with a DateTime property for every combination of <c>DateTimeKind</c> (Utc, Local, Unspecified, none)
/// with and without a <c>Format</c>, so each is read back under several machine time zones.
/// </summary>
[DynamoDbTable(typeof(DateTimeKindFormatE2eTable))]
public partial class DateTimeKindFormatE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("utcO", DateTimeKind = DateTimeKind.Utc, Format = "o")] public DateTime UtcO { get; set; }
    [DynamoDbAttribute("utcONullable", DateTimeKind = DateTimeKind.Utc, Format = "o")] public DateTime? UtcONullable { get; set; }
    [DynamoDbAttribute("utcPlain", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd HH:mm:ss")] public DateTime UtcPlain { get; set; }
    [DynamoDbAttribute("utcNoFormat", DateTimeKind = DateTimeKind.Utc)] public DateTime UtcNoFormat { get; set; }
    [DynamoDbAttribute("utcList")] public List<DateTime> UtcList { get; set; } = new();
    [DynamoDbAttribute("localO", DateTimeKind = DateTimeKind.Local, Format = "o")] public DateTime LocalO { get; set; }
    [DynamoDbAttribute("localPlain", DateTimeKind = DateTimeKind.Local, Format = "yyyy-MM-dd HH:mm:ss")] public DateTime LocalPlain { get; set; }
    [DynamoDbAttribute("localNoFormat", DateTimeKind = DateTimeKind.Local)] public DateTime LocalNoFormat { get; set; }
    [DynamoDbAttribute("unspecifiedO", DateTimeKind = DateTimeKind.Unspecified, Format = "o")] public DateTime UnspecifiedO { get; set; }
    [DynamoDbAttribute("unspecifiedNoFormat", DateTimeKind = DateTimeKind.Unspecified)] public DateTime UnspecifiedNoFormat { get; set; }
    [DynamoDbAttribute("noKindO", Format = "o")] public DateTime NoKindO { get; set; }
    [DynamoDbAttribute("noKindNoFormat")] public DateTime NoKindNoFormat { get; set; }
}
// The view repeats every property on purpose, to compare it with the entity read.
#pragma warning disable PROJ101
/// <summary>Projection of <see cref="DateTimeKindFormatE2eItem"/> with every DateTime shape.</summary>
[DynamoDbProjection(typeof(DateTimeKindFormatE2eItem))]
public partial class DateTimeKindFormatE2eView
{
    [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("utcO")] public DateTime UtcO { get; set; }
    [DynamoDbAttribute("utcONullable")] public DateTime? UtcONullable { get; set; }
    [DynamoDbAttribute("utcPlain")] public DateTime UtcPlain { get; set; }
    [DynamoDbAttribute("utcNoFormat")] public DateTime UtcNoFormat { get; set; }
    [DynamoDbAttribute("utcList")] public List<DateTime> UtcList { get; set; } = new();
    [DynamoDbAttribute("localO")] public DateTime LocalO { get; set; }
    [DynamoDbAttribute("localPlain")] public DateTime LocalPlain { get; set; }
    [DynamoDbAttribute("localNoFormat")] public DateTime LocalNoFormat { get; set; }
    [DynamoDbAttribute("unspecifiedO")] public DateTime UnspecifiedO { get; set; }
    [DynamoDbAttribute("unspecifiedNoFormat")] public DateTime UnspecifiedNoFormat { get; set; }
    [DynamoDbAttribute("noKindO")] public DateTime NoKindO { get; set; }
    [DynamoDbAttribute("noKindNoFormat")] public DateTime NoKindNoFormat { get; set; }
}
#pragma warning restore PROJ101
