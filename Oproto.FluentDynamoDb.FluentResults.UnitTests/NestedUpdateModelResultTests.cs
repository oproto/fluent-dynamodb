// The shapes under test need nested [DynamoDbMap] members, which raise the DYNDB design warnings. Those are not under test here.
#pragma warning disable DYNDB021, DYNDB023, DYNDB027
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

[DynamoDbEntity]
public partial class RnAddr
{
    [DynamoDbAttribute("city")] public string? City { get; set; }
    [DynamoDbAttribute("street1")] public string? Street1 { get; set; }
}

public partial class RnCompTable { }

[DynamoDbTable(typeof(RnCompTable))]
public partial class RnComp
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("dba")] public string? Dba { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("mailingAddress")] public RnAddr? MailingAddress { get; set; }
}

/// <summary>
/// GitHub issue #452: <c>UpdateAsyncResult()</c> runs the same translator as <c>UpdateAsync()</c>. The translator runs when
/// <c>Set()</c> is called, before the terminal, so a nested update model that is not built inline throws
/// <see cref="UnsupportedExpressionException"/> from <c>Set()</c> and no <c>Result</c> exists to carry it.
/// The supported conditional form works through the Result terminal.
/// </summary>
public class NestedUpdateModelResultTests
{
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    private static string Resolve(UpdateItemRequest request)
    {
        var text = request.UpdateExpression;
        foreach (var name in request.ExpressionAttributeNames.OrderByDescending(n => n.Key.Length))
        {
            text = text.Replace(name.Key, name.Value);
        }
        return text;
    }

    [Fact]
    public async Task UpdateAsyncResult_WithAConditionalInlineModel_SendsNestedPaths()
    {
        UpdateItemRequest? sent = null;
        _client.UpdateItemAsync(Arg.Do<UpdateItemRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new UpdateItemResponse()));
        var table = new RnCompTable(_client, "companies");
        var flag = true;

        var result = await table.RnComps.Update("p")
            .Set(x => new RnCompUpdateModel { MailingAddress = flag ? new RnAddrUpdateModel { City = "Dover" } : x.MailingAddress.NoUpdate() })
            .UpdateAsyncResult();

        result.IsSuccess.Should().BeTrue();
        Resolve(sent!).Should().MatchRegex(@"^SET mailingAddress\.city = :p\d+$");
    }

    [Fact]
    public async Task UpdateAsyncResult_WithAConditionalInlineModelThatIsFalse_LeavesTheMemberOutOfTheRequest()
    {
        UpdateItemRequest? sent = null;
        _client.UpdateItemAsync(Arg.Do<UpdateItemRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new UpdateItemResponse()));
        var table = new RnCompTable(_client, "companies");
        var flag = false;

        var result = await table.RnComps.Update("p")
            .Set(x => new RnCompUpdateModel { Dba = "Smoke", MailingAddress = flag ? new RnAddrUpdateModel { City = "Dover" } : x.MailingAddress.NoUpdate() })
            .UpdateAsyncResult();

        result.IsSuccess.Should().BeTrue();
        Resolve(sent!).Should().MatchRegex(@"^SET dba = :p\d+$");
        sent!.ExpressionAttributeNames.Values.Should().NotContain("mailingAddress");
    }

    [Fact]
    public void UpdateAsyncResult_WithACapturedModel_ThrowsFromSetAndSendsNothing()
    {
        var table = new RnCompTable(_client, "companies");
        var captured = new RnAddrUpdateModel { City = "Dover" };

        // The lambda is translated by Set(), so the exception cannot become a failed Result.
        var act = () => table.RnComps.Update("p").Set(x => new RnCompUpdateModel { MailingAddress = captured });

        act.Should().Throw<UnsupportedExpressionException>().Which.Message.Should().Contain("'MailingAddress'").And.Contain("RnAddrUpdateModel");
        _client.ReceivedCalls().Should().BeEmpty();
    }
}
