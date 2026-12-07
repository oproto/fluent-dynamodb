using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
// Entities for the key attribute type end-to-end tests (GitHub issue #354): table creation declares each key
// with the attribute type that the mapper writes, so a Put succeeds on a table that CreateTableAsync made.
public partial class SbyteKeyE2eTable;
/// <summary>
/// An <c>sbyte</c> partition key, sort key and index keys. An <c>sbyte</c> is stored as a number (N). The table has two
/// entities, so its index is a plain <c>DynamoDbIndex</c> (a typed index class of a single-entity table gives CS0108).
/// </summary>
[DynamoDbTable(typeof(SbyteKeyE2eTable), IsDefault = true)]
public partial class SbyteKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public sbyte Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public sbyte Sk { get; set; }
    [GsiPartitionKey("sbyte-index", Name = "SbyteIndex")] [DynamoDbAttribute("k")] public sbyte K { get; set; }
    [GsiSortKey("sbyte-index")] [DynamoDbAttribute("k2")] public sbyte K2 { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
/// <summary>A second entity of <see cref="SbyteKeyE2eTable"/>.</summary>
[DynamoDbTable(typeof(SbyteKeyE2eTable))]
public partial class SbyteKeyE2eOther
{
    [PartitionKey] [DynamoDbAttribute("pk")] public sbyte Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public sbyte Sk { get; set; }
}
