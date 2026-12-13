using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;
namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStrict;

/// <summary>
/// GitHub issue #330, PR 4: the paths that <c>Strict</c> does not check yet. The documentation lists them, and these tests pin each
/// one: the value with the wrong <c>Kind</c> is accepted and written exactly as in <c>Lenient</c>. The change that gives <c>Strict</c>
/// its effect on condition and update values, and the change for key components, edit the tests of the paths they cover, so the
/// documentation and the code cannot drift apart.
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
public class StrictUnprotectedPathsTests
{
    private static readonly IAmazonDynamoDB Client = Substitute.For<IAmazonDynamoDB>();
    private static readonly DateTime Local = new(2025, 3, 4, 9, 30, 0, DateTimeKind.Local);
    private static readonly DateTime Unspecified = new(2025, 3, 4, 9, 30, 0, DateTimeKind.Unspecified);

    [Fact]
    public void ALambdaConditionValue_OfAnotherKind_IsNotCheckedYet()
    {
        var table = new StrictKindsTable(Client, "t");
        var request = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue >= Local).ToQueryRequest();
        request.FilterExpression.Should().NotBeNullOrEmpty();
        var lenient = new LenientKindsTable(Client, "t").LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue >= Local).ToQueryRequest();
        request.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal(lenient.ExpressionAttributeValues.Values.Select(v => v.S));
    }

    [Fact]
    public void ALambdaUpdateValue_OfAnotherKind_IsNotCheckedYet()
    {
        var table = new StrictKindsTable(Client, "t");
        var request = table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = Local, WallValue = Unspecified }).ToUpdateItemRequest();
        request.UpdateExpression.Should().NotBeNullOrEmpty();
        var lenient = new LenientKindsTable(Client, "t").LenientKindss.Update("p").Set(x => new LenientKindsUpdateModel { UtcValue = Local, WallValue = Unspecified }).ToUpdateItemRequest();
        request.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal(lenient.ExpressionAttributeValues.Values.Select(v => v.S));
    }

    [Fact]
    public void AWholeCollectionAssignedInAnUpdate_OfAnotherKind_IsNotCheckedYet()
    {
        var table = new StrictKindsTable(Client, "t");
        var dates = new List<DateTime> { Local, Unspecified };
        var meta = new Dictionary<string, DateTime> { ["k"] = Local };
        var request = table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { Dates = dates, Meta = meta }).ToUpdateItemRequest();
        request.UpdateExpression.Should().NotBeNullOrEmpty();
    }


    [Fact]
    public void BetweenIfNotExistsAndListOperations_OfAnotherKind_AreNotCheckedYet()
    {
        var table = new StrictKindsTable(Client, "t");
        table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.UtcValue.Between(Local, Unspecified)).ToQueryRequest()
            .FilterExpression.Should().NotBeNullOrEmpty();
        table.StrictKindss.Update("p").Set(x => new StrictKindsUpdateModel { UtcValue = x.UtcValue.IfNotExists(Local) }).ToUpdateItemRequest()
            .UpdateExpression.Should().NotBeNullOrEmpty();
        table.StrictKindss.Update("p").Set(x => x.Dates.Append(Local)).ToUpdateItemRequest()
            .UpdateExpression.Should().NotBeNullOrEmpty();
        table.StrictKindss.Update("p").Set(x => x.Dates.SetAt(0, Unspecified)).ToUpdateItemRequest()
            .UpdateExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void AnUpdateIntoANestedMap_OfAnotherKind_IsNotCheckedYet()
    {
        var table = new StrictParentTable(Client, "t");
        table.StrictParents.Update("p").Set(x => new StrictParentUpdateModel { Inner = new StrictInnerUpdateModel { Moment = Local } }).ToUpdateItemRequest()
            .UpdateExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void AKeyComponent_OfAnotherKind_IsNotCheckedYet()
    {
        var key = StrictKeyed.Keys.Pk(Local, "m");
        key.Should().StartWith("2025-03-04").And.EndWith("#m");
        var item = StrictKeyed.ToDynamoDb(new StrictKeyed { Day = Local, Marker = "m", Note = "n" });
        item["pk"].S.Should().Be(key, "the key text of a Local value is its clock and a literal Z, as in Lenient");
        var table = new StrictKeyedTable(Client, "t");
        table.StrictKeyeds.Get(Local, "m").Should().NotBeNull();
    }
}
