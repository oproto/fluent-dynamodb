using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

/// <summary>
/// GitHub issue #436: the FluentResults terminals send the request of the builder, so a lambda condition on a <c>short</c> property with a
/// <c>Format</c> is the formatted text in <c>S</c> there too. A value outside the property type is rejected when the condition is built
/// (the lambda is translated by <c>Where</c>, not by the terminal), so it throws and is not a failed result.
/// </summary>
public class FormattedWideningResultTests
{
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    private FrWideningTable Table() => new(_client, "fr-widening", options: null);

    [Fact]
    public async Task PutAsyncResult_WithAWhereOnAFormattedShort_SendsTheFormattedText()
    {
        PutItemRequest? sent = null;
        _client.PutItemAsync(Arg.Do<PutItemRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PutItemResponse()));
        short s = 7;
        short? sMaybe = 8;
        var result = await Table().FrWidenings.Put(new FrWidening { Pk = "p" }).Where(x => x.ShortD5 == s && x.ShortN == sMaybe).PutAsyncResult();
        result.IsSuccess.Should().BeTrue();
        sent!.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal("00007", "00008");
    }

    [Fact]
    public async Task ToListAsyncResult_WithAFilterOnAFormattedShort_SendsTheFormattedText()
    {
        QueryRequest? sent = null;
        _client.QueryAsync(Arg.Do<QueryRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse { Items = new List<Dictionary<string, AttributeValue>>() }));
        short s = 7;
        var result = await Table().FrWidenings.Query(x => x.Pk == "p").WithFilter(x => x.ShortD5 == s).ToListAsyncResult();
        result.IsSuccess.Should().BeTrue();
        sent!.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal("p", "00007");
    }

    [Fact]
    public void AValueOutsideTheType_ThrowsWhenTheConditionIsBuilt()
    {
        var tooBig = 70000;
        Record.Exception(() => Table().FrWidenings.Put(new FrWidening { Pk = "p" }).Where(x => x.ShortD5 == tooBig))
            .Should().BeOfType<ExpressionTranslationException>();
    }
}

[DynamoDbTable(typeof(FrWideningTable))]
public partial class FrWidening
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("short_d5", Format = "D5")] public short ShortD5 { get; set; }
    [DynamoDbAttribute("short_n", Format = "D5")] public short? ShortN { get; set; }
}

public partial class FrWideningTable;
