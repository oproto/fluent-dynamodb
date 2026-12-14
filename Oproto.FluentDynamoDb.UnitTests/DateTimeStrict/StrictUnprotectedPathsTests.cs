using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;
namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStrict;

/// <summary>
/// GitHub issue #330: the paths that <c>Strict</c> does not check. The documentation lists them, and these tests pin each one: the
/// value with the wrong <c>Kind</c> is accepted and written exactly as in <c>Lenient</c>. Lambda conditions, filters, key conditions
/// and top-level update values are checked since PR 5 (<c>StrictTranslatorTests</c>); what is left here is an assignment into a nested
/// map in an update (decision D12) and the components of a key, which the change for key components covers. A change of either edits
/// these tests, so the documentation and the code cannot drift apart.
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
public class StrictUnprotectedPathsTests
{
    private static readonly IAmazonDynamoDB Client = Substitute.For<IAmazonDynamoDB>();
    private static readonly DateTime Local = new(2025, 3, 4, 9, 30, 0, DateTimeKind.Local);
    private static readonly DateTime Unspecified = new(2025, 3, 4, 9, 30, 0, DateTimeKind.Unspecified);

    [Fact]
    public void AnUpdateIntoANestedMap_OfAnotherKind_IsNotCheckedYet()
    {
        var table = new StrictParentTable(Client, "t");
        // The nested type is Strict itself, and the value is Local where Utc is declared: no metadata of the type that the nested path belongs to
        // reaches the update translator (decision D12, b1), so the assignment is written, converted as in Lenient (#382)
        var request = table.StrictParents.Update("p").Set(x => new StrictParentUpdateModel { Inner = new StrictInnerUpdateModel { Moment = Local } }).ToUpdateItemRequest();
        request.UpdateExpression.Should().NotBeNullOrEmpty();
        request.ExpressionAttributeValues.Values.Should().Contain(v => v.S != null && v.S.EndsWith("Z"));
    }

    [Fact]
    public void AConditionOnOneElementOfAList_OfAnotherKind_IsNotChecked()
    {
        // x.Dates[0] is a path through a list index: no metadata describes it, so the value is written as in Lenient (one element is not converted)
        var table = new StrictKindsTable(Client, "t");
        var strict = table.StrictKindss.Query(x => x.Pk == "p").WithFilter(x => x.Dates[0] == Local).ToQueryRequest();
        var lenient = new LenientKindsTable(Client, "t").LenientKindss.Query(x => x.Pk == "p").WithFilter(x => x.Dates[0] == Local).ToQueryRequest();
        strict.FilterExpression.Should().Be(lenient.FilterExpression);
        strict.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal(lenient.ExpressionAttributeValues.Values.Select(v => v.S));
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
