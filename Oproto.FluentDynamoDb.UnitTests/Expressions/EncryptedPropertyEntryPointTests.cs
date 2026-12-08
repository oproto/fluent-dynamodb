using System.Linq.Expressions;
using Amazon.DynamoDBv2;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// #251, every way a lambda can reference an <c>[Encrypted]</c> property, one case per entry point of
/// <see cref="ExpressionTranslator"/>. The rule: an encrypted property can only be used where the translation sends no
/// data about its value, that is <c>AttributeExists()</c>, <c>AttributeNotExists()</c> and a direct comparison with null.
/// Every other reference throws <see cref="UnsupportedExpressionException"/>.
/// <code>
/// Entry point (ExpressionTranslator)                       Case
/// Translate / VisitBinaryOperandWithBooleanCheck / VisitUnary    bare, negated, == true bool property
/// VisitBinary comparison                                   value on either side, property to property, == null
/// VisitBinary CompareOrdinal / CompareTo                   value, null and property arguments
/// IsDynamoDbFunction StartsWith / Contains                 value, null and property arguments, encrypted property as the argument
/// IsDynamoDbFunction Between                               value, null and property bounds
/// IsDynamoDbFunction AttributeExists / AttributeNotExists  allowed
/// IsDynamoDbFunction Size                                  rejected
/// VisitConditional                                         the chosen branch is visited like any expression
/// VisitMember / BuildDocumentPathFromMemberChain           member of an encrypted property, nested encrypted member
/// VisitIndex / list indexer                                element of an encrypted list
/// VisitMethodCall                                          method called on an encrypted property
/// GeoLocation comparison / WithinDistance / WithinBoundingBox  rejected, null allowed
/// </code>
/// Each case runs on the entity and on its projection where the projection has the property, and the comparison
/// cases also run in every builder context (query filter, scan filter, put, update, delete and condition check).
/// </summary>
public class EncryptedPropertyEntryPointTests
{
    private const string Plaintext = "123-45-6789";

    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    private EeTable Table() => new(_client, "ee", null);

    private static void ShouldBeRejected(Action build, string propertyName)
    {
        var error = Record.Exception(build);
        error.Should().BeOfType<UnsupportedExpressionException>();
        error!.Message.Should().Contain($"'{propertyName}'");
        error.Message.Should().Contain("[Encrypted]");
        error.Message.Should().Contain("cannot be compared");
        error.Message.Should().NotContain(Plaintext);
    }

    private void FilterRejected(Expression<Func<EeEntity, bool>> filter, string propertyName = "Ssn") =>
        ShouldBeRejected(() => Table().Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(filter).ToQueryRequest(), propertyName);

    private void ProjectionFilterRejected(Expression<Func<EeSummary, bool>> filter, string propertyName = "Ssn") =>
        ShouldBeRejected(() => Table().Query<EeSummary>().Where(x => x.Pk == "a").WithFilter(filter).ToQueryRequest(), propertyName);

    private Amazon.DynamoDBv2.Model.QueryRequest FilterAccepted(Expression<Func<EeEntity, bool>> filter) =>
        Table().Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(filter).ToQueryRequest();

    // ---------------------------------------------------------------- comparison, property to property

    [Fact]
    public void PropertyToProperty_EncryptedOnEitherSide_IsRejected()
    {
        FilterRejected(x => x.Ssn == x.Name);
        FilterRejected(x => x.Name == x.Ssn);
        FilterRejected(x => x.Ssn == x.SsnLookup);
        FilterRejected(x => x.Ssn != x.Name);
        FilterRejected(x => x.Ssn == x.Ssn);
        FilterRejected(x => x.Pin > x.Age, "Pin");
        FilterRejected(x => x.Age < x.Pin, "Pin");
        FilterRejected(x => x.Profile!.TaxId == x.Name, "Profile.TaxId");
        FilterRejected(x => x.Name == x.Profile!.TaxId, "Profile.TaxId");
        FilterRejected(x => x.Profile!.TaxId == x.Profile!.City, "Profile.TaxId");
        ProjectionFilterRejected(x => x.Ssn == x.Name);
        ProjectionFilterRejected(x => x.Name == x.Ssn);
    }

