#pragma warning disable BIDX012 // these entities truncate the index on purpose, to test the truncated forms
using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Entities of the blind index search end-to-end tests (DynamoDB Local). Each index property that is searched through a GSI
// declares the GSI; CreateTableAsync of the generated table class builds it.

/// <summary>Generated table class of <see cref="BiE2eSearchItem"/>.</summary>
public partial class BiE2eSearchTable;

/// <summary>
/// <c>ssn_idx</c> is vector V01 (default provider, version 1, no normalization, 256 bits) with a GSI; <c>email_idx</c> has no GSI
/// (a filter search).
/// </summary>
[DynamoDbTable(typeof(BiE2eSearchTable))]
[Scannable]
public partial class BiE2eSearchItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("label")] public string? Label { get; set; }
    [Encrypted] [DynamoDbAttribute("email")] public string? Email { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Email), Normalization = BlindIndexNormalization.Email)]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
}

/// <summary>Generated table class of <see cref="BiE2eSmallItem"/>.</summary>
public partial class BiE2eSmallTable;

/// <summary>An 8-bit index with a GSI: many values share a tag, so DynamoDB returns false positives.</summary>
[DynamoDbTable(typeof(BiE2eSmallTable))]
[Scannable]
public partial class BiE2eSmallItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn), Bits = 8)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>A projection of <see cref="BiE2eSearchItem"/> that lists the source of the index: a search through it is re-checked.</summary>
[DynamoDbProjection(typeof(BiE2eSearchItem))]
public partial class BiE2eSearchSummary
{
    public string Pk { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}
/// <summary>A projection of <see cref="BiE2eSearchItem"/> that does not list the source: a search through it is rejected.</summary>
[DynamoDbProjection(typeof(BiE2eSearchItem))]
public partial class BiE2eSearchLabelOnly
{
    public string Pk { get; set; } = string.Empty;
    public string? Label { get; set; }
}
/// <summary>A projection of <see cref="BiE2eSmallItem"/> that lists the source of its 8-bit index.</summary>
[DynamoDbProjection(typeof(BiE2eSmallItem))]
public partial class BiE2eSmallSummary
{
    public string Pk { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}
/// <summary>Generated table class of <see cref="BiE2eRotItem"/>.</summary>
public partial class BiE2eRotTable;

/// <summary>A rotation window: one source, two bound indexes (key versions 1 and 2, two providers), each with its own GSI.</summary>
[DynamoDbTable(typeof(BiE2eRotTable))]
[Scannable]
public partial class BiE2eRotItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local", Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index-v2")]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndexV2 { get; set; }
}

/// <summary>Generated table class of <see cref="BiE2eKmsItem"/>.</summary>
public partial class BiE2eKmsTable;

/// <summary>
/// A rotation window over two providers: <c>ssn_idx</c> uses the default provider (KMS behind a substitute client, vector DK1 for
/// the SSN of the specification) and <c>ssn_idx_local</c> uses the provider <c>local</c> (key version 2). Each has its own GSI.
/// </summary>
[DynamoDbTable(typeof(BiE2eKmsTable))]
[Scannable]
public partial class BiE2eKmsItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local")]
    [GsiPartitionKey("ssn-index-local")]
    [DynamoDbAttribute("ssn_idx_local")]
    public string? SsnIndexLocal { get; set; }
}


// ----- PR 7: the employee end-to-end suite -----

/// <summary>Generated table class of <see cref="BiE2eEmployee"/>.</summary>
public partial class BiE2eEmployeeTable;

/// <summary>
/// A realistic employee: two encrypted sources, each with a bound index and its own GSI. <c>ssn_idx</c> is DigitsOnly (vector V08
/// for <c>123-45-6789</c>) and <c>email_idx</c> is Email (vector V10 for <c>  Alice@Example.COM </c>). Both use the default
/// provider and key version 1.
/// </summary>
[DynamoDbTable(typeof(BiE2eEmployeeTable))]
[Scannable]
public partial class BiE2eEmployee
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string? Name { get; set; }
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [Encrypted] [DynamoDbAttribute("email")] public string? Email { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Email), Normalization = BlindIndexNormalization.Email)]
    [GsiPartitionKey("email-index")]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
}

// ----- PR 7: the rotation recipe (specification 5.10): one table, three deploys of the same entity -----
// "before" (BiE2eRotV1Item), "both" (BiE2eRotBothItem) and "after" (BiE2eRotV2Item) map the same attributes of one table. Only the
// "both" entity declares GSIs (the table is created from it). The other two are searched by a filter on the base table.

/// <summary>Generated table class of <see cref="BiE2eRotV1Item"/>.</summary>
public partial class BiE2eRotV1Table;

/// <summary>Rotation, before: one bound index (<c>ssn_idx</c>, key version 1, DigitsOnly).</summary>
[DynamoDbTable(typeof(BiE2eRotV1Table))]
[Scannable]
public partial class BiE2eRotV1Item
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>Generated table class of <see cref="BiE2eRotBothItem"/>.</summary>
public partial class BiE2eRotBothTable;

/// <summary>Rotation, both: the old index and the new one (<c>ssn_idx_v2</c>, key version 2), each with its own GSI.</summary>
[DynamoDbTable(typeof(BiE2eRotBothTable))]
[Scannable]
public partial class BiE2eRotBothItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2)]
    [GsiPartitionKey("ssn-index-v2")]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}

/// <summary>Generated table class of <see cref="BiE2eRotV2Item"/>.</summary>
public partial class BiE2eRotV2Table;

/// <summary>Rotation, after: only the new index (<c>ssn_idx_v2</c>, key version 2). The old attribute is no longer mapped.</summary>
[DynamoDbTable(typeof(BiE2eRotV2Table))]
[Scannable]
public partial class BiE2eRotV2Item
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2)]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}

// ----- PR 7: switching from KMS to the local hasher (new index property, rehash) -----

/// <summary>Generated table class of <see cref="BiE2eKmsOnlyItem"/>.</summary>
public partial class BiE2eKmsOnlyTable;

/// <summary>Before the switch: only the KMS-backed index (<c>ssn_idx</c>, default provider). Shares its table with <see cref="BiE2eKmsItem"/>.</summary>
[DynamoDbTable(typeof(BiE2eKmsOnlyTable))]
[Scannable]
public partial class BiE2eKmsOnlyItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>Generated table class of <see cref="BiE2eLocalOnlyItem"/>.</summary>
public partial class BiE2eLocalOnlyTable;

/// <summary>After the switch: only the local index (<c>ssn_idx_local</c>, provider <c>local</c>, key version 2). Shares its table with <see cref="BiE2eKmsItem"/>.</summary>
[DynamoDbTable(typeof(BiE2eLocalOnlyTable))]
[Scannable]
public partial class BiE2eLocalOnlyItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local")]
    [DynamoDbAttribute("ssn_idx_local")]
    public string? SsnIndexLocal { get; set; }
}
