#pragma warning disable BIDX012 // these entities truncate the index on purpose, to test the truncated forms
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
/// <summary>
/// Entity with the declaration of a blind index (issue #320): the attribute and its named properties compile in the
/// patterns of docs/reference/AttributeReference.md. The generated mapper writes each index from its source on every write that
/// goes through it (Put, batch put, transaction put), an update of the source keeps it, and a search by equality uses it.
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
    // Bound index: Source required in this version, KeyVersion 1, default provider, no normalization, 256 bits.
    // No GSI here (BIDX009 is information): a typed GSI of a single entity table has its own generated-code warning that this sample must not add.
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    // Rotation: a second index of the same source with the next key version, a named provider, a normalizer and truncation
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}

/// <summary>A projection of <see cref="BlindIndexEmployee"/> that lists the source of its indexes: a search can go through it.</summary>
[DynamoDbProjection(typeof(BlindIndexEmployee))]
public partial class BlindIndexEmployeeSummary
{
    public string Pk { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}
