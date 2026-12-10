using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
// Entities for the key attribute type end-to-end tests (GitHub issues #354 and #355): table creation declares each key
// with the attribute type that the mapper writes, so a Put succeeds on a table that CreateTableAsync made.
public partial class SbyteKeyE2eTable;
/// <summary>
/// An <c>sbyte</c> partition key, sort key and index keys. An <c>sbyte</c> is stored as a number (N). The table has two
/// entities, so its index is a plain <c>DynamoDbIndex</c> (a typed index class of a single-entity table gives CS0108).
/// </summary>
[DynamoDbTable(typeof(SbyteKeyE2eTable), IsDefault = true)]
public partial class SbyteKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public sbyte Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public sbyte Sk { get; set; }
    [GsiPartitionKey("sbyte-index", Name = "SbyteIndex")] [DynamoDbAttribute("k")] public sbyte K { get; set; }
    [GsiSortKey("sbyte-index")] [DynamoDbAttribute("k2")] public sbyte K2 { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
/// <summary>A second entity of <see cref="SbyteKeyE2eTable"/>.</summary>
[DynamoDbTable(typeof(SbyteKeyE2eTable))]
public partial class SbyteKeyE2eOther
{
    [PartitionKey] [DynamoDbAttribute("pk")] public sbyte Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public sbyte Sk { get; set; }
}
public partial class FormattedKeyE2eTable;
/// <summary>
/// Number keys with a <c>Format</c>: the mapper writes <c>00042</c> as text (S), so table creation declares S. The
/// index keys do the same. The table has two entities, so its indexes are plain <c>DynamoDbIndex</c> classes.
/// </summary>
[DynamoDbTable(typeof(FormattedKeyE2eTable), IsDefault = true)]
public partial class FormattedKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk", Format = "D5")] public int Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk", Format = "D8")] public long Sk { get; set; }
    [GsiPartitionKey("fint-index", Name = "FormattedIndex")] [DynamoDbAttribute("k_fint", Format = "D5")] public int FormattedIntKey { get; set; }
    [GsiSortKey("fint-index")] [DynamoDbAttribute("k_fdec", Format = "F2")] public decimal FormattedDecimalKey { get; set; }
    [GsiPartitionKey("plain-index", Name = "PlainIndex")] [DynamoDbAttribute("k_plain")] public int PlainIntKey { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
/// <summary>A second entity of <see cref="FormattedKeyE2eTable"/>.</summary>
[DynamoDbTable(typeof(FormattedKeyE2eTable))]
public partial class FormattedKeyE2eOther
{
    [PartitionKey] [DynamoDbAttribute("pk", Format = "D5")] public int Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk", Format = "D8")] public long Sk { get; set; }
}
public partial class NonStringPartitionKeyE2eTable;
/// <summary>
/// An entity whose partition key is an <c>int</c>, with related lines. The composite query groups the items of the
/// result by <c>GetPartitionKey(item)</c> (GitHub issue #356), so that method must return a different text for each key.
/// </summary>
[DynamoDbTable(typeof(NonStringPartitionKeyE2eTable), IsDefault = true)]
[Scannable]
public partial class IntPartitionKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public int Pk { get; set; }
    [SortKey(Prefix = "INV")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
    [RelatedEntity("INV#*#LINE#*", EntityType = typeof(IntPartitionKeyE2eLine))] public List<IntPartitionKeyE2eLine> Lines { get; set; } = new();
}
/// <summary>A line of <see cref="IntPartitionKeyE2eItem"/>.</summary>
[DynamoDbTable(typeof(NonStringPartitionKeyE2eTable))]
public partial class IntPartitionKeyE2eLine
{
    [PartitionKey] [DynamoDbAttribute("pk")] public int Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
}
public partial class GuidPartitionKeyE2eTable;
/// <summary>An entity whose partition key is a <c>Guid</c> (stored as S), with related lines.</summary>
[DynamoDbTable(typeof(GuidPartitionKeyE2eTable), IsDefault = true)]
[Scannable]
public partial class GuidPartitionKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public Guid Pk { get; set; }
    [SortKey(Prefix = "INV")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
    [RelatedEntity("INV#*#LINE#*", EntityType = typeof(GuidPartitionKeyE2eLine))] public List<GuidPartitionKeyE2eLine> Lines { get; set; } = new();
}
/// <summary>A line of <see cref="GuidPartitionKeyE2eItem"/>.</summary>
[DynamoDbTable(typeof(GuidPartitionKeyE2eTable))]
public partial class GuidPartitionKeyE2eLine
{
    [PartitionKey] [DynamoDbAttribute("pk")] public Guid Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
}
public partial class DateTimePartitionKeyE2eTable;
/// <summary>An entity whose partition key is a <c>DateTime</c> (stored as S with seven fraction digits), with related lines.</summary>
[DynamoDbTable(typeof(DateTimePartitionKeyE2eTable), IsDefault = true)]
[Scannable]
public partial class DateTimePartitionKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public DateTime Pk { get; set; }
    [SortKey(Prefix = "INV")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
    [RelatedEntity("INV#*#LINE#*", EntityType = typeof(DateTimePartitionKeyE2eLine))] public List<DateTimePartitionKeyE2eLine> Lines { get; set; } = new();
}
/// <summary>A line of <see cref="DateTimePartitionKeyE2eItem"/>.</summary>
[DynamoDbTable(typeof(DateTimePartitionKeyE2eTable))]
public partial class DateTimePartitionKeyE2eLine
{
    [PartitionKey] [DynamoDbAttribute("pk")] public DateTime Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
}
/// <summary>Constants for the <c>Format</c> of <see cref="ConstantFormatE2eItem"/> (GitHub issue #379).</summary>
public static class ConstantFormats
{
    public const string Money = "F2";
    public const string Padded = "D5";
    public const string Number = "D";
    public const string Day = "yyyy-MM-dd";
    public const string UsDate = "MM/dd/yyyy";
    public const string Clock = "HH:mm";
}
public partial class ConstantFormatE2eTable;
/// <summary>
/// <c>Format</c> spelled as a constant on number, enum and <c>DateTimeOffset</c> properties
/// and on a number sort key (GitHub issue #379). The generator read only a string literal before 1.2, so these properties
/// were written without their format: numbers as <c>N</c>, an enum as its name, a number key with attribute type <c>N</c>.
/// </summary>
[DynamoDbTable(typeof(ConstantFormatE2eTable), IsDefault = true)]
public partial class ConstantFormatE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk", Format = ConstantFormats.Money)] public decimal Sk { get; set; }
    [DynamoDbAttribute("amount", Format = ConstantFormats.Money)] public decimal Amount { get; set; }
    [DynamoDbAttribute("count", Format = ConstantFormats.Padded)] public int Count { get; set; }
    [DynamoDbAttribute("day_of_week", Format = ConstantFormats.Number)] public DayOfWeek Weekday { get; set; }
    [DynamoDbAttribute("offset", Format = ConstantFormats.Day)] public DateTimeOffset Offset { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class ConstantFormatDateE2eTable;
/// <summary>
/// <c>Format</c> spelled as a constant on <c>DateOnly</c> and <c>TimeOnly</c> properties (GitHub issue #379). It is a second
/// entity so that no entity has three complex properties (DYNDB027).
/// </summary>
[DynamoDbTable(typeof(ConstantFormatDateE2eTable), IsDefault = true)]
public partial class ConstantFormatDateE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("date", Format = ConstantFormats.UsDate)] public DateOnly Date { get; set; }
    [DynamoDbAttribute("time", Format = ConstantFormats.Clock)] public TimeOnly Time { get; set; }
}