    [Fact]
    public void PropertyToProperty_WithoutAnEncryptedProperty_IsUnchanged()
    {
        FilterAccepted(x => x.Name == x.SsnLookup).FilterExpression.Should().Be("#attr1 = #attr2");
        FilterAccepted(x => x.Profile!.City == x.Name).FilterExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void PropertyToProperty_IsRejectedInEveryBuilderContext()
    {
        var table = Table();
        var entity = new EeEntity { Pk = "a", Sk = "b" };

        ShouldBeRejected(() => table.Scan<EeEntity>().WithFilter(x => x.Ssn == x.Name).ToScanRequest(), "Ssn");
        ShouldBeRejected(() => table.Put(entity).Where(x => x.Ssn == x.Name), "Ssn");
        ShouldBeRejected(() => table.Update<EeEntity>().WithKey("pk", "a").Where(x => x.Ssn == x.Name).ToUpdateItemRequest(), "Ssn");
        ShouldBeRejected(() => table.Delete<EeEntity>().WithKey("pk", "a").Where(x => x.Name == x.Ssn).ToDeleteItemRequest(), "Ssn");
        ShouldBeRejected(() => table.ConditionCheck<EeEntity>().WithKey("pk", "a").Where(x => x.Ssn == x.Name), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == x.Name).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.EeEntitys.Query(x => x.Pk == "a", x => x.Ssn == x.Name).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void PropertyToProperty_OnTheEncryptedKeys_IsRejected()
    {
        var table = new EeKeyedTable(_client, "ee-keyed", null);
        ShouldBeRejected(() => table.Query<EeKeyedEntity>().Where(x => x.Pk == x.Sk).ToQueryRequest(), "Pk");
        ShouldBeRejected(() => table.Query<EeKeyedEntity>().Where(x => x.Sk == x.Pk).ToQueryRequest(), "Pk");
    }

    [Fact]
    public void PropertyToProperty_OnTheKeysOnlyRecord_IsRejected()
    {
        ShouldBeRejected(
            () => Table().SsnIndex.Query<EeTable.SsnIndexKeysProjection>(x => x.Ssn == x.Ssn).ToQueryRequest(), "Ssn");
    }

    // ---------------------------------------------------------------- comparison, null

    [Fact]
    public void ComparisonWithNull_IsAllowedOnEitherSideAndForEveryOperand()
    {
        string? none = null;

        FilterAccepted(x => x.Ssn == null).FilterExpression.Should().Be("#attr1 = :p1");
        FilterAccepted(x => null == x.Ssn).FilterExpression.Should().Be(":p1 = #attr1");
        FilterAccepted(x => x.Ssn != null).FilterExpression.Should().Be("#attr1 <> :p1");
        FilterAccepted(x => x.Ssn == none).FilterExpression.Should().Be("#attr1 = :p1");
        FilterAccepted(x => x.Pin == null).FilterExpression.Should().Be("#attr1 = :p1");
        FilterAccepted(x => x.Profile!.TaxId == null).FilterExpression.Should().NotBeNullOrEmpty();
        Table().Query<EeSummary>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == null).ToQueryRequest()
            .FilterExpression.Should().Be("#attr1 = :p1");
    }

    [Fact]
    public void ComparisonWithAStatefulOperand_IsEvaluatedOnceAndCannotSmuggleThePlaintext()
    {
        // The operand returns null on its first call and the plaintext afterwards. The null check must not be
        // followed by a second evaluation that sends the plaintext.
        var calls = 0;
        Func<string?> next = () => ++calls == 1 ? null : Plaintext;
        var request = FilterAccepted(x => x.Ssn == next());
        calls.Should().Be(1);
        request.ExpressionAttributeValues.Values.Should().NotContain(v => v.S == Plaintext);
        calls = 0;
        request = FilterAccepted(x => next() != x.Ssn);
        calls.Should().Be(1);
        request.ExpressionAttributeValues.Values.Should().NotContain(v => v.S == Plaintext);
        calls = 0;
        var summary = Table().Query<EeSummary>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == next()).ToQueryRequest();
        calls.Should().Be(1);
        summary.ExpressionAttributeValues.Values.Should().NotContain(v => v.S == Plaintext);
        // A stateful operand that is not null on its first call is a value and is rejected
        calls = 1;
        FilterRejected(x => x.Ssn == next());
    }
    [Fact]
    public void ComparisonWithNull_IsStillRejectedForRangeOperators()
    {
        string? none = null;
        int? noPin = null;
        FilterRejected(x => x.Pin > noPin, "Pin");
        FilterRejected(x => x.Ssn!.CompareTo(none!) >= 0);
    }

