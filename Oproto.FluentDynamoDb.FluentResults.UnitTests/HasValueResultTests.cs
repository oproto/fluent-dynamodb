#pragma warning disable DYNDB021, CS8629 // "rank" is a reserved word, and the tests read .Value of a nullable property on purpose
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;
/// <summary>
/// GitHub issue #443: the FluentResults terminals send the request of the builder, so <c>HasValue</c> of a nullable property is
/// <c>attribute_exists</c> there too and <c>.Value</c> is the formatted property. <c>GetValueOrDefault()</c> is rejected when the condition is built
/// (the lambda is translated by <c>Where</c>, not by the terminal), so it throws and is not a failed result.
/// </summary>
public class HasValueResultTests
{
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private FrHasValueTable Table() => new(_client, "fr-hasvalue", options: null);
    private static string Resolve(string text, Dictionary<string, string> names, Dictionary<string, AttributeValue>? values) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"[#:]\w+", m => m.Value[0] == '#' ? names[m.Value] : values![m.Value].S ?? "N:" + values[m.Value].N);
    [Fact]
    public async Task PutAsyncResult_WithAWhereOnHasValue_SendsAttributeNotExists()
    {
        PutItemRequest? sent = null;
        _client.PutItemAsync(Arg.Do<PutItemRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PutItemResponse()));
        var result = await Table().FrHasValues.Put(new FrHasValue { Pk = "p" }).Where(x => !x.Age.HasValue).PutAsyncResult();
        result.IsSuccess.Should().BeTrue();
        Resolve(sent!.ConditionExpression, sent.ExpressionAttributeNames, sent.ExpressionAttributeValues).Should().Be("attribute_not_exists(age)");
    }
    [Fact]
    public async Task ToListAsyncResult_WithAFilterOnHasValueAndValue_SendsTheExistenceCheckAndTheFormattedProperty()
    {
        QueryRequest? sent = null;
        _client.QueryAsync(Arg.Do<QueryRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse { Items = new List<Dictionary<string, AttributeValue>>() }));
        var result = await Table().FrHasValues.Query(x => x.Pk == "p").WithFilter(x => x.Age.HasValue && x.Rank.Value > 7).ToListAsyncResult();
        result.IsSuccess.Should().BeTrue();
        Resolve(sent!.FilterExpression, sent.ExpressionAttributeNames, sent.ExpressionAttributeValues).Should().Be("(attribute_exists(age)) AND (rank > 00007)");
    }
    [Fact]
    public void GetValueOrDefault_ThrowsWhenTheConditionIsBuilt_AndNamesTheProperty()
    {
        var failure = Record.Exception(() => Table().FrHasValues.Put(new FrHasValue { Pk = "p" }).Where(x => x.Age.GetValueOrDefault() == 7));
        failure.Should().BeOfType<UnsupportedExpressionException>();
        failure!.Message.Should().Contain("'Age'").And.Contain("GetValueOrDefault");
    }
}
[DynamoDbTable(typeof(FrHasValueTable))]
public partial class FrHasValue
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("age")] public int? Age { get; set; }
    [DynamoDbAttribute("rank", Format = "D5")] public int? Rank { get; set; }
}
public partial class FrHasValueTable;
