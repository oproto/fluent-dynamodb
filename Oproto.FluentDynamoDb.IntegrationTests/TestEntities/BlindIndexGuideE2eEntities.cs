using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
// Entity of the recipes in docs/core-features/searchable-encryption.md (DynamoDB Local): the tenant is the partition key.
/// <summary>Generated table class of <see cref="BiE2eGuideEmployee"/>.</summary>
public partial class BiE2eGuideEmployeeTable;
/// <summary>
/// The entity of the guide: <c>ssn_idx</c> has a GSI (a key condition search), <c>email_idx</c> has none (a filter search). The
/// attribute names and the normalizers are the ones the guide shows.
/// </summary>
[DynamoDbTable(typeof(BiE2eGuideEmployeeTable))]
[Scannable]
public partial class BiE2eGuideEmployee
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string EmployeeId { get; set; } = string.Empty;
    [Encrypted] [Sensitive] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [Encrypted] [Sensitive] [DynamoDbAttribute("email")] public string? Email { get; set; }
    [BlindIndex(Source = nameof(Email), Normalization = BlindIndexNormalization.Email)]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
    [DynamoDbAttribute("department")] public string? Department { get; set; }
}
