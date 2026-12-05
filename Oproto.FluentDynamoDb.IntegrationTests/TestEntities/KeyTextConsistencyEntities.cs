using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Entities for the computed key text consistency tests (GitHub issue #326). Each entity has a computed partition key
// and a computed sort key that both use a Format. The mapper writes the key text on Put, the generated Keys class and
// the typed Get/Delete/Update overloads write it for a lookup. The two must produce the same text.
//
// "fmt" is a Format without a specifier on any placeholder, "fmtmix" is a Format where one placeholder has a
// specifier and another has none, "sep" is the Separator form.

public partial class KeyTextDateTimeATable;

/// <summary>DateTime and string components. Partition key: fmt. Sort key: fmtmix (DateTime without a specifier, int with D4).</summary>
[DynamoDbTable(typeof(KeyTextDateTimeATable))]
public partial class KeyTextDateTimeAItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("G#{Day}#M#{Marker}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceDate}#LINE#{LineNumber:D4}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public DateTime Day { get; set; }

    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public DateTime InvoiceDate { get; set; }

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;
}

public partial class KeyTextDateTimeBTable;

/// <summary>The same shapes as <see cref="KeyTextDateTimeAItem"/> with the key roles swapped: partition key fmtmix, sort key fmt.</summary>
[DynamoDbTable(typeof(KeyTextDateTimeBTable))]
public partial class KeyTextDateTimeBItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("INVOICE#{InvoiceDate}#LINE#{LineNumber:D4}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("G#{Day}#M#{Marker}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public DateTime InvoiceDate { get; set; }

    [Extracted("Pk", 1)]
    public int LineNumber { get; set; }

    [Extracted("Sk", 0)]
    public DateTime Day { get; set; }

    [Extracted("Sk", 1)]
    public string Marker { get; set; } = string.Empty;

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;
}

public partial class KeyTextDateTimeSeparatorTable;

/// <summary>DateTime in the Separator form. Both sides already write the same text, the test pins it.</summary>
[DynamoDbTable(typeof(KeyTextDateTimeSeparatorTable))]
public partial class KeyTextDateTimeSeparatorItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("InvoiceDate", "LineNumber", Separator = "#")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public DateTime Day { get; set; }

    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public DateTime InvoiceDate { get; set; }

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;
}

public partial class KeyTextInvariantTable;

/// <summary>int and string components, text that agrees today. Partition key: fmt. Sort key: fmtmix.</summary>
[DynamoDbTable(typeof(KeyTextInvariantTable))]
public partial class KeyTextInvariantItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("G#{Count}#M#{Marker}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("H#{Label}#N#{Seq:D4}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public int Count { get; set; }

    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string Label { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int Seq { get; set; }

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;
}

public partial class KeyTextDecimalTable;

/// <summary>decimal components. Partition key: fmtmix. Sort key: fmt. The text is culture-dependent in de-DE and stays as it is in this change.</summary>
[DynamoDbTable(typeof(KeyTextDecimalTable))]
public partial class KeyTextDecimalItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("G#{Amount}#N#{Seq:D4}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("H#{Price}#M#{Marker}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public decimal Amount { get; set; }

    [Extracted("Pk", 1)]
    public int Seq { get; set; }

    [Extracted("Sk", 0)]
    public decimal Price { get; set; }

    [Extracted("Sk", 1)]
    public string Marker { get; set; } = string.Empty;

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;
}
