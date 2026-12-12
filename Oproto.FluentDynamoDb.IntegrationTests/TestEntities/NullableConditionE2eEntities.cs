using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>The enum of <see cref="NullableConditionE2eItem"/>.</summary>
public enum NullableConditionE2eStatus
{
    Pending = 0,
    Shipped = 1,
    Delivered = 2
}

/// <summary>Generated table class for <see cref="FormattedConditionE2eItem"/> (GitHub issue #394).</summary>
public partial class FormattedConditionE2eTable;

/// <summary>
/// An entity with formatted columns: a Put stores the formatted text, and a lambda condition compares the column with a nullable value
/// of its own type (#394). It has no index, because every generated index class adds CS0108 warnings.
/// </summary>
[DynamoDbTable(typeof(FormattedConditionE2eTable))]
public partial class FormattedConditionE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("count", Format = "D5")] public int Count { get; set; }
    [DynamoDbAttribute("big", Format = "D8")] public long Big { get; set; }
    [DynamoDbAttribute("amount", Format = "F2")] public decimal Amount { get; set; }
    [DynamoDbAttribute("at", Format = "yyyy-MM-dd")] public DateTimeOffset At { get; set; }
    [DynamoDbAttribute("day", Format = "yyyyMMdd")] public DateOnly Day { get; set; }
}

/// <summary>Generated table class for <see cref="EnumConditionE2eItem"/> (GitHub issue #394).</summary>
public partial class EnumConditionE2eTable;

/// <summary>An entity with an enum column that has a <c>Format</c> and one that has none.</summary>
[DynamoDbTable(typeof(EnumConditionE2eTable))]
public partial class EnumConditionE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("status", Format = "D")] public NullableConditionE2eStatus Status { get; set; }
    [DynamoDbAttribute("status_name")] public NullableConditionE2eStatus StatusName { get; set; }
}

/// <summary>Generated table class for <see cref="NullableEnumConditionE2eItem"/> (GitHub issue #394).</summary>
public partial class NullableEnumConditionE2eTable;

/// <summary>An entity with a nullable enum column that has a <c>Format</c> (a separate entity: three enum columns trip DYNDB027).</summary>
[DynamoDbTable(typeof(NullableEnumConditionE2eTable))]
public partial class NullableEnumConditionE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("status_maybe", Format = "D")] public NullableConditionE2eStatus? StatusMaybe { get; set; }
}

/// <summary>Generated table class for <see cref="NullableConditionE2eItem"/> (GitHub issue #393).</summary>
public partial class NullableConditionE2eTable;

/// <summary>An entity with nullable columns that a lambda condition checks with <c>Between</c> (#393).</summary>
[DynamoDbTable(typeof(NullableConditionE2eTable))]
public partial class NullableConditionE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("age_maybe")] public int? AgeMaybe { get; set; }
    [DynamoDbAttribute("price_maybe")] public decimal? PriceMaybe { get; set; }
    [DynamoDbAttribute("seen_maybe", DateTimeKind = DateTimeKind.Utc)] public DateTime? SeenMaybe { get; set; }
    [DynamoDbAttribute("seen_date_maybe", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd")] public DateTime? SeenDateMaybe { get; set; }
}
