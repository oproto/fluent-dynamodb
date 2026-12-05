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
    [DynamoDbAttribute("localONullable", DateTimeKind = DateTimeKind.Local, Format = "o")] public DateTime? LocalONullable { get; set; }
    [DynamoDbAttribute("localNoFormatNullable", DateTimeKind = DateTimeKind.Local)] public DateTime? LocalNoFormatNullable { get; set; }
    [DynamoDbAttribute("unspecifiedPlain", DateTimeKind = DateTimeKind.Unspecified, Format = "yyyy-MM-dd HH:mm:ss")] public DateTime UnspecifiedPlain { get; set; }
    [DynamoDbAttribute("unspecifiedONullable", DateTimeKind = DateTimeKind.Unspecified, Format = "o")] public DateTime? UnspecifiedONullable { get; set; }
    [DynamoDbAttribute("unspecifiedNoFormatNullable", DateTimeKind = DateTimeKind.Unspecified)] public DateTime? UnspecifiedNoFormatNullable { get; set; }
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
    [DynamoDbAttribute("localONullable")] public DateTime? LocalONullable { get; set; }
    [DynamoDbAttribute("localNoFormatNullable")] public DateTime? LocalNoFormatNullable { get; set; }
    [DynamoDbAttribute("unspecifiedPlain")] public DateTime UnspecifiedPlain { get; set; }
    [DynamoDbAttribute("unspecifiedONullable")] public DateTime? UnspecifiedONullable { get; set; }
    [DynamoDbAttribute("unspecifiedNoFormatNullable")] public DateTime? UnspecifiedNoFormatNullable { get; set; }
}
#pragma warning restore PROJ101

/// <summary>
/// Generated table class for the encrypted DateTime kind round-trip tests (GitHub issue #299).
/// </summary>
public partial class DateTimeKindEncryptedE2eTable;
/// <summary>An entity with <c>[Encrypted]</c> DateTime properties of every declared kind.</summary>
[DynamoDbTable(typeof(DateTimeKindEncryptedE2eTable))]
public partial class DateTimeKindEncryptedE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("encUtc", DateTimeKind = DateTimeKind.Utc)] public DateTime EncUtc { get; set; }
    [Encrypted] [DynamoDbAttribute("encUtcNullable", DateTimeKind = DateTimeKind.Utc)] public DateTime? EncUtcNullable { get; set; }
    [Encrypted] [DynamoDbAttribute("encLocal", DateTimeKind = DateTimeKind.Local)] public DateTime EncLocal { get; set; }
    [Encrypted] [DynamoDbAttribute("encUnspecified", DateTimeKind = DateTimeKind.Unspecified)] public DateTime EncUnspecified { get; set; }
}
#pragma warning disable PROJ101
/// <summary>Projection of <see cref="DateTimeKindEncryptedE2eItem"/>.</summary>
[DynamoDbProjection(typeof(DateTimeKindEncryptedE2eItem))]
public partial class DateTimeKindEncryptedE2eView
{
    [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("encUtc")] public DateTime EncUtc { get; set; }
    [DynamoDbAttribute("encUtcNullable")] public DateTime? EncUtcNullable { get; set; }
    [DynamoDbAttribute("encLocal")] public DateTime EncLocal { get; set; }
    [DynamoDbAttribute("encUnspecified")] public DateTime EncUnspecified { get; set; }
}
#pragma warning restore PROJ101
