using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStrict;

/// <summary>
/// GitHub issue #330, PR 6: what a <c>Strict</c> entity does with the <c>DateTime</c> components of a computed key. The declared kind of
/// a key component is an assertion and never a conversion: the check compares the exact <c>Kind</c> of the value with the declared
/// kind before the key text is built, and a value that passes gives the text that the same entity gives in <c>Lenient</c>. The key
/// builders (<c>Keys.Pk</c>, <c>Keys.Sk</c>, the GSI builders and the typed <c>Get</c>, <c>Delete</c> and <c>Update</c> overloads that
/// call them) throw <see cref="ArgumentException"/> with the parameter name; the mapper (<c>Put</c>) throws
/// <see cref="DynamoDbMappingException"/>. Nothing is sent. The tests run in three process time zones and two cultures: the text of a
/// value that passes does not depend on the zone, and the verdict never does.
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
public class StrictKeyComponentTests
{
    private static readonly IAmazonDynamoDB Client = Substitute.For<IAmazonDynamoDB>();

    // A value whose text no message may hold
    private static readonly string[] MarkerParts = { "1987", "06-05", "04:03:02", "987" };
    private static DateTime Marker(DateTimeKind kind) => new(1987, 6, 5, 4, 3, 2, 987, kind);
    private static DateTime Clock(DateTimeKind kind) => StoredFormatEnvironment.ClockValue(kind.ToString());

    public static IEnumerable<object[]> Zones() => StoredFormatEnvironment.Zones.Select(z => new object[] { z });

    // zone, component, declared kind, actual kind
    public static IEnumerable<object[]> ComponentMatrix() =>
        from zone in StoredFormatEnvironment.Zones
        from component in new (string Name, DateTimeKind Declared)[] { ("day", DateTimeKind.Utc), ("stamp", DateTimeKind.Local) }
        from actual in Enum.GetValues<DateTimeKind>()
        select new object[] { zone, component.Name, component.Declared, actual };

    // The same, for the Put: a mapped component of a computed attribute is checked there too
    public static IEnumerable<object[]> PutMatrix() =>
        from zone in StoredFormatEnvironment.Zones
        from component in new (string Name, DateTimeKind Declared)[] { ("day", DateTimeKind.Utc), ("stamp", DateTimeKind.Local), ("start", DateTimeKind.Utc) }
        from actual in Enum.GetValues<DateTimeKind>()
        select new object[] { zone, component.Name, component.Declared, actual };

    // The key text of the two key builders with the value of one component replaced
    private static string Build(string component, DateTime value, bool strict)
    {
        var day = component == "day" ? value : Clock(DateTimeKind.Utc);
        var stamp = component == "stamp" ? value : Clock(DateTimeKind.Local);
        return component switch
        {
            "day" => strict ? StrictCalendar.Keys.Pk(day, "m") : LenientCalendar.Keys.Pk(day, "m"),
            _ => strict ? StrictCalendar.Keys.Sk(stamp, "z") : LenientCalendar.Keys.Sk(stamp, "z"),
        };
    }

    private static (StrictCalendar Strict, LenientCalendar Lenient) Pair(string? component = null, DateTime? value = null)
    {
        var strict = new StrictCalendar();
        var lenient = new LenientCalendar();
        foreach (var entity in new object[] { strict, lenient })
        {
            Set(entity, "Day", component == "day" ? value : Clock(DateTimeKind.Utc));
            Set(entity, "Marker", "m");
            Set(entity, "Stamp", component == "stamp" ? value : Clock(DateTimeKind.Local));
            Set(entity, "Zone", "z");
            Set(entity, "Start", component == "start" ? value : Clock(DateTimeKind.Utc));
            Set(entity, "Tag", "t");
        }
        return (strict, lenient);
    }

    private static void Set(object entity, string property, object? value) =>
        entity.GetType().GetProperty(property)!.SetValue(entity, value);

    private static string PropertyOf(string component) => component switch { "day" => "Day", "stamp" => "Stamp", _ => "Start" };

    // ---- The key builders ---------------------------------------------------------------------------------------------------------

