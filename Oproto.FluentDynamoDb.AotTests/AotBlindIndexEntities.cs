using Oproto.FluentDynamoDb.Attributes;
#pragma warning disable SEC001 // [Encrypted] is exercised with a fake encryptor, no KMS package
namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>Generated table class of <see cref="AotBlindIndexItem"/>.</summary>
public partial class AotBlindIndexTable;

/// <summary>
/// Entity with an encrypted source and two bound blind indexes of it (a rotation window: key versions 1 and 2, both with the
/// default provider and the local hasher). <see cref="AotBlindIndexTests"/> puts, updates and searches it in the native
/// binary. It declares no GSI, so no index class is generated (and no CS0108 warning).
/// </summary>
[DynamoDbTable(typeof(AotBlindIndexTable))]
public partial class AotBlindIndexItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("label")]
    public string? Label { get; set; }

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2)]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}
