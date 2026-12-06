using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Entities for the key text tests of a date or time component with a format specifier (GitHub issues #295 and #304):
// the specifier that writes the text also reads it, so a day-first specifier is never read month first.
// The last entity covers the integer types that Keys.Extract*Components and [Extracted] could not read.

public partial class KeyTextSpecDayFirstTable;

[DynamoDbTable(typeof(KeyTextSpecDayFirstTable))]
public partial class KeyTextSpecDayFirstItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("D#{Day:dd.MM.yyyy}#{Seq}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)] public DateOnly Day { get; set; }
    [Extracted("Sk", 1)] public int Seq { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

public partial class KeyTextSpecCompactTable;

[DynamoDbTable(typeof(KeyTextSpecCompactTable))]
public partial class KeyTextSpecCompactItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("C#{Day:yyyyMMdd}#{Seq}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)] public DateOnly Day { get; set; }
    [Extracted("Sk", 1)] public int Seq { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

public partial class KeyTextSpecStampTable;

[DynamoDbTable(typeof(KeyTextSpecStampTable))]
public partial class KeyTextSpecStampItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("T#{Stamp:dd/MM/yyyy HH:mm}#{Seq}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)] public DateTime Stamp { get; set; }
    [Extracted("Sk", 1)] public int Seq { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

public partial class KeyTextSpecOffsetTable;

[DynamoDbTable(typeof(KeyTextSpecOffsetTable))]
public partial class KeyTextSpecOffsetItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("O#{Stamp:dd/MM/yyyy HH:mm zzz}#{Seq}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)] public DateTimeOffset Stamp { get; set; }
    [Extracted("Sk", 1)] public int Seq { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

public partial class KeyTextSpecClockTable;

[DynamoDbTable(typeof(KeyTextSpecClockTable))]
public partial class KeyTextSpecClockItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("K#{Clock:HHmm}#{Seq}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)] public TimeOnly Clock { get; set; }
    [Extracted("Sk", 1)] public int Seq { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

public partial class KeyTextSpecIntegersTable;

[DynamoDbTable(typeof(KeyTextSpecIntegersTable))]
public partial class KeyTextSpecIntegersItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("N#{A}#{B}#{C}#{D}#{E}#{F}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)] public short A { get; set; }
    [Extracted("Sk", 1)] public ushort B { get; set; }
    [Extracted("Sk", 2)] public uint C { get; set; }
    [Extracted("Sk", 3)] public ulong D { get; set; }
    [Extracted("Sk", 4)] public byte E { get; set; }
    [Extracted("Sk", 5)] public sbyte F { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
