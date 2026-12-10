// Fixture "data-migration": the three entities of docs/reference/DataMigration.md. Employee has [Encrypted] properties
// of the types whose stored text changed (date, date and time, decimal, int, bool). Timesheet has a computed sort key
// that holds the text of a DateOnly. Shift has a GSI partition key that holds the text of a DateOnly while its table
// key is plain text. Each entity has its own single-entity table (generated classes EmployeesTable, TimesheetsTable
// and ShiftsTable). The items the page migrates were written by version 1.1.1 with these definitions (Timesheet and
// Shift with the equivalent positional Computed form).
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
[DynamoDbTable("shifts")]
[Scannable]
public partial class Shift
{
    [PartitionKey(Prefix = "EMPLOYEE")]
    [DynamoDbAttribute("pk")]
    public string EmployeeId { get; set; } = string.Empty;
    [SortKey(Prefix = "SHIFT")]
    [DynamoDbAttribute("sk")]
    public string ShiftId { get; set; } = string.Empty;
    [GsiPartitionKey("day-index")]
    [DynamoDbAttribute("gsi1pk")]
    [Computed("DAY#{ShiftDay}")]
    public string DayKey { get; set; } = string.Empty;
    [Extracted("DayKey", 0)]
    public DateOnly ShiftDay { get; set; }
    [DynamoDbAttribute("locale")]
    public string Locale { get; set; } = string.Empty;
}

// Group 5 (nested [Encrypted] member that an update stored in clear text): the entity shape after the fix. The nested type no
// longer declares the member and the entity has it as a top-level [Encrypted] property.
[DynamoDbEntity]
public partial class CustomerProfile
{
    [DynamoDbAttribute("display_name")]
    public string DisplayName { get; set; } = string.Empty;
}
[DynamoDbTable("customers")]
[Scannable]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [DynamoDbMap]
    [DynamoDbAttribute("profile")]
    public CustomerProfile Profile { get; set; } = new();
    [Encrypted]
    [DynamoDbAttribute("tax_id")]
    public string TaxId { get; set; } = string.Empty;
}