    [ZoneTheory]
    [MemberData(nameof(ComponentMatrix))]
    public void TheKeyBuilder_PassesWhenTheKindIsTheDeclaredKind_AndThrowsAnArgumentExceptionOtherwise(
        string zone, string component, DateTimeKind declared, DateTimeKind actual)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var value = Clock(actual);
            if (declared == actual)
            {
                Build(component, value, strict: true).Should().Be(Build(component, value, strict: false),
                    $"{component} in {zone} under {culture}: a value that passes gives the key text of Lenient");
                return;
            }
            var ex = Assert.Throws<ArgumentException>(() => Build(component, value, strict: true));
            ex.ParamName.Should().Be(component);
            ex.Message.Should().Contain($"declared DateTimeKind.{declared} but the value has Kind {actual}");
            // The Lenient twin builds a key from the same value without a word
            Build(component, value, strict: false).Should().NotBeNullOrEmpty();
        });
    }

    [Fact]
    public void ADefaultValue_StillMeetsTheExistingCheck_FirstAndTheKindCheckDoesNotReplaceIt()
    {
        var ex = Assert.Throws<ArgumentException>(() => StrictCalendar.Keys.Pk(default, "m"));
        ex.Message.Should().Contain("cannot be default value");
        ex.ParamName.Should().Be("day");
    }

    [Fact]
    public void TheMessage_NamesTheParameterAndTheKinds_AndNeverHoldsTheValue()
    {
        foreach (var kind in new[] { DateTimeKind.Local, DateTimeKind.Unspecified })
        {
            var ex = Assert.Throws<ArgumentException>(() => StrictCalendar.Keys.Pk(Marker(kind), "m"));
            ex.Message.Should().Contain("The day argument").And.Contain("DateTimeKind.Utc").And.Contain($"Kind {kind}").And.Contain("ToUniversalTime()");
            foreach (var part in MarkerParts)
            {
                ex.Message.Should().NotContain(part);
            }
        }
    }

    [ZoneTheory]
    [MemberData(nameof(Zones))]
    public void TheTypedOverloads_CallTheKeyBuilders_SoTheyThrowBeforeAnyRequestExists(string zone)
    {
        StoredFormatEnvironment.Run(zone, _ =>
        {
            Client.ClearReceivedCalls();
            var table = new StrictCalendarTable(Client, "t");
            var utc = Clock(DateTimeKind.Utc);
            var local = Clock(DateTimeKind.Local);
            // Wrong Kind of the partition component and of the sort component of a typed overload
            Assert.Throws<ArgumentException>(() => table.StrictCalendars.Get(local, "m", local, "z")).ParamName.Should().Be("day");
            Assert.Throws<ArgumentException>(() => table.StrictCalendars.Get(utc, "m", utc, "z")).ParamName.Should().Be("stamp");
            Assert.Throws<ArgumentException>(() => table.StrictCalendars.Delete(local, "m", local, "z")).ParamName.Should().Be("day");
            Assert.Throws<ArgumentException>(() => table.StrictCalendars.Delete(utc, "m", utc, "z")).ParamName.Should().Be("stamp");
            Assert.Throws<ArgumentException>(() => table.StrictCalendars.Update(local, "m", local, "z")).ParamName.Should().Be("day");
            Assert.Throws<ArgumentException>(() => table.StrictCalendars.Update(utc, "m", utc, "z")).ParamName.Should().Be("stamp");
            Client.ReceivedCalls().Should().BeEmpty();
            // The right kinds build the request of the Lenient twin
            var strict = table.StrictCalendars.Get(utc, "m", local, "z").ToGetItemRequest();
            var lenient = new LenientCalendarTable(Client, "t").LenientCalendars.Get(utc, "m", local, "z").ToGetItemRequest();
            strict.Key["pk"].S.Should().Be(lenient.Key["pk"].S);
            strict.Key["sk"].S.Should().Be(lenient.Key["sk"].S);
        });
    }

    // ---- The mapper (Put) ----------------------------------------------------------------------------------------------------------

    [ZoneTheory]
    [MemberData(nameof(PutMatrix))]
    public void ThePut_PassesWhenTheKindIsTheDeclaredKind_AndThrowsAMappingExceptionOtherwise(
        string zone, string component, DateTimeKind declared, DateTimeKind actual)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var (strict, lenient) = Pair(component, Clock(actual));
            if (declared == actual)
            {
                var strictItem = StrictCalendar.ToDynamoDb(strict);
                var lenientItem = LenientCalendar.ToDynamoDb(lenient);
                foreach (var name in new[] { "pk", "sk", "gsi_pk", "start", "tag", "note" })
                {
                    strictItem.ContainsKey(name).Should().Be(lenientItem.ContainsKey(name), name);
                    if (strictItem.TryGetValue(name, out var value))
                    {
                        value.S.Should().Be(lenientItem[name].S, $"{name} in {zone} under {culture}: a value that passes writes the item of Lenient");
                    }
                }
                return;
            }
            var ex = Assert.Throws<DynamoDbMappingException>(() => StrictCalendar.ToDynamoDb(strict));
            ex.PropertyName.Should().Be(PropertyOf(component));
            ex.EntityType.Should().Be(typeof(StrictCalendar));
            ex.Message.Should().Contain($"declared DateTimeKind.{declared} but the value has Kind {actual}");
            LenientCalendar.ToDynamoDb(lenient).Should().NotBeNull();
        });
    }

    [Fact]
    public void ThePutMessage_NeverHoldsTheValue()
    {
        var (strict, _) = Pair("day", Marker(DateTimeKind.Local));
        var ex = Assert.Throws<DynamoDbMappingException>(() => StrictCalendar.ToDynamoDb(strict));
        foreach (var part in MarkerParts)
        {
            ex.Message.Should().NotContain(part);
        }
    }

    [Fact]
    public async Task TheAsyncPut_ChecksTheComponentsToo()
    {
        var table = new StrictCalendarTable(Client, "t");
        Client.ClearReceivedCalls();
        var (strict, _) = Pair("day", Clock(DateTimeKind.Local));
        await Assert.ThrowsAsync<DynamoDbMappingException>(() => table.StrictCalendars.Put(strict).PutAsync());
        Client.ReceivedCalls().Should().BeEmpty();
    }

    // ---- What an entity that was read writes back -----------------------------------------------------------------------------------

    [ZoneTheory]
    [MemberData(nameof(Zones))]
    public void AnEntityThatWasRead_WritesBack_SoTheCheckAcceptsWhatTheKeyReadReturns(string zone)
    {
        StoredFormatEnvironment.Run(zone, _ =>
        {
            var (strict, _) = Pair();
            var item = StrictCalendar.ToDynamoDb(strict);
            var read = StrictCalendar.FromDynamoDb<StrictCalendar>(item);
            read.Day.Kind.Should().Be(DateTimeKind.Utc, "the key read of a component without a specifier is UTC");
            StrictCalendar.ToDynamoDb(read)["pk"].S.Should().Be(item["pk"].S);
        });
    }

    // ---- Decisions of the specification ----------------------------------------------------------------------------------------------

    [ZoneTheory]
    [MemberData(nameof(Zones))]
    public void TheDeclaredKindOfAComponent_IsAnAssertionAndNeverAConversion(string zone)
    {
        StoredFormatEnvironment.Run(zone, _ =>
        {
            // The key text of a Utc value is its clock and a literal Z: 09:30 stays 09:30 whatever the process zone is (D5)
            var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
            StrictCalendar.Keys.Pk(utc, "m").Should().Be("2025-03-04T09:30:00.123Z#m");
        });
    }

    [ZoneFact]
    public void TheOrphanHazard_ALocalClockAndItsUtcInstant_AreTwoKeys()
    {
        // Under Lenient a Local value gives clock + Z. Under Strict the caller must pass the UTC instant, which has another clock, so
        // the key text of the same moment changes in a zone other than UTC (R2). In UTC the two are equal and the hazard is invisible
        StoredFormatEnvironment.Run("America/Chicago", _ =>
        {
            var local = new DateTime(2025, 3, 4, 9, 30, 0, 0, DateTimeKind.Local);
            var lenientText = LenientCalendar.Keys.Pk(local, "m");
            var strictText = StrictCalendar.Keys.Pk(local.ToUniversalTime(), "m");
            lenientText.Should().Be("2025-03-04T09:30:00.000Z#m");
            strictText.Should().Be("2025-03-04T15:30:00.000Z#m");
            strictText.Should().NotBe(lenientText);
        });
    }

    [Fact]
    public void TheModeOfAComponent_IsItsOwn_AndALenientComponentOfAStrictEntityIsNotChecked()
    {
        // StrictKeyedLenientDay: the entity is Strict and the component says Lenient
        StrictKeyedLenientDay.Keys.Pk(Clock(DateTimeKind.Local), "m").Should().EndWith("#m");
    }

    [Fact]
    public void ANonDateTimeKeyComponent_IsNotChecked()
    {
        StrictNumberedKey.Keys.Pk(7, "m").Should().Be("7#m");
    }

    [Fact]
    public void AnEntityThatWasRead_WithASpecifierThatWritesNoZone_HasTheKindOfTheText_AndNeedsItsKindBeforeItIsWrittenAgain()
    {
        // The read of a key component does not apply the declared kind (no validation and no label on read in this version): a text without
        // a zone gives Unspecified, so the entity that was read fails the check of Utc when it is written again, until the caller says
        // what the clock is. The guide lists this under "Strict for key components"
        var item = StrictDayKeyed.ToDynamoDb(new StrictDayKeyed { Day = new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Utc), Marker = "m" });
        item["pk"].S.Should().Be("D#2025-03-04#m");
        var read = StrictDayKeyed.FromDynamoDb<StrictDayKeyed>(item);
        read.Day.Kind.Should().Be(DateTimeKind.Unspecified);
        Assert.Throws<DynamoDbMappingException>(() => StrictDayKeyed.ToDynamoDb(read)).PropertyName.Should().Be("Day");
        read.Day = DateTime.SpecifyKind(read.Day, DateTimeKind.Utc);
        StrictDayKeyed.ToDynamoDb(read)["pk"].S.Should().Be(item["pk"].S);
    }
}