    // ---------------------------------------------------------------- StartsWith, Contains, Between, CompareTo

    [Fact]
    public void StartsWithAndContains_WithANullArgument_AreRejected()
    {
        string? none = null;
        FilterRejected(x => x.Ssn!.StartsWith(none!));
        FilterRejected(x => x.Ssn!.Contains(none!));
        FilterRejected(x => x.Profile!.TaxId!.StartsWith(none!), "Profile.TaxId");
        FilterRejected(x => x.Profile!.TaxId!.Contains(none!), "Profile.TaxId");
        ProjectionFilterRejected(x => x.Ssn!.StartsWith(none!));
        ProjectionFilterRejected(x => x.Ssn!.Contains(none!));
    }

    [Fact]
    public void StartsWithAndContains_WithAnEncryptedPropertyAsTheArgument_AreRejected()
    {
        FilterRejected(x => x.Name!.StartsWith(x.Ssn!));
        FilterRejected(x => x.Name!.Contains(x.Ssn!));
        FilterRejected(x => x.Ssn!.StartsWith(x.Name!));
        FilterRejected(x => x.Ssn!.Contains(x.Name!));
        ProjectionFilterRejected(x => x.Name!.StartsWith(x.Ssn!));
        ProjectionFilterRejected(x => x.Name!.Contains(x.Ssn!));
    }

    [Fact]
    public void Between_WithNullOrPropertyBounds_IsRejected()
    {
        string? none = null;
        FilterRejected(x => x.Ssn!.Between(none!, none!));
        FilterRejected(x => x.Ssn!.Between("1", none!));
        FilterRejected(x => x.Ssn!.Between(x.Name!, "9"));
        FilterRejected(x => x.Name!.Between(x.Ssn!, "z"));
        FilterRejected(x => x.Name!.Between("a", x.Ssn!));
        ProjectionFilterRejected(x => x.Ssn!.Between(none!, none!));
        ProjectionFilterRejected(x => x.Name!.Between("a", x.Ssn!));
    }

    [Fact]
    public void CompareToAndCompareOrdinal_WithAnyArgument_AreRejected()
    {
        string? none = null;
        FilterRejected(x => x.Ssn!.CompareTo(none!) >= 0);
        FilterRejected(x => x.Ssn!.CompareTo(x.Name!) >= 0);
        FilterRejected(x => x.Name!.CompareTo(x.Ssn!) >= 0);
        FilterRejected(x => string.CompareOrdinal(x.Ssn, Plaintext) >= 0);
        FilterRejected(x => string.CompareOrdinal(x.Ssn, none) >= 0);
        FilterRejected(x => string.CompareOrdinal(x.Name, x.Ssn) >= 0);
        ProjectionFilterRejected(x => x.Ssn!.CompareTo(none!) >= 0);
        ProjectionFilterRejected(x => string.CompareOrdinal(x.Name, x.Ssn) >= 0);
    }

    [Fact]
    public void Size_OnAnEncryptedProperty_IsRejected()
    {
        FilterRejected(x => x.Ssn!.Size() > 5);
        ProjectionFilterRejected(x => x.Ssn!.Size() > 5);
    }

    // ---------------------------------------------------------------- bool, conditional, members, methods

    [Fact]
    public void BoolProperty_BareNegatedAndComparedWithALiteral_IsRejected()
    {
        FilterRejected(x => x.Vip, "Vip");
        FilterRejected(x => !x.Vip, "Vip");
        FilterRejected(x => x.Age > 1 && x.Vip, "Vip");
        FilterRejected(x => x.Age > 1 && !x.Vip, "Vip");
        FilterRejected(x => x.Vip == true, "Vip");
        FilterRejected(x => x.Vip != false, "Vip");
    }

    [Fact]
    public void Conditional_TheChosenBranchIsCheckedLikeAnyExpression()
    {
        var useSsn = true;
        var useName = false;
        FilterRejected(x => useSsn ? x.Ssn == Plaintext : x.Name == "n");
        FilterRejected(x => useSsn ? x.Ssn == x.Name : x.Name == "n");
        FilterRejected(x => useName ? x.Name == "n" : x.Ssn!.StartsWith("1"));

        // the branch that is not chosen is never translated
        FilterAccepted(x => useName ? x.Ssn == Plaintext : x.Name == "n").FilterExpression.Should().Be("#attr1 = :p1");
    }

