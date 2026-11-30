namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>
/// Entity whose computed partition key and computed sort key are built from the same source
/// property (the "daily partition" pattern). Used by API surface compile tests to verify that
/// typed parameter overloads take one parameter per distinct source property (issue #249).
/// </summary>
[DynamoDbTable(typeof(SharedSourceKeyTable))]
public partial class SharedSourceKeyEntity
{
    public DateTime Timestamp { get; set; }

    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(Timestamp), Format = "EVENT#{0:yyyy-MM-dd}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed(nameof(Timestamp), Format = "{0:HH:mm:ss.fff}")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}

/// <summary>
/// Type-based table reference for SharedSourceKeyEntity.
/// The source generator generates the table class implementation as a partial class.
/// </summary>
public partial class SharedSourceKeyTable { }
