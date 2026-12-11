namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
/// <summary>
/// Entity with the declaration of a blind index (issue #320): the attribute and its named properties compile in the
/// patterns of docs/reference/AttributeReference.md. The attribute is validated and has no effect at run time in this version.
/// </summary>
[DynamoDbTable("blind-index-employees")]
public partial class BlindIndexEmployee
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    // Bound index: Source required in this version, KeyVersion 1, default provider, no normalization, 256 bits
    [BlindIndex(Source = nameof(Ssn))]
    [GsiPartitionKey("ssn-index", Name = "SsnIndex")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    // Rotation: a second index of the same source with the next key version, a named provider, a normalizer and truncation
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)]
    [GsiPartitionKey("ssn-index-v2", Name = "SsnIndexV2")]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}