    [Fact]
    public void MembersAndMethodsOfAnEncryptedProperty_AreRejected()
    {
        var error = Record.Exception(() => FilterAccepted(x => x.Ssn!.Length > 3));
        error.Should().BeOfType<UnsupportedExpressionException>();
        error!.Message.Should().Contain("Ssn").And.Contain("[Encrypted]");

        Record.Exception(() => FilterAccepted(x => x.Ssn!.ToUpper() == "A")).Should().BeOfType<UnsupportedExpressionException>();
        Record.Exception(() => FilterAccepted(x => x.Ssn!.Trim().StartsWith("1"))).Should().BeOfType<UnsupportedExpressionException>();
        Record.Exception(() => FilterAccepted(x => x.Pin.GetValueOrDefault() == 3)).Should().BeOfType<UnsupportedExpressionException>();
    }

    // ---------------------------------------------------------------- existence checks stay allowed

    [Fact]
    public void Existence_OnEncryptedPropertiesAndNegation_IsAllowed()
    {
        FilterAccepted(x => x.Ssn.AttributeExists()).FilterExpression.Should().Be("attribute_exists(#attr1)");
        FilterAccepted(x => x.Ssn.AttributeNotExists()).FilterExpression.Should().Be("attribute_not_exists(#attr1)");
        FilterAccepted(x => !x.Ssn.AttributeExists()).FilterExpression.Should().Be("NOT (attribute_exists(#attr1))");
        FilterAccepted(x => x.Vip.AttributeExists()).FilterExpression.Should().Be("attribute_exists(#attr1)");
        FilterAccepted(x => x.Profile!.TaxId.AttributeNotExists()).FilterExpression.Should().NotBeNullOrEmpty();
        FilterAccepted(x => x.Ssn.AttributeExists() && x.Name == "n").FilterExpression.Should().Be("(attribute_exists(#attr1)) AND (#attr2 = :p1)");
        Table().Query<EeSummary>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn.AttributeExists()).ToQueryRequest()
            .FilterExpression.Should().Be("attribute_exists(#attr1)");
    }

    // ---------------------------------------------------------------- #318: existence and null checks stop at the encrypted member
    [Fact]
    public void Existence_BelowAnEncryptedProperty_IsRejected()
    {
        FilterRejected(x => x.Ssn!.Length.AttributeNotExists());
        FilterRejected(x => x.Ssn!.Length.AttributeExists());
        FilterRejected(x => !x.Ssn!.Length.AttributeNotExists());
        FilterRejected(x => x.Age > 1 && x.Ssn!.Length.AttributeNotExists());
        FilterRejected(x => x.Pin!.Value.AttributeNotExists(), "Pin");
        FilterRejected(x => x.Pin!.Value.AttributeExists(), "Pin");
        FilterRejected(x => x.Profile!.TaxId!.Length.AttributeNotExists(), "Profile.TaxId");
        FilterRejected(x => x.Profile!.TaxId!.Length.AttributeExists(), "Profile.TaxId");
        ProjectionFilterRejected(x => x.Ssn!.Length.AttributeNotExists());
        ProjectionFilterRejected(x => x.Ssn!.Length.AttributeExists());
        ProjectionFilterRejected(x => !x.Ssn!.Length.AttributeNotExists());
    }

    [Fact]
    public void Existence_BelowAnEncryptedProperty_NamesTheEncryptedPropertyAndSaysWhereTheChecksApply()
    {
        var error = Record.Exception(() => FilterAccepted(x => x.Ssn!.Length.AttributeNotExists()));
        error.Should().BeOfType<UnsupportedExpressionException>();
        error!.Message.Should().Contain("'Ssn'").And.NotContain("Ssn.Length");
        error.Message.Should().Contain("[Encrypted]");
        error.Message.Should().Contain("the encrypted property itself");
        error.Message.Should().Contain("not on a member or element of it");
    }

    // The lambdas compare a non-nullable int with null on purpose: the expression tree is what is tested
