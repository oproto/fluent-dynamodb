using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>
/// Generated table class for the composite collection tests (GitHub issue #477).
/// </summary>
public partial class CollectionVehicleTable;
/// <summary>
/// A vehicle with attribute-mapped collection properties of several kinds next to a <c>[RelatedEntity]</c> list of reminders.
/// A composite read has to give each collection property the stored list, set or map of the primary item.
/// </summary>
[DynamoDbTable(typeof(CollectionVehicleTable), IsDefault = true, DiscriminatorProperty = "sk", DiscriminatorPattern = "VEHICLE#*")]
[GenerateEntityProperty(Name = "Vehicles")]
public partial class CollectionVehicle
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("shared")]
    public List<string> SharedCompanyIds { get; set; } = new();
    [DynamoDbAttribute("mileage")]
    public List<int> Mileage { get; set; } = new();
    [DynamoDbAttribute("checks")]
    public List<bool> Checks { get; set; } = new();
    [DynamoDbAttribute("serviced")]
    public List<DateTime> Serviced { get; set; } = new();
    [DynamoDbAttribute("labels")]
    public HashSet<string> Labels { get; set; } = new();
    [DynamoDbAttribute("specs")]
    public Dictionary<string, string> Specs { get; set; } = new();
    [DynamoDbMap]
    [DynamoDbAttribute("stops")]
    public List<CollectionStop> Stops { get; set; } = new();
    [DynamoDbAttribute("notes")]
    public List<string>? Notes { get; set; }
    [RelatedEntity("VEHICLE#*#REMINDER#*", EntityType = typeof(CollectionReminder))]
    public List<CollectionReminder> Reminders { get; set; } = new();
}
[DynamoDbTable(typeof(CollectionVehicleTable))]
[GenerateEntityProperty(Name = "Reminders")]
public partial class CollectionReminder
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("what")]
    public string What { get; set; } = string.Empty;
}
[DynamoDbEntity]
public partial class CollectionStop
{
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
}
