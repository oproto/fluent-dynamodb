using System.Linq.Expressions;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Xunit;
namespace Oproto.FluentDynamoDb.UnitTests.FormattedWidening;
/// <summary>
/// GitHub issues #436 and #443. <c>GetValueOrDefault()</c> of a nullable <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c> property that declares a
/// <c>Format</c> is rejected with the property and the Format named, in every builder that takes a lambda condition (#436). <c>HasValue</c> of such a property
/// is <c>attribute_exists</c> like every other nullable property (#443); #436 rejected it, because it would have been translated as the child
/// <c>#short_n.#HasValue</c> of a scalar text attribute.
/// </summary>
[Trait("Category", "Unit")]
public class FormattedWideningHasValueTests
{
    private static FwNullableTable Table() => new(Substitute.For<IAmazonDynamoDB>(), "fwn");
    public static IEnumerable<object[]> Properties() => new (string Property, string Format)[]
    {
        ("ShortD5", "D5"), ("ShortN0", "N0"), ("ShortZero", "0"),
        ("ByteD5", "D5"), ("ByteN0", "N0"), ("ByteZero", "0"),
        ("SbyteD5", "D5"), ("SbyteN0", "N0"), ("SbyteZero", "0"),
        ("UshortD5", "D5"), ("UshortN0", "N0"), ("UshortZero", "0"),
    }.Select(p => new object[] { p.Property, p.Format });
    /// <summary>The attribute name of a property of <see cref="FwNullableItem"/>: <c>ShortD5</c> is stored as <c>short_d5</c>.</summary>
    private static string Attribute(string property) => System.Text.RegularExpressions.Regex.Replace(property, "(?<=.)([A-Z])", "_$1").ToLowerInvariant();
    /// <summary>The shapes of a lambda condition that read <c>HasValue</c> of the property, as the compiler writes them, with the expression that each one builds.</summary>
    private static IEnumerable<(Expression<Func<FwNullableItem, bool>> Shape, string Expected)> HasValueShapes(string property, bool keyCondition = false)
    {
        var x = Expression.Parameter(typeof(FwNullableItem), "x");
        var hasValue = Expression.Property(Expression.Property(x, property), "HasValue");
        // In a key condition the other operand is the partition key
        var plain = keyCondition
            ? Expression.Equal(Expression.Property(x, nameof(FwNullableItem.Pk)), Expression.Constant("p"))
            : Expression.Equal(Expression.Property(x, nameof(FwNullableItem.PlainShort)), Expression.Constant((short)1));
        var a = Attribute(property);
        yield return (Expression.Lambda<Func<FwNullableItem, bool>>(Expression.Equal(hasValue, Expression.Constant(true)), x), $"attribute_exists({a})");
        yield return (Expression.Lambda<Func<FwNullableItem, bool>>(Expression.Equal(hasValue, Expression.Constant(false)), x), $"attribute_not_exists({a})");
        yield return (Expression.Lambda<Func<FwNullableItem, bool>>(hasValue, x), $"attribute_exists({a})");
        yield return (Expression.Lambda<Func<FwNullableItem, bool>>(Expression.Not(hasValue), x), $"attribute_not_exists({a})");
        if (!keyCondition) // a key condition rejects HasValue before it checks the other operand
        {
            yield return (Expression.Lambda<Func<FwNullableItem, bool>>(Expression.AndAlso(hasValue, plain), x), $"(attribute_exists({a})) AND (plain_short = N:1)");
            yield return (Expression.Lambda<Func<FwNullableItem, bool>>(Expression.AndAlso(plain, hasValue), x), $"(plain_short = N:1) AND (attribute_exists({a}))");
            yield return (Expression.Lambda<Func<FwNullableItem, bool>>(Expression.OrElse(plain, Expression.Not(hasValue)), x), $"(plain_short = N:1) OR (attribute_not_exists({a}))");
        }
    }
    /// <summary>The shapes that read <c>GetValueOrDefault()</c> of the property (the compiler widens the result to <c>int</c>).</summary>
    private static IEnumerable<Expression<Func<FwNullableItem, bool>>> GetValueOrDefaultShapes(string property)
    {
        var x = Expression.Parameter(typeof(FwNullableItem), "x");
        var member = Expression.Property(x, property);
        var call = Expression.Call(member, member.Type.GetMethod("GetValueOrDefault", Type.EmptyTypes)!);
        var widened = Expression.Convert(call, typeof(int));
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.Equal(widened, Expression.Constant(7)), x);
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.GreaterThanOrEqual(widened, Expression.Constant(7)), x);
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.Equal(call, Expression.Default(call.Type)), x);
    }
    private static void ShouldNameThePropertyAndTheFormat(Exception? failure, string property, string format, string shape)
    {
        failure.Should().BeOfType<UnsupportedExpressionException>(shape);
        failure!.Message.Should().Contain($"'{property}'").And.Contain($"'{format}'", shape);
    }
    private static string Resolved(string? text, Dictionary<string, string>? names, Dictionary<string, AttributeValue>? values) =>
        string.IsNullOrEmpty(text)
            ? string.Empty
            : System.Text.RegularExpressions.Regex.Replace(text, @"[#:]\w+", m => m.Value[0] == '#' ? names![m.Value] : (values![m.Value].S ?? "N:" + values[m.Value].N));
    [Theory]
    [MemberData(nameof(Properties))]
    public void HasValue_QueryAndScanFilter_AreAttributeExists(string property, string format)
    {
        _ = format;
        var table = Table();
        foreach (var (shape, expected) in HasValueShapes(property))
        {
            var scan = table.FwNullableItems.Scan().WithFilter(shape).ToScanRequest();
            Resolved(scan.FilterExpression, scan.ExpressionAttributeNames, scan.ExpressionAttributeValues).Should().Be(expected, shape.ToString());
            var query = table.FwNullableItems.Query(x => x.Pk == "p").WithFilter(shape).ToQueryRequest();
            Resolved(query.FilterExpression, query.ExpressionAttributeNames, query.ExpressionAttributeValues).Should().Be(expected, shape.ToString());
        }
    }
    [Theory]
    [MemberData(nameof(Properties))]
    public void HasValue_PutUpdateDeleteAndConditionCheckCondition_AreAttributeExists(string property, string format)
    {
        _ = format;
        var table = Table();
        foreach (var (shape, expected) in HasValueShapes(property))
        {
            var text = shape.ToString();
            var put = table.FwNullableItems.Put(new FwNullableItem { Pk = "p" }).Where(shape).ToPutItemRequest();
            Resolved(put.ConditionExpression, put.ExpressionAttributeNames, put.ExpressionAttributeValues).Should().Be(expected, text);
            var update = table.FwNullableItems.Update("p").Where(shape).ToUpdateItemRequest();
            Resolved(update.ConditionExpression, update.ExpressionAttributeNames, update.ExpressionAttributeValues).Should().Be(expected, text);
            var delete = table.FwNullableItems.Delete("p").Where(shape).ToDeleteItemRequest();
            Resolved(delete.ConditionExpression, delete.ExpressionAttributeNames, delete.ExpressionAttributeValues).Should().Be(expected, text);
            var check = (Oproto.FluentDynamoDb.Requests.Interfaces.ITransactableConditionCheckBuilder)table.FwNullableItems.ConditionCheck("p").Where(shape);
            Resolved(check.GetConditionExpression(), check.GetExpressionAttributeNames(), check.GetExpressionAttributeValues()).Should().Be(expected, text);
        }
    }
    [Theory]
    [MemberData(nameof(Properties))]
    public void HasValue_InAKeyCondition_IsRejected_AndNamesTheProperty(string property, string format)
    {
        _ = format;
        // The property is not a key (a nullable key part is DYNDB132): HasValue is not valid in a key condition, whatever the property
        var table = Table();
        foreach (var (shape, _) in HasValueShapes(property, keyCondition: true))
        {
            var failure = Record.Exception(() => table.FwNullableItems.Query().Where(shape));
            failure.Should().BeOfType<InvalidKeyExpressionException>(shape.ToString());
            failure!.Message.Should().Contain($"'{property}'").And.Contain("HasValue").And.Contain("key condition");
        }
    }
    [Theory]
    [MemberData(nameof(Properties))]
    public void GetValueOrDefault_QueryAndScanFilter_Rejects(string property, string format)
    {
        var table = Table();
        foreach (var shape in GetValueOrDefaultShapes(property))
        {
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Query(x => x.Pk == "p").WithFilter(shape)), property, format, shape.ToString());
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Scan().WithFilter(shape)), property, format, shape.ToString());
        }
    }
    [Theory]
    [MemberData(nameof(Properties))]
    public void GetValueOrDefault_KeyConditionWhere_Rejects(string property, string format)
    {
        // The property is not a key (a nullable key part is DYNDB132): the shape is rejected before the key check, with the same error
        var table = Table();
        foreach (var shape in GetValueOrDefaultShapes(property))
        {
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Query().Where(shape)), property, format, shape.ToString());
        }
    }
    [Theory]
    [MemberData(nameof(Properties))]
    public void GetValueOrDefault_PutUpdateAndDeleteCondition_Reject(string property, string format)
    {
        var table = Table();
        foreach (var shape in GetValueOrDefaultShapes(property))
        {
            var text = shape.ToString();
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Put(new FwNullableItem { Pk = "p" }).Where(shape)), property, format, text);
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Update("p").Where(shape)), property, format, text);
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Delete("p").Where(shape)), property, format, text);
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.ConditionCheck("p").Where(shape)), property, format, text);
        }
    }
    [Fact]
    public void TheCompilerWrittenForms_AreTranslated_ExceptGetValueOrDefault()
    {
        var table = Table();
        string Filter(Expression<Func<FwNullableItem, bool>> shape)
        {
            var request = table.FwNullableItems.Scan().WithFilter(shape).ToScanRequest();
            return Resolved(request.FilterExpression, request.ExpressionAttributeNames, request.ExpressionAttributeValues);
        }
        Filter(x => x.ShortD5.HasValue == true).Should().Be("attribute_exists(short_d5)");
        Filter(x => x.ByteN0.HasValue).Should().Be("attribute_exists(byte_n0)");
        Filter(x => !x.SbyteZero.HasValue).Should().Be("attribute_not_exists(sbyte_zero)");
        Filter(x => x.UshortD5.HasValue && x.PlainShort == 1).Should().Be("(attribute_exists(ushort_d5)) AND (plain_short = N:1)");
        Filter(x => x.ShortD5.HasValue && x.ShortD5.Value == 7).Should().Be("(attribute_exists(short_d5)) AND (short_d5 = 00007)");
        ShouldNameThePropertyAndTheFormat(Record.Exception(() => table.FwNullableItems.Scan().WithFilter(x => x.ShortD5.GetValueOrDefault() == 7)), "ShortD5", "D5", "GetValueOrDefault");
    }
    [Fact]
    public void ThePropertyItself_AndTheOtherSupportedShapes_AreUnchanged()
    {
        var table = Table();
        short? s = 7;
        var request = table.FwNullableItems.Scan().WithFilter(x => x.ShortD5 == s).ToScanRequest();
        request.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal("00007");
        Record.Exception(() => table.FwNullableItems.Scan().WithFilter(x => x.ShortD5.AttributeExists())).Should().BeNull();
        Record.Exception(() => table.FwNullableItems.Scan().WithFilter(x => x.ShortD5 == null)).Should().BeNull();
    }
}
