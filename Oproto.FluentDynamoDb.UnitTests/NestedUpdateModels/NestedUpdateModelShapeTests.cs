using System.Text.RegularExpressions;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.UnitTests.NestedUpdateModels;

/// <summary>
/// GitHub issue #452: in <c>Update().Set(x =&gt; new Model { ... })</c> a nested update model becomes nested paths only when it is
/// an inline <c>new</c> expression. A generated update model that comes from anywhere else (a variable, a field, a property of
/// another object, a method result) was written with <c>ToString()</c>, the type name, as an <c>S</c> attribute. It now throws
/// <see cref="UnsupportedExpressionException"/> when <c>Set()</c> translates the lambda. A captured <c>null</c> stays NULL.
/// </summary>
[Trait("Category", "Unit")]
public class NestedUpdateModelShapeTests
{
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private readonly NmCompTable _table;
    private static readonly NmAddrUpdateModel StaticModel = new() { City = "Static" };
    private sealed class Holder
    {
        public NmAddrUpdateModel? Model { get; set; }
        public NmAddrUpdateModel? Field;
    }
    public NestedUpdateModelShapeTests()
    {
        _table = new NmCompTable(_client, "companies");
    }
    private static NmAddrUpdateModel Build(string city) => new() { City = city };
    // The update expression with the attribute names resolved and the values written in place: "SET dba = S(x), mailingAddress.city = S(Dover)".
    private static string Describe(UpdateItemRequest request)
    {
        var text = request.UpdateExpression;
        foreach (var name in request.ExpressionAttributeNames.OrderByDescending(n => n.Key.Length))
        {
            text = text.Replace(name.Key, name.Value);
        }
        return Regex.Replace(text, @":p\d+", m => Show(request.ExpressionAttributeValues[m.Value]));
    }
    private static string Show(AttributeValue value) =>
        value.NULL == true ? "NULL" : value.S != null ? $"S({value.S})" : "?";

    // ---- shapes that translate: nested paths ---------------------------------------------------------------------------------

