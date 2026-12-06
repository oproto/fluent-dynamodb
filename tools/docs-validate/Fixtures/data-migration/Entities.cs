// Fixture "data-migration": the two entities of docs/reference/DataMigration.md. Employee has [Encrypted] properties of
// the types whose stored text changed (date, date and time, decimal, int, bool). Timesheet has a computed sort key
// that holds the text of a DateOnly. Each entity has its own single-entity table (generated classes EmployeesTable and
// TimesheetsTable). The items the page migrates were written by version 1.1.1 with these two definitions (Timesheet
// with the equivalent positional Computed form).
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("employees")]
[Scannable]
public partial class Employee
{
    [PartitionKey(Prefix = "EMPLOYEE")]
    [DynamoDbAttribute("pk")]
    public string EmployeeId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("locale")]
    public string Locale { get; set; } = string.Empty;

    [DynamoDbAttribute("birth_date")]
    [Encrypted]
    public DateOnly BirthDate { get; set; }

    [DynamoDbAttribute("hired_at")]
    [Encrypted]
    public DateTime HiredAt { get; set; }

    [DynamoDbAttribute("salary")]
    [Encrypted]
    public decimal Salary { get; set; }

    [DynamoDbAttribute("bonus_points")]
    [Encrypted]
    public int BonusPoints { get; set; }

    [DynamoDbAttribute("is_manager")]
    [Encrypted]
    public bool IsManager { get; set; }
}

[DynamoDbTable("timesheets")]
[Scannable]
public partial class Timesheet
{
    [PartitionKey(Prefix = "EMPLOYEE")]
    [DynamoDbAttribute("pk")]
    public string EmployeeId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("WORKDAY#{WorkDate}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public DateOnly WorkDate { get; set; }

    [DynamoDbAttribute("hours")]
    public decimal Hours { get; set; }

    [DynamoDbAttribute("locale")]
    public string Locale { get; set; } = string.Empty;
}
