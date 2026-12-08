using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Geospatial.GeoHash;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// #251: a filter, condition or key expression that compares an <c>[Encrypted]</c> property to a value
/// is rejected with <see cref="UnsupportedExpressionException"/>. The stored attribute is ciphertext that differs on
/// every write, so the comparison could never match, and the plaintext value would be sent to DynamoDB.
/// Existence checks send no value and keep working. Entities, projections and the KeysOnly record are generated
/// by the real source generator (see <c>EncryptedExpressionTestEntities.cs</c>).
/// </summary>
public class EncryptedPropertyExpressionTests
{
    private const string Plaintext = "123-45-6789";

    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    private EeTable Table(FluentDynamoDbOptions? options = null) => new(_client, "ee", options);

    private static void ShouldBeRejected(Action build, string propertyName)
    {
        var error = Record.Exception(build);
        error.Should().BeOfType<UnsupportedExpressionException>();
        error!.Message.Should().Contain($"'{propertyName}'");
        error.Message.Should().Contain("[Encrypted]");
        error.Message.Should().Contain("cannot be compared");
        error.Message.Should().NotContain(Plaintext, "the plaintext value must not be echoed in the message");
    }

    // ---------------------------------------------------------------- filter on a query, entity

    [Fact]
    public void Filter_Equality_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == Plaintext).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_EqualityWithCapturedVariable_IsRejected()
    {
        var table = Table();
        var ssn = Plaintext;
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == ssn).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_ValueOnTheLeft_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => Plaintext == x.Ssn).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_ValueBuiltByAnyExpression_IsRejected()
    {
        // A value that is not a constant, a captured variable or a call (a conditional, a concatenation)
        // takes another path through the translator. It must be rejected like the others.
        var table = Table();
        var usePrimary = true;
        var primary = Plaintext;
        var fallback = "987-65-4321";
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == (usePrimary ? primary : fallback)).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => (usePrimary ? primary : fallback) == x.Ssn).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == "123-" + "45-6789").ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn.StartsWith(usePrimary ? primary : fallback)).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn.Contains(usePrimary ? primary : fallback)).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.Between(usePrimary ? primary : fallback, "999-99-9999")).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn.CompareTo(usePrimary ? primary : fallback) >= 0).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Put(new EeEntity { Pk = "a" }).Where(x => x.Ssn == (usePrimary ? primary : fallback)).ToPutItemRequest(), "Ssn");
    }

    [Fact]
    public void Filter_ValueBuiltByAnyExpression_NullIsNotRejectedAndNonEncryptedIsUnchanged()
    {
        var table = Table();
        var usePrimary = true;
        string? none = null;
        var request = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == (usePrimary ? none : none)).ToQueryRequest();
        request.ExpressionAttributeValues.Values.Should().NotContain(v => v.S == Plaintext);

        var lookup = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Name == (usePrimary ? "x" : "y")).ToQueryRequest();
        lookup.FilterExpression.Should().NotBeNullOrEmpty();
        lookup.ExpressionAttributeValues.Values.Should().Contain(v => v.S == "x");
    }

    [Fact]
    public void Filter_NotEqualAndRangeOperators_AreRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn != Plaintext).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Pin > 5).ToQueryRequest(), "Pin");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Pin <= 5).ToQueryRequest(), "Pin");
    }

    [Fact]
    public void Filter_NullableNumericProperty_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Pin == 1234).ToQueryRequest(), "Pin");
    }

    [Fact]
    public void Filter_CompareTo_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.CompareTo(Plaintext) >= 0).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_Between_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.Between("1", "9")).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_StartsWith_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.StartsWith("123")).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_Contains_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.Contains("45")).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_Size_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn.Size() > 3).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_BareBooleanProperty_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Vip).ToQueryRequest(), "Vip");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => !x.Vip).ToQueryRequest(), "Vip");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Age > 1 && x.Vip).ToQueryRequest(), "Vip");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Vip == true).ToQueryRequest(), "Vip");
    }

    [Fact]
    public void Filter_EncryptedComparisonInsideACompoundExpression_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Name == "n" && x.Ssn == Plaintext).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Name == "n" || x.Ssn == Plaintext).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => !(x.Ssn == Plaintext)).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_ConditionalFilterPatternOnEncryptedProperty_IsRejectedWhenTheClauseApplies()
    {
        var table = Table();
        string? ssn = Plaintext;
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => string.IsNullOrEmpty(ssn) || x.Ssn == ssn).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Filter_ConditionalFilterPatternOnEncryptedProperty_BuildsNothingWhenTheClauseIsSkipped()
    {
        var table = Table();
        string? ssn = null;

        var request = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => string.IsNullOrEmpty(ssn) || x.Ssn == ssn).ToQueryRequest();

        request.FilterExpression.Should().BeNullOrEmpty("a skipped clause compares nothing and sends no value");
    }

    [Fact]
    public void Query_FilterOverload_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.EeEntitys.Query(x => x.Pk == "a", x => x.Ssn == Plaintext).ToQueryRequest(), "Ssn");
    }

    // ---------------------------------------------------------------- non-encrypted properties are unchanged

    [Fact]
    public void Filter_NonEncryptedProperty_IsUnchanged()
    {
        var table = Table();

        var request = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Name == "n" && x.Age > 3 && x.Name!.StartsWith("n")).ToQueryRequest();

        request.FilterExpression.Should().Be("((#attr1 = :p1) AND (#attr2 > :p2)) AND (begins_with(#attr3, :p3))");
        request.ExpressionAttributeValues[":p1"].S.Should().Be("n");
    }

    [Fact]
    public void Filter_NestedPropertyWithTheNameOfAnEncryptedParentProperty_IsNotRejected()
    {
        var table = Table();

        var request = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Profile!.Ssn == "plain").ToQueryRequest();

        request.FilterExpression.Should().NotBeNullOrEmpty();
        request.ExpressionAttributeValues.Values.Should().Contain(v => v.S == "plain");
    }

    // ---------------------------------------------------------------- existence checks and null

    [Fact]
    public void Filter_AttributeExistsAndNotExists_KeepWorkingOnEncryptedProperties()
    {
        var table = Table();

        var request = table.Query<EeEntity>().Where(x => x.Pk == "a")
            .WithFilter(x => x.Ssn.AttributeExists() && x.Pin.AttributeNotExists())
            .ToQueryRequest();

        request.FilterExpression.Should().Be("(attribute_exists(#attr1)) AND (attribute_not_exists(#attr2))");
        request.ExpressionAttributeNames["#attr1"].Should().Be("ssn");
        request.ExpressionAttributeNames["#attr2"].Should().Be("pin");
        request.ExpressionAttributeValues.Keys.Should().NotContain(k => k != ":p0", "an existence check sends no value");
    }

    [Fact]
    public void Filter_ComparisonWithNull_SendsNoPlaintextAndIsNotRejected()
    {
        var table = Table();

        var isNull = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == null).ToQueryRequest();
        var notNull = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn != null).ToQueryRequest();

        isNull.FilterExpression.Should().Be("#attr1 = :p1");
        isNull.ExpressionAttributeValues[":p1"].NULL.Should().BeTrue();
        notNull.FilterExpression.Should().Be("#attr1 <> :p1");
        notNull.ExpressionAttributeValues[":p1"].NULL.Should().BeTrue();
    }

    // ---------------------------------------------------------------- the documented workaround: a separate non-encrypted lookup attribute

    [Fact]
    public void LookupAttribute_NextToTheEncryptedProperty_CanBeFilteredOn()
    {
        var table = Table();
        var lookup = "9F2C";

        var byFilter = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.SsnLookup == lookup).ToQueryRequest();

        byFilter.FilterExpression.Should().Be("#attr1 = :p1");
        byFilter.ExpressionAttributeNames["#attr1"].Should().Be("ssn_lookup");
        byFilter.ExpressionAttributeValues[":p1"].S.Should().Be(lookup);
    }

    // ---------------------------------------------------------------- scan

    [Fact]
    public void Scan_Filter_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Scan<EeEntity>().WithFilter(x => x.Ssn == Plaintext).ToScanRequest(), "Ssn");
    }

    [Fact]
    public void Scan_Filter_NonEncryptedAndExistence_Work()
    {
        var table = Table();

        var request = table.Scan<EeEntity>().WithFilter(x => x.Name == "n" && x.Ssn.AttributeExists()).ToScanRequest();

        request.FilterExpression.Should().Be("(#attr0 = :p0) AND (attribute_exists(#attr1))");
    }

    // ---------------------------------------------------------------- conditions on writes

    [Fact]
    public void PutCondition_IsRejected()
    {
        var table = Table();
        var entity = new EeEntity { Pk = "a", Sk = "b" };
        ShouldBeRejected(() => table.Put(entity).Where(x => x.Ssn == Plaintext), "Ssn");
    }

    [Fact]
    public void PutCondition_ExistenceCheckOnEncryptedProperty_Works()
    {
        var table = Table();
        var entity = new EeEntity { Pk = "a", Sk = "b" };

        // The entity is encrypted, so the request itself is built asynchronously: only the condition is under test here.
        var error = Record.Exception(() => table.Put(entity).Where(x => x.Ssn.AttributeNotExists()));

        error.Should().BeNull();
    }

    [Fact]
    public void UpdateCondition_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(
            () => table.Update<EeEntity>().WithKey("pk", "a").Where(x => x.Ssn == Plaintext).ToUpdateItemRequest(),
            "Ssn");
    }

    [Fact]
    public void DeleteCondition_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(
            () => table.Delete<EeEntity>().WithKey("pk", "a").Where(x => x.Pin == 5).ToDeleteItemRequest(),
            "Pin");
    }

    [Fact]
    public void TransactionConditionCheck_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(
            () => table.ConditionCheck<EeEntity>().WithKey("pk", "a").Where(x => x.Ssn == Plaintext),
            "Ssn");
    }

    [Fact]
    public void TransactionConditionCheck_ExistenceCheck_Works()
    {
        var table = Table();

        var builder = table.ConditionCheck<EeEntity>().WithKey("pk", "a").Where(x => x.Ssn.AttributeExists());

        builder.Should().NotBeNull();
    }

    [Fact]
    public void TransactionWrite_PutAndDeleteConditions_AreRejected()
    {
        var table = Table();
        var entity = new EeEntity { Pk = "a", Sk = "b" };

        ShouldBeRejected(
            () => DynamoDbTransactions.Write.Add(table.Put(entity).Where(x => x.Ssn == Plaintext)),
            "Ssn");
        ShouldBeRejected(
            () => DynamoDbTransactions.Write.Add(table.Delete<EeEntity>().WithKey("pk", "a").Where(x => x.Ssn == Plaintext)),
            "Ssn");
    }

    // ---------------------------------------------------------------- #318: existence below an encrypted member, every builder context
    [Fact]
    public void ExistenceBelowAnEncryptedProperty_IsRejectedInEveryBuilderContext()
    {
        var table = Table();
        var entity = new EeEntity { Pk = "a", Sk = "b" };
        ShouldBeRejected(() => table.Scan<EeEntity>().WithFilter(x => x.Ssn!.Length.AttributeNotExists()).ToScanRequest(), "Ssn");
        ShouldBeRejected(() => table.Put(entity).Where(x => x.Ssn!.Length.AttributeNotExists()), "Ssn");
        ShouldBeRejected(() => table.Put(entity).Where(x => x.Profile!.TaxId!.Length.AttributeNotExists()), "Profile.TaxId");
        ShouldBeRejected(() => table.Update<EeEntity>().WithKey("pk", "a").Where(x => x.Ssn!.Length.AttributeNotExists()).ToUpdateItemRequest(), "Ssn");
        ShouldBeRejected(() => table.Delete<EeEntity>().WithKey("pk", "a").Where(x => x.Pin!.Value.AttributeExists()).ToDeleteItemRequest(), "Pin");
        ShouldBeRejected(() => table.ConditionCheck<EeEntity>().WithKey("pk", "a").Where(x => x.Ssn!.Length.AttributeNotExists()), "Ssn");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.Length.AttributeExists()).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.EeEntitys.Query(x => x.Pk == "a", x => x.Ssn!.Length.AttributeNotExists()).ToQueryRequest(), "Ssn");
