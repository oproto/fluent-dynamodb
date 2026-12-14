using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute.Core;
using Oproto.FluentDynamoDb.Logging;
using System.Globalization;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStrict;

/// <summary>
/// GitHub issue #330, PR 5: <c>DateTimeEnforcement.Strict</c> in the expression translators. A condition, filter, key condition or
/// update value that holds a <see cref="DateTime"/> whose <c>Kind</c> is not the declared kind throws
/// <see cref="ExpressionTranslationException"/> from the call of <c>Where</c>, <c>WithFilter</c> or <c>Set</c>, before a request exists.
/// The check compares the raw value, so it runs before the conversion of the declared kind. These tests compare <c>Kind</c> only, so they
/// do not depend on the time zone; the requests of values that pass are compared with the request of the Lenient twin of the entity.
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
public class StrictTranslatorTests
{
    private static readonly IAmazonDynamoDB Client = Substitute.For<IAmazonDynamoDB>();

    private static DateTime At(DateTimeKind kind) => new(2025, 3, 4, 9, 30, 0, kind);

    private static StrictKindsTable Strict() => new(Client, "t");

    private static LenientKindsTable Lenient() => new(Client, "t");

    public static IEnumerable<object[]> AllKinds() =>
        new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified }.Select(k => new object[] { k });

    /// <summary>Every (declared kind, value kind) pair: three properties of StrictKinds declare Utc, Local and Unspecified.</summary>
    public static IEnumerable<object[]> DeclaredAndActual() =>
        from declared in new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified }
        from actual in new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified }
        select new object[] { declared, actual };

    private static string PropertyOf(DateTimeKind declared) => declared switch
    {
        DateTimeKind.Utc => "UtcValue",
        DateTimeKind.Local => "LocalValue",
        _ => "WallValue"
    };

    /// <summary>Asserts the exception, its message (entity, property, kinds, how to convert, never the value) and that it carries no expression.</summary>
    private static void Rejects(Action act, string property, DateTimeKind declared, DateTimeKind actual, string entity = "StrictKinds", string? where = null)
    {
        var exception = act.Should().Throw<ExpressionTranslationException>().Which;
        exception.Should().BeOfType<ExpressionTranslationException>();
        exception.Message.Should().Contain($"Property '{property}' of {entity} is declared DateTimeKind.{declared}")
            .And.Contain($"but {where ?? "the value"} has Kind {actual}")
            .And.Contain("DateTime.SpecifyKind(value, DateTimeKind.");
        exception.Message.Should().NotContain("2025").And.NotContain("9:30").And.NotContain("09:30").And.NotContain("03-04").And.NotContain("3/4");
        exception.OriginalExpression.Should().BeNull("the lambda can hold the value as a literal");
        exception.InnerException.Should().BeNull();
    }

    // ---- conditions and filters --------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(DeclaredAndActual))]
    public void AFilterValue_IsCheckedAgainstTheDeclaredKind_ForEveryKindCombination(DateTimeKind declared, DateTimeKind actual)
    {
        var v = At(actual);
        Action act = declared switch
        {
            DateTimeKind.Utc => () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == v),
            DateTimeKind.Local => () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.LocalValue == v),
            _ => () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.WallValue == v)
        };
        if (declared == actual)
        {
            act.Should().NotThrow();
        }
        else
        {
            Rejects(act, PropertyOf(declared), declared, actual);
        }
    }

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void EveryComparisonOperatorAndOperandOrder_IsChecked(DateTimeKind actual)
    {
        var v = At(actual);
        var ok = actual == DateTimeKind.Utc;
        var shapes = new Action[]
        {
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == v),
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue != v),
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue < v),
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue <= v),
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue > v),
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue >= v),
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => v == x.UtcValue),
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => v < x.UtcValue),
            () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue > v && x.Pk == "p"),
            () => Strict().StrictKindss.Query(x => x.Pk == "p", x => x.UtcValue >= v)
        };
        foreach (var shape in shapes)
        {
            if (ok)
            {
                shape.Should().NotThrow();
            }
            else
            {
                Rejects(shape, "UtcValue", DateTimeKind.Utc, actual);
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void BetweenChecksBothBounds(DateTimeKind actual)
    {
        var v = At(actual);
        var good = At(DateTimeKind.Utc);
        if (actual == DateTimeKind.Utc)
        {
            Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue.Between(good, v));
            return;
        }
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue.Between(v, good)), "UtcValue", DateTimeKind.Utc, actual);
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue.Between(good, v)), "UtcValue", DateTimeKind.Utc, actual);
    }

    [Fact]
    public void ANullableProperty_ComparedWithANullableValue_IsCheckedWhenTheValueIsNotNull()
    {
        // The compiler lifts x.UtcMaybe >= maybe to Convert(x.UtcMaybe, DateTime?) >= maybe (issues #378, #394)
        DateTime? local = At(DateTimeKind.Local);
        DateTime? utc = At(DateTimeKind.Utc);
        DateTime? none = null;
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe >= local), "UtcMaybe", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe == local), "UtcMaybe", DateTimeKind.Utc, DateTimeKind.Local);
        Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe >= utc).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
        // a null is not a DateTime and is not checked
        Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe == none).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
        Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe == null).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void AValueOfAnotherKind_IsCheckedThroughAClosureAMethodAndAConstantExpression()
    {
        var holder = new { Moment = At(DateTimeKind.Local) };
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == holder.Moment), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == Fetch()), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == DateTime.Now), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == DateTime.Today), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == DateTime.UtcNow.AddDays(-1)).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
    }

    private static DateTime Fetch() => At(DateTimeKind.Local);

    [Fact]
    public void AFormattedProperty_IsCheckedBeforeTheFormat()
    {
        // utc_day has Format yyyy-MM-dd and utc_round has Format o: after the conversion the value would be text, and a Local one would pass
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcDay == At(DateTimeKind.Local)), "UtcDay", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcRound == At(DateTimeKind.Unspecified)), "UtcRound", DateTimeKind.Utc, DateTimeKind.Unspecified);
        Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcDay == At(DateTimeKind.Utc)).ToQueryRequest()
            .ExpressionAttributeValues.Values.Should().Contain(v => v.S == "2025-03-04");
    }

    [Fact]
    public void ASensitiveProperty_NamesThePropertyAndNeverTheValue()
    {
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.PrivateUtc == At(DateTimeKind.Local)), "PrivateUtc", DateTimeKind.Utc, DateTimeKind.Local);
    }

    [Fact]
    public void AWholeListComparedWithAProperty_ChecksEachElementAndNamesItsPosition()
    {
        var dates = new List<DateTime> { At(DateTimeKind.Utc), At(DateTimeKind.Local) };
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Dates == dates), "Dates", DateTimeKind.Utc, DateTimeKind.Local, where: "element 1");
        var good = new List<DateTime> { At(DateTimeKind.Utc) };
        Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Dates == good).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void AWholeMapComparedWithAProperty_ChecksEachValueAndNamesItsKey_ButNotForASensitiveProperty()
    {
        var meta = new Dictionary<string, DateTime> { ["a"] = At(DateTimeKind.Utc), ["bad"] = At(DateTimeKind.Local) };
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Meta == meta), "Meta", DateTimeKind.Utc, DateTimeKind.Local, where: "the value for key 'bad'");
        var secret = new Dictionary<string, DateTime> { ["alice@example.com"] = At(DateTimeKind.Utc) };
        var exception = FluentActions.Invoking(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.PrivateMeta == secret))
            .Should().Throw<ExpressionTranslationException>().Which;
        exception.Message.Should().Contain("Property 'PrivateMeta'").And.Contain("a value has Kind Utc").And.NotContain("alice");
    }

    [Fact]
    public void AOneShotSequence_ComparedWithAProperty_IsReadOnce()
    {
        var reads = 0;
        IEnumerable<DateTime> Sequence()
        {
            reads++;
            yield return At(DateTimeKind.Utc);
            yield return At(DateTimeKind.Utc);
        }
        var sequence = Sequence();
        var request = Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Sequence == sequence).ToQueryRequest();
        reads.Should().Be(1);
        request.ExpressionAttributeValues.Values.Should().Contain(v => v.L != null && v.L.Count == 2);

        reads = 0;
        var bad = BadSequence();
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Sequence == bad), "Sequence", DateTimeKind.Utc, DateTimeKind.Local, where: "element 1");
        reads.Should().Be(1);

        IEnumerable<DateTime> BadSequence()
        {
            reads++;
            yield return At(DateTimeKind.Utc);
            yield return At(DateTimeKind.Local);
        }
    }

    [Fact]
    public void ContainsOnAStringProperty_IsNotAffectedByStrict()
    {
        Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Pk.Contains("a")).ToQueryRequest().FilterExpression.Should().Contain("contains(");
    }

    [Fact]
    public void ListContainsOfADateTime_KeepsItsTranslationOrThrowsAsItDidInLenient()
    {
        var local = At(DateTimeKind.Local);
        var strictOutcome = Outcome(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Dates.Contains(local)).ToQueryRequest());
        var lenientOutcome = Outcome(() => Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.Dates.Contains(local)).ToQueryRequest());
        strictOutcome.Should().Be(lenientOutcome);
    }

    private static string Outcome(Func<QueryRequest> build)
    {
        try
        {
            var r = build();
            return r.FilterExpression + "|" + string.Join(",", r.ExpressionAttributeValues.Values.Select(v => v.S));
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    // ---- key conditions ----------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void AKeyConditionOnABareDateTimeKey_IsChecked(DateTimeKind actual)
    {
        var v = At(actual);
        var table = new StrictSlotTable(Client, "t");
        // Day is a partition key declared Utc, Seq a sort key declared Local
        if (actual == DateTimeKind.Utc)
        {
            table.StrictSlots.Query(x => x.Day == v).ToQueryRequest();
        }
        else
        {
            Rejects(() => table.StrictSlots.Query(x => x.Day == v), "Day", DateTimeKind.Utc, actual, "StrictSlot");
        }
        var pk = At(DateTimeKind.Utc);
        if (actual == DateTimeKind.Local)
        {
            table.StrictSlots.Query(x => x.Day == pk && x.Seq > v).ToQueryRequest();
            table.StrictSlots.Query(x => x.Day == pk && x.Seq.Between(v, v)).ToQueryRequest();
        }
        else
        {
            Rejects(() => table.StrictSlots.Query(x => x.Day == pk && x.Seq > v), "Seq", DateTimeKind.Local, actual, "StrictSlot");
            Rejects(() => table.StrictSlots.Query(x => x.Day == pk && x.Seq.Between(v, v)), "Seq", DateTimeKind.Local, actual, "StrictSlot");
        }
    }

    // ---- conditions of the write builders ----------------------------------------------------------------------------

    [Fact]
    public void TheConditionOfPutUpdateAndDelete_IsChecked()
    {
        var local = At(DateTimeKind.Local);
        var table = Strict();
        var item = new StrictKinds { Pk = "p", UtcValue = At(DateTimeKind.Utc), LocalValue = At(DateTimeKind.Local), WallValue = At(DateTimeKind.Unspecified), UtcDay = At(DateTimeKind.Utc), UtcRound = At(DateTimeKind.Utc), PrivateUtc = At(DateTimeKind.Utc) };
        Rejects(() => table.StrictKindss.Put(item).Where(x => x.UtcValue == local), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => table.StrictKindss.Delete("p").Where(x => x.UtcValue == local), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { WallValue = At(DateTimeKind.Unspecified) }).Where(x => x.UtcValue == local), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        var utc = At(DateTimeKind.Utc);
        table.StrictKindss.Put(item).Where(x => x.UtcValue == utc).ToPutItemRequest().ConditionExpression.Should().NotBeNullOrEmpty();
    }

    // ---- update values -----------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(DeclaredAndActual))]
    public void AnUpdateSetValue_IsCheckedAgainstTheDeclaredKind_ForEveryKindCombination(DateTimeKind declared, DateTimeKind actual)
    {
        var v = At(actual);
        Action act = declared switch
        {
            DateTimeKind.Utc => () => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = v }),
            DateTimeKind.Local => () => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { LocalValue = v }),
            _ => () => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { WallValue = v })
        };
        if (declared == actual)
        {
            act.Should().NotThrow();
        }
        else
        {
            Rejects(act, PropertyOf(declared), declared, actual);
        }
    }

    [Fact]
    public void AnUpdateOfAFormattedProperty_IsCheckedBeforeTheFormat()
    {
        Rejects(() => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcDay = At(DateTimeKind.Local) }), "UtcDay", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcRound = At(DateTimeKind.Unspecified) }), "UtcRound", DateTimeKind.Utc, DateTimeKind.Unspecified);
    }

    [Fact]
    public void ANullableUpdateValue_IsCheckedWhenItHasAValue_AndANullIsNot()
    {
        DateTime? local = At(DateTimeKind.Local);
        DateTime? utc = At(DateTimeKind.Utc);
        DateTime? none = null;
        Rejects(() => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcMaybe = local }), "UtcMaybe", DateTimeKind.Utc, DateTimeKind.Local);
        Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcMaybe = utc }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
        Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcMaybe = none }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
        Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcMaybe = null }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void IfNotExists_Append_Prepend_AppendRange_PrependRange_AndSetAt_AreChecked()
    {
        var local = At(DateTimeKind.Local);
        var many = new[] { At(DateTimeKind.Utc), local };
        var table = Strict();
        Rejects(() => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = x.UtcValue.IfNotExists(local) }), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => table.StrictKindss.Update("p").Set(x => x.Dates.Append(local)), "Dates", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => table.StrictKindss.Update("p").Set(x => x.Dates.Prepend(local)), "Dates", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => table.StrictKindss.Update("p").Set(x => x.Dates.AppendRange(many)), "Dates", DateTimeKind.Utc, DateTimeKind.Local, where: "element 1");
        Rejects(() => table.StrictKindss.Update("p").Set(x => x.Dates.PrependRange(many)), "Dates", DateTimeKind.Utc, DateTimeKind.Local, where: "element 1");
        Rejects(() => table.StrictKindss.Update("p").Set(x => x.Dates.SetAt(0, local)), "Dates", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => table.StrictKindss.Update("p").Set(x => x.Dates.SetAt(0, At(DateTimeKind.Utc)).SetAt(1, local)), "Dates", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Dates = x.Dates.Append(local), UtcValue = At(DateTimeKind.Utc) }), "Dates", DateTimeKind.Utc, DateTimeKind.Local);
        var utc = At(DateTimeKind.Utc);
        foreach (var request in new[]
        {
            table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = x.UtcValue.IfNotExists(utc) }).ToUpdateItemRequest(),
            table.StrictKindss.Update("p").Set(x => x.Dates.Append(utc)).ToUpdateItemRequest(),
            table.StrictKindss.Update("p").Set(x => x.Dates.Prepend(utc)).ToUpdateItemRequest(),
            table.StrictKindss.Update("p").Set(x => x.Dates.AppendRange(new[] { utc })).ToUpdateItemRequest(),
            table.StrictKindss.Update("p").Set(x => x.Dates.PrependRange(new[] { utc })).ToUpdateItemRequest(),
            table.StrictKindss.Update("p").Set(x => x.Dates.SetAt(0, utc)).ToUpdateItemRequest()
        })
        {
            request.UpdateExpression.Should().NotBeNullOrEmpty();
        }
    }

    [Fact]
    public void AWholeListAssignedInAnUpdate_IsCheckedPerElement_BeforeTheConversion()
    {
        var dates = new List<DateTime> { At(DateTimeKind.Utc), At(DateTimeKind.Utc), At(DateTimeKind.Unspecified) };
        Rejects(() => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Dates = dates }), "Dates", DateTimeKind.Utc, DateTimeKind.Unspecified, where: "element 2");
        var good = new List<DateTime> { At(DateTimeKind.Utc) };
        Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Dates = good }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void AWholeMapAssignedInAnUpdate_IsCheckedPerValue_AndTheMessageNamesTheKey_ButNotForASensitiveProperty()
    {
        var meta = new Dictionary<string, DateTime> { ["ok"] = At(DateTimeKind.Utc), ["when"] = At(DateTimeKind.Local) };
        Rejects(() => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Meta = meta }), "Meta", DateTimeKind.Utc, DateTimeKind.Local, where: "the value for key 'when'");
        var secret = new Dictionary<string, DateTime> { ["alice@example.com"] = At(DateTimeKind.Utc) };
        var exception = FluentActions.Invoking(() => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { PrivateMeta = secret }))
            .Should().Throw<ExpressionTranslationException>().Which;
        exception.Message.Should().Contain("Property 'PrivateMeta'").And.Contain("declared DateTimeKind.Local").And.Contain("a value has Kind Utc").And.NotContain("alice");
        var good = new Dictionary<string, DateTime> { ["ok"] = At(DateTimeKind.Utc) };
        Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Meta = good }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void AOneShotSequenceAssignedInAnUpdate_IsReadOnce()
    {
        var reads = 0;
        IEnumerable<DateTime> Sequence(DateTimeKind second)
        {
            reads++;
            yield return At(DateTimeKind.Utc);
            yield return At(second);
        }
        var good = Sequence(DateTimeKind.Utc);
        var request = Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Sequence = good }).ToUpdateItemRequest();
        reads.Should().Be(1);
        request.ExpressionAttributeValues.Values.Should().ContainSingle(v => v.L != null && v.L.Count == 2);

        reads = 0;
        var bad = Sequence(DateTimeKind.Local);
        Rejects(() => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Sequence = bad }), "Sequence", DateTimeKind.Utc, DateTimeKind.Local, where: "element 1");
        reads.Should().Be(1);
    }

    [Fact]
    public void ASensitiveUpdateValue_NamesThePropertyAndNeverTheValue()
    {
        Rejects(() => Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { PrivateUtc = At(DateTimeKind.Local) }), "PrivateUtc", DateTimeKind.Utc, DateTimeKind.Local);
    }

    [Fact]
    public void AnEncryptedUpdateValue_IsCheckedAndTheMessageHasNoValue()
    {
        var table = new StrictSecretTable(Client, "t");
        Rejects(() => table.StrictSecrets.Update("p").Set(x => new StrictSecretUpdateModel { SecretUtc = At(DateTimeKind.Local) }), "SecretUtc", DateTimeKind.Utc, DateTimeKind.Local, "StrictSecret");
        DateTime? wall = At(DateTimeKind.Unspecified);
        Rejects(() => table.StrictSecrets.Update("p").Set(x => new StrictSecretUpdateModel { SecretLocal = wall }), "SecretLocal", DateTimeKind.Local, DateTimeKind.Unspecified, "StrictSecret");
        table.StrictSecrets.Update("p").Set(x => new StrictSecretUpdateModel { SecretUtc = At(DateTimeKind.Utc) }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void TheRecomputeOfAComputedAttribute_ChecksTheDateTimeSourceValue()
    {
        var table = new StrictRecomputeTable(Client, "t");
        Rejects(() => table.StrictRecomputes.Update("p").Set(x => new StrictRecomputeUpdateModel { Day = At(DateTimeKind.Local), Marker = "m" }), "Day", DateTimeKind.Utc, DateTimeKind.Local, "StrictRecompute");
        Rejects(() => table.StrictRecomputes.Update("p").Set(x => new StrictRecomputeUpdateModel { Marker = "m", Day = At(DateTimeKind.Unspecified) }), "Day", DateTimeKind.Utc, DateTimeKind.Unspecified, "StrictRecompute");
        var strict = table.StrictRecomputes.Update("p").Set(x => new StrictRecomputeUpdateModel { Day = At(DateTimeKind.Utc), Marker = "m" }).ToUpdateItemRequest();
        var lenient = new LenientRecomputeTable(Client, "t").LenientRecomputes.Update("p").Set(x => new LenientRecomputeUpdateModel { Day = At(DateTimeKind.Utc), Marker = "m" }).ToUpdateItemRequest();
        strict.UpdateExpression.Should().Be(lenient.UpdateExpression);
        strict.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal(lenient.ExpressionAttributeValues.Values.Select(v => v.S));
    }

    // ---- time to live ------------------------------------------------------------------------------------------------

    [Fact]
    public void ATimeToLiveProperty_RejectsUnspecifiedOnly_InConditionsAndUpdates()
    {
        var table = new StrictExpiringTable(Client, "t");
        var wall = At(DateTimeKind.Unspecified);
        static void Rejected(Action act)
        {
            var ex = act.Should().Throw<ExpressionTranslationException>().Which;
            ex.Message.Should().Contain("Property 'ExpiresAt' of StrictExpiring is a time-to-live value")
                .And.Contain("Kind Unspecified").And.NotContain("2025");
            ex.OriginalExpression.Should().BeNull();
        }
        Rejected(() => table.StrictExpirings.Query(x => x.Pk == "p").WithFilter(x => x.ExpiresAt > wall));
        Rejected(() => table.StrictExpirings.Update("p").Set(x => new StrictExpiringUpdateModel { ExpiresAt = wall }));
        Rejected(() => table.StrictExpirings.Update("p").Set(x => new StrictExpiringUpdateModel { ExpiresAt = x.ExpiresAt.IfNotExists(wall) }));
        foreach (var kind in new[] { DateTimeKind.Utc, DateTimeKind.Local })
        {
            var v = At(kind);
            var filter = table.StrictExpirings.Query(x => x.Pk == "p").WithFilter(x => x.ExpiresAt > v).ToQueryRequest();
            filter.ExpressionAttributeValues.Values.Should().Contain(a => a.N != null, "a TTL value is the Unix seconds of the instant (#391)");
            table.StrictExpirings.Update("p").Set(x => new StrictExpiringUpdateModel { ExpiresAt = v }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
        }
        var maybe = new StrictExpiringMaybeTable(Client, "t");
        DateTime? nullableWall = wall;
        Rejected2(() => maybe.StrictExpiringMaybes.Query(x => x.Pk == "p").WithFilter(x => x.ExpiresAt > nullableWall));

        static void Rejected2(Action act) => act.Should().Throw<ExpressionTranslationException>().Which.Message.Should().Contain("time-to-live");
    }

    // ---- nested maps -------------------------------------------------------------------------------------------------

    [Fact]
    public void AConditionOnAMemberOfAStrictNestedType_IsChecked_AndOnAWeakNestedTypeIsNot()
    {
        var table = new StrictParentTable(Client, "t");
        var local = At(DateTimeKind.Local);
        Rejects(() => table.StrictParents.Query(x => x.Pk == "p").WithFilter(x => x.Inner!.Moment == local), "Moment", DateTimeKind.Utc, DateTimeKind.Local, "StrictParent");
        table.StrictParents.Query(x => x.Pk == "p").WithFilter(x => x.Weak!.Moment == local).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void ANestedMapOfASensitiveParent_ComparedWithAProperty_NamesNoKey()
    {
        var table = new StrictPrivateParentTable(Client, "t");
        var visits = new Dictionary<string, DateTime> { ["alice@example.com"] = At(DateTimeKind.Local) };
        var exception = FluentActions.Invoking(() => table.StrictPrivateParents.Query(x => x.Pk == "p").WithFilter(x => x.PrivateInner!.Visits == visits))
            .Should().Throw<ExpressionTranslationException>().Which;
        exception.Message.Should().Contain("Property 'Visits' of StrictPrivateParent is declared DateTimeKind.Utc")
            .And.Contain("a value has Kind Local").And.NotContain("alice").And.NotContain("key");
        exception.OriginalExpression.Should().BeNull();
        // the same map under a parent that is not sensitive still names the key
        Rejects(() => table.StrictPrivateParents.Query(x => x.Pk == "p").WithFilter(x => x.Inner!.Visits == visits), "Visits", DateTimeKind.Utc, DateTimeKind.Local,
            "StrictPrivateParent", where: "the value for key 'alice@example.com'");
    }

    // ---- a conditional (?:) value -------------------------------------------------------------------------------------
    [Theory]
    [MemberData(nameof(AllKinds))]
    public void AConditionalValue_IsCheckedInFiltersKeyConditionsAndWriteConditions(DateTimeKind actual)
    {
        var chosen = At(actual);
        var good = At(DateTimeKind.Utc);
        var pickChosen = true;
        var table = Strict();
        var slots = new StrictSlotTable(Client, "t");
        var item = new StrictKinds { Pk = "p", UtcValue = At(DateTimeKind.Utc), LocalValue = At(DateTimeKind.Local), WallValue = At(DateTimeKind.Unspecified), UtcDay = At(DateTimeKind.Utc), UtcRound = At(DateTimeKind.Utc), PrivateUtc = At(DateTimeKind.Utc) };
        Action[] acts =
        {
            () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (pickChosen ? chosen : good)),
            () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => (pickChosen ? chosen : good) < x.UtcValue),
            () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe == (pickChosen ? chosen : good)),
            () => table.StrictKindss.Put(item).Where(x => x.UtcValue == (pickChosen ? chosen : good)),
            () => table.StrictKindss.Delete("p").Where(x => x.UtcValue == (pickChosen ? chosen : good)),
            () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { WallValue = At(DateTimeKind.Unspecified) }).Where(x => x.UtcValue == (pickChosen ? chosen : good)),
            () => slots.StrictSlots.Query(x => x.Day == (pickChosen ? chosen : good)),
        };
        foreach (var act in acts)
        {
            if (actual == DateTimeKind.Utc)
            {
                act.Should().NotThrow();
            }
            else
            {
                var exception = act.Should().Throw<ExpressionTranslationException>().Which;
                exception.Message.Should().Contain("is declared DateTimeKind.Utc").And.Contain($"has Kind {actual}")
                    .And.NotContain("2025").And.NotContain("09:30").And.NotContain("03-04");
                exception.OriginalExpression.Should().BeNull();
            }
        }
    }

    [Fact]
    public void AConditionalValueThatPasses_WritesTheRequestOfTheLenientTwin_AndLenientAcceptsEveryKind()
    {
        var utc = At(DateTimeKind.Utc);
        var local = At(DateTimeKind.Local);
        var otherwise = false;
        var strict = Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (otherwise ? local : utc)).ToQueryRequest();
        var lenient = Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (otherwise ? local : utc)).ToQueryRequest();
        strict.FilterExpression.Should().Be(lenient.FilterExpression);
        strict.ExpressionAttributeValues.Values.Select(v => v.S).Should().BeEquivalentTo(lenient.ExpressionAttributeValues.Values.Select(v => v.S));
        // Lenient converts nothing for a conditional value and still accepts every kind
        otherwise = true;
        Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (otherwise ? local : utc)).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void AConditionalValueThatPasses_WritesTheTextOfLenient_ForAFormatAPropertyOfTimeToLiveAndANestedConditional()
    {
        var utc = At(DateTimeKind.Utc);
        var local = At(DateTimeKind.Local);
        var flag = true;
        var otherwise = false;
        static List<(string Name, string? S, string? N)> Values(QueryRequest request) =>
            request.ExpressionAttributeValues.OrderBy(p => p.Key).Select(p => (Name: p.Key, S: (string?)p.Value.S, N: (string?)p.Value.N)).ToList();
        // a property with a Format: Lenient writes the value of the branch as it is (no Format, no conversion), and so does Strict
        var strictDay = Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcDay == (flag ? utc : local)).ToQueryRequest();
        var lenientDay = Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcDay == (flag ? utc : local)).ToQueryRequest();
        strictDay.FilterExpression.Should().Be(lenientDay.FilterExpression);
        Values(strictDay).Should().Equal(Values(lenientDay));
        // a [TimeToLive] property: Lenient writes the text of the value, Strict does not turn it into Unix seconds for a conditional value
        var strictExpiring = new StrictExpiringTable(Client, "t").StrictExpirings.Query(x => x.Pk == "p").WithFilter(x => x.ExpiresAt > (flag ? utc : local)).ToQueryRequest();
        var lenientExpiring = new LenientExpiringTable(Client, "t").LenientExpirings.Query(x => x.Pk == "p").WithFilter(x => x.ExpiresAt > (flag ? utc : local)).ToQueryRequest();
        Values(strictExpiring).Should().Equal(Values(lenientExpiring));
        // a nested conditional, a method call and a cast as the chosen branch
        var strictNested = Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? (otherwise ? local : utc) : local)).ToQueryRequest();
        var lenientNested = Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? (otherwise ? local : utc) : local)).ToQueryRequest();
        Values(strictNested).Should().Equal(Values(lenientNested));
        var strictCall = Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? utc.AddHours(1) : local)).ToQueryRequest();
        var lenientCall = Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? utc.AddHours(1) : local)).ToQueryRequest();
        Values(strictCall).Should().Equal(Values(lenientCall));
        // a shape that Lenient does not translate is not translated by Strict either (the check does not widen what a lambda may hold)
        Action lenientNew = () => Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Utc) : utc));
        Action strictNew = () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Utc) : utc));
        lenientNew.Should().Throw<UnsupportedExpressionException>();
        strictNew.Should().Throw<UnsupportedExpressionException>();
    }
    [Fact]
    public void AConditionalValueWithAWrongKind_ChosenThroughANestedConditionalOrAMethodCall_IsRejected()
    {
        var utc = At(DateTimeKind.Utc);
        var local = At(DateTimeKind.Local);
        var flag = true;
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? (flag ? local : utc) : utc)), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
        Rejects(() => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? local.AddHours(1) : utc)), "UtcValue", DateTimeKind.Utc, DateTimeKind.Local);
    }
    // ---- every value is evaluated once (review F4) ---------------------------------------------------------------------

    /// <summary>
    /// Each shape calls <see cref="StrictCallCounter"/> a known number of times in the lambda. Under Strict a value is evaluated exactly
    /// once: the value that is checked is the value that is converted and sent (a second call would send what the check never saw).
    /// </summary>
    private static (string Name, Action Act, int Calls)[] CountedShapes(StrictKindsTable table, StrictSlotTable slots, StrictRecomputeTable recompute, StrictKinds item)
    {
        var flag = true;
        var utc = At(DateTimeKind.Utc);
        return new (string, Action, int)[]
        {
            ("plain operand", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == StrictCallCounter.Value()), 1),
            ("plain operand on the left", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => StrictCallCounter.Value() < x.UtcValue), 1),
            ("branch", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? StrictCallCounter.Value() : utc)), 1),
            ("branch on the left", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => (flag ? StrictCallCounter.Value() : utc) < x.UtcValue), 1),
            ("branch cast to nullable", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe >= (flag ? StrictCallCounter.Value() : (DateTime?)null)), 1),
            ("branch of a nullable method", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe == (flag ? StrictCallCounter.Maybe() : null)), 1),
            ("false branch", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (!flag ? utc : StrictCallCounter.Value())), 1),
            ("nested conditional", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? (flag ? StrictCallCounter.Value() : utc) : utc)), 1),
            ("method in the branch and in the test", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (StrictCallCounter.Flag() ? StrictCallCounter.Value() : utc)), 2),
            ("branch in the key condition", () => slots.StrictSlots.Query(x => x.Day == (flag ? StrictCallCounter.Value() : utc)), 1),
            ("branch in a Put condition", () => table.StrictKindss.Put(item).Where(x => x.UtcValue == (flag ? StrictCallCounter.Value() : utc)), 1),
            ("branch in a Delete condition", () => table.StrictKindss.Delete("p").Where(x => x.UtcValue == (flag ? StrictCallCounter.Value() : utc)), 1),
            ("branch in an Update condition", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = utc }).Where(x => x.UtcValue == (flag ? StrictCallCounter.Value() : utc)), 1),
            ("Between", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue.Between(StrictCallCounter.Value(), StrictCallCounter.Value())), 2),
            ("Between with a branch", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue.Between(utc, flag ? StrictCallCounter.Value() : utc)), 1),
            ("whole list", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Dates == StrictCallCounter.List()), 1),
            ("whole list with an element from a method", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Dates == new List<DateTime> { StrictCallCounter.Value() }), 1),
            ("whole dictionary", () => table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Meta == StrictCallCounter.Map()), 1),
            ("update value", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = StrictCallCounter.Value() }), 1),
            ("update value of a nullable", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcMaybe = StrictCallCounter.Maybe() }), 1),
            ("update branch", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = flag ? StrictCallCounter.Value() : utc }), 1),
            ("update IfNotExists", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = x.UtcValue.IfNotExists(StrictCallCounter.Value()) }), 1),
            ("update whole list", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Dates = StrictCallCounter.List() }), 1),
            ("update whole list with an element from a method", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Dates = new List<DateTime> { StrictCallCounter.Value() } }), 1),
            ("update whole sequence", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Sequence = StrictCallCounter.List() }), 1),
            ("update whole dictionary", () => table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Meta = StrictCallCounter.Map() }), 1),
            ("update Append", () => table.StrictKindss.Update("p").Set(x => x.Dates.Append(StrictCallCounter.Value())), 1),
            ("update Prepend", () => table.StrictKindss.Update("p").Set(x => x.Dates.Prepend(StrictCallCounter.Value())), 1),
            ("update AppendRange", () => table.StrictKindss.Update("p").Set(x => x.Dates.AppendRange(StrictCallCounter.List())), 1),
            ("update PrependRange", () => table.StrictKindss.Update("p").Set(x => x.Dates.PrependRange(StrictCallCounter.List())), 1),
            ("update SetAt", () => table.StrictKindss.Update("p").Set(x => x.Dates.SetAt(0, StrictCallCounter.Value())), 1),
            ("recompute of a computed attribute", () => recompute.StrictRecomputes.Update("p").Set(x => new StrictRecomputeUpdateModel { Day = StrictCallCounter.Value(), Marker = "m" }), 1),
        };
    }

    [Fact]
    public void AMethodUsedAsAValue_IsCalledOncePerValueUnderStrict_InEveryTranslator()
    {
        var table = Strict();
        var slots = new StrictSlotTable(Client, "t");
        var recompute = new StrictRecomputeTable(Client, "t");
        var item = new StrictKinds { Pk = "p", UtcValue = At(DateTimeKind.Utc), LocalValue = At(DateTimeKind.Local), WallValue = At(DateTimeKind.Unspecified), UtcDay = At(DateTimeKind.Utc), UtcRound = At(DateTimeKind.Utc), PrivateUtc = At(DateTimeKind.Utc) };
        foreach (var (name, act, expected) in CountedShapes(table, slots, recompute, item))
        {
            StrictCallCounter.Reset(DateTimeKind.Utc);
            act();
            StrictCallCounter.Calls.Should().Be(expected, name);
        }

        // the test of a conditional value is evaluated once as well
        var utc = At(DateTimeKind.Utc);
        StrictCallCounter.Reset(DateTimeKind.Utc);
        table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (StrictCallCounter.Flag() ? utc : utc));
        StrictCallCounter.Calls.Should().Be(1, "method as the test");
    }

    [Fact]
    public void AMethodWhoseKindChangesBetweenCalls_CannotPassABadValue_InEveryTranslator()
    {
        var table = Strict();
        var slots = new StrictSlotTable(Client, "t");
        var recompute = new StrictRecomputeTable(Client, "t");
        var item = new StrictKinds { Pk = "p", UtcValue = At(DateTimeKind.Utc), LocalValue = At(DateTimeKind.Local), WallValue = At(DateTimeKind.Unspecified), UtcDay = At(DateTimeKind.Utc), UtcRound = At(DateTimeKind.Utc), PrivateUtc = At(DateTimeKind.Utc) };
        foreach (var (name, act, expected) in CountedShapes(table, slots, recompute, item).Where(s => s.Calls > 0))
        {
            // the first call returns Local: the value that is checked is rejected, and no later call is made for it
            StrictCallCounter.Reset(DateTimeKind.Local, DateTimeKind.Utc);
            act.Should().Throw<ExpressionTranslationException>(name);
            StrictCallCounter.Calls.Should().BeLessThanOrEqualTo(expected, name);
        }
    }

    [Fact]
    public void AMethodThatReturnsUtcFirstAndLocalLater_SendsTheValueThatWasChecked()
    {
        var utc = At(DateTimeKind.Utc);
        var local = At(DateTimeKind.Local);
        var flag = true;
        var table = Strict();
        static List<(string Name, string? S, string? N)> Values(Dictionary<string, AttributeValue> values) =>
            values.OrderBy(p => p.Key).Select(p => (Name: p.Key, S: (string?)p.Value.S, N: (string?)p.Value.N)).ToList();

        StrictCallCounter.Reset(DateTimeKind.Utc, DateTimeKind.Local);
        var branch = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? StrictCallCounter.Value() : local)).ToQueryRequest();
        StrictCallCounter.Calls.Should().Be(1);
        var branchTwin = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? utc : local)).ToQueryRequest();
        Values(branch.ExpressionAttributeValues).Should().Equal(Values(branchTwin.ExpressionAttributeValues));

        StrictCallCounter.Reset(DateTimeKind.Utc, DateTimeKind.Local);
        var cast = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe >= (flag ? StrictCallCounter.Value() : (DateTime?)null)).ToQueryRequest();
        StrictCallCounter.Calls.Should().Be(1);
        var castTwin = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe >= (flag ? utc : (DateTime?)null)).ToQueryRequest();
        Values(cast.ExpressionAttributeValues).Should().Equal(Values(castTwin.ExpressionAttributeValues));

        StrictCallCounter.Reset(DateTimeKind.Utc, DateTimeKind.Local);
        var plain = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == StrictCallCounter.Value()).ToQueryRequest();
        StrictCallCounter.Calls.Should().Be(1);
        var plainTwin = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == utc).ToQueryRequest();
        Values(plain.ExpressionAttributeValues).Should().Equal(Values(plainTwin.ExpressionAttributeValues));

        StrictCallCounter.Reset(DateTimeKind.Utc, DateTimeKind.Local);
        var update = table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = flag ? StrictCallCounter.Value() : local }).ToUpdateItemRequest();
        StrictCallCounter.Calls.Should().Be(1);
        var updateTwin = table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = flag ? utc : local }).ToUpdateItemRequest();
        Values(update.ExpressionAttributeValues).Should().Equal(Values(updateTwin.ExpressionAttributeValues));
    }

    [Fact]
    public void AConditionalValueThatPasses_WritesTheRequestOfTheLenientTwin_AndLenientCallsTheMethodOnce()
    {
        var utc = At(DateTimeKind.Utc);
        var flag = true;
        static List<(string Name, string? S, string? N)> Values(QueryRequest request) =>
            request.ExpressionAttributeValues.OrderBy(p => p.Key).Select(p => (Name: p.Key, S: (string?)p.Value.S, N: (string?)p.Value.N)).ToList();

        StrictCallCounter.Reset(DateTimeKind.Utc);
        var strict = Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? StrictCallCounter.Value() : utc)).ToQueryRequest();
        var strictCalls = StrictCallCounter.Calls;
        StrictCallCounter.Reset(DateTimeKind.Utc);
        var lenient = Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? StrictCallCounter.Value() : utc)).ToQueryRequest();
        var lenientCalls = StrictCallCounter.Calls;
        strictCalls.Should().Be(1).And.Be(lenientCalls);
        strict.FilterExpression.Should().Be(lenient.FilterExpression);
        Values(strict).Should().Equal(Values(lenient));

        StrictCallCounter.Reset(DateTimeKind.Utc);
        var strictCast = Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe >= (flag ? StrictCallCounter.Value() : (DateTime?)null)).ToQueryRequest();
        StrictCallCounter.Reset(DateTimeKind.Utc);
        var lenientCast = Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcMaybe >= (flag ? StrictCallCounter.Value() : (DateTime?)null)).ToQueryRequest();
        StrictCallCounter.Calls.Should().Be(1);
        Values(strictCast).Should().Equal(Values(lenientCast));
    }

    [Fact]
    public void AConditionalBranchThatIsNotAValue_IsRejectedWithoutAValueInTheMessage()
    {
        var utc = At(DateTimeKind.Utc);
        var maybe = (DateTime?)At(DateTimeKind.Local);
        var span = TimeSpan.FromHours(1);
        var flag = true;
        // Lenient does not translate these shapes either; Strict throws the same exception type, with a message that names no value
        Action lenientNew = () => Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Local) : utc));
        Action strictNew = () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Local) : utc));
        Action lenientCoalesce = () => Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? (maybe ?? utc) : utc));
        Action strictCoalesce = () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? (maybe ?? utc) : utc));
        Action lenientAdd = () => Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? utc + span : utc));
        Action strictAdd = () => Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == (flag ? utc + span : utc));
        foreach (var (lenient, strict) in new[] { (lenientNew, strictNew), (lenientCoalesce, strictCoalesce), (lenientAdd, strictAdd) })
        {
            lenient.Should().Throw<ExpressionTranslationException>();
            var exception = strict.Should().Throw<UnsupportedExpressionException>().Which;
            exception.Message.Should().Contain("UtcValue").And.Contain("local variable")
                .And.NotContain("2025").And.NotContain("09:30").And.NotContain("03-04");
            exception.OriginalExpression.Should().BeNull();
        }
    }

    // ---- a request is never produced -----------------------------------------------------------------------------------

    [Fact]
    public void ARejectedLambda_LeavesNothingInTheBuilder_AndTheClientIsNeverCalled()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        var table = new StrictKindsTable(client, "t");
        var local = At(DateTimeKind.Local);
        var utc = At(DateTimeKind.Utc);
        var update = table.StrictKindss.Update("p");
        FluentActions.Invoking(() => update.Set(x => new StrictKindsUpdateModel { UtcValue = utc, LocalValue = At(DateTimeKind.Local), WallValue = local })).Should().Throw<ExpressionTranslationException>();
        FluentActions.Invoking(() => update.Set(x => new StrictKindsUpdateModel { UtcValue = utc, WallValue = At(DateTimeKind.Unspecified), LocalValue = local, Dates = new List<DateTime> { local } })).Should().Throw<ExpressionTranslationException>();
        // the first assignments captured values before the third was rejected: they are removed again
        var request = update.Set(x => new StrictKindsUpdateModel { WallValue = At(DateTimeKind.Unspecified) }).ToUpdateItemRequest();
        request.ExpressionAttributeValues.Should().HaveCount(1, "the values that the rejected lambdas captured before the failing assignment are removed again");
        var query = table.StrictKindss.Query(x => x.Pk == "p");
        FluentActions.Invoking(() => query.WithFilter(x => x.UtcValue == utc && x.WallValue == local)).Should().Throw<ExpressionTranslationException>();
        client.ReceivedCalls().Should().BeEmpty();
    }

    // ---- Lenient and Declared are unchanged ---------------------------------------------------------------------------------

    [Fact]
    public void LenientAndDeclared_AcceptEveryKind_AndWriteTheSameRequestsAsBefore()
    {
        var lenient = Lenient().LenientKindss;
        var declared = new DeclaredKindsTable(Client, "t").DeclaredKindss;
        foreach (var kind in new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified })
        {
            var v = At(kind);
            lenient.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == v).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
            lenient.Update("p").Set(x => new LenientKindsUpdateModel { UtcValue = v, Dates = new List<DateTime> { v } }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
            declared.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue == v).ToQueryRequest().FilterExpression.Should().NotBeNullOrEmpty();
            declared.Update("p").Set(x => new DeclaredKindsUpdateModel { UtcValue = v, Dates = new List<DateTime> { v } }).ToUpdateItemRequest().UpdateExpression.Should().NotBeNullOrEmpty();
        }
    }

    [Fact]
    public void ValuesThatPass_WriteTheRequestOfTheLenientTwin_ByteForByte()
    {
        var utc = At(DateTimeKind.Utc);
        var local = At(DateTimeKind.Local);
        var wall = At(DateTimeKind.Unspecified);
        var dates = new List<DateTime> { utc, utc.AddDays(1) };
        var meta = new Dictionary<string, DateTime> { ["k"] = utc };
        var privateMeta = new Dictionary<string, DateTime> { ["k"] = local };

        var strictQuery = Strict().StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue.Between(utc, utc.AddDays(1)) && x.LocalValue >= local && x.WallValue != wall && x.UtcDay == utc && x.UtcRound < utc && x.Dates == dates && x.Meta == meta).ToQueryRequest();
        var lenientQuery = Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue.Between(utc, utc.AddDays(1)) && x.LocalValue >= local && x.WallValue != wall && x.UtcDay == utc && x.UtcRound < utc && x.Dates == dates && x.Meta == meta).ToQueryRequest();
        strictQuery.FilterExpression.Should().Be(lenientQuery.FilterExpression);
        strictQuery.ExpressionAttributeNames.Should().BeEquivalentTo(lenientQuery.ExpressionAttributeNames);
        Same(strictQuery.ExpressionAttributeValues, lenientQuery.ExpressionAttributeValues);

        var strictUpdate = Strict().StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = utc, LocalValue = local, WallValue = wall, UtcDay = utc, UtcRound = utc, Dates = dates, Meta = meta, PrivateMeta = privateMeta, UtcMaybe = utc }).ToUpdateItemRequest();
        var lenientUpdate = Lenient().LenientKindss.Update("p").Set(x => new LenientKindsUpdateModel { UtcValue = utc, LocalValue = local, WallValue = wall, UtcDay = utc, UtcRound = utc, Dates = dates, Meta = meta, PrivateMeta = privateMeta, UtcMaybe = utc }).ToUpdateItemRequest();
        strictUpdate.UpdateExpression.Should().Be(lenientUpdate.UpdateExpression);
        Same(strictUpdate.ExpressionAttributeValues, lenientUpdate.ExpressionAttributeValues);

        var strictList = Strict().StrictKindss.Update("p").Set(x => x.Dates.Append(utc)).ToUpdateItemRequest();
        var lenientList = Lenient().LenientKindss.Update("p").Set(x => x.Dates.Append(utc)).ToUpdateItemRequest();
        strictList.UpdateExpression.Should().Be(lenientList.UpdateExpression);
        Same(strictList.ExpressionAttributeValues, lenientList.ExpressionAttributeValues);
    }

    private static void Same(Dictionary<string, AttributeValue> actual, Dictionary<string, AttributeValue> expected)
    {
        actual.Keys.Should().Equal(expected.Keys);
        foreach (var key in expected.Keys)
        {
            Text(actual[key]).Should().Be(Text(expected[key]), key);
        }
    }

    private static string Text(AttributeValue v) =>
        v.S ?? v.N ?? (v.L != null ? "[" + string.Join(",", v.L.Select(Text)) + "]" : v.M != null ? "{" + string.Join(",", v.M.Select(p => p.Key + "=" + Text(p.Value))) + "}" : v.NULL == true ? "null" : "?");

    // ---- generated metadata --------------------------------------------------------------------------------------------

    [Fact]
    public void TheMetadata_CarriesStrictForTheDateTimeShapedPropertiesOfAStrictEntityOnly()
    {
        var strict = StrictKinds.GetEntityMetadata().Properties.ToDictionary(p => p.PropertyName);
        foreach (var name in new[] { "UtcValue", "LocalValue", "WallValue", "UtcMaybe", "UtcDay", "UtcRound", "PrivateUtc", "Dates", "Sequence", "PrivateDates", "Meta", "PrivateMeta" })
        {
            strict[name].DateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict, name);
            strict[name].DateTimeKind.Should().NotBeNull(name);
        }
        strict["Pk"].DateTimeEnforcement.Should().BeNull();
        StrictExpiring.GetEntityMetadata().Properties.Single(p => p.PropertyName == "ExpiresAt").DateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict);
        StrictSlot.GetEntityMetadata().Properties.Single(p => p.PropertyName == "Seq").DateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict);
        StrictSlot.GetEntityMetadata().Properties.Single(p => p.PropertyName == "Note").DateTimeEnforcement.Should().BeNull();

        LenientKinds.GetEntityMetadata().Properties.Should().OnlyContain(p => p.DateTimeEnforcement == null);
        DeclaredKinds.GetEntityMetadata().Properties.Should().OnlyContain(p => p.DateTimeEnforcement == null);
        DeclaredKinds.GetEntityMetadata().Properties.Single(p => p.PropertyName == "UtcValue").DateTimeKind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void TheMetadataOfANestedTypeCarriesItsOwnMode()
    {
        StrictInner.GetEntityMetadata().Properties.Single().DateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict);
        WeakInner.GetEntityMetadata().Properties.Single().DateTimeEnforcement.Should().BeNull();
    }

    /// <summary>
    /// Review F5: a conditional value that passes the Strict check is captured with no conversion metadata (the text of Lenient), and the
    /// debug log still redacts it for a [Sensitive] property. The marker value must be in no template and no argument.
    /// </summary>
    [Fact]
    public void AConditionalValueThatPasses_ForASensitiveProperty_IsNotWrittenToTheDebugLog()
    {
        var marker = new DateTime(1987, 6, 5, 4, 32, 11, DateTimeKind.Utc);
        var logged = new List<string>();
        var logger = Substitute.For<IDynamoDbLogger>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        logger.When(l => l.LogDebug(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<object[]>())).Do(call =>
        {
            logged.Add((string)call[1]);
            logged.AddRange(((object[])call[2]).Select(a => Convert.ToString(a, CultureInfo.InvariantCulture) ?? string.Empty));
        });
        var table = new StrictKindsTable(Client, "t", new FluentDynamoDbOptions().WithLogger(logger));
        var flag = true;
        var other = marker.AddDays(1);
        string[] fragments = { "1987", "6/5/", "06-05", "04:32", "4:32", "11AM", "Jun" };
        void NoMarker()
        {
            logged.Should().NotBeEmpty("the capture is logged at debug level");
            foreach (var entry in logged)
            {
                foreach (var fragment in fragments)
                {
                    entry.Should().NotContain(fragment);
                }
            }
        }
        // every shape of the conditional branch that Strict accepts: variable, cast, method call, nested conditional
        table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.PrivateUtc == (flag ? marker : other));
        table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => (flag ? marker : other) > x.PrivateUtc);
        table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.PrivateUtc == (flag ? (DateTime?)marker : null));
        table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.PrivateUtc == (flag ? (flag ? marker : other) : other));
        StrictCallCounter.Reset(DateTimeKind.Utc);
        table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.PrivateUtc == (flag ? StrictCallCounter.Value() : other));
        NoMarker();
        // the request text is still the text of the Lenient twin (the redaction does not touch the conversion)
        var strictValues = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.PrivateUtc == (flag ? marker : other)).ToQueryRequest().ExpressionAttributeValues;
        var lenientValues = Lenient().LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.PrivateUtc == (flag ? marker : other)).ToQueryRequest().ExpressionAttributeValues;
        strictValues.Values.Select(v => v.S ?? v.N).Should().Equal(lenientValues.Values.Select(v => v.S ?? v.N));
        NoMarker();
    }

    [Fact]
    public void AConditionalValueForAnEncryptedProperty_IsRejectedWithoutTheValueInTheMessageOrTheLog()
    {
        var marker = new DateTime(1987, 6, 5, 4, 32, 11, DateTimeKind.Utc);
        var logged = new List<string>();
        var logger = Substitute.For<IDynamoDbLogger>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        logger.When(l => l.LogDebug(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<object[]>())).Do(call =>
            logged.AddRange(((object[])call[2]).Select(a => Convert.ToString(a, CultureInfo.InvariantCulture) ?? string.Empty)));
        var table = new StrictSecretTable(Client, "t", new FluentDynamoDbOptions().WithLogger(logger));
        var flag = true;
        var other = marker.AddDays(1);
        var exception = FluentActions.Invoking(() => table.StrictSecrets.Query(x => x.Pk == "p").WithFilter(x => x.SecretUtc == (flag ? marker : other)))
            .Should().Throw<UnsupportedExpressionException>().Which;
        exception.Message.Should().NotContain("1987").And.NotContain("4:32");
        exception.InnerException.Should().BeNull();
        logged.Should().NotContain(e => e.Contains("1987") || e.Contains("4:32"));
    }
}

/// <summary>
/// A method with a call counter and a Kind that depends on the call: the test double of a value that a lambda takes from a method
/// (<c>Reset</c> gives the Kind of the first call, of the second call, and so on; the last Kind repeats).
/// </summary>
internal static class StrictCallCounter
{
    [ThreadStatic] private static int _calls;
    [ThreadStatic] private static int _values;
    [ThreadStatic] private static DateTimeKind[]? _kinds;
    public static int Calls => _calls;
    public static void Reset(params DateTimeKind[] kinds)
    {
        _calls = 0;
        _values = 0;
        _kinds = kinds;
    }
    private static DateTimeKind Next()
    {
        var kinds = _kinds ?? new[] { DateTimeKind.Utc };
        var kind = kinds[Math.Min(_values, kinds.Length - 1)];
        _values++;
        _calls++;
        return kind;
    }
    public static DateTime Value() => new(2025, 3, 4, 9, 30, 0, Next());
    public static DateTime? Maybe() => Value();
    public static List<DateTime> List() => new() { Value() };
    public static Dictionary<string, DateTime> Map() => new() { ["when"] = Value() };
    public static bool Flag()
    {
        _calls++;
        return true;
    }
}
