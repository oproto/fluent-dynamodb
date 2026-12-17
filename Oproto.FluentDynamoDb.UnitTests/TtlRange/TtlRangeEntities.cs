#pragma warning disable DYNDB021 // the attribute name "ttl" is a reserved word, as in the entities of the other TTL tests
using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.UnitTests.TtlRange;
// GitHub issue #446: the entities of the TTL range tests, one per stored shape (an entity has one [TimeToLive] property). None has
// an index, because every generated index class adds CS0108 warnings.
public partial class TtlRangeDtTable;
/// <summary>A <c>[TimeToLive] DateTime</c>.</summary>
[DynamoDbTable(typeof(TtlRangeDtTable))]
public partial class TtlRangeDt
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTime Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class TtlRangeDtNullableTable;
/// <summary>A <c>[TimeToLive] DateTime?</c>.</summary>
[DynamoDbTable(typeof(TtlRangeDtNullableTable))]
public partial class TtlRangeDtNullable
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTime? Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class TtlRangeDtoTable;
/// <summary>A <c>[TimeToLive] DateTimeOffset</c>.</summary>
[DynamoDbTable(typeof(TtlRangeDtoTable))]
public partial class TtlRangeDto
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTimeOffset Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
public partial class TtlRangeDtoNullableTable;
/// <summary>A <c>[TimeToLive] DateTimeOffset?</c>.</summary>
[DynamoDbTable(typeof(TtlRangeDtoNullableTable))]
public partial class TtlRangeDtoNullable
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTimeOffset? Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
