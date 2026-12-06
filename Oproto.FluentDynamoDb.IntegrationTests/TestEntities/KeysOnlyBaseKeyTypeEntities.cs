using Oproto.FluentDynamoDb.Attributes;
using KeysOnly = Oproto.FluentDynamoDb.Metadata.ProjectionType;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
// Entities for the keys-only record end-to-end tests of a base table key that is not a string (GitHub issue #293).
// Every entity has a partition key and a sort key of the types in its name and a keys-only GSI on a string, so the
// generated record <Name>KeysProjection holds the index key and both table keys. A key of the table is a bare key
// (no Prefix, no Computed): the type of the property is the type of the key.
// bool and byte[] are not DynamoDB key types, so they have no entity here. Ulid has none because the integration project
// has no Ulid package, and sbyte has none because table creation maps an sbyte key to S (see
// .agents/tasks/fix-key-types/issue-drafts/sbyte-index-key-attribute-type.md). The generator tests cover those types.
public partial class KeysOnlyGuidDateOnlyTable;
/// <summary>Guid partition key, DateOnly sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyGuidDateOnlyTable))]
public partial class KeysOnlyGuidDateOnlyItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public Guid Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public DateOnly Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyIntDecimalTable;
/// <summary>int partition key, decimal sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyIntDecimalTable))]
public partial class KeysOnlyIntDecimalItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public int Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public decimal Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyLongTimeSpanTable;
/// <summary>long partition key, TimeSpan sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyLongTimeSpanTable))]
public partial class KeysOnlyLongTimeSpanItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public long Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public TimeSpan Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyDateTimeOffsetTable;
/// <summary>DateTime partition key, DateTimeOffset sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyDateTimeOffsetTable))]
public partial class KeysOnlyDateTimeOffsetItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public DateTime Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public DateTimeOffset Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyEnumCharTable;
/// <summary>enum partition key, char sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyEnumCharTable))]
public partial class KeysOnlyEnumCharItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public KeysOnlyKeyColor Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public char Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyTimeOnlyULongTable;
/// <summary>TimeOnly partition key, ulong sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyTimeOnlyULongTable))]
public partial class KeysOnlyTimeOnlyULongItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public TimeOnly Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public ulong Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyUShortByteTable;
/// <summary>ushort partition key, byte sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyUShortByteTable))]
public partial class KeysOnlyUShortByteItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public ushort Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public byte Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyUIntDoubleTable;
/// <summary>uint partition key, double sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyUIntDoubleTable))]
public partial class KeysOnlyUIntDoubleItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public uint Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public double Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyStringFloatTable;
/// <summary>string partition key, float sort key: <c>GetPartitionKey()</c> is the partition key as it is.</summary>
[DynamoDbTable(typeof(KeysOnlyStringFloatTable))]
public partial class KeysOnlyStringFloatItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public float Sk { get; set; }
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyShortStringTable;
/// <summary>short partition key, string sort key: <c>GetSortKey()</c> is the sort key as it is.</summary>
[DynamoDbTable(typeof(KeysOnlyShortStringTable))]
public partial class KeysOnlyShortStringItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public short Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class KeysOnlyGsiTypedKeysTable;
/// <summary>Guid partition key, int sort key, and a keys-only GSI with a DateOnly partition key and a decimal sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyGsiTypedKeysTable))]
public partial class KeysOnlyGsiTypedKeysItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public Guid Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public int Sk { get; set; }
    [GsiPartitionKey("day-index", Name = "DayIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("day")] public DateOnly Day { get; set; }
    [GsiSortKey("day-index")]
    [DynamoDbAttribute("amount")] public decimal Amount { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

public partial class KeysOnlyFormattedBaseKeyTable;

/// <summary>An entity whose base table partition key is a <c>DateOnly</c> with a format, with a keys-only index.</summary>
[DynamoDbTable(typeof(KeysOnlyFormattedBaseKeyTable))]
public partial class KeysOnlyFormattedBaseKeyItem
{
    [PartitionKey] [DynamoDbAttribute("pk", Format = "MM/dd/yyyy")] public DateOnly Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("group-index", Name = "GroupIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("grp")] public string Group { get; set; } = string.Empty;
}
