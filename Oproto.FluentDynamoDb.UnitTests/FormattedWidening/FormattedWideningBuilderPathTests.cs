using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Xunit;

// The tests compare a property with a constant outside its type on purpose: the translator rejects it.
#pragma warning disable CS0652

namespace Oproto.FluentDynamoDb.UnitTests.FormattedWidening;

/// <summary>
/// GitHub issue #436 at the builder level: every builder that takes a lambda condition sends the formatted text in <c>S</c> for a
/// <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c> property with a <c>Format</c> (the compiler widens the property to <c>int</c>),
/// and rejects a value that does not fit the property type before a request is built. The requests are built from a substitute client.
/// </summary>
[Trait("Category", "Unit")]
public class FormattedWideningBuilderPathTests
{
    private static FwTable Table() => new(Substitute.For<IAmazonDynamoDB>(), "fw");
    private static FwKeyTable KeyTable() => new(Substitute.For<IAmazonDynamoDB>(), "fwk");

    private static string[] Shown(Dictionary<string, AttributeValue>? values) =>
        (values ?? new()).Values.Select(v => v.S != null ? "S:" + v.S : v.N != null ? "N:" + v.N : v.NULL == true ? "NULL" : "?").ToArray();

    [Fact]
    public void QueryFilter_FindsTheFormattedText_ForEveryType()
    {
        short s = 7; byte b = 8; sbyte sb = -9; ushort us = 65535;
        short? sMaybe = 7; byte? bMaybe = 8; sbyte? sbMaybe = -9; ushort? usMaybe = 1234;
        var number = 7;
        var table = Table();
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.ShortD5 == s).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:00007");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.ByteD5 != b).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:00008");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.SbyteZero < sb).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:-9");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.UshortN0 >= us).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:65,535");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.ShortN == sMaybe).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:00007");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.ByteN == bMaybe).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:8");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.SbyteN <= sbMaybe).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:-009");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.UshortN == usMaybe).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:1234");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.ShortD5 == number).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:00007");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.ShortD5 == 7).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:00007");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.ShortD5.Between((short)1, (short)5)).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:00001", "S:00005");
        Shown(table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.IntD5 == (long)number).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:p", "S:00007");
    }

    [Fact]
    public void ScanFilter_FindsTheFormattedText()
    {
        short s = 7; ushort? usMaybe = 1234;
        var table = Table();
        Shown(table.FwItems.Scan().WithFilter(x => x.ShortD5 == s).ToScanRequest().ExpressionAttributeValues).Should().Equal("S:00007");
        Shown(table.FwItems.Scan().WithFilter(x => x.UshortN == usMaybe).ToScanRequest().ExpressionAttributeValues).Should().Equal("S:1234");
        Shown(table.FwItems.Scan().WithFilter(x => x.PlainShort == s).ToScanRequest().ExpressionAttributeValues).Should().Equal("N:7");
    }

    [Fact]
    public void KeyCondition_OnAFormattedUshortPartitionKeyAndSbyteSortKey_IsTheFormattedText()
    {
        ushort us = 7; sbyte sb = 5;
        var table = KeyTable();
        var request = table.FwKeyItems.Query(x => x.Pk == us && x.Sk >= sb).ToQueryRequest();
        Shown(request.ExpressionAttributeValues).Should().Equal("S:00007", "S:005");
        Shown(table.FwKeyItems.Query(x => x.Pk == 7 && x.Sk >= 5).ToQueryRequest().ExpressionAttributeValues).Should().Equal("S:00007", "S:005");
        Shown(table.FwKeyItems.Query(x => x.Pk == us && x.Sk.Between((sbyte)1, (sbyte)9)).ToQueryRequest().ExpressionAttributeValues)
            .Should().Equal("S:00007", "S:001", "S:009");
    }

    [Fact]
    public void PutUpdateAndDeleteCondition_AreTheFormattedText()
    {
        short s = 7; byte? bMaybe = 8; var number = 9;
        var table = Table();
        Shown(table.FwItems.Put(new FwItem { Pk = "p" }).Where(x => x.ShortD5 == s).ToPutItemRequest().ExpressionAttributeValues)
            .Should().Equal("S:00007");
        Shown(table.FwItems.Put(new FwItem { Pk = "p" }).Where(x => x.ByteN == bMaybe).ToPutItemRequest().ExpressionAttributeValues)
            .Should().Equal("S:8");
        Shown(table.FwItems.Update("p").Set(x => new FwItemUpdateModel { PlainShort = 1 }).Where(x => x.UshortN0 == number).ToUpdateItemRequest().ExpressionAttributeValues)
            .Should().Equal("N:1", "S:9");
        Shown(table.FwItems.Delete("p").Where(x => x.SbyteZero == -3).ToDeleteItemRequest().ExpressionAttributeValues)
            .Should().Equal("S:-3");
    }

    [Fact]
    public async Task TransactionConditionCheckAndWrite_AreTheFormattedText()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        TransactWriteItemsRequest? sent = null;
        client.TransactWriteItemsAsync(Arg.Do<TransactWriteItemsRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TransactWriteItemsResponse()));
        var table = new FwTable(client, "fw");
        short s = 7; short? sMaybe = 8;
        await DynamoDbTransactions.Write
            .Add(table.FwItems.ConditionCheck("p").Where(x => x.ShortD5 == s))
            .Add(table.FwItems.Put(new FwItem { Pk = "q" }).Where(x => x.ShortN == sMaybe))
            .Add(table.FwItems.Delete("r").Where(x => x.ByteD5 == 3))
            .ExecuteAsync();
        sent!.TransactItems[0].ConditionCheck.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal("00007");
        sent.TransactItems[1].Put.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal("00008");
        sent.TransactItems[2].Delete.ExpressionAttributeValues.Values.Select(v => v.S).Should().Equal("00003");
    }

    [Fact]
    public void AValueOutsideThePropertyType_Throws_WhenTheConditionIsBuilt()
    {
        var tooBig = 70000;
        var table = Table();
        Record.Exception(() => table.FwItems.Query(x => x.Pk == "p").WithFilter(x => x.ShortD5 == tooBig))
            .Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => table.FwItems.Scan().WithFilter(x => x.ByteD5 == 256))
            .Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => table.FwItems.Put(new FwItem { Pk = "p" }).Where(x => x.ShortD5 == tooBig))
            .Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => table.FwItems.Update("p").Where(x => x.ShortD5 == tooBig))
            .Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => table.FwItems.Delete("p").Where(x => x.ShortD5 == tooBig))
            .Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => table.FwItems.ConditionCheck("p").Where(x => x.ShortD5 == tooBig))
            .Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => KeyTable().FwKeyItems.Query(x => x.Pk == tooBig))
            .Should().BeOfType<ExpressionTranslationException>();
    }
}
