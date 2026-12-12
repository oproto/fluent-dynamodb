namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>Nullable value type properties that a lambda condition checks with <c>Between</c> (GitHub issue #393).</summary>
[DynamoDbTable("nullableBetween")]
public partial class NullableBetweenEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("age")]
    public int Age { get; set; }

    [DynamoDbAttribute("ageMaybe")]
    public int? AgeMaybe { get; set; }

    [DynamoDbAttribute("priceMaybe")]
    public decimal? PriceMaybe { get; set; }

    [DynamoDbAttribute("seenMaybe")]
    public DateTime? SeenMaybe { get; set; }
}
