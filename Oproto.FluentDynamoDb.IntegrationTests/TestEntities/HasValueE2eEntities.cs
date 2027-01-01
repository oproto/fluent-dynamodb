using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>The enum of <see cref="HasValueE2eItem"/>.</summary>
public enum HasValueE2eTier
{
    Basic = 0,
    Gold = 1
}
/// <summary>A nested map with a nullable number.</summary>
[DynamoDbEntity]
public partial class HasValueE2eAddress
{
    [DynamoDbAttribute("zip")] public int? Zip { get; set; }
}
/// <summary>Generated table class for <see cref="HasValueE2eItem"/> (GitHub issue #443).</summary>
public partial class HasValueE2eTable;
/// <summary>
/// An entity with nullable columns that a lambda condition tests with <c>HasValue</c> and <c>.Value</c> (#443). It has no index,
/// because every generated index class adds CS0108 warnings.
/// </summary>
[DynamoDbTable(typeof(HasValueE2eTable))]
[Scannable]
public partial class HasValueE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string? Name { get; set; }
    [DynamoDbAttribute("age")] public int? Age { get; set; }
    [DynamoDbAttribute("age_d5", Format = "D5")] public int? AgeD5 { get; set; }
    [DynamoDbAttribute("level", Format = "D5")] public short? Level { get; set; }
    [DynamoDbAttribute("tier")] public HasValueE2eTier? Tier { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("address")] public HasValueE2eAddress Address { get; set; } = new();
}
