// Fixture "searchable-encryption": the Employee entity of docs/core-features/searchable-encryption.md (the tenant is the
// partition key, an encrypted SSN with a blind index and a GSI, an encrypted email with a blind index and no GSI) in its own
// single-entity table (generated class EmployeesTable: employees.Employees, employees.SsnIndex), with a projection that lists
// the source property. Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("employees")]
[Scannable]
public partial class Employee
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
// Lists the source property, so a search can go through it
[DynamoDbProjection(typeof(Employee))]
public partial class EmployeeSummary
{
    public string TenantId { get; set; } = string.Empty;
    public string EmployeeId { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}
