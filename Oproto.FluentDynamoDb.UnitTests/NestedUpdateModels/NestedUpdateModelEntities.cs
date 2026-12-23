// The shapes under test need nested [DynamoDbMap] members, which raise the DYNDB design warnings. Those are not under test here.
#pragma warning disable DYNDB021, DYNDB023, DYNDB027
using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.UnitTests.NestedUpdateModels;

// GitHub issue #452: an entity with two nested maps, one of which has a nested map of its own. The generator creates
// NmAddrUpdateModel and NmCountryUpdateModel for the [DynamoDbEntity] types and NmCompUpdateModel for the table entity.
[DynamoDbEntity]
public partial class NmCountry
{
    [DynamoDbAttribute("code")] public string? Code { get; set; }
}

[DynamoDbEntity]
public partial class NmAddr
{
    [DynamoDbAttribute("street1")] public string? Street1 { get; set; }
    [DynamoDbAttribute("city")] public string? City { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("country")] public NmCountry? Country { get; set; }
}

public partial class NmCompTable { }

[DynamoDbTable(typeof(NmCompTable))]
public partial class NmComp
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("dba")] public string? Dba { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("mailingAddress")] public NmAddr? MailingAddress { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("physicalAddress")] public NmAddr? PhysicalAddress { get; set; }
}
