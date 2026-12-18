using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
namespace Oproto.FluentDynamoDb.UnitTests.Attributes;

/// <summary>
/// GitHub issue #330, PR 2: the public surface of <c>DateTimeEnforcement</c>. The setting is accepted and has no run-time
/// effect: the metadata of an entity that sets <c>Strict</c> carries no mode, because nothing consumes it yet.
/// </summary>
public class DateTimeEnforcementAttributeTests
{
    [Fact]
    public void Enum_HasTheThreeModesWithFixedValues_AndLenientIsDefault()
    {
        ((int)DateTimeEnforcement.Lenient).Should().Be(0);
        ((int)DateTimeEnforcement.Declared).Should().Be(1);
        ((int)DateTimeEnforcement.Strict).Should().Be(2);
        default(DateTimeEnforcement).Should().Be(DateTimeEnforcement.Lenient);
        Enum.GetNames<DateTimeEnforcement>().Should().Equal("Lenient", "Declared", "Strict");
        typeof(DateTimeEnforcement).Namespace.Should().Be("Oproto.FluentDynamoDb.Attributes");
    }

    [Fact]
    public void EveryAttribute_DefaultsToLenient_AndTakesTheNamedProperty()
    {
        new DynamoDbAttributeAttribute("a").DateTimeEnforcement.Should().Be(DateTimeEnforcement.Lenient);
        new DynamoDbTableAttribute("t").DateTimeEnforcement.Should().Be(DateTimeEnforcement.Lenient);
        new DynamoDbEntityAttribute().DateTimeEnforcement.Should().Be(DateTimeEnforcement.Lenient);
        new ExtractedAttribute("Pk", 0).DateTimeEnforcement.Should().Be(DateTimeEnforcement.Lenient);
        new ExtractedAttribute("Pk", 0).DateTimeKind.Should().Be(DateTimeKind.Unspecified);

        new DynamoDbAttributeAttribute("a") { DateTimeEnforcement = DateTimeEnforcement.Strict }.DateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict);
        new DynamoDbTableAttribute("t") { DateTimeEnforcement = DateTimeEnforcement.Declared }.DateTimeEnforcement.Should().Be(DateTimeEnforcement.Declared);
        new DynamoDbEntityAttribute { DateTimeEnforcement = DateTimeEnforcement.Strict }.DateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict);
        var extracted = new ExtractedAttribute("Pk", 0) { DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict };
        (extracted.DateTimeKind, extracted.DateTimeEnforcement).Should().Be((DateTimeKind.Utc, DateTimeEnforcement.Strict));
    }

    [Fact]
    public void PropertyMetadata_HasNoModeByDefault()
    {
        new PropertyMetadata().DateTimeEnforcement.Should().BeNull();
    }

    [Fact]
    public void EntityThatSetsEveryMode_HasTheModeInTheMetadataOfItsStrictDateTimePropertiesOnly()
    {
        var metadata = EnforcementEntity.GetEntityMetadata();
        metadata.Properties.Should().NotBeEmpty();
        // Only a Strict DateTime property carries the mode: Dates inherits Strict from the entity; the Declared and Lenient properties and the string do not
        metadata.Properties.Where(p => p.DateTimeEnforcement != null).Select(p => p.PropertyName).Should().Equal(nameof(EnforcementEntity.Dates));
        metadata.Properties.Single(p => p.PropertyName == nameof(EnforcementEntity.Dates)).DateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict);
        // The declared kind keeps being emitted as before
        metadata.Properties.Single(p => p.PropertyName == nameof(EnforcementEntity.CreatedAt)).DateTimeKind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void EntityThatSetsAMode_WithValuesThatPassTheCheck_WritesTheSameItemAsOneThatSetsNone()
    {
        var at = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
        var strict = new EnforcementEntity { Id = "1", CreatedAt = at, LocalValue = DateTime.SpecifyKind(at, DateTimeKind.Local), Dates = new List<DateTime> { at } };
        var plain = new PlainEntity { Id = "1", CreatedAt = at, LocalValue = DateTime.SpecifyKind(at, DateTimeKind.Local), Dates = new List<DateTime> { at } };
        var strictItem = EnforcementEntity.ToDynamoDb(strict);
        var plainItem = PlainEntity.ToDynamoDb(plain);
        strictItem.Keys.Should().BeEquivalentTo(plainItem.Keys);
        foreach (var (key, value) in plainItem)
        {
            strictItem[key].S.Should().Be(value.S, key);
            (strictItem[key].L ?? new List<Amazon.DynamoDBv2.Model.AttributeValue>()).Select(x => x.S)
                .Should().Equal((value.L ?? new List<Amazon.DynamoDBv2.Model.AttributeValue>()).Select(x => x.S), key);
        }
        // A Local value declared Utc is converted exactly as before and nothing throws: the property sets Lenient, and the Utc elements of the Strict list pass the check
        strictItem["local_value"].S.Should().Be(plainItem["local_value"].S);
    }
}

[DynamoDbTable("enforcement-entities", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class EnforcementEntity
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Id { get; set; } = string.Empty;
    [DynamoDbAttribute("created", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Declared)] public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("local_value", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Lenient)] public DateTime LocalValue { get; set; }
    [DynamoDbAttribute("dates", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Dates { get; set; } = new();
    [DynamoDbAttribute("display_label")] public string Name { get; set; } = string.Empty;
}

[DynamoDbTable("plain-entities")]
public partial class PlainEntity
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Id { get; set; } = string.Empty;
    [DynamoDbAttribute("created", DateTimeKind = DateTimeKind.Utc)] public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("local_value", DateTimeKind = DateTimeKind.Utc)] public DateTime LocalValue { get; set; }
    [DynamoDbAttribute("dates", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Dates { get; set; } = new();
    [DynamoDbAttribute("display_label")] public string Name { get; set; } = string.Empty;
}
