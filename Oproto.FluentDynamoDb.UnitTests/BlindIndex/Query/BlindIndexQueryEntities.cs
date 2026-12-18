#pragma warning disable BIDX012 // these entities truncate the index on purpose, to test the truncated forms
#pragma warning disable SEC001 // the tests use [Encrypted] with an in-memory encryptor, no KMS package
using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

// Entities of the blind index search tests. Each declares the GSI of its index property, so a search by the source or by the
// index property can be a key condition of that GSI, and each is [Scannable], so a search can also be a scan filter.

/// <summary>One bound index on the SSN (label <c>ssn_idx</c>, key version 1, no normalization, 256 bits) and one on the email.</summary>
public partial class BiqTable;

[DynamoDbTable(typeof(BiqTable))]
[Scannable]
public partial class Biq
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

/// <summary>A rotation window: two bound indexes of one SSN with different key versions and different normalizers.</summary>
public partial class BiqRotationTable;

[DynamoDbTable(typeof(BiqRotationTable))]
[Scannable]
public partial class BiqRotation
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2)]
    [GsiPartitionKey("ssn-index-v2")]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndexV2 { get; set; }
}

/// <summary>Three bound indexes of one source (the ambiguity error names all three).</summary>
public partial class BiqThreeTable;

[DynamoDbTable(typeof(BiqThreeTable))]
[Scannable]
public partial class BiqThree
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2)]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndex2 { get; set; }

    [BlindIndex(Source = nameof(Ssn), KeyVersion = 3)]
    [DynamoDbAttribute("ssn_idx3")]
    public string? SsnIndex3 { get; set; }
}

/// <summary>An 8-bit index: a hasher with controlled tags forces collisions.</summary>
public partial class BiqBits8Table;

[DynamoDbTable(typeof(BiqBits8Table))]
[Scannable]
public partial class BiqBits8
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn), Bits = 8)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>Two sources, two indexes: one query can name both indexes.</summary>
public partial class BiqDualTable;

[DynamoDbTable(typeof(BiqDualTable))]
[Scannable]
public partial class BiqDual
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [Encrypted] [DynamoDbAttribute("email")] public string? Email { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Email), Normalization = BlindIndexNormalization.Email)]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
}

/// <summary>The same source normalized twice, to prove that each record is re-checked with its own normalizer (BI-R4-001).</summary>
public partial class BiqNormTable;

[DynamoDbTable(typeof(BiqNormTable))]
[Scannable]
public partial class BiqNorm
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Normalization = BlindIndexNormalization.None)]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndexV2 { get; set; }
}

/// <summary>A projection of <see cref="Biq"/> that lists the source of the index: a search through it can be re-checked.</summary>
[DynamoDbProjection(typeof(Biq))]
public partial class BiqSummary
{
    public string Pk { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}

/// <summary>A projection of <see cref="BiqRotation"/> that lists the source of its two indexes.</summary>
[DynamoDbProjection(typeof(BiqRotation))]
public partial class BiqRotationSummary
{
    public string Pk { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}

/// <summary>A projection of <see cref="Biq"/> that does not list the source of the index: a search through it is rejected.</summary>
[DynamoDbProjection(typeof(Biq))]
public partial class BiqLabelOnly
{
    public string Pk { get; set; } = string.Empty;
    public string? Label { get; set; }
}

/// <summary>A discriminated entity with a bound index (no GSI), for the discriminated projection terminal.</summary>
public partial class BiqDiscTable;

[DynamoDbTable(typeof(BiqDiscTable), DiscriminatorProperty = "kind", DiscriminatorValue = "disc")]
[Scannable]
public partial class BiqDisc
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("kind")] public string Kind { get; set; } = "disc";
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>A discriminated projection of <see cref="BiqDisc"/> that lists the source of the index.</summary>
[DynamoDbProjection(typeof(BiqDisc))]
public partial class BiqDiscSummary
{
    public string Pk { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}