#pragma warning disable CS0472 // an int is compared with null on purpose: the expression tree is what is tested
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.Length == null).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Put(entity).Where(x => x.Pin!.Value == null), "Pin");
#pragma warning restore CS0472
        ShouldBeRejected(() => table.Query<EeSummary>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.Length.AttributeNotExists()).ToQueryRequest(), "Ssn");
        ShouldBeRejected(
            () => DynamoDbTransactions.Write.Add(table.Put(entity).Where(x => x.Ssn!.Length.AttributeNotExists())), "Ssn");
        _client.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public void ExistenceBelowAnEncryptedKey_IsRejectedInAKeyCondition()
    {
        var table = new EeKeyedTable(_client, "ee-keyed", options: null);
        ShouldBeRejected(() => table.Query<EeKeyedEntity>().Where(x => x.Pk.Length.AttributeNotExists()).ToQueryRequest(), "Pk");
        ShouldBeRejected(() => table.EeKeyedEntitys.Query(x => x.Pk.Length.AttributeExists()).ToQueryRequest(), "Pk");
        _client.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public void RejectedExistenceBelowAnEncryptedProperty_LeavesNothingInAReusedBuilder()
    {
        var table = Table();
        var query = table.Query<EeEntity>().Where(x => x.Pk == "a");
        Record.Exception(() => query.WithFilter(x => x.Name == "first" && x.Ssn!.Length.AttributeNotExists()))
            .Should().BeOfType<UnsupportedExpressionException>();
        var request = query.WithFilter(x => x.Age > 30).ToQueryRequest();
        request.ExpressionAttributeValues.Values.Should().NotContain(v => v.S == "first");
        request.FilterExpression.Should().NotContain("ssn");
    }

    // ---------------------------------------------------------------- key conditions

    [Fact]
    public void KeyCondition_OnEncryptedPartitionKey_IsRejected()
    {
        var table = new EeKeyedTable(_client, "ee-keyed", options: null);
        ShouldBeRejected(() => table.Query<EeKeyedEntity>().Where(x => x.Pk == Plaintext).ToQueryRequest(), "Pk");
        ShouldBeRejected(() => table.EeKeyedEntitys.Query(x => x.Pk == Plaintext && x.Sk.StartsWith("s")).ToQueryRequest(), "Pk");
    }

    [Fact]
    public void KeyCondition_OnTheNonEncryptedSortKeyOfThatEntity_StillWorksWhenThePartitionKeyIsBuiltByHand()
    {
        var table = new EeKeyedTable(_client, "ee-keyed", options: null);

        var request = table.Query<EeKeyedEntity>().SetConditionExpression("pk = :pk").WithValue(":pk", "cipher").WithFilter(x => x.Sk == "s").ToQueryRequest();

        request.KeyConditionExpression.Should().Be("pk = :pk");
        request.FilterExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void KeyCondition_ExistenceCheckOnEncryptedKey_IsNotRejected()
    {
        var table = new EeKeyedTable(_client, "ee-keyed", options: null);

        var request = table.Query<EeKeyedEntity>().Where(x => x.Pk.AttributeExists()).ToQueryRequest();

        request.KeyConditionExpression.Should().Be("attribute_exists(#attr0)");
    }

    // ---------------------------------------------------------------- nested maps

    [Fact]
    public void Filter_NestedEncryptedMember_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Profile!.TaxId == "T-1").ToQueryRequest(), "Profile.TaxId");
        ShouldBeRejected(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Profile!.TaxId!.StartsWith("T")).ToQueryRequest(), "Profile.TaxId");
    }

    [Fact]
    public void Filter_NestedEncryptedMember_ExistenceCheckAndNonEncryptedSiblingWork()
    {
        var table = Table();

        var request = table.Query<EeEntity>().Where(x => x.Pk == "a")
            .WithFilter(x => x.Profile!.TaxId.AttributeExists() && x.Profile!.City == "Oslo")
            .ToQueryRequest();

        request.FilterExpression.Should().Be("(attribute_exists(#attr1.#attr2)) AND (#attr1.#attr3 = :p1)");
        request.ExpressionAttributeValues[":p1"].S.Should().Be("Oslo");
    }

    [Fact]
    public void PutCondition_NestedEncryptedMember_IsRejected()
    {
        var table = Table();
        var entity = new EeEntity { Pk = "a", Sk = "b" };
        ShouldBeRejected(() => table.Put(entity).Where(x => x.Profile!.TaxId == "T-1"), "Profile.TaxId");
    }

    // ---------------------------------------------------------------- projections

    [Fact]
    public void Projection_Filter_IsRejectedLikeOnTheEntity()
    {
        var table = Table();
        ShouldBeRejected(() => table.Query<EeSummary>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == Plaintext).ToQueryRequest(), "Ssn");
        ShouldBeRejected(() => table.Query<EeSummary>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn!.StartsWith("1")).ToQueryRequest(), "Ssn");
    }

    [Fact]
    public void Projection_NonEncryptedPropertyAndExistenceCheck_Work()
    {
        var table = Table();

        var request = table.Query<EeSummary>().Where(x => x.Pk == "a")
            .WithFilter(x => x.Name == "n" && x.Ssn.AttributeExists())
            .ToQueryRequest();

        request.FilterExpression.Should().Be("(#attr1 = :p1) AND (attribute_exists(#attr2))");
    }

    [Fact]
    public void Projection_TerminalWithEntityBuilder_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(
            () => table.EeEntitys.Query(x => x.Pk == "a").WithFilter(x => x.Ssn == Plaintext).ToQueryRequest(),
            "Ssn");
    }

    [Fact]
    public void ProjectionTypedIndexQuery_OnEncryptedKeysOnlyRecord_IsRejected()
    {
        var table = Table();
        ShouldBeRejected(
            () => table.SsnIndex.Query<EeTable.SsnIndexKeysProjection>(x => x.Ssn == Plaintext).ToQueryRequest(),
            "Ssn");
        ShouldBeRejected(
            () => table.SsnIndex.Query<EeTable.SsnIndexKeysProjection>().Where(x => x.Ssn == Plaintext).ToQueryRequest(),
            "Ssn");
    }

    [Fact]
    public void KeysOnlyRecord_NonEncryptedKeyProperty_Works()
    {
        var table = Table();

        var request = table.SsnIndex.Query<EeTable.SsnIndexKeysProjection>(x => x.Ssn.AttributeExists()).ToQueryRequest();

        request.IndexName.Should().Be("ssn-index");
    }

    // ---------------------------------------------------------------- translator level

    [Fact]
    public void Translator_HandBuiltMetadata_EncryptedFlagDecides()
    {
        var metadata = new EntityMetadata
        {
            TableName = "t",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "id", PropertyType = typeof(string), IsPartitionKey = true, IsEncrypted = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "Secret", AttributeName = "secret", PropertyType = typeof(string), IsEncrypted = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "Plain", AttributeName = "plain", PropertyType = typeof(string), SupportedOperations = null! },
            }
        };
        var translator = new ExpressionTranslator();
        ExpressionContext NewContext(ExpressionValidationMode mode) => new(
            new AttributeValueInternal(), new AttributeNameInternal(), metadata, mode);

        ShouldBeRejected(
            () => translator.Translate<HandBuilt>(x => x.Id == Plaintext, NewContext(ExpressionValidationMode.KeysOnly)), "Id");
        ShouldBeRejected(
            () => translator.Translate<HandBuilt>(x => x.Secret == Plaintext, NewContext(ExpressionValidationMode.None)), "Secret");
        translator.Translate<HandBuilt>(x => x.Plain == "v", NewContext(ExpressionValidationMode.None)).Should().Be("#attr0 = :p0");
        translator.Translate<HandBuilt>(x => x.Secret.AttributeExists(), NewContext(ExpressionValidationMode.None)).Should().Be("attribute_exists(#attr0)");
    }

    private class HandBuilt
    {
        public string Id { get; set; } = string.Empty;
        public string Secret { get; set; } = string.Empty;
        public string Plain { get; set; } = string.Empty;
    }

    [Fact]
    public void Translator_EncryptedGeoLocation_WithinDistanceAndBoundingBox_AreRejected()
    {
        var metadata = new EntityMetadata
        {
            TableName = "t",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Where", AttributeName = "where", PropertyType = typeof(GeoLocation), IsEncrypted = true, SupportedOperations = null! },
            }
        };
        var translator = new ExpressionTranslator(new FluentDynamoDbOptions().AddGeospatial(Substitute.For<IGeospatialProvider>()));
        ExpressionContext NewContext() => new(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
        var center = new GeoLocation(59.9, 10.7);
        var corner = new GeoLocation(60.0, 10.8);

        ShouldBeRejected(() => translator.Translate<HandBuiltGeo>(x => x.Where.WithinDistanceMeters(center, 500), NewContext()), "Where");
        ShouldBeRejected(() => translator.Translate<HandBuiltGeo>(x => x.Where.WithinBoundingBox(center, corner), NewContext()), "Where");
    }

    private class HandBuiltGeo
    {
        public GeoLocation Where { get; set; }
    }

    // ---------------------------------------------------------------- the rejection happens before any logging of the value

    [Fact]
    public void Rejection_DoesNotLogTheValue()
    {
        var logger = Substitute.For<IDynamoDbLogger>();
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        var table = Table(new FluentDynamoDbOptions().WithLogger(logger));

        Record.Exception(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => x.Ssn == Plaintext).ToQueryRequest())
            .Should().BeOfType<UnsupportedExpressionException>();

        logger.DidNotReceive().LogDebug(
            LogEventIds.ExpressionTranslation,
            Arg.Any<string>(),
            Arg.Any<string>(),
            Plaintext,
            Arg.Any<string>());
    }

    // ---------------------------------------------------------------- a rejected expression leaves nothing in a reused builder
    [Fact]
    public void RejectedFilter_ValueOnTheLeft_LeavesNoPlaintextInAReusedQueryBuilder()
    {
        var table = Table();
        var query = table.Query<EeEntity>().Where(x => x.Pk == "a");
        Record.Exception(() => query.WithFilter(x => Plaintext == x.Ssn)).Should().BeOfType<UnsupportedExpressionException>();
        Record.Exception(() => query.WithFilter(x => x.Name == "first" && Plaintext == x.Ssn)).Should().BeOfType<UnsupportedExpressionException>();
        Record.Exception(() => query.WithFilter(x => x.Name == "first" && x.Ssn.StartsWith(Plaintext))).Should().BeOfType<UnsupportedExpressionException>();
        var request = query.WithFilter(x => x.Age > 30).ToQueryRequest();
        request.ExpressionAttributeValues.Values.Should().NotContain(v => v.S == Plaintext || v.S == "first");
        request.ExpressionAttributeValues.Values.Should().OnlyContain(v => v.S == "a" || v.N == "30");
        request.FilterExpression.Should().NotContain("ssn");
    }
    [Fact]
    public void RejectedCondition_ValueOnTheLeft_LeavesNoPlaintextInAReusedUpdateBuilder()
    {
        var table = Table();
        var update = table.Update<EeEntity>().WithKey("pk", "a");
        Record.Exception(() => update.Where(x => Plaintext == x.Ssn)).Should().BeOfType<UnsupportedExpressionException>();
        var request = update.Where(x => x.Age > 30).ToUpdateItemRequest();
        request.ExpressionAttributeValues.Values.Should().NotContain(v => v.S == Plaintext);
        request.ExpressionAttributeValues.Values.Should().OnlyContain(v => v.N == "30");
    }
    [Fact]
    public void RejectedFilter_ValueOnTheLeft_IsNotLoggedWithItsValue()
    {
        var logger = Substitute.For<IDynamoDbLogger>();
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        var table = Table(new FluentDynamoDbOptions().WithLogger(logger));
        Record.Exception(() => table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter(x => Plaintext == x.Ssn).ToQueryRequest())
            .Should().BeOfType<UnsupportedExpressionException>();
        logger.DidNotReceive().LogDebug(
            LogEventIds.ExpressionTranslation,
            Arg.Any<string>(),
            Arg.Any<string>(),
            Plaintext,
            Arg.Any<string>());
    }
    // ---------------------------------------------------------------- limits that are documented, not enforced

    [Fact]
    public void FormatStringAndManualValues_AreNotCheckedBecauseTheyDoNotKnowTheirProperty()
    {
        var table = Table();

        var format = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter("#s = {0}", Plaintext).WithAttribute("#s", "ssn").ToQueryRequest();
        var manual = table.Query<EeEntity>().Where(x => x.Pk == "a").WithFilter("#s = :s").WithAttribute("#s", "ssn").WithValue(":s", Plaintext).ToQueryRequest();

        format.ExpressionAttributeValues.Values.Should().Contain(v => v.S == Plaintext);
        manual.ExpressionAttributeValues.Values.Should().Contain(v => v.S == Plaintext);
    }
}
