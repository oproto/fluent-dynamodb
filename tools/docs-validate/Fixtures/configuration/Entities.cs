// Fixture "configuration": the single-entity tables the Configuration page creates with different options
// (users, locations, documents, secrets and my-table), so a usage block can build the generated UsersTable,
// LocationsTable, DocumentsTable, SecretsTable and MyTable classes without repeating an entity declaration.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("tenantId")]
    public string TenantId { get; set; } = string.Empty;
}

[DynamoDbTable("locations")]
public partial class Location
{
    [PartitionKey(Prefix = "LOCATION")]
    [DynamoDbAttribute("pk")]
    public string LocationId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey(Prefix = "DOC")]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;

    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}

[DynamoDbTable("secrets")]
public partial class Secret
{
    [PartitionKey(Prefix = "SECRET")]
    [DynamoDbAttribute("pk")]
    public string SecretId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

[DynamoDbTable("my")]
public partial class MyItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
