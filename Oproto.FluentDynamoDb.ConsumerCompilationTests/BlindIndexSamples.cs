#pragma warning disable BIDX012 // these entities truncate the index on purpose, to test the truncated forms
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
// Issue #320: the declaration of a blind index in a consumer project (a namespace outside Oproto.FluentDynamoDb, no global
// usings). The project must build without a BIDX error, and the generated code, which now writes the index from its source,
// must compile there.
namespace ConsumerApp;
[DynamoDbTable("blind-index-employees")]
public partial class BlindIndexEmployee
{
    private const string SsnSource = "Ssn";
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
#pragma warning disable SEC001 // The Kms package is deliberately not referenced: the sample only needs the attribute.
    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    [Encrypted]
    [DynamoDbAttribute("email")]
    public string? Email { get; set; }
#pragma warning restore SEC001
    // Bound index, key version 1. No GSI in the sample: BIDX009 is information, and the typed index class of a single entity table
    // has a generated-code warning (CS0108) that this project must not gain. The GSI shape is covered by the generator tests.
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    // The rotation index of the same source: another key version, another provider, truncated, a constant as the source
    [BlindIndex(Source = SsnSource, KeyVersion = 2, Provider = "local", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
    [BlindIndex(Source = nameof(Email), Normalization = BlindIndexNormalization.Email)]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
}
// A projection of the source entity that holds the source and not the index property
[DynamoDbProjection(typeof(BlindIndexEmployee))]
public partial class BlindIndexEmployeeView
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
}