#pragma warning disable CS0472
    [Fact]
    public void NullComparison_BelowAnEncryptedProperty_IsRejected()
    {
        FilterRejected(x => x.Ssn!.Length == null);
        FilterRejected(x => null == x.Ssn!.Length);
        FilterRejected(x => x.Ssn!.Length != null);
        FilterRejected(x => x.Pin!.Value == null, "Pin");
        FilterRejected(x => x.Profile!.TaxId!.Length != null, "Profile.TaxId");
        ProjectionFilterRejected(x => x.Ssn!.Length == null);
        ProjectionFilterRejected(x => null != x.Ssn!.Length);
    }

#pragma warning restore CS0472
    [Fact]
    public void ExistenceAndNull_AtTheEncryptedMember_StayAllowed()
    {
        FilterAccepted(x => x.Ssn.AttributeExists()).FilterExpression.Should().Be("attribute_exists(#attr1)");
        FilterAccepted(x => x.Ssn.AttributeNotExists()).FilterExpression.Should().Be("attribute_not_exists(#attr1)");
        FilterAccepted(x => x.Pin.AttributeNotExists()).FilterExpression.Should().Be("attribute_not_exists(#attr1)");
        FilterAccepted(x => x.Vip.AttributeExists()).FilterExpression.Should().Be("attribute_exists(#attr1)");
        FilterAccepted(x => x.Profile!.TaxId.AttributeExists()).FilterExpression.Should().Be("attribute_exists(#attr1.#attr2)");
        FilterAccepted(x => x.Profile!.TaxId.AttributeNotExists()).FilterExpression.Should().Be("attribute_not_exists(#attr1.#attr2)");
        FilterAccepted(x => x.Ssn == null).FilterExpression.Should().Be("#attr1 = :p1");
        FilterAccepted(x => x.Ssn != null).FilterExpression.Should().Be("#attr1 <> :p1");
        FilterAccepted(x => null != x.Pin).FilterExpression.Should().Be(":p1 <> #attr1");
        FilterAccepted(x => x.Profile!.TaxId == null).FilterExpression.Should().Be("#attr1.#attr2 = :p1");
        FilterAccepted(x => x.Profile!.TaxId != null).FilterExpression.Should().Be("#attr1.#attr2 <> :p1");
        Table().Query<EeSummary>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn.AttributeNotExists()).ToQueryRequest()
            .FilterExpression.Should().Be("attribute_not_exists(#attr1)");
    }

    [Fact]
    public void ExistenceBelowAPlainProperty_IsUnchanged()
    {
        FilterAccepted(x => x.Profile!.City.AttributeExists()).FilterExpression.Should().Be("attribute_exists(#attr1.#attr2)");
        // EeProfile.Ssn shares its name with the encrypted EeEntity.Ssn but is a plain member of the map
        FilterAccepted(x => x.Profile!.Ssn.AttributeNotExists()).FilterExpression.Should().Be("attribute_not_exists(#attr1.#attr2)");
        FilterAccepted(x => x.SsnLookup.AttributeNotExists()).FilterExpression.Should().Be("attribute_not_exists(#attr1)");
        FilterAccepted(x => x.Profile!.City == null).FilterExpression.Should().Be("#attr1.#attr2 = :p1");
    }

    // ---------------------------------------------------------------- hand-built metadata: lists, geo

    private class HandBuilt
    {
        public string Id { get; set; } = string.Empty;
        public List<string> Tags { get; set; } = new();
        public List<string> PlainTags { get; set; } = new();
        public GeoLocation Where { get; set; }
        public GeoLocation PlainWhere { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private static ExpressionContext NewContext() => new(
        new AttributeValueInternal(),
        new AttributeNameInternal(),
        new EntityMetadata
        {
            TableName = "t",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "id", PropertyType = typeof(string), IsPartitionKey = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "Tags", AttributeName = "tags", PropertyType = typeof(List<string>), IsEncrypted = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "PlainTags", AttributeName = "plain_tags", PropertyType = typeof(List<string>), SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "Where", AttributeName = "where", PropertyType = typeof(GeoLocation), IsEncrypted = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "PlainWhere", AttributeName = "plain_where", PropertyType = typeof(GeoLocation), SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "Name", AttributeName = "name", PropertyType = typeof(string), SupportedOperations = null! },
            }
        },
        ExpressionValidationMode.None);

    private static ExpressionTranslator NewTranslator() =>
        new(new FluentDynamoDbOptions().AddGeospatial(Substitute.For<IGeospatialProvider>()));

    private static string Translate(Expression<Func<HandBuilt, bool>> expression) =>
        NewTranslator().Translate(expression, NewContext());

    [Fact]
    public void ListIndexer_OnAnEncryptedList_IsRejectedAndOnAPlainListIsNot()
    {
        ShouldBeRejected(() => Translate(x => x.Tags[0] == Plaintext), "Tags");
        ShouldBeRejected(() => Translate(x => x.Tags[0] == x.Name), "Tags");
        Record.Exception(() => Translate(x => x.Tags[0].StartsWith("a"))).Should().BeOfType<UnsupportedExpressionException>();
        ShouldBeRejected(() => Translate(x => x.Name == x.Tags[1]), "Tags");

        Translate(x => x.PlainTags[0] == "a").Should().Be("#attr0[0] = :p0");
    }

    [Fact]
    public void ExistenceCheck_OnAnEncryptedList_IsAllowed()
    {
        Translate(x => x.Tags.AttributeExists()).Should().Be("attribute_exists(#attr0)");
    }

    [Fact]
    public void Existence_BelowAnEncryptedMember_IsRejectedOnHandBuiltMetadata()
    {
        ShouldBeRejected(() => Translate(x => x.Where.SpatialIndex.AttributeNotExists()), "Where");
        ShouldBeRejected(() => Translate(x => x.Where.SpatialIndex.AttributeExists()), "Where");
        // An element of a list is not a property path for AttributeExists(), the call is rejected on its own
        Record.Exception(() => Translate(x => x.Tags[0].AttributeExists())).Should().BeOfType<UnsupportedExpressionException>();
        Record.Exception(() => Translate(x => x.Tags[0].AttributeNotExists())).Should().BeOfType<UnsupportedExpressionException>();
        Translate(x => x.PlainWhere.SpatialIndex.AttributeNotExists()).Should().StartWith("attribute_not_exists(#attr0");
        Translate(x => x.Tags.AttributeNotExists()).Should().Be("attribute_not_exists(#attr0)");
        Translate(x => x.Where.AttributeNotExists()).Should().Be("attribute_not_exists(#attr0)");
    }

    [Fact]
    public void NullComparison_BelowAnEncryptedMember_IsRejectedOnHandBuiltMetadata()
    {
        ShouldBeRejected(() => Translate(x => x.Where.SpatialIndex == null), "Where");
        ShouldBeRejected(() => Translate(x => null != x.Where.SpatialIndex), "Where");
        ShouldBeRejected(() => Translate(x => x.Tags[0] == null), "Tags");
        ShouldBeRejected(() => Translate(x => null != x.Tags[0]), "Tags");
        Translate(x => x.PlainWhere.SpatialIndex == null).Should().Be("#attr0 = :p0");
        Translate(x => x.Tags == null).Should().Be("#attr0 = :p0");
    }

    [Fact]
    public void Geo_ValueAndPropertyComparisons_AreRejectedAndNullIsAllowed()
    {
        ShouldBeRejected(() => Translate(x => x.Where.SpatialIndex == "abc"), "Where");
        ShouldBeRejected(() => Translate(x => "abc" == x.Where.SpatialIndex), "Where");
        ShouldBeRejected(() => Translate(x => x.Where.SpatialIndex != x.Name), "Where");
        ShouldBeRejected(() => Translate(x => x.Name == x.Where.SpatialIndex), "Where");

        Translate(x => x.PlainWhere.SpatialIndex == "abc").Should().Be("#attr0 = :p0");
        ShouldBeRejected(() => Translate(x => x.Where.SpatialIndex == null), "Where");
        Translate(x => x.Where.AttributeExists()).Should().Be("attribute_exists(#attr0)");
    }

    // ---------------------------------------------------------------- the rejection never reaches the request

    [Fact]
    public void Rejection_HappensBeforeAnyRequestIsBuilt()
    {
        var table = Table();
        var builder = table.Query<EeEntity>().Where(x => x.Pk == "a");

        Record.Exception(() => builder.WithFilter(x => x.Ssn == x.Name)).Should().BeOfType<UnsupportedExpressionException>();
        _client.ReceivedCalls().Should().BeEmpty();
    }
}
