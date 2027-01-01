using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Requests.Interfaces;
using Xunit;
namespace Oproto.FluentDynamoDb.UnitTests.HasValueConditions;
/// <summary>
/// GitHub issue #443: <c>HasValue</c> of a nullable property is <c>attribute_exists(#p)</c> (<c>attribute_not_exists(#p)</c> when negated), and
/// <c>.Value</c> is the property itself, with the value conversion, Format and <c>DateTimeKind</c> of the property. Before, both were built as the
/// path to a child attribute (<c>#p.#HasValue</c>, <c>#p.#Value</c>) of a scalar, so the condition matched nothing and no error was raised.
/// The requests are built from a substitute client in the six places that take a lambda condition (Scan filter, Query filter, Put, Update and
/// Delete condition, transaction ConditionCheck) and shown with the attribute names and values written into the text, for example
/// <c>attribute_exists(int_n)</c> or <c>int_n = N:7</c>.
/// </summary>
[Trait("Category", "Unit")]
public class HasValueRequestTests
{
    private enum Place { Scan, QueryFilter, Put, Update, Delete, ConditionCheck }
    private static readonly Place[] Places = Enum.GetValues<Place>();
    private static HvTable Table() => new(Substitute.For<IAmazonDynamoDB>(), "hv");
    private static string Show(AttributeValue value) =>
        value.S != null ? "S:" + value.S
        : value.N != null ? "N:" + value.N
        : value.IsBOOLSet ? "BOOL:" + value.BOOL
        : value.NULL == true ? "NULL"
        : "?";
    /// <summary>The expression with every <c>#name</c> and <c>:value</c> placeholder replaced by the attribute name or by <c>S:text</c>, <c>N:number</c>, <c>BOOL:b</c> or <c>NULL</c>.</summary>
    private static string Resolve(string? text, Dictionary<string, string>? names, Dictionary<string, AttributeValue>? values) =>
        string.IsNullOrEmpty(text)
            ? string.Empty
            : Regex.Replace(text, @"[#:]\w+", m => m.Value[0] == '#' ? names![m.Value] : Show(values![m.Value]));
    /// <summary>The raw request pieces of the condition: the expression with its placeholders, and the name and value maps.</summary>
    private static (string? Text, Dictionary<string, string>? Names, Dictionary<string, AttributeValue>? Values) Raw(Place place, Expression<Func<HvItem, bool>> condition)
    {
        var table = Table();
        switch (place)
        {
            case Place.Scan:
            {
                var r = table.HvItems.Scan().WithFilter(condition).ToScanRequest();
                return (r.FilterExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.QueryFilter:
            {
                var r = table.HvItems.Query(x => x.Pk == "a").WithFilter(condition).ToQueryRequest();
                return (r.FilterExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.Put:
            {
                var r = table.HvItems.Put(new HvItem { Pk = "a" }).Where(condition).ToPutItemRequest();
                return (r.ConditionExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.Update:
            {
                var r = table.HvItems.Update("a").Set(x => new HvItemUpdateModel { Name = "n" }).Where(condition).ToUpdateItemRequest();
                return (r.ConditionExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.Delete:
            {
                var r = table.HvItems.Delete("a").Where(condition).ToDeleteItemRequest();
                return (r.ConditionExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            default:
            {
                var check = (ITransactableConditionCheckBuilder)table.HvItems.ConditionCheck("a").Where(condition);
                return (check.GetConditionExpression(), check.GetExpressionAttributeNames(), check.GetExpressionAttributeValues());
            }
        }
    }
    private static string Built(Place place, Expression<Func<HvItem, bool>> condition)
    {
        var (text, names, values) = Raw(place, condition);
        return Resolve(text, names, values);
    }
    /// <summary>The resolved condition in every place. The shapes translate in one translator, so the six texts are the same.</summary>
    private static string BuiltEverywhere(Expression<Func<HvItem, bool>> condition)
    {
        var texts = Places.Select(p => (Place: p, Text: Built(p, condition))).ToList();
        texts.Select(t => t.Text).Distinct().Should().HaveCount(1, $"every place builds the same condition for {condition}: {string.Join(" | ", texts.Select(t => t.Place + "=" + t.Text))}");
        return texts[0].Text;
    }
    private static Exception? ThrownIn(Place place, Expression<Func<HvItem, bool>> condition) => Record.Exception(() => Raw(place, condition));
    private static void AssertGolden(IEnumerable<(Expression<Func<HvItem, bool>> Condition, string Expected)> shapes)
    {
        var failures = new List<string>();
        foreach (var (condition, expected) in shapes)
        {
            try
            {
                var actual = BuiltEverywhere(condition);
                if (actual != expected)
                {
                    failures.Add($"{condition}\n    expected: {expected}\n    actual:   {actual}");
                }
            }
            catch (Exception ex)
            {
                failures.Add($"{condition}\n    expected: {expected}\n    threw:    {ex.GetType().Name}: {ex.Message}");
            }
        }
        failures.Should().BeEmpty("every shape builds the documented condition:\n" + string.Join("\n", failures));
    }
    // ---- HasValue ----
    [Fact]
    public void HasValue_IsAttributeExists_AndItsNegationIsAttributeNotExists()
    {
        var flagTrue = true;
        var flagFalse = false;
        bool? maybeTrue = true;
        bool? maybeFalse = false;
        AssertGolden(new (Expression<Func<HvItem, bool>>, string)[]
        {
            (x => x.IntN.HasValue, "attribute_exists(int_n)"),
            (x => x.IntN.HasValue == true, "attribute_exists(int_n)"),
            (x => x.IntN.HasValue == false, "attribute_not_exists(int_n)"),
            (x => !x.IntN.HasValue, "attribute_not_exists(int_n)"),
            (x => x.IntN.HasValue != true, "attribute_not_exists(int_n)"),
            (x => x.IntN.HasValue != false, "attribute_exists(int_n)"),
            (x => true == x.IntN.HasValue, "attribute_exists(int_n)"),
            (x => false == x.IntN.HasValue, "attribute_not_exists(int_n)"),
            (x => true != x.IntN.HasValue, "attribute_not_exists(int_n)"),
            (x => x.IntN.HasValue == flagTrue, "attribute_exists(int_n)"),
            (x => x.IntN.HasValue == flagFalse, "attribute_not_exists(int_n)"),
            (x => x.IntN.HasValue != flagTrue, "attribute_not_exists(int_n)"),
            (x => flagFalse != x.IntN.HasValue, "attribute_exists(int_n)"),
            (x => x.IntN.HasValue == maybeTrue, "attribute_exists(int_n)"),
            (x => x.IntN.HasValue == maybeFalse, "attribute_not_exists(int_n)"),
            (x => !(x.IntN.HasValue == true), "NOT (attribute_exists(int_n))"),
            (x => !!x.IntN.HasValue, "NOT (attribute_not_exists(int_n))"),
        });
    }
    [Fact]
    public void HasValue_ComposesWithOtherConditions()
    {
        AssertGolden(new (Expression<Func<HvItem, bool>>, string)[]
        {
            (x => x.IntN.HasValue && x.Name == "a", "(attribute_exists(int_n)) AND (name = S:a)"),
            (x => x.Name == "a" && x.IntN.HasValue, "(name = S:a) AND (attribute_exists(int_n))"),
            (x => x.Name == "a" && !x.IntN.HasValue, "(name = S:a) AND (attribute_not_exists(int_n))"),
            (x => x.IntN.HasValue || x.Name == "a", "(attribute_exists(int_n)) OR (name = S:a)"),
            (x => !x.IntN.HasValue || x.Name == "a", "(attribute_not_exists(int_n)) OR (name = S:a)"),
            (x => !(x.IntN.HasValue && x.Name == "a"), "NOT ((attribute_exists(int_n)) AND (name = S:a))"),
            (x => x.IntN.HasValue && x.Age.HasValue, "(attribute_exists(int_n)) AND (attribute_exists(age))"),
            (x => x.IntN.HasValue && !x.Age.HasValue, "(attribute_exists(int_n)) AND (attribute_not_exists(age))"),
            (x => (x.IntN.HasValue || x.Age.HasValue) && x.Name == "a", "((attribute_exists(int_n)) OR (attribute_exists(age))) AND (name = S:a)"),
            (x => x.IntN.HasValue && x.IntN.Value > 7, "(attribute_exists(int_n)) AND (int_n > N:7)"),
            (x => x.IntN.HasValue && x.IntN.Value == 7, "(attribute_exists(int_n)) AND (int_n = N:7)"),
            (x => x.IntN.HasValue && x.Flag == true, "(attribute_exists(int_n)) AND (flag = BOOL:True)"),
            (x => x.Active && x.IntN.HasValue, "(active = BOOL:True) AND (attribute_exists(int_n))"),
            (x => x.IntN.HasValue && x.IntN.AttributeExists(), "(attribute_exists(int_n)) AND (attribute_exists(int_n))"),
        });
    }
    [Fact]
    public void HasValue_IsTheSameExpressionAsAttributeExistsAndAttributeNotExists()
    {
        foreach (var place in Places)
        {
            Raw(place, x => x.IntN.HasValue).Text.Should().Be(Raw(place, x => x.IntN.AttributeExists()).Text, place.ToString());
            Raw(place, x => !x.IntN.HasValue).Text.Should().Be(Raw(place, x => x.IntN.AttributeNotExists()).Text, place.ToString());
            Raw(place, x => x.Address.Zip.HasValue).Text.Should().Be(Raw(place, x => x.Address.Zip.AttributeExists()).Text, place.ToString());
            Raw(place, x => x.IntN.HasValue).Text.Should().NotContain(":", "an existence check sends no value");
        }
    }
    [Fact]
    public void HasValue_OfEveryNullablePropertyType_IsAttributeExists()
    {
        AssertGolden(new (Expression<Func<HvItem, bool>>, string)[]
        {
            (x => x.IntN.HasValue, "attribute_exists(int_n)"),
            (x => x.IntND5.HasValue, "attribute_exists(int_nd5)"),
            (x => x.ShortN.HasValue, "attribute_exists(short_n)"),
            (x => x.ShortND5.HasValue, "attribute_exists(short_nd5)"),
            (x => x.ByteND5.HasValue, "attribute_exists(byte_nd5)"),
            (x => x.SbyteND5.HasValue, "attribute_exists(sbyte_nd5)"),
            (x => x.UshortND5.HasValue, "attribute_exists(ushort_nd5)"),
            (x => x.DecimalN.HasValue, "attribute_exists(decimal_n)"),
            (x => x.DateTimeN.HasValue, "attribute_exists(dt_n)"),
            (x => x.DateTimeOffsetN.HasValue, "attribute_exists(dto_n)"),
            (x => x.EnumN.HasValue, "attribute_exists(enum_n)"),
            (x => x.GuidN.HasValue, "attribute_exists(guid_n)"),
            (x => x.Flag.HasValue, "attribute_exists(flag)"),
            (x => x.Ttl.HasValue, "attribute_exists(ttl)"),
            (x => !x.ShortND5.HasValue, "attribute_not_exists(short_nd5)"),
            (x => !x.ByteND5.HasValue, "attribute_not_exists(byte_nd5)"),
            (x => !x.SbyteND5.HasValue, "attribute_not_exists(sbyte_nd5)"),
            (x => !x.UshortND5.HasValue, "attribute_not_exists(ushort_nd5)"),
            (x => x.ShortND5.HasValue == true && x.ByteND5.HasValue != false, "(attribute_exists(short_nd5)) AND (attribute_exists(byte_nd5))"),
            (x => x.ShortND5.HasValue && x.ShortND5.Value == 7, "(attribute_exists(short_nd5)) AND (short_nd5 = S:00007)"),
        });
    }
    [Fact]
    public void HasValue_OfANestedMapMember_IsTheExistenceOfTheNestedPath()
    {
        AssertGolden(new (Expression<Func<HvItem, bool>>, string)[]
        {
            (x => x.Address.Zip.HasValue, "attribute_exists(address.zip)"),
            (x => !x.Address.Zip.HasValue, "attribute_not_exists(address.zip)"),
            (x => x.Address.Zip5.HasValue == false, "attribute_not_exists(address.zip5)"),
            (x => x.Address.Zip.HasValue && x.Address.City == "c", "(attribute_exists(address.zip)) AND (address.city = S:c)"),
            (x => x.Address.Zip.HasValue && x.Address.Zip.Value > 3, "(attribute_exists(address.zip)) AND (address.zip > N:3)"),
            (x => x.Lines[0].Qty.HasValue, "attribute_exists(lines[0].qty)"),
            (x => !x.Lines[1].Qty.HasValue, "attribute_not_exists(lines[1].qty)"),
            (x => x.Lines[0].Qty.Value == 3, "lines[0].qty = N:3"),
        });
    }
    // ---- .Value ----
    [Fact]
    public void Value_IsThePropertyItself_WithTheValueConversionOfTheProperty()
    {
        var dt = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var dto = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var guid = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var seven = 7;
        short sevenShort = 7;
        int? sevenMaybe = 7;
        HvColor? maybeColor = HvColor.Green;
        AssertGolden(new (Expression<Func<HvItem, bool>>, string)[]
        {
            (x => x.IntN.Value == 7, "int_n = N:7"),
            (x => x.IntN.Value != seven, "int_n <> N:7"),
            (x => x.IntN.Value > 7, "int_n > N:7"),
            (x => x.IntN.Value >= 7, "int_n >= N:7"),
            (x => x.IntN.Value < 7, "int_n < N:7"),
            (x => x.IntN.Value <= 7, "int_n <= N:7"),
            (x => x.IntN.Value == sevenMaybe, "int_n = N:7"),
            (x => x.IntN.Value.Between(1, 9), "int_n BETWEEN N:1 AND N:9"),
            (x => x.IntN.Value == x.Age.Value, "int_n = age"),
            (x => x.IntN.Value == x.Age, "int_n = age"),
            (x => x.IntN.Value == 7 && x.Name == "a", "(int_n = N:7) AND (name = S:a)"),
            (x => x.IntND5.Value == 7, "int_nd5 = S:00007"),
            (x => x.IntND5.Value > seven, "int_nd5 > S:00007"),
            (x => x.IntND5.Value.Between(1, 9), "int_nd5 BETWEEN S:00001 AND S:00009"),
            (x => x.ShortN.Value == 7, "short_n = N:7"),
            (x => x.ShortND5.Value == 7, "short_nd5 = S:00007"),
            (x => x.ShortND5.Value == sevenShort, "short_nd5 = S:00007"),
            (x => x.ShortND5.Value != seven, "short_nd5 <> S:00007"),
            (x => x.ShortND5.Value >= sevenMaybe, "short_nd5 >= S:00007"),
            (x => x.ShortND5.Value.Between((short)1, (short)9), "short_nd5 BETWEEN S:00001 AND S:00009"),
            (x => x.ByteND5.Value == 7, "byte_nd5 = S:00007"),
            (x => x.SbyteND5.Value == 7, "sbyte_nd5 = S:00007"),
            (x => x.UshortND5.Value == 7, "ushort_nd5 = S:00007"),
            (x => x.ShortND5 != null && x.ShortND5.Value == 7, "(short_nd5 <> NULL) AND (short_nd5 = S:00007)"),
            (x => x.DecimalN.Value == 7.5m, "decimal_n = N:7.5"),
            (x => x.DateTimeN.Value == dt, "dt_n = S:2024-01-02T03:04:05.0000000Z"),
            (x => x.DateTimeOffsetN.Value == dto, "dto_n = S:2024-01-02T03:04:05.0000000+00:00"),
            (x => x.EnumN.Value == maybeColor, "enum_n = S:Green"),
            (x => x.GuidN.Value == guid, "guid_n = S:11111111-2222-3333-4444-555555555555"),
            (x => x.Ttl.Value == dt, "ttl = N:1704164645"),
            (x => x.LongN.Value == 7, "long_n = N:7"),
            (x => x.DoubleN.Value >= 2.5, "double_n >= N:2.5"),
            (x => x.CharN.Value == 'z', "char_n = S:z"),
            (x => x.Address.Zip.Value == 7, "address.zip = N:7"),
            (x => x.Address.Zip5.Value == 7, "address.zip5 = S:00007"),
            (x => x.Address.Zip.Value.Between(1, 9), "address.zip BETWEEN N:1 AND N:9"),
        });
    }
    [Fact]
    public void ValueOfABoolProperty_IsThePropertyItself()
    {
        AssertGolden(new (Expression<Func<HvItem, bool>>, string)[]
        {
            (x => x.Flag.Value, "flag = BOOL:True"),
            (x => !x.Flag.Value, "flag = BOOL:False"),
            (x => x.Flag.Value == true, "flag = BOOL:True"),
            (x => x.Flag.Value == false, "flag = BOOL:False"),
            (x => x.Flag.Value != true, "flag <> BOOL:True"),
            (x => x.Flag.HasValue && x.Flag.Value, "(attribute_exists(flag)) AND (flag = BOOL:True)"),
            (x => x.Flag.HasValue && !x.Flag.Value, "(attribute_exists(flag)) AND (flag = BOOL:False)"),
            (x => x.Name == "a" && x.Flag.Value, "(name = S:a) AND (flag = BOOL:True)"),
        });
    }
    /// <summary>The <c>.Value</c> form must build the request of the property form byte for byte: the same expression, names and values.</summary>
    [Fact]
    public void Value_BuildsTheRequestOfThePropertyForm()
    {
        var dt = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var dto = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var guid = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var seven = 7;
        int? sevenMaybe = 7;
        decimal? priceMaybe = 7.5m;
        DateTime? dtMaybe = dt;
        HvColor? maybeColor = HvColor.Green;
        var span = TimeSpan.FromMinutes(90);
        var pairs = new (Expression<Func<HvItem, bool>> ValueForm, Expression<Func<HvItem, bool>> PropertyForm)[]
        {
            (x => x.IntN.Value == 7, x => x.IntN == 7),
            (x => x.IntN.Value != seven, x => x.IntN != seven),
            (x => x.IntN.Value < 7, x => x.IntN < 7),
            (x => x.IntN.Value <= sevenMaybe, x => x.IntN <= sevenMaybe),
            (x => 7 < x.IntN.Value, x => 7 < x.IntN),
            (x => x.IntN.Value > 7 && x.Name == "a", x => x.IntN > 7 && x.Name == "a"),
            (x => x.IntN.Value.Between(1, 9), x => x.IntN.Between(1, 9)),
            (x => x.IntND5.Value == 7, x => x.IntND5 == 7),
            (x => x.IntND5.Value == sevenMaybe, x => x.IntND5 == sevenMaybe),
            (x => x.IntND5.Value.Between(1, 9), x => x.IntND5.Between(1, 9)),
            (x => x.ShortN.Value == 7, x => x.ShortN == 7),
            (x => x.ShortND5.Value == 7, x => x.ShortND5 == 7),
            (x => x.ShortND5.Value > seven, x => x.ShortND5 > seven),
            (x => x.ByteND5.Value == 7, x => x.ByteND5 == 7),
            (x => x.SbyteND5.Value == 7, x => x.SbyteND5 == 7),
            (x => x.UshortND5.Value == 7, x => x.UshortND5 == 7),
            (x => x.DecimalN.Value == priceMaybe, x => x.DecimalN == priceMaybe),
            (x => x.DecimalN.Value >= 7.5m, x => x.DecimalN >= 7.5m),
            (x => x.DateTimeN.Value == dt, x => x.DateTimeN == dt),
            (x => x.DateTimeN.Value > dtMaybe, x => x.DateTimeN > dtMaybe),
            (x => x.DateTimeOffsetN.Value == dto, x => x.DateTimeOffsetN == dto),
            (x => x.EnumN.Value == maybeColor, x => x.EnumN == maybeColor),
            (x => x.LongN.Value == 7, x => x.LongN == 7),
            (x => x.LongN.Value > seven, x => x.LongN > seven),
            (x => x.DoubleN.Value >= 2.5, x => x.DoubleN >= 2.5),
            (x => x.CharN.Value == 'z', x => x.CharN == 'z'),
            (x => x.SpanN.Value > span, x => x.SpanN > span),
            (x => x.GuidN.Value == guid, x => x.GuidN == guid),
            (x => x.Ttl.Value == dt, x => x.Ttl == dt),
            (x => x.Ttl.Value < dtMaybe, x => x.Ttl < dtMaybe),
            (x => x.Flag.Value == true, x => x.Flag == true),
            (x => x.Address.Zip.Value == 7, x => x.Address.Zip == 7),
            (x => x.Address.Zip5.Value == 7, x => x.Address.Zip5 == 7),
            (x => x.Lines[0].Qty.Value == 7, x => x.Lines[0].Qty == 7),
            (x => x.IntN.Value == x.Age.Value, x => x.IntN == x.Age),
        };
        foreach (var place in Places)
        {
            foreach (var (valueForm, propertyForm) in pairs)
            {
                var actual = Raw(place, valueForm);
                var expected = Raw(place, propertyForm);
                actual.Text.Should().Be(expected.Text, $"{place}: {valueForm}");
                actual.Names.Should().BeEquivalentTo(expected.Names, $"{place}: {valueForm}");
                actual.Values.Should().BeEquivalentTo(expected.Values, $"{place}: {valueForm}");
            }
        }
    }
    // ---- shapes that are rejected ----
    private static void ShouldThrowNaming(Place place, Expression<Func<HvItem, bool>> condition, params string[] fragments)
    {
        var ex = ThrownIn(place, condition);
        ex.Should().BeOfType<UnsupportedExpressionException>($"{place}: {condition}");
        foreach (var fragment in fragments)
        {
            ex!.Message.Should().Contain(fragment, $"{place}: {condition}");
        }
    }
    [Fact]
    public void GetValueOrDefault_IsRejected_AndNamesTheProperty()
    {
        foreach (var place in Places)
        {
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault() == 7, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault(7) == 7, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntND5.GetValueOrDefault() > 7, "'IntND5'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.DecimalN.GetValueOrDefault() == 1m, "'DecimalN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.DateTimeN.GetValueOrDefault() == default, "'DateTimeN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.EnumN.GetValueOrDefault() == HvColor.Red, "'EnumN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Flag.GetValueOrDefault(), "'Flag'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Address.Zip.GetValueOrDefault() == 7, "'Address.Zip'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.ShortND5.GetValueOrDefault() == 7, "'ShortND5'", "'D5'", "GetValueOrDefault");
        }
    }
    [Fact]
    public void NullableMembersUnderAnOuterCallOperatorOrConditional_AreRejected_AndNameTheProperty()
    {
        // HasValue, .Value and GetValueOrDefault() of a nullable property, each under a call (ToString, Between, Equals, CompareTo), an arithmetic operator and a ternary:
        // every unsupported shape is rejected by an error that names the full path of the property and the member, never by a generic method or operator error
        foreach (var place in Places)
        {
            // GetValueOrDefault()
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault().ToString() == "7", "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault().Between(1, 9), "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault(5).Between(1, 9), "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault().Equals(7), "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault().CompareTo(7) > 0, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault() + 1 > 5, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => (x.IntN.GetValueOrDefault() > 5 ? x.Name == "a" : x.Name == "b"), "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => ((long?)x.IntN).GetValueOrDefault().ToString() == "7", "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Address.Zip.GetValueOrDefault().ToString() == "7", "'Address.Zip'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Address.Zip.GetValueOrDefault().Between(1, 9), "'Address.Zip'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntND5.GetValueOrDefault().Between(1, 9), "'IntND5'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.ShortND5.GetValueOrDefault().ToString() == "7", "'ShortND5'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.DecimalN.GetValueOrDefault().Equals(1m), "'DecimalN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Name.Equals(x.IntN.GetValueOrDefault().ToString()), "'IntN'", "GetValueOrDefault");
            // .Value
            ShouldThrowNaming(place, x => (x.IntN.Value + 1).Between(1, 9), "'IntN'", "Value");
            ShouldThrowNaming(place, x => x.IntN.Value.ToString().Equals("7"), "'IntN'", "Value");
            ShouldThrowNaming(place, x => x.IntN.Value.CompareTo(7).Between(-1, 1), "'IntN'", "Value");
            ShouldThrowNaming(place, x => (x.IntN.Value > 5 ? x.Name == "a" : x.Name == "b"), "'IntN'", "Value");
            ShouldThrowNaming(place, x => (x.Address.Zip.Value + 1).Between(1, 9), "'Address.Zip'", "Value");
            ShouldThrowNaming(place, x => x.Address.Zip.Value.ToString().Equals("7"), "'Address.Zip'", "Value");
            ShouldThrowNaming(place, x => x.IntND5.Value.Equals(7).Equals(true), "'IntND5'", "Value");
            // HasValue
            ShouldThrowNaming(place, x => x.IntN.HasValue.ToString() == "True", "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue.Equals(true), "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue.CompareTo(true) == 0, "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => (x.IntN.HasValue ? 1 : 2).Between(1, 2), "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => (x.IntN.HasValue ? 1 : 2) + 1 > 1, "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.Address.Zip.HasValue.ToString() == "True", "'Address.Zip'", "HasValue");
            ShouldThrowNaming(place, x => x.Address.Zip.HasValue.CompareTo(false) > 0, "'Address.Zip'", "HasValue");
            // as an operand or receiver in other positions
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault() == x.Age.GetValueOrDefault(), "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => !x.Flag.GetValueOrDefault(), "'Flag'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Flag.GetValueOrDefault() && x.Name == "a", "'Flag'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => -x.IntN.GetValueOrDefault() > 5, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.IntN.GetValueOrDefault() % 2 == 1, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Name.StartsWith(x.IntN.GetValueOrDefault().ToString()), "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => new[] { 1, 2 }.Contains(x.IntN.GetValueOrDefault()), "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Lines[x.IntN.GetValueOrDefault()].Qty == 1, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => x.Lines[x.IntN.Value].Qty == 1, "'IntN'", "Value");
            ShouldThrowNaming(place, x => new[] { 1, 2 }.Contains(x.IntN.Value), "'IntN'", "Value");
            ShouldThrowNaming(place, x => x.IntN.HasValue == (x.Age.GetValueOrDefault() > 3), "'IntN'", "HasValue");
        }
    }
    [Fact]
    public void HasValueComparedWithAnythingButABoolValue_IsRejected_AndNamesTheProperty()
    {
        bool? none = null;
        var flag = true;
        foreach (var place in Places)
        {
            // another property or another condition on the other side: no wrong request is built
            ShouldThrowNaming(place, x => x.IntN.HasValue == x.Flag.HasValue, "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue == (x.Name != null), "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue == x.Active, "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.Active == x.IntN.HasValue, "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue == (x.Age.Value > 3), "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue == x.Flag.Value, "'IntN'", "HasValue");
            // a null bool on the other side
            ShouldThrowNaming(place, x => x.IntN.HasValue == none, "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue != none, "'IntN'", "HasValue");
            // the operators that are not comparisons
            ShouldThrowNaming(place, x => x.IntN.HasValue & x.Name == "a", "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue | x.Name == "a", "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.HasValue ^ flag, "'IntN'", "HasValue");
            // nested member
            ShouldThrowNaming(place, x => x.Address.Zip.HasValue == x.Address.Zip5.HasValue, "'Address.Zip'", "HasValue");
        }
    }
    [Fact]
    public void OtherShapesOfHasValueAndValue_StillThrow_AndNameTheProperty()
    {
        foreach (var place in Places)
        {
            ShouldThrowNaming(place, x => x.IntN.HasValue.Equals(true), "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => (x.IntN.HasValue ? x.Name == "a" : x.Name == "b"), "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => x.IntN.Value.Equals(7), "'IntN'", "Value");
            ShouldThrowNaming(place, x => x.IntN.Value.CompareTo(7) > 0, "'IntN'", "Value");
            ShouldThrowNaming(place, x => x.IntN.Value.ToString() == "7", "'IntN'", "Value");
            ShouldThrowNaming(place, x => x.IntN.Value + 1 > 5, "'IntN'", "Value");
            ShouldThrowNaming(place, x => x.IntN.Value % 2 == 1, "'IntN'", "Value");
            ShouldThrowNaming(place, x => -x.IntN.Value > 5, "'IntN'", "Value");
            ShouldThrowNaming(place, x => x.ShortND5.Value.CompareTo((short)7) >= 0, "'ShortND5'", "CompareTo");
            ShouldThrowNaming(place, x => x.DecimalN.Value.Equals(1m), "'DecimalN'", "Value");
            ShouldThrowNaming(place, x => x.Flag.HasValue.Equals(false), "'Flag'", "HasValue");
            // a nested member names the whole path
            ShouldThrowNaming(place, x => x.Address.Zip.Value.Equals(7), "'Address.Zip'", "Value");
            ShouldThrowNaming(place, x => x.Address.Zip.Value + 1 > 5, "'Address.Zip'", "Value");
            ShouldThrowNaming(place, x => (x.Address.Zip.HasValue ? x.Name == "a" : x.Name == "b"), "'Address.Zip'", "HasValue");
            // a nullable member under a method that is otherwise unsupported
            ShouldThrowNaming(place, x => x.Name.Equals(x.IntN.Value.ToString()), "'IntN'", "Value");
        }
    }
    [Fact]
    public void ValueOfANullableEnum_ComparedAsANumber_IsRejected_AndNamesTheProperty()
    {
        // the compiler writes x.EnumN.Value == HvColor.Green as Convert(x.EnumN.Value, int) == 1, the tree of an explicit (int) cast: the property itself is translated
        var color = HvColor.Green;
        foreach (var place in Places)
        {
            ShouldThrowNaming(place, x => x.EnumN.Value == HvColor.Green, "'EnumN'", "x.EnumN == value");
            ShouldThrowNaming(place, x => x.EnumN.Value != color, "'EnumN'", "x.EnumN == value");
            ShouldThrowNaming(place, x => (int)x.EnumN.Value == 1, "'EnumN'");
        }
        BuiltEverywhere(x => x.EnumN == HvColor.Green).Should().Be("enum_n = S:Green");
    }
    [Fact]
    public void AMemberBelowTheValueOfANullableProperty_IsRejected_AndNamesTheProperty()
    {
        foreach (var place in Places)
        {
            // x.DateTimeN.Value.Year would be the path dt_n.Value.Year, an attribute that does not exist
            ShouldThrowNaming(place, x => x.DateTimeN.Value.Year == 2024, "'DateTimeN'", "Value");
            ShouldThrowNaming(place, x => x.DateTimeOffsetN.Value.Offset == TimeSpan.Zero, "'DateTimeOffsetN'", "Value");
        }
    }
    /// <summary>A list of a nullable number cannot be an entity property (DYNDB134), so the list element is checked with the translator on a plain class.</summary>
    private sealed class ScoreHolder
    {
        public List<int?> Scores { get; set; } = new();
        public Dictionary<string, int?> ByName { get; set; } = new();
    }
    [Fact]
    public void HasValueAndValue_OfAListElementOrDictionaryValue_AreRejected_AndNameTheProperty()
    {
        foreach (Expression<Func<ScoreHolder, bool>> condition in new Expression<Func<ScoreHolder, bool>>[]
        {
            x => x.Scores[0].HasValue,
            x => !x.Scores[0].HasValue,
            x => x.Scores[0].HasValue == true,
            x => x.Scores[0].Value == 1,
            x => x.ByName["a"].HasValue,
            x => x.ByName["a"].Value == 1,
        })
        {
            var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), null, ExpressionValidationMode.None);
            var ex = Record.Exception(() => new ExpressionTranslator().Translate(condition, context));
            ex.Should().BeOfType<UnsupportedExpressionException>(condition.ToString());
            ex!.Message.Should().ContainAny("'Scores[...]'", "'ByName[...]'");
            ex.Message.Should().Contain(condition.ToString().Contains("HasValue") ? "HasValue member" : "Value member");
        }
    }
    // ---- converted .Value, and nullable members that hide in other nodes (review of issue #443) ----
    [Fact]
    public void ConvertedValueOfAFormattedNullable_IsRejected_AndNamesThePropertyAndTheFormat()
    {
        long sevenLong = 7;
        decimal sevenDecimal = 7m;
        foreach (var place in Places)
        {
            // the compiler writes Convert(x.IntND5.Value, long) for these: no metadata would be found, and the number would be sent where the item stores "00007"
            ShouldThrowNaming(place, x => x.IntND5.Value == 7L, "'IntND5'", "'D5'");
            ShouldThrowNaming(place, x => 7L == x.IntND5.Value, "'IntND5'", "'D5'");
            ShouldThrowNaming(place, x => x.IntND5.Value > sevenLong, "'IntND5'", "'D5'");
            ShouldThrowNaming(place, x => (long)x.IntND5.Value == 7, "'IntND5'", "'D5'");
            ShouldThrowNaming(place, x => (decimal)x.IntND5.Value == sevenDecimal, "'IntND5'", "'D5'");
            ShouldThrowNaming(place, x => x.Address.Zip5.Value == 7L, "'Address.Zip5'", "'D5'");
            ShouldThrowNaming(place, x => x.Lines[0].Qty.Value == 7L && x.IntND5.Value <= 9L, "'IntND5'", "'D5'");
            // Between of a converted value is no function of the property
            ShouldThrowNaming(place, x => ((long)x.IntND5.Value).Between(1L, 9L), "'IntND5'");
        }
    }
    [Fact]
    public void ConvertedValueOfANullableWithoutAFormat_IsThePropertyItself()
    {
        long sevenLong = 7;
        var pairs = new (Expression<Func<HvItem, bool>> ValueForm, Expression<Func<HvItem, bool>> PropertyForm)[]
        {
            (x => x.IntN.Value == 7L, x => x.IntN == 7L),
            (x => x.IntN.Value > sevenLong, x => x.IntN > sevenLong),
            (x => (long)x.IntN.Value == 7, x => (long)x.IntN == 7),
            (x => x.Address.Zip.Value == 7L, x => x.Address.Zip == 7L),
        };
        foreach (var place in Places)
        {
            foreach (var (valueForm, propertyForm) in pairs)
            {
                var actual = Raw(place, valueForm);
                var expected = Raw(place, propertyForm);
                actual.Text.Should().Be(expected.Text, $"{place}: {valueForm}");
                actual.Names.Should().BeEquivalentTo(expected.Names, $"{place}: {valueForm}");
                actual.Values.Should().BeEquivalentTo(expected.Values, $"{place}: {valueForm}");
            }
        }
    }
    [Fact]
    public void ConvertedGetValueOrDefault_IsRejected_AndNamesTheProperty()
    {
        foreach (var place in Places)
        {
            ShouldThrowNaming(place, x => ((long?)x.IntN).GetValueOrDefault() == 7L, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => ((long?)x.IntN).GetValueOrDefault(7L) == 7L, "'IntN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => ((decimal?)x.DecimalN).GetValueOrDefault() > 1m, "'DecimalN'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => ((long?)x.Address.Zip).GetValueOrDefault() == 7L, "'Address.Zip'", "GetValueOrDefault");
            ShouldThrowNaming(place, x => ((int?)x.ShortND5).GetValueOrDefault() == 7, "'ShortND5'", "GetValueOrDefault");
        }
    }
    [Fact]
    public void ConversionOfValueThatCanChangeTheNumber_IsRejected_AndNamesTheProperty()
    {
        foreach (var place in Places)
        {
            // (byte)257 is 1 in C# and 257 in DynamoDB: the stripped cast would match other items
            ShouldThrowNaming(place, x => (byte)x.IntN.Value == (byte)1, "'IntN'", "Value", "conver");
            ShouldThrowNaming(place, x => checked((byte)x.IntN.Value) == (byte)1, "'IntN'", "Value", "conver");
            ShouldThrowNaming(place, x => (short)x.IntN.Value > 5, "'IntN'");
            ShouldThrowNaming(place, x => (int)x.LongN.Value == 7, "'LongN'");
            ShouldThrowNaming(place, x => checked((int)x.LongN.Value) == 7, "'LongN'");
            ShouldThrowNaming(place, x => (int)x.DecimalN.Value == 7, "'DecimalN'");
            ShouldThrowNaming(place, x => (long)x.DoubleN.Value == 7L, "'DoubleN'");
            ShouldThrowNaming(place, x => (float)x.IntN.Value == 7f, "'IntN'");
            ShouldThrowNaming(place, x => (double)x.LongN.Value == 7d, "'LongN'");
            ShouldThrowNaming(place, x => (int)(long)x.IntN.Value == 7, "'IntN'");
            ShouldThrowNaming(place, x => (byte)x.Address.Zip.Value == (byte)1, "'Address.Zip'");
            ShouldThrowNaming(place, x => x.Pk == "a" && (byte)x.IntN.Value == (byte)1, "'IntN'");
            ShouldThrowNaming(place, x => ((byte)x.IntN.Value).Between((byte)1, (byte)9), "'IntN'");
            ShouldThrowNaming(place, x => (object)x.IntN.Value != null, "'IntN'");
        }
    }
    [Fact]
    public void LosslessConversionOfValue_IsThePropertyItself()
    {
        long sevenLong = 7;
        var pairs = new (Expression<Func<HvItem, bool>> ValueForm, Expression<Func<HvItem, bool>> PropertyForm)[]
        {
            (x => (double)x.IntN.Value == 7d, x => (double)x.IntN == 7d),
            (x => (decimal)x.IntN.Value == 7m, x => (decimal)x.IntN == 7m),
            (x => (long?)x.IntN.Value == sevenLong, x => (long?)x.IntN == sevenLong),
            (x => (int?)x.IntN.Value == 7, x => x.IntN == 7),
            (x => x.ShortN.Value == 7, x => x.ShortN == 7),
            (x => (decimal)x.LongN.Value == 7m, x => (decimal)x.LongN == 7m),
            (x => x.CharN.Value == 'a', x => x.CharN == 'a'),
        };
        foreach (var place in Places)
        {
            foreach (var (valueForm, propertyForm) in pairs)
            {
                var actual = Raw(place, valueForm);
                var expected = Raw(place, propertyForm);
                actual.Text.Should().Be(expected.Text, $"{place}: {valueForm}");
                actual.Names.Should().BeEquivalentTo(expected.Names, $"{place}: {valueForm}");
                actual.Values.Should().BeEquivalentTo(expected.Values, $"{place}: {valueForm}");
            }
        }
    }
    private sealed class Wrapper
    {
        public int V { get; set; }
    }
    private static int CallWith(int value) => value;
    [Fact]
    public void NullableMembersInOtherNodeKinds_AreRejected_AndNameTheProperty()
    {
        var other = new[] { 1, 2 };
        foreach (var place in Places)
        {
            // an array, a list initializer, a member initializer, an invocation and a nested lambda hide the member from a partial walk
            ShouldThrowNaming(place, x => new[] { x.IntN.Value }.Contains(1), "'IntN'", "Value");
            ShouldThrowNaming(place, x => new[] { 1, x.Age.Value }.Contains(1), "'Age'", "Value");
            ShouldThrowNaming(place, x => new List<int> { x.IntN.Value }.Contains(1), "'IntN'", "Value");
            ShouldThrowNaming(place, x => new Wrapper { V = x.IntN.Value }.V == 1, "'IntN'", "Value");
            ShouldThrowNaming(place, x => other.Any(v => v == x.Age.Value), "'Age'", "Value");
            ShouldThrowNaming(place, x => ((Func<int>)(() => x.IntN.Value))() == 1, "'IntN'", "Value");
            ShouldThrowNaming(place, x => new[] { x.IntN.HasValue }.Contains(true), "'IntN'", "HasValue");
            ShouldThrowNaming(place, x => CallWith(x.IntN.Value) == 1, "'IntN'", "Value");
            ShouldThrowNaming(place, x => new[] { x.Address.Zip.Value }.Contains(1), "'Address.Zip'", "Value");
        }
    }

    // ---- DateTimeEnforcement.Strict ----
    private static (string? Text, Dictionary<string, string>? Names, Dictionary<string, AttributeValue>? Values) RawStrict(Place place, Expression<Func<HvStrictItem, bool>> condition)
    {
        var table = new HvStrictTable(Substitute.For<IAmazonDynamoDB>(), "hvs");
        switch (place)
        {
            case Place.Scan:
            {
                var r = table.HvStrictItems.Scan().WithFilter(condition).ToScanRequest();
                return (r.FilterExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.QueryFilter:
            {
                var r = table.HvStrictItems.Query(x => x.Pk == "a").WithFilter(condition).ToQueryRequest();
                return (r.FilterExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.Put:
            {
                var r = table.HvStrictItems.Put(new HvStrictItem { Pk = "a" }).Where(condition).ToPutItemRequest();
                return (r.ConditionExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.Update:
            {
                var r = table.HvStrictItems.Update("a").Set(x => new HvStrictItemUpdateModel { Name = "n" }).Where(condition).ToUpdateItemRequest();
                return (r.ConditionExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.Delete:
            {
                var r = table.HvStrictItems.Delete("a").Where(condition).ToDeleteItemRequest();
                return (r.ConditionExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            default:
            {
                var check = (ITransactableConditionCheckBuilder)table.HvStrictItems.ConditionCheck("a").Where(condition);
                return (check.GetConditionExpression(), check.GetExpressionAttributeNames(), check.GetExpressionAttributeValues());
            }
        }
    }
    [Fact]
    public void Value_OfAStrictDateTime_AcceptsTheDeclaredKind_AndBuildsTheRequestOfThePropertyForm()
    {
        var utc = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        DateTime? utcMaybe = utc;
        var pairs = new (Expression<Func<HvStrictItem, bool>> ValueForm, Expression<Func<HvStrictItem, bool>> PropertyForm)[]
        {
            (x => x.DateTimeN.Value == utc, x => x.DateTimeN == utc),
            (x => x.DateTimeN.Value > utcMaybe, x => x.DateTimeN > utcMaybe),
            (x => utc < x.DateTimeN.Value, x => utc < x.DateTimeN),
            (x => x.DateTimeN.Value.Between(utc, utc.AddDays(1)), x => x.DateTimeN.Between(utc, utc.AddDays(1))),
        };
        foreach (var place in Places)
        {
            foreach (var (valueForm, propertyForm) in pairs)
            {
                var actual = RawStrict(place, valueForm);
                var expected = RawStrict(place, propertyForm);
                actual.Text.Should().NotBeNullOrEmpty($"{place}: {valueForm}");
                actual.Text.Should().Be(expected.Text, $"{place}: {valueForm}");
                actual.Names.Should().BeEquivalentTo(expected.Names, $"{place}: {valueForm}");
                actual.Values.Should().BeEquivalentTo(expected.Values, $"{place}: {valueForm}");
            }
        }
    }
    [Fact]
    public void Value_OfAStrictDateTime_RejectsAnotherKind_LikeTheProperty()
    {
        var local = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Local);
        var unspecified = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);
        DateTime? localMaybe = local;
        var pairs = new (Expression<Func<HvStrictItem, bool>> ValueForm, Expression<Func<HvStrictItem, bool>> PropertyForm)[]
        {
            (x => x.DateTimeN.Value == local, x => x.DateTimeN == local),
            (x => x.DateTimeN.Value != unspecified, x => x.DateTimeN != unspecified),
            (x => x.DateTimeN.Value > localMaybe, x => x.DateTimeN > localMaybe),
            (x => unspecified < x.DateTimeN.Value, x => unspecified < x.DateTimeN),
            (x => x.DateTimeN.Value.Between(local, local.AddDays(1)), x => x.DateTimeN.Between(local, local.AddDays(1))),
        };
        foreach (var place in Places)
        {
            foreach (var (valueForm, propertyForm) in pairs)
            {
                var expected = Record.Exception(() => RawStrict(place, propertyForm));
                expected.Should().NotBeNull($"{place}: the property form {propertyForm} rejects a value of another Kind");
                var actual = Record.Exception(() => RawStrict(place, valueForm));
                actual.Should().NotBeNull($"{place}: {valueForm}");
                actual!.GetType().Should().Be(expected!.GetType(), $"{place}: {valueForm}");
                actual.Message.Should().Be(expected.Message, $"{place}: {valueForm}");
                actual.Message.Should().Contain("DateTimeN", $"{place}: {valueForm}");
            }
        }
    }

    // ---- [Encrypted] ----
    private static (string? Text, Dictionary<string, string>? Names, Dictionary<string, AttributeValue>? Values) RawEncrypted(Place place, Expression<Func<HvEncryptedItem, bool>> condition)
    {
        var table = new HvEncryptedTable(Substitute.For<IAmazonDynamoDB>(), "hve");
        switch (place)
        {
            case Place.Scan:
            {
                var r = table.HvEncryptedItems.Scan().WithFilter(condition).ToScanRequest();
                return (r.FilterExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.QueryFilter:
            {
                var r = table.HvEncryptedItems.Query(x => x.Pk == "a").WithFilter(condition).ToQueryRequest();
                return (r.FilterExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.Update:
            {
                var r = table.HvEncryptedItems.Update("a").Set(x => new HvEncryptedItemUpdateModel { Name = "n" }).Where(condition).ToUpdateItemRequest();
                return (r.ConditionExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            case Place.Delete:
            {
                var r = table.HvEncryptedItems.Delete("a").Where(condition).ToDeleteItemRequest();
                return (r.ConditionExpression, r.ExpressionAttributeNames, r.ExpressionAttributeValues);
            }
            default:
            {
                var check = (ITransactableConditionCheckBuilder)table.HvEncryptedItems.ConditionCheck("a").Where(condition);
                return (check.GetConditionExpression(), check.GetExpressionAttributeNames(), check.GetExpressionAttributeValues());
            }
        }
    }
    // A Put of an entity with an [Encrypted] property is built by PutAsync, so the encrypted shapes are probed in the other five places.
    private static readonly Place[] EncryptedPlaces = Places.Where(p => p != Place.Put).ToArray();
    [Fact]
    public void HasValue_OfAnEncryptedProperty_IsAnExistenceCheck_LikeAttributeExists()
    {
        foreach (var place in EncryptedPlaces)
        {
            var exists = RawEncrypted(place, x => x.SecretN.HasValue);
            Resolve(exists.Text, exists.Names, exists.Values).Should().Be("attribute_exists(secret_n)", place.ToString());
            exists.Text.Should().NotContain(":", "an existence check sends no value");
            exists.Text.Should().Be(RawEncrypted(place, x => x.SecretN.AttributeExists()).Text);
            var notExists = RawEncrypted(place, x => !x.SecretN.HasValue);
            Resolve(notExists.Text, notExists.Names, notExists.Values).Should().Be("attribute_not_exists(secret_n)", place.ToString());
            notExists.Text.Should().Be(RawEncrypted(place, x => x.SecretN.AttributeNotExists()).Text);
            var composed = RawEncrypted(place, x => x.SecretN.HasValue == false || x.Name == "a");
            Resolve(composed.Text, composed.Names, composed.Values).Should().Be("(attribute_not_exists(secret_n)) OR (name = S:a)", place.ToString());
        }
    }
    [Fact]
    public void ValueOfAnEncryptedProperty_IsRejected_LikeTheProperty()
    {
        foreach (var place in EncryptedPlaces)
        {
            foreach (Expression<Func<HvEncryptedItem, bool>> condition in new Expression<Func<HvEncryptedItem, bool>>[]
            {
                x => x.SecretN.Value == 7,
                x => x.SecretN.Value > 7,
                x => x.SecretN.Value.Between(1, 9),
                x => x.SecretN.HasValue && x.SecretN.Value == 7,
            })
            {
                var ex = Record.Exception(() => RawEncrypted(place, condition));
                ex.Should().BeOfType<UnsupportedExpressionException>($"{place}: {condition}");
                ex!.Message.Should().Contain("'SecretN'").And.Contain("[Encrypted]", $"{place}: {condition}");
            }
        }
    }
    [Fact]
    public void ValueOfAnEncryptedProperty_IsRejectedWhenAPutConditionIsBuilt_LikeTheProperty()
    {
        var table = new HvEncryptedTable(Substitute.For<IAmazonDynamoDB>(), "hve");
        foreach (Expression<Func<HvEncryptedItem, bool>> condition in new Expression<Func<HvEncryptedItem, bool>>[]
        {
            x => x.SecretN.Value == 7,
            x => x.SecretN.Value > 7,
            x => x.SecretN.Value.Between(1, 9),
            x => x.SecretN.HasValue && x.SecretN.Value == 7,
        })
        {
            var ex = Record.Exception(() => table.HvEncryptedItems.Put(new HvEncryptedItem { Pk = "a" }).Where(condition));
            ex.Should().BeOfType<UnsupportedExpressionException>(condition.ToString());
            ex!.Message.Should().Contain("'SecretN'").And.Contain("[Encrypted]", condition.ToString());
        }
        // the existence check builds in a Put condition, as in the other places
        Record.Exception(() => table.HvEncryptedItems.Put(new HvEncryptedItem { Pk = "a" }).Where(x => !x.SecretN.HasValue)).Should().BeNull();
    }
    // ---- key conditions ----
    [Fact]
    public void HasValue_InAKeyCondition_IsRejected_WithAClearMessage()
    {
        var table = Table();
        foreach (Expression<Func<HvItem, bool>> keyCondition in new Expression<Func<HvItem, bool>>[]
        {
            x => x.Pk == "a" && x.IntN.HasValue,
            x => x.IntN.HasValue && x.Pk == "a",
            x => x.Pk == "a" && !x.IntN.HasValue,
            x => x.Pk == "a" && x.IntN.HasValue == true,
            x => x.Pk == "a" && x.Address.Zip.HasValue,
        })
        {
            var ex = Record.Exception(() => table.HvItems.Query(keyCondition));
            ex.Should().BeOfType<InvalidKeyExpressionException>(keyCondition.ToString());
            ex!.Message.Should().Contain("HasValue", keyCondition.ToString())
                .And.NotContain("Nested property access", "the old text read 'Property 'Nested property access ...' is not a key attribute'")
                .And.Contain("key condition");
        }
    }
    [Fact]
    public void HasValue_UnderOrInAKeyCondition_IsRejected_AndNamesTheProperty()
    {
        var table = Table();
        foreach (Expression<Func<HvItem, bool>> keyCondition in new Expression<Func<HvItem, bool>>[]
        {
            x => x.Pk == "a" || x.IntN.HasValue,
            x => x.IntN.HasValue || x.Pk == "a",
            x => x.Pk == "a" || !x.IntN.HasValue,
            x => x.Pk == "a" || x.IntN.HasValue == true,
            x => x.Pk == "a" || x.Address.Zip.HasValue,
        })
        {
            var ex = Record.Exception(() => table.HvItems.Query(keyCondition));
            ex.Should().BeAssignableTo<Exception>(keyCondition.ToString());
            ex!.Message.Should().Contain("HasValue", keyCondition.ToString()).And.Contain("key condition");
            ex.Message.Should().MatchRegex("'(IntN|Address\\.Zip)'", keyCondition.ToString());
        }
    }
    [Fact]
    public void Value_UnderOrInAKeyCondition_IsRejected_AndNamesTheProperty()
    {
        var table = Table();
        var ex = Record.Exception(() => table.HvItems.Query(x => x.Pk == "a" || x.IntN.Value > 5));
        ex.Should().BeOfType<UnsupportedExpressionException>();
        ex!.Message.Should().Contain("'IntN'").And.Contain("OR");
    }
    [Fact]
    public void ValueOfANonKeyProperty_InAKeyCondition_IsRejected_LikeTheProperty()
    {
        var table = Table();
        var ex = Record.Exception(() => table.HvItems.Query(x => x.Pk == "a" && x.IntN.Value > 5));
        ex.Should().BeOfType<InvalidKeyExpressionException>();
        ex!.Message.Should().Contain("'IntN'").And.Contain("is not a key attribute");
        var plain = Record.Exception(() => table.HvItems.Query(x => x.Pk == "a" && x.IntN > 5));
        plain!.Message.Should().Be(ex.Message);
    }
    [Fact]
    public void KeyCondition_OnAGsiKeyWithAnUnwrappedValue_IsTheKeyProperty_AndHasValueIsRejected()
    {
        // A nullable GSI key property is the one nullable key shape: a base table key cannot be nullable (DYNDB132)
        var metadata = HvItem.GetEntityMetadata();
        metadata.Indexes = new[] { new Oproto.FluentDynamoDb.Metadata.IndexMetadata { IndexName = "gsi-n", PartitionKeyProperty = nameof(HvItem.IntN) } };
        string Translate(Expression<Func<HvItem, bool>> condition)
        {
            var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.KeysOnly, "gsi-n");
            var text = new ExpressionTranslator().Translate(condition, context);
            return Resolve(text, context.AttributeNames.AttributeNames, context.AttributeValues.AttributeValues);
        }
        Translate(x => x.IntN == 5).Should().Be("int_n = N:5");
        Translate(x => x.IntN.Value == 5).Should().Be("int_n = N:5");
        foreach (Expression<Func<HvItem, bool>> condition in new Expression<Func<HvItem, bool>>[] { x => x.IntN.HasValue, x => !x.IntN.HasValue, x => x.IntN.HasValue == false })
        {
            var ex = Record.Exception(() => Translate(condition));
            ex.Should().BeOfType<InvalidKeyExpressionException>(condition.ToString());
            ex!.Message.Should().Contain("'IntN'").And.Contain("HasValue").And.Contain("key condition");
        }
    }
    [Fact]
    public void QueryFilterNextToAKeyCondition_TranslatesHasValue()
    {
        var table = Table();
        var request = table.HvItems.Query(x => x.Pk == "a", x => x.IntN.HasValue).ToQueryRequest();
        Resolve(request.FilterExpression, request.ExpressionAttributeNames, request.ExpressionAttributeValues).Should().Be("attribute_exists(int_n)");
        Resolve(request.KeyConditionExpression, request.ExpressionAttributeNames, request.ExpressionAttributeValues).Should().Be("pk = S:a");
        var negated = table.HvItems.Query(x => x.Pk == "a", x => !x.Address.Zip.HasValue && x.IntND5.Value > 3).ToQueryRequest();
        Resolve(negated.FilterExpression, negated.ExpressionAttributeNames, negated.ExpressionAttributeValues)
            .Should().Be("(attribute_not_exists(address.zip)) AND (int_nd5 > S:00003)");
    }
    // ---- requests of every other shape do not change ----
    [Fact]
    public void OtherShapes_BuildTheRequestsOfBefore()
    {
        int? maybe = 5;
        int? none = null;
        bool? flagNone = null;
        AssertGolden(new (Expression<Func<HvItem, bool>>, string)[]
        {
            (x => x.IntN.AttributeExists(), "attribute_exists(int_n)"),
            (x => x.IntN.AttributeNotExists(), "attribute_not_exists(int_n)"),
            (x => x.Address.Zip.AttributeExists(), "attribute_exists(address.zip)"),
            (x => x.IntN == null, "int_n = NULL"),
            (x => x.IntN != null, "int_n <> NULL"),
            (x => x.IntN == 7, "int_n = N:7"),
            (x => x.IntN > 7, "int_n > N:7"),
            (x => x.IntN.Between(1, 9), "int_n BETWEEN N:1 AND N:9"),
            (x => x.IntND5 == 7, "int_nd5 = S:00007"),
            (x => x.ShortND5 == 7, "short_nd5 = S:00007"),
            (x => x.ShortN == 7, "short_n = N:7"),
            (x => (int)x.IntN == 7, "int_n = N:7"),
            (x => x.Flag == true, "flag = BOOL:True"),
            (x => x.Flag == false, "flag = BOOL:False"),
            (x => x.Flag != true, "flag <> BOOL:True"),
            (x => x.Flag == null, "flag = NULL"),
            (x => x.Active, "active = BOOL:True"),
            (x => !x.Active, "active = BOOL:False"),
            (x => x.Active && x.IntN == 7, "(active = BOOL:True) AND (int_n = N:7)"),
            (x => x.Name == "a" || x.Age > 3, "(name = S:a) OR (age > N:3)"),
            // a nullable local is a captured value, not a property of the entity
            (x => maybe.HasValue && x.Name == "a", "name = S:a"),
            (x => none.HasValue && x.Name == "a", ""),
            (x => none.HasValue || x.Name == "a", "name = S:a"),
            (x => x.IntN == maybe.Value, "int_n = N:5"),
            (x => x.IntND5 == maybe.Value, "int_nd5 = S:00005"),
            (x => x.IntN > maybe.Value, "int_n > N:5"),
            (x => x.IntN.Between(maybe.Value, 9), "int_n BETWEEN N:5 AND N:9"),
            (x => x.IntN == maybe, "int_n = N:5"),
            (x => x.IntN == none, "int_n = NULL"),
            (x => x.Flag == flagNone, "flag = NULL"),
        });
    }
}