    [Fact]
    public void InlineNestedModel_WritesNestedPaths()
    {
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { Dba = "Smoke", MailingAddress = new NmAddrUpdateModel { Street1 = "1 Main St", City = "Dover" } })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET dba = S(Smoke), mailingAddress.street1 = S(1 Main St), mailingAddress.city = S(Dover)");
    }

    [Fact]
    public void InlineNestedModelInsideInlineNestedModel_WritesMultiLevelPaths()
    {
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { MailingAddress = new NmAddrUpdateModel { City = "Dover", Country = new NmCountryUpdateModel { Code = "US" } } })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET mailingAddress.city = S(Dover), mailingAddress.country.code = S(US)");
    }

    [Fact]
    public void ConditionalWithInlineModel_WhenTheFlagIsTrue_WritesNestedPaths()
    {
        var flag = true;
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel
            {
                Dba = "Smoke",
                MailingAddress = flag ? new NmAddrUpdateModel { Street1 = "1 Main St", City = "Dover" } : x.MailingAddress.NoUpdate()
            })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET dba = S(Smoke), mailingAddress.street1 = S(1 Main St), mailingAddress.city = S(Dover)");
    }

    [Fact]
    public void ConditionalWithInlineModel_WhenTheFlagIsFalse_WritesNothingForTheMember()
    {
        var flag = false;
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel
            {
                Dba = "Smoke",
                MailingAddress = flag ? new NmAddrUpdateModel { Street1 = "1 Main St", City = "Dover" } : x.MailingAddress.NoUpdate()
            })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET dba = S(Smoke)");
        request.ExpressionAttributeNames.Values.Should().NotContain("mailingAddress");
    }

    [Fact]
    public void ConditionalWithInlineModel_WhenOnlyTheMemberIsConditionalAndFalse_HasNoUpdateExpressionForIt()
    {
        var flag = false;
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel
            {
                Dba = "Smoke",
                MailingAddress = flag ? new NmAddrUpdateModel { City = "Dover" } : x.MailingAddress.NoUpdate(),
                PhysicalAddress = new NmAddrUpdateModel { City = "Austin" }
            })
            .ToUpdateItemRequest();
        // The mailing address is left alone and the physical address is still written.
        Describe(request).Should().Be("SET dba = S(Smoke), physicalAddress.city = S(Austin)");
    }

    [Fact]
    public void ConditionalWithNullElseBranch_WhenTheFlagIsFalse_StaysSetNull()
    {
        var flag = false;
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { MailingAddress = flag ? new NmAddrUpdateModel { City = "Dover" } : null })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET mailingAddress = NULL");
    }

    [Fact]
    public void ConditionalWithInlineModel_TheBranchThatIsNotTakenIsNotChecked()
    {
        var flag = true;
        var captured = new NmAddrUpdateModel { City = "Captured" };
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { MailingAddress = flag ? new NmAddrUpdateModel { City = "Dover" } : captured })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET mailingAddress.city = S(Dover)");
    }

    // ---- captured null stays the documented NULL -------------------------------------------------------------------------------

    [Fact]
    public void CapturedNull_StaysSetNull()
    {
        NmAddrUpdateModel? none = null;
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { Dba = "Smoke", MailingAddress = none })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET dba = S(Smoke), mailingAddress = NULL");
    }

    [Fact]
    public void LiteralNull_StaysSetNull()
    {
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { MailingAddress = null })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET mailingAddress = NULL");
    }

    [Fact]
    public void CapturedNullInsideInlineNestedModel_StaysSetNull()
    {
        NmCountryUpdateModel? none = null;
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { MailingAddress = new NmAddrUpdateModel { City = "Dover", Country = none } })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET mailingAddress.city = S(Dover), mailingAddress.country = NULL");
    }

    // ---- shapes that were written as the type name and now throw -----------------------------------------------------------

    [Fact]
    public void CapturedVariable_ThrowsWhenSetIsCalled()
    {
        var captured = new NmAddrUpdateModel { Street1 = "1 Main St", City = "Dover" };
        var builder = _table.NmComps.Update("p");
        var act = () => builder.Set(x => new NmCompUpdateModel { Dba = "Smoke", MailingAddress = captured });
        var message = act.Should().Throw<UnsupportedExpressionException>().Which.Message;
        message.Should().Contain("'MailingAddress'").And.Contain("NmAddrUpdateModel");
        message.Should().Contain("inline").And.Contain("new NmAddrUpdateModel { ... }");
        message.Should().Contain("x.MailingAddress.NoUpdate()");
        message.Should().Contain("null");
        message.Should().NotContain("1 Main St").And.NotContain("Dover");
    }

    [Fact]
    public void CapturedVariable_ThrowsBeforeAnyRequestIsBuilt()
    {
        var captured = new NmAddrUpdateModel { City = "Dover" };
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = captured }).ToUpdateItemRequest();
        act.Should().Throw<UnsupportedExpressionException>();
        _client.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public void PropertyOfAnotherObject_Throws()
    {
        var holder = new Holder { Model = new NmAddrUpdateModel { City = "Dover" } };
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = holder.Model });
        act.Should().Throw<UnsupportedExpressionException>().Which.Message.Should().Contain("'MailingAddress'").And.Contain("NmAddrUpdateModel");
    }

    [Fact]
    public void FieldOfAnotherObject_Throws()
    {
        var holder = new Holder { Field = new NmAddrUpdateModel { City = "Dover" } };
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = holder.Field });
        act.Should().Throw<UnsupportedExpressionException>();
    }

    [Fact]
    public void StaticField_Throws()
    {
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = StaticModel });
        act.Should().Throw<UnsupportedExpressionException>();
    }

    [Fact]
    public void MethodCallResult_Throws()
    {
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = Build("Dover") });
        act.Should().Throw<UnsupportedExpressionException>().Which.Message.Should().Contain("'MailingAddress'");
    }

    [Fact]
    public void ConditionalThatYieldsACapturedModel_Throws()
    {
        var flag = true;
        var captured = new NmAddrUpdateModel { City = "Dover" };
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = flag ? captured : x.MailingAddress.NoUpdate() });
        act.Should().Throw<UnsupportedExpressionException>();
    }

    [Fact]
    public void NewWithoutInitializer_Throws()
    {
        // new NmAddrUpdateModel() has no object initializer, so it is not an inline model with members: it is a value.
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = new NmAddrUpdateModel() });
        act.Should().Throw<UnsupportedExpressionException>();
    }

    [Fact]
    public void CapturedModelInsideInlineNestedModel_ThrowsAndNamesThePath()
    {
        var capturedCountry = new NmCountryUpdateModel { Code = "US" };
        var act = () => _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { MailingAddress = new NmAddrUpdateModel { City = "Dover", Country = capturedCountry } });
        var message = act.Should().Throw<UnsupportedExpressionException>().Which.Message;
        message.Should().Contain("'MailingAddress.Country'").And.Contain("NmCountryUpdateModel");
    }

    [Fact]
    public void TheOtherMemberOfTheSameLambdaIsStillChecked()
    {
        var captured = new NmAddrUpdateModel { City = "Dover" };
        var act = () => _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { MailingAddress = new NmAddrUpdateModel { City = "Austin" }, PhysicalAddress = captured });
        act.Should().Throw<UnsupportedExpressionException>().Which.Message.Should().Contain("'PhysicalAddress'");
    }

    [Fact]
    public void CapturedSubclassOfAGeneratedModel_Throws_WhateverItsName()
    {
        // The generated update models are public and not sealed: a subclass has another name but is written the same way.
        var captured = new Fancy { City = "Dover" };
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = captured });
        var message = act.Should().Throw<UnsupportedExpressionException>().Which.Message;
        message.Should().Contain("'MailingAddress'").And.Contain("NmAddrUpdateModel");
    }
    [Fact]
    public void CapturedSubclassTypedAsTheSubclass_Throws()
    {
        Fancy? captured = new Fancy { City = "Dover" };
        var flag = true;
        var act = () => _table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = flag ? captured : x.MailingAddress.NoUpdate() });
        act.Should().Throw<UnsupportedExpressionException>().Which.Message.Should().Contain("NmAddrUpdateModel");
    }
    private sealed class Fancy : NmAddrUpdateModel { }
    // ---- NoUpdate() on a nested map member -----------------------------------------------------------------------------------------
    [Fact]
    public void NoUpdateOnTheMember_WritesNothingForIt()
    {
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel { Dba = "Smoke", MailingAddress = x.MailingAddress.NoUpdate() })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET dba = S(Smoke)");
        request.ExpressionAttributeNames.Values.Should().NotContain("mailingAddress");
    }
    [Theory]
    [InlineData(true, "SET mailingAddress.city = S(Dover), mailingAddress.country.code = S(US)")]
    [InlineData(false, "SET mailingAddress.city = S(Dover)")]
    public void NoUpdateOnANestedMemberOfAnInlineModel_SkipsOnlyThatMember(bool flag, string expected)
    {
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel
            {
                MailingAddress = new NmAddrUpdateModel
                {
                    City = "Dover",
                    Country = flag ? new NmCountryUpdateModel { Code = "US" } : x.MailingAddress.Country.NoUpdate()
                }
            })
            .ToUpdateItemRequest();
        Describe(request).Should().Be(expected);
    }
    [Fact]
    public void NoUpdateOnOneMember_DoesNotAffectTheOtherNestedMember()
    {
        var request = _table.NmComps.Update("p")
            .Set(x => new NmCompUpdateModel
            {
                MailingAddress = x.MailingAddress.NoUpdate(),
                PhysicalAddress = new NmAddrUpdateModel { City = "Austin" }
            })
            .ToUpdateItemRequest();
        Describe(request).Should().Be("SET physicalAddress.city = S(Austin)");
    }
    [Fact]
    public void NoUpdate_CalledOutsideAnExpression_Throws()
    {
        var act = () => new NmAddrUpdateExpressions().NoUpdate();
        act.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("only for use in update expressions");
    }
    // ---- the transaction path shares the translator --------------------------------------------------------------------------------

    [Fact]
    public async Task TransactionWrite_WithAConditionalInlineModel_CarriesTheNestedPaths()
    {
        TransactWriteItemsRequest? sent = null;
        _client.TransactWriteItemsAsync(Arg.Do<TransactWriteItemsRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TransactWriteItemsResponse()));
        var flag = true;
        await DynamoDbTransactions.Write
            .Add(_table.NmComps.Update("p").Set(x => new NmCompUpdateModel
            {
                MailingAddress = flag ? new NmAddrUpdateModel { City = "Dover" } : x.MailingAddress.NoUpdate()
            }))
            .ExecuteAsync();
        var update = sent!.TransactItems.Should().ContainSingle().Which.Update;
        var text = update.UpdateExpression;
        foreach (var name in update.ExpressionAttributeNames) { text = text.Replace(name.Key, name.Value); }
        text.Should().MatchRegex(@"^SET mailingAddress\.city = :p\d+$");
    }

    [Fact]
    public void TransactionWrite_WithACapturedModel_ThrowsBeforeTheUpdateIsAdded()
    {
        var captured = new NmAddrUpdateModel { City = "Dover" };
        var act = () => DynamoDbTransactions.Write
            .Add(_table.NmComps.Update("p").Set(x => new NmCompUpdateModel { MailingAddress = captured }));
        act.Should().Throw<UnsupportedExpressionException>();
        _client.ReceivedCalls().Should().BeEmpty();
    }
}
