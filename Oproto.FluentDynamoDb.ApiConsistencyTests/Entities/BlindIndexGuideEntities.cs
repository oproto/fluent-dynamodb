namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
/// <summary>
/// The entity of docs/core-features/searchable-encryption.md: the tenant is the partition key, the SSN is encrypted and has a
/// blind index with a GSI (a key condition search), the email has a blind index without a GSI (a filter search).
/// </summary>
[DynamoDbTable("guide-employees")]
[Scannable]
public partial class GuideEmployee
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string EmployeeId { get; set; } = string.Empty;
    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("email")]
    public string? Email { get; set; }
    [BlindIndex(Source = nameof(Email), Normalization = BlindIndexNormalization.Email)]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
    [DynamoDbAttribute("department")]
    public string? Department { get; set; }
}
/// <summary>A projection of <see cref="GuideEmployee"/> that lists the source property, so a search can go through it.</summary>
[DynamoDbProjection(typeof(GuideEmployee))]
public partial class GuideEmployeeSummary
{
    public string TenantId { get; set; } = string.Empty;
    public string EmployeeId { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}
/// <summary>The rotation window of the guide: <see cref="SsnIndex"/> (key version 1) and <see cref="SsnIndexV2"/> (key version 2, its own GSI).</summary>
[DynamoDbTable("guide-rotating-employees")]
[Scannable]
public partial class GuideRotatingEmployee
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string EmployeeId { get; set; } = string.Empty;
    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2)]
    [GsiPartitionKey("ssn-index-v2")]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}
/// <summary>The same table after the switch of the guide's KMS-to-local recipe: the second index uses the provider "local".</summary>
[DynamoDbTable("guide-switching-employees")]
public partial class GuideSwitchingEmployee
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string EmployeeId { get; set; } = string.Empty;
    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    // The default provider (KMS in the recipe), key version 1
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    // The provider "local", key version 2
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2, Provider = "local")]
    [GsiPartitionKey("ssn-index-v2")]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}
