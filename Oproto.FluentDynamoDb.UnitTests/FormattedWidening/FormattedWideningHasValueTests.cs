using System.Linq.Expressions;
using Amazon.DynamoDBv2;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Xunit;
namespace Oproto.FluentDynamoDb.UnitTests.FormattedWidening;
/// <summary>
/// GitHub issue #436, fail closed: <c>HasValue</c> and <c>GetValueOrDefault()</c> of a nullable <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c>
/// property that declares a <c>Format</c> are rejected with the property and the Format named, in every builder that takes a lambda condition.
/// Without the guard <c>x.ShortN.HasValue</c> would be translated as the child <c>#short_n.#HasValue</c> of a scalar text attribute.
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

    /// <summary>The shapes of a lambda condition that read <c>HasValue</c> of the property, as the compiler writes them.</summary>
    private static IEnumerable<Expression<Func<FwNullableItem, bool>>> HasValueShapes(string property, bool keyCondition = false)
    {
        var x = Expression.Parameter(typeof(FwNullableItem), "x");
        var hasValue = Expression.Property(Expression.Property(x, property), "HasValue");
        // In a key condition the other operand is the partition key: the guard is reached in any order
        var plain = keyCondition
            ? Expression.Equal(Expression.Property(x, nameof(FwNullableItem.Pk)), Expression.Constant("p"))
            : Expression.Equal(Expression.Property(x, nameof(FwNullableItem.PlainShort)), Expression.Constant((short)1));
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.Equal(hasValue, Expression.Constant(true)), x);
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.Equal(hasValue, Expression.Constant(false)), x);
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(hasValue, x);
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.Not(hasValue), x);
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.AndAlso(hasValue, plain), x);
        yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.AndAlso(plain, hasValue), x);
        if (!keyCondition) // a key condition rejects OR before it reaches the property
        {
            yield return Expression.Lambda<Func<FwNullableItem, bool>>(Expression.OrElse(plain, Expression.Not(hasValue)), x);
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

    private static IEnumerable<Expression<Func<FwNullableItem, bool>>> AllShapes(string property) =>
        HasValueShapes(property).Concat(GetValueOrDefaultShapes(property));

    [Theory]
    [MemberData(nameof(Properties))]
    public void QueryFilter_Rejects(string property, string format)
    {
        var table = Table();
        foreach (var shape in AllShapes(property))
        {
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Query(x => x.Pk == "p").WithFilter(shape)), property, format, shape.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void ScanFilter_Rejects(string property, string format)
    {
        var table = Table();
        foreach (var shape in AllShapes(property))
        {
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Scan().WithFilter(shape)), property, format, shape.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void KeyConditionWhere_Rejects(string property, string format)
    {
        // The property is not a key (a nullable key part is DYNDB132): the shape is rejected before the key check, with the same error
        var table = Table();
        foreach (var shape in HasValueShapes(property, keyCondition: true).Concat(GetValueOrDefaultShapes(property)))
        {
            ShouldNameThePropertyAndTheFormat(
                Record.Exception(() => table.FwNullableItems.Query().Where(shape)), property, format, shape.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void PutUpdateAndDeleteCondition_Reject(string property, string format)
    {
        var table = Table();
        foreach (var shape in AllShapes(property))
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
    public void TheCompilerWrittenForms_Reject()
    {
        var table = Table();
        ShouldNameThePropertyAndTheFormat(Record.Exception(() => table.FwNullableItems.Scan().WithFilter(x => x.ShortD5.HasValue == true)), "ShortD5", "D5", "== true");
        ShouldNameThePropertyAndTheFormat(Record.Exception(() => table.FwNullableItems.Scan().WithFilter(x => x.ByteN0.HasValue)), "ByteN0", "N0", "bare");
        ShouldNameThePropertyAndTheFormat(Record.Exception(() => table.FwNullableItems.Scan().WithFilter(x => !x.SbyteZero.HasValue)), "SbyteZero", "0", "negated");
        ShouldNameThePropertyAndTheFormat(Record.Exception(() => table.FwNullableItems.Scan().WithFilter(x => x.UshortD5.HasValue && x.PlainShort == 1)), "UshortD5", "D5", "and");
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
