// Fixture "projection-models": the entities and projection models that docs/core-features/ProjectionModels.md and
// docs/examples/ProjectionModelsExamples.md declare in one block and use in later blocks.
//   - Transaction (single-entity table "Transactions", StatusIndex GSI) with the projections TransactionSummary and
//     MinimalTransaction (generated class TransactionsTable: table.Transactions, table.StatusIndex).
//   - Product (single-entity table "Products") with the projection ProductListItem (generated class ProductsTable).
//   - Employee (single-entity table "Employees") with an [Encrypted] social security number and a lazy [BlobStorage]
//     resume, and the projections EmployeeProfile (both of them) and EmployeeListItem (neither), generated class
//     EmployeesTable.
// A block that declares a projection must also declare the source entity itself: the generator only sees entities
// of the same compilation (FDDB060 otherwise), so those blocks stay self-contained and do not use this fixture.
// Projections of entities with EntityDiscriminator are not in the fixture: their generated code does not compile
// in the harness (CS0104, DiscriminatorMismatchException is ambiguous).
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
}

[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Transaction))]
public partial class MinimalTransaction
{
    public string Id { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("stock_quantity")]
    public int StockQuantity { get; set; }

    [GsiPartitionKey("CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Product))]
public partial class ProductListItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
}
[DynamoDbTable("Employees")]
public partial class Employee
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("department")]
    public string Department { get; set; } = string.Empty;
    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? SocialSecurityNumber { get; set; }
    [BlobStorage(LazyLoad = true)]
    [DynamoDbAttribute("resume")]
    public BlobData<byte[]>? Resume { get; set; }
}
[DynamoDbProjection(typeof(Employee))]
public partial class EmployeeProfile
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? SocialSecurityNumber { get; set; }
    public BlobData<byte[]>? Resume { get; set; }
}
[DynamoDbProjection(typeof(Employee))]
public partial class EmployeeListItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
}
