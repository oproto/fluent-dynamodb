// Generator corpus: entities that exercise generator branches no other IntegrationTests entity reaches
// (for example enum, DateOnly/TimeOnly, complex and compound discriminators, default and lazy blob
// providers, constant keys). They are compile-time only: no test uses them and none needs DynamoDB.
// scripts/generated-output-diff.sh includes this project, so a generator refactor that changes the
// output for any of these entities shows up in its comparison.
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorCorpus;

/// <summary>Computed partition key with separator, extracted components.</summary>
[DynamoDbTable("corpus-events", IsDefault = true)]
[GenerateEntityProperty(Name = "Events")]
public partial class EventItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Year", "Month", "Day", Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)] public int Year { get; set; }
    [Extracted("Pk", 1)] public int Month { get; set; }
    [Extracted("Pk", 2)] public int Day { get; set; }

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
}

/// <summary>Named and positional format computed keys, format specifiers, GSI with computed key.</summary>
[DynamoDbTable("corpus-invoice-lines", IsDefault = true)]
[GenerateEntityProperty(Name = "InvoiceLines")]
public partial class InvoiceLineItem
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)] public string InvoiceId { get; set; } = string.Empty;
    [Extracted("Sk", 1)] public int LineNumber { get; set; }

    [GsiPartitionKey("by-day")]
    [DynamoDbAttribute("gsi1pk")]
    [Computed("DAY#{Day:yyyy-MM-dd}")]
    public string Gsi1Pk { get; set; } = string.Empty;

    [Extracted("Gsi1Pk", 0)] public DateTime Day { get; set; }

    [GsiSortKey("by-day")]
    [DynamoDbAttribute("gsi1sk")]
    [Computed("Sequence", Format = "SEQ#{0:D4}")]
    public string Gsi1Sk { get; set; } = string.Empty;

    [Extracted("Gsi1Sk", 0)] public int Sequence { get; set; }

    [DynamoDbAttribute("amount", Format = "F2")] public decimal Amount { get; set; }
}

/// <summary>Prefixed keys with custom separator, constant keys.</summary>
[DynamoDbTable("corpus-prefixed", IsDefault = true)]
[GenerateEntityProperty(Name = "Prefixed")]
public partial class PrefixedItem
{
    [PartitionKey(Prefix = "USER", Separator = "_")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "PROFILE", Separator = ":")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
}

[DynamoDbTable("corpus-constant-keys", IsDefault = true)]
[GenerateEntityProperty(Name = "Customers")]
public partial class ConstantKeyCustomer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => "PROFILE";

    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
}

[DynamoDbTable("corpus-config", IsDefault = true)]
[GenerateEntityProperty(Name = "Settings")]
public partial class AppSettings
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; } = "APP_CONFIG";

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; } = "SETTINGS";

    [DynamoDbAttribute("theme")] public string Theme { get; set; } = string.Empty;
}
