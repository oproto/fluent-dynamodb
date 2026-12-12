using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #393: <c>Between</c> on a nullable value type property (<c>DateTime?</c>, <c>int?</c>, <c>decimal?</c>) compiles and
/// translates to one <c>BETWEEN</c>. The overload for a non-nullable value keeps its signature and keeps binding for a non-nullable property.
/// </summary>
public class ExpressionTranslatorNullableBetweenTests
{
    private class Item
    {
        public string Id { get; set; } = string.Empty;
        public int Age { get; set; }
        public int? AgeMaybe { get; set; }
        public decimal? PriceMaybe { get; set; }
        public DateTime? SeenMaybe { get; set; }
        public DateTime? FormattedMaybe { get; set; }
        public DateTime Seen { get; set; }
        public long? BigMaybe { get; set; }
        public TimeSpan? SpanMaybe { get; set; }
        public Guid? GuidMaybe { get; set; }
        public string? Name { get; set; }
        public int? SecretMaybe { get; set; }
    }

    private static EntityMetadata Metadata() => new()
    {
        TableName = "Items",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Age", AttributeName = "age", PropertyType = typeof(int), SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "AgeMaybe", AttributeName = "age_maybe", PropertyType = typeof(int?), SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "PriceMaybe", AttributeName = "price_maybe", PropertyType = typeof(decimal?), SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "SeenMaybe", AttributeName = "seen_maybe", PropertyType = typeof(DateTime?), DateTimeKind = DateTimeKind.Utc, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "FormattedMaybe", AttributeName = "formatted_maybe", PropertyType = typeof(DateTime?), DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Seen", AttributeName = "seen", PropertyType = typeof(DateTime), DateTimeKind = DateTimeKind.Utc, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "BigMaybe", AttributeName = "big_maybe", PropertyType = typeof(long?), SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "SpanMaybe", AttributeName = "span_maybe", PropertyType = typeof(TimeSpan?), SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "GuidMaybe", AttributeName = "guid_maybe", PropertyType = typeof(Guid?), SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "SecretMaybe", AttributeName = "secret_maybe", PropertyType = typeof(int?), IsEncrypted = true, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Name", AttributeName = "name", PropertyType = typeof(string), SupportedOperations = null! },
        }
    };

    private static ExpressionContext Context() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None);

    [Fact]
    public void Int_Nullable_IsOneBetween()
    {
        var context = Context();
        var translated = new ExpressionTranslator().Translate<Item>(x => x.AgeMaybe.Between(18, 65), context);
        translated.Should().Be("#attr0 BETWEEN :p0 AND :p1");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("age_maybe");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("18");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be("65");
    }

    [Fact]
    public void Decimal_Nullable_IsOneBetween()
    {
        decimal low = 1.5m;
        decimal high = 9.25m;
        var context = Context();
        var translated = new ExpressionTranslator().Translate<Item>(x => x.PriceMaybe.Between(low, high), context);
        translated.Should().Be("#attr0 BETWEEN :p0 AND :p1");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("1.5");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be("9.25");
    }

    [Fact]
    public void DateTime_Nullable_IsOneBetween_AndAppliesTheDeclaredKind()
    {
        var low = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Local);
        var high = new DateTime(2025, 3, 4, 11, 30, 0, DateTimeKind.Unspecified);
        var context = Context();
        var translated = new ExpressionTranslator().Translate<Item>(x => x.SeenMaybe.Between(low, high), context);
        translated.Should().Be("#attr0 BETWEEN :p0 AND :p1");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be(low.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
        context.AttributeValues.AttributeValues[":p1"].S.Should().Be(high.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void DateTime_Nullable_AppliesTheFormat()
    {
        var low = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
        var high = low.AddDays(10);
        var context = Context();
        new ExpressionTranslator().Translate<Item>(x => x.FormattedMaybe.Between(low, high), context);
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("2025-03-04");
        context.AttributeValues.AttributeValues[":p1"].S.Should().Be("2025-03-14");
    }

    [Fact]
    public void OtherValueTypes_Nullable_AreOneBetween()
    {
        var context = Context();
        new ExpressionTranslator().Translate<Item>(x => x.BigMaybe.Between(1L, 5L) && x.SpanMaybe.Between(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)), context);
        context.AttributeValues.AttributeValues.Values.Select(v => v.N).Should().Equal("1", "5", TimeSpan.FromSeconds(1).Ticks.ToString(), TimeSpan.FromSeconds(2).Ticks.ToString());

        var guids = Context();
        var low = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var high = Guid.Parse("00000000-0000-0000-0000-000000000009");
        var translated = new ExpressionTranslator().Translate<Item>(x => x.GuidMaybe.Between(low, high), guids);
        translated.Should().Be("#attr0 BETWEEN :p0 AND :p1");
        guids.AttributeValues.AttributeValues[":p0"].S.Should().Be(low.ToString());
    }

    [Fact]
    public void Nullable_CombinesWithOtherConditions()
    {
        var context = Context();
        var translated = new ExpressionTranslator().Translate<Item>(x => x.Id == "p" && x.AgeMaybe.Between(18, 65) && x.Name!.StartsWith("J"), context);
        translated.Should().Contain("#attr1 BETWEEN :p1 AND :p2").And.Contain("begins_with(#attr2, :p3)").And.Contain("#attr0 = :p0");
        context.AttributeValues.AttributeValues.Should().HaveCount(4);
    }

    // The bounds are not nullable, and the existing overloads keep binding: the same call compiles for a non-nullable property and
    // binds to the overload with the IComparable<T> constraint.
    [Fact]
    public void NonNullableProperty_StillBindsToTheOriginalOverload()
    {
        Expression<Func<Item, bool>> age = x => x.Age.Between(18, 65);
        Expression<Func<Item, bool>> seen = x => x.Seen.Between(DateTime.MinValue, DateTime.MaxValue);
        Expression<Func<Item, bool>> name = x => x.Name!.Between("a", "z");
        Expression<Func<Item, bool>> nullable = x => x.AgeMaybe.Between(18, 65);

        var original = typeof(DynamoDbExpressionExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "Between" && m.GetParameters()[0].ParameterType.IsGenericParameter);
        foreach (var lambda in new[] { age, seen, name })
        {
            ((MethodCallExpression)lambda.Body).Method.GetGenericMethodDefinition().Should().BeSameAs(original, lambda.ToString());
        }

        var nullableMethod = ((MethodCallExpression)nullable.Body).Method.GetGenericMethodDefinition();
        nullableMethod.Should().NotBeSameAs(original);
        nullableMethod.GetParameters()[0].ParameterType.IsGenericParameter.Should().BeFalse("the nullable overload takes a T?");
    }

    [Fact]
    public void BothOverloads_HaveTheDocumentedSignatures()
    {
        var overloads = typeof(DynamoDbExpressionExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == "Between").ToList();
        overloads.Should().HaveCount(2);
        overloads.Should().OnlyContain(m => m.GetParameters().Length == 3 && m.ReturnType == typeof(bool) && m.IsGenericMethodDefinition);
        overloads.Count(m => m.GetParameters()[0].ParameterType.IsGenericParameter).Should().Be(1, "T value, T low, T high");
        overloads.Count(m => !m.GetParameters()[0].ParameterType.IsGenericParameter).Should().Be(1, "T? value, T low, T high");
    }

    [Fact]
    public void Nullable_CalledDirectly_Throws()
    {
        int? value = 5;
        var act = () => value.Between(1, 10);
        act.Should().Throw<InvalidOperationException>();
    }

    // The attribute of an [Encrypted] property is ciphertext: a range check on it is rejected for a nullable property as for a string.
    [Fact]
    public void EncryptedNullableProperty_IsRejected()
    {
        var act = () => new ExpressionTranslator().Translate<Item>(x => x.SecretMaybe.Between(1, 5), Context());
        act.Should().Throw<UnsupportedExpressionException>();
    }
}
