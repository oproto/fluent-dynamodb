using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Utility;
namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStrict;

/// <summary>
/// GitHub issue #330, PR 4: the run-time guard of <c>DateTimeEnforcement.Strict</c>. It compares the label (<see cref="DateTime.Kind"/>)
/// with the declared kind, for every pair of the three kinds, and the message holds the entity, the property, both kinds and how to
/// convert, never the value. The tests compare the <c>Kind</c> only, so they do not depend on the time zone of the machine.
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeKindGuardTests
{
    // A value whose text could be told from any other text: no message may hold a part of it
    private static readonly DateTime Marker = new(1987, 6, 5, 4, 3, 2, 987);
    private static readonly string[] MarkerParts = { "1987", "06-05", "04:03:02", "987", "6/5" };

    private static DateTime Value(DateTimeKind kind) => DateTime.SpecifyKind(Marker, kind);

    public static IEnumerable<object[]> KindPairs() =>
        from declared in Enum.GetValues<DateTimeKind>()
        from actual in Enum.GetValues<DateTimeKind>()
        select new object[] { declared, actual };

    private static void NoMarker(Exception ex)
    {
        var text = ex.Message + "\n" + ex;
        foreach (var part in MarkerParts)
        {
            text.Should().NotContain(part, "the message never holds the value");
        }
        if (ex is DynamoDbMappingException mapping)
        {
            mapping.Context.Values.Select(v => v.ToString()).Should().OnlyContain(v => !MarkerParts.Any(p => v!.Contains(p)));
            mapping.DynamoDbItem.Should().BeNull();
        }
    }

    [Theory]
    [MemberData(nameof(KindPairs))]
    public void Require_ReturnsTheValueOnAMatch_AndThrowsOnEveryOtherPair(DateTimeKind declared, DateTimeKind actual)
    {
        var value = Value(actual);
        if (declared == actual)
        {
            DateTimeKindGuard.Require(value, declared, typeof(Order), "CreatedAt").Should().Be(value);
            DateTimeKindGuard.Require(value, declared, typeof(Order), "CreatedAt").Kind.Should().Be(actual);
            return;
        }
        var ex = Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.Require(value, declared, typeof(Order), "CreatedAt"));
        ex.EntityType.Should().Be(typeof(Order));
        ex.PropertyName.Should().Be("CreatedAt");
        ex.Operation.Should().Be(MappingOperation.ToDynamoDb);
        ex.Message.Should().StartWith($"Property 'CreatedAt' of Order is declared DateTimeKind.{declared} but the value has Kind {actual}. ");
        ex.Context["DeclaredKind"].Should().Be(declared.ToString());
        ex.Context["ActualKind"].Should().Be(actual.ToString());
        NoMarker(ex);
    }

    [Theory]
    [InlineData(DateTimeKind.Utc, "value.ToUniversalTime()", "DateTime.SpecifyKind(value, DateTimeKind.Utc) only if it already holds a UTC clock time")]
    [InlineData(DateTimeKind.Local, "value.ToLocalTime()", "DateTime.SpecifyKind(value, DateTimeKind.Local) only if it already holds a local clock time")]
    public void TheMessage_SaysHowToConvert(DateTimeKind declared, string conversion, string specify)
    {
        var other = declared == DateTimeKind.Utc ? DateTimeKind.Local : DateTimeKind.Utc;
        var ex = Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.Require(Value(other), declared, typeof(Order), "CreatedAt"));
        ex.Message.Should().Contain("Convert it first, with " + conversion).And.Contain(specify);
    }

    [Fact]
    public void ADeclaredUnspecified_TellsHowToMakeAWallClockValue()
    {
        var ex = Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.Require(Value(DateTimeKind.Utc), DateTimeKind.Unspecified, typeof(Order), "Day"));
        ex.Message.Should().Contain("DateTime.SpecifyKind(value, DateTimeKind.Unspecified)");
    }

    [Fact]
    public void DefaultAndMinValue_AreUnspecified_AndDoNotPassADeclaredUtc()
    {
        Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.Require(default, DateTimeKind.Utc, typeof(Order), "CreatedAt"));
        Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.Require(DateTime.MinValue, DateTimeKind.Utc, typeof(Order), "CreatedAt"));
        Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.Require(DateTime.Now, DateTimeKind.Utc, typeof(Order), "CreatedAt"));
        Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.Require(DateTime.Today, DateTimeKind.Utc, typeof(Order), "CreatedAt"));
        DateTimeKindGuard.Require(DateTime.UtcNow, DateTimeKind.Utc, typeof(Order), "CreatedAt");
    }

    [Fact]
    public void SpecifyKind_PassesTheCheck_BecauseTheLabelIsCompared_NotTheInstant()
    {
        // R1 of the specification: Strict checks the label. This is documented, and pinned here
        var local = Value(DateTimeKind.Local);
        DateTimeKindGuard.Require(DateTime.SpecifyKind(local, DateTimeKind.Utc), DateTimeKind.Utc, typeof(Order), "CreatedAt");
    }

    [Theory]
    [MemberData(nameof(KindPairs))]
    public void RequireArgument_ThrowsAnArgumentExceptionWithTheParameterName(DateTimeKind declared, DateTimeKind actual)
    {
        var value = Value(actual);
        if (declared == actual)
        {
            DateTimeKindGuard.RequireArgument(value, declared, "pK").Should().Be(value);
            return;
        }
        var ex = Assert.Throws<ArgumentException>(() => DateTimeKindGuard.RequireArgument(value, declared, "pK"));
        ex.ParamName.Should().Be("pK");
        ex.Message.Should().Contain($"declared DateTimeKind.{declared} but the value has Kind {actual}");
        NoMarker(ex);
    }

    [Theory]
    [InlineData(DateTimeKind.Utc, true)]
    [InlineData(DateTimeKind.Local, true)]
    [InlineData(DateTimeKind.Unspecified, false)]
    public void RequireInstant_RejectsUnspecifiedOnly(DateTimeKind actual, bool passes)
    {
        var value = Value(actual);
        if (passes)
        {
            DateTimeKindGuard.RequireInstant(value, typeof(Order), "ExpiresAt").Should().Be(value);
            return;
        }
        var ex = Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.RequireInstant(value, typeof(Order), "ExpiresAt"));
        ex.Message.Should().Contain("Property 'ExpiresAt' of Order").And.Contain("Kind Unspecified").And.Contain("local time");
        ex.EntityType.Should().Be(typeof(Order));
        ex.PropertyName.Should().Be("ExpiresAt");
        NoMarker(ex);
    }

    [Theory]
    [MemberData(nameof(KindPairs))]
    public void RequireElement_NamesTheIndexOfTheElement(DateTimeKind declared, DateTimeKind actual)
    {
        var value = Value(actual);
        if (declared == actual)
        {
            DateTimeKindGuard.RequireElement(value, declared, typeof(Order), "Dates", 2).Should().Be(value);
            return;
        }
        var ex = Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.RequireElement(value, declared, typeof(Order), "Dates", 2));
        ex.Message.Should().StartWith($"Property 'Dates' of Order is declared DateTimeKind.{declared} but element 2 has Kind {actual}. ");
        ex.PropertyName.Should().Be("Dates");
        NoMarker(ex);
    }

    [Theory]
    [MemberData(nameof(KindPairs))]
    public void RequireMapValue_NamesTheKey_UnlessThePropertyHidesItsValues(DateTimeKind declared, DateTimeKind actual)
    {
        var value = Value(actual);
        if (declared == actual)
        {
            DateTimeKindGuard.RequireMapValue(value, declared, typeof(Order), "Meta", "k", true).Should().Be(value);
            return;
        }
        var named = Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.RequireMapValue(value, declared, typeof(Order), "Meta", "launch", true));
        named.Message.Should().StartWith($"Property 'Meta' of Order is declared DateTimeKind.{declared} but the value for key 'launch' has Kind {actual}. ");
        var hidden = Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.RequireMapValue(value, declared, typeof(Order), "Meta", "launch", false));
        hidden.Message.Should().StartWith($"Property 'Meta' of Order is declared DateTimeKind.{declared} but a value has Kind {actual}. ");
        hidden.Message.Should().NotContain("launch");
        hidden.ToString().Should().NotContain("launch");
        NoMarker(named);
        NoMarker(hidden);
    }

    [Fact]
    public void TheFactory_IsThePublicWayToBuildTheException()
    {
        var ex = DynamoDbMappingException.DateTimeKindMismatch(typeof(Order), "CreatedAt", DateTimeKind.Utc, DateTimeKind.Local);
        ex.Message.Should().StartWith("Property 'CreatedAt' of Order is declared DateTimeKind.Utc but the value has Kind Local. ");
        var inCollection = DynamoDbMappingException.DateTimeKindMismatch(typeof(Order), "Dates", DateTimeKind.Utc, DateTimeKind.Local, "element 3");
        inCollection.Message.Should().Contain("but element 3 has Kind Local");
    }

    [Fact]
    public void TheGuard_IsHiddenFromIntelliSense()
    {
        typeof(DateTimeKindGuard).GetCustomAttributes(typeof(System.ComponentModel.EditorBrowsableAttribute), false)
            .Cast<System.ComponentModel.EditorBrowsableAttribute>().Single().State.Should().Be(System.ComponentModel.EditorBrowsableState.Never);
        typeof(DateTimeKindGuard).IsAbstract.Should().BeTrue("a static class");
        typeof(DateTimeKindGuard).IsSealed.Should().BeTrue();
        typeof(DateTimeKindGuard).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly)
            .Select(m => m.Name).Should().BeEquivalentTo(new[] { "Require", "RequireArgument", "RequireInstant", "RequireElement", "RequireMapValue" });
    }

    private sealed class Order;
}
