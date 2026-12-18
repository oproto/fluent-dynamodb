#pragma warning disable SEC001 // the measurement uses [Encrypted] with an in-memory encryptor, no KMS package
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Measurement;

// Entities of the gated cost measurement. They declare no GSI (no CS0108).

/// <summary>Control: an encrypted source without an index.</summary>
public partial class BiPerfPlainTable;

[DynamoDbTable(typeof(BiPerfPlainTable))]
public partial class BiPerfPlain
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("label")] public string? Label { get; set; }
}

/// <summary>One bound index (DigitsOnly, 256 bits, key version 1).</summary>
public partial class BiPerfOneTable;

[DynamoDbTable(typeof(BiPerfOneTable))]
[Scannable]
public partial class BiPerfOne
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("label")] public string? Label { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>Two bound indexes of one source (a rotation window: key versions 1 and 2).</summary>
public partial class BiPerfTwoTable;

[DynamoDbTable(typeof(BiPerfTwoTable))]
public partial class BiPerfTwo
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("label")] public string? Label { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2)]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndex2 { get; set; }
}
