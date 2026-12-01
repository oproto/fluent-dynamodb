// Generator corpus: entities that exercise generator branches no other IntegrationTests entity reaches
// (for example enum, DateOnly/TimeOnly, complex and compound discriminators, default and lazy blob
// providers, constant keys). They are compile-time only: no test uses them and none needs DynamoDB.
// scripts/generated-output-diff.sh includes this project, so a generator refactor that changes the
// output for any of these entities shows up in its comparison.
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorCorpus;

// Dynamic fields.
[DynamoDbTable("corpus-nodes", IsDefault = true)]
[EnableDynamicFields]
[GenerateEntityProperty(Name = "Nodes")]
public partial class TreeNode
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("v")] public int Version { get; set; }
}

[DynamoDbEntity]
public partial class ChildRef
{
    [DynamoDbAttribute("amt")] public decimal Amount { get; set; }
    [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
}

// Write transactions and scanning.
[DynamoDbTable("corpus-results", IsDefault = true)]
[RequireWriteTransaction]
[Scannable]
[GenerateEntityProperty(Name = "ResultItems")]
public partial class ResultItem
{
    [PartitionKey(Prefix = "RES")] [DynamoDbAttribute("pk")] public string Id { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("version")] public int Version { get; set; }
    [DynamoDbAttribute("tags")] public HashSet<string>? Tags { get; set; }
}

// Type-based table reference and custom accessor options.
public partial class CustomTable { }

[DynamoDbTable(typeof(CustomTable))]
[GenerateAccessors(Operations = TableOperation.Get | TableOperation.Put, Modifier = AccessModifier.Internal)]
public partial class TypedTableItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
}

// Table in a custom namespace, PK only, with stream conversion.
[DynamoDbTable("corpus-plain", Namespace = "Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorCorpus.Tables")]
[GenerateStreamConversion]
public partial class PlainItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Id { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("count")] public int Count { get; set; }
}
