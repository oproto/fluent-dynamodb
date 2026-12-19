using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Xunit;
using static Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat.StoredText;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;

/// <summary>
/// Characterization (GitHub issue #306, spec of #330, PR 1) of the other public paths that write a <see cref="DateTime"/> and reuse the
/// conversion of another path (spec 3.9, rows P3, P4, P7, P10 and P12): the <c>Where</c> of <c>Delete</c>, <c>Update</c> and a
/// transaction <c>ConditionCheck</c>, the typed <c>Delete</c> and <c>Update</c> overloads of a bare <see cref="DateTime"/> key, and
/// a batch write and a transaction write of an entity. Each path must write the text of the path it reuses, so each test compares with
/// the expected row of that path (<c>C1</c> for conditions, <c>B1</c> for the bare key). The requests are captured from a substitute
/// client, nothing is sent.
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
public class OtherBuilderPathTests
{
    public static IEnumerable<object[]> C1Rows() => ExpectedRows.Load("C1", 2);
    public static IEnumerable<object[]> B1Rows() => ExpectedRows.Load("B1", 1);
    public static IEnumerable<object[]> ZoneAndKind() =>
        StoredFormatEnvironment.Zones.SelectMany(z => StoredFormatEnvironment.ValueKinds.Select(k => new object[] { z, k }));

    private static string PutConditionText(string expected) =>
        expected.Split('\t').Single(c => c.StartsWith("put-condition ", StringComparison.Ordinal))["put-condition ".Length..];

    private static string Texts(Dictionary<string, AttributeValue>? values) =>
        string.Join(",", (values ?? new()).Select(kv => kv.Value.S ?? kv.Value.N ?? "?"));

    private static (IAmazonDynamoDB Client, Func<TransactWriteItemsRequest> Transaction, Func<BatchWriteItemRequest> Batch) Capture()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        TransactWriteItemsRequest? transaction = null;
        BatchWriteItemRequest? batch = null;
        client.TransactWriteItemsAsync(Arg.Do<TransactWriteItemsRequest>(r => transaction = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TransactWriteItemsResponse()));
        client.BatchWriteItemAsync(Arg.Do<BatchWriteItemRequest>(r => batch = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BatchWriteItemResponse { UnprocessedItems = new() }));
        return (client, () => transaction!, () => batch!);
    }

    // The Where of Delete, Update and ConditionCheck creates the same translator as the Where of Put (C1 put-condition), so the value is the same.
    [ZoneTheory]
    [MemberData(nameof(C1Rows))]
    public async Task Where_OfDeleteUpdateAndConditionCheck_WritesTheTextOfThePutCondition(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        var putText = PutConditionText(expected);
        await StoredFormatEnvironment.RunAsync(zone, async culture =>
        {
            var (client, transaction, _) = Capture();
            var attr = new SfAttrTable(client, "probe_attr");
            var v = StoredFormatEnvironment.ClockValue(k[1]);
            var marker = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            // the typed lambda per property, as in the C1 test
            var delete = k[0] switch
            {
                "KnFnone (no kind, no Format)" => Texts(attr.SfAttrs.Delete("p").Where(x => x.KnFnone == v).ToDeleteItemRequest().ExpressionAttributeValues),
                "KuFnone (Utc)" => Texts(attr.SfAttrs.Delete("p").Where(x => x.KuFnone == v).ToDeleteItemRequest().ExpressionAttributeValues),
                "KlFnone (Local)" => Texts(attr.SfAttrs.Delete("p").Where(x => x.KlFnone == v).ToDeleteItemRequest().ExpressionAttributeValues),
                "KsFnone (Unspecified declared)" => Texts(attr.SfAttrs.Delete("p").Where(x => x.KsFnone == v).ToDeleteItemRequest().ExpressionAttributeValues),
                "KuFdate (Utc, Format yyyy-MM-dd)" => Texts(attr.SfAttrs.Delete("p").Where(x => x.KuFdate == v).ToDeleteItemRequest().ExpressionAttributeValues),
                "KuFo (Utc, Format o)" => Texts(attr.SfAttrs.Delete("p").Where(x => x.KuFo == v).ToDeleteItemRequest().ExpressionAttributeValues),
                _ => throw new InvalidOperationException(k[0]),
            };
            var update = k[0] switch
            {
                "KnFnone (no kind, no Format)" => Texts(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KnFdate = marker }).Where(x => x.KnFnone == v).ToUpdateItemRequest().ExpressionAttributeValues),
                "KuFnone (Utc)" => Texts(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KnFdate = marker }).Where(x => x.KuFnone == v).ToUpdateItemRequest().ExpressionAttributeValues),
                "KlFnone (Local)" => Texts(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KnFdate = marker }).Where(x => x.KlFnone == v).ToUpdateItemRequest().ExpressionAttributeValues),
                "KsFnone (Unspecified declared)" => Texts(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KnFdate = marker }).Where(x => x.KsFnone == v).ToUpdateItemRequest().ExpressionAttributeValues),
                "KuFdate (Utc, Format yyyy-MM-dd)" => Texts(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KnFdate = marker }).Where(x => x.KuFdate == v).ToUpdateItemRequest().ExpressionAttributeValues),
                "KuFo (Utc, Format o)" => Texts(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KnFdate = marker }).Where(x => x.KuFo == v).ToUpdateItemRequest().ExpressionAttributeValues),
                _ => throw new InvalidOperationException(k[0]),
            };
            delete.Should().Be(putText, $"Delete.Where of {key} in {zone} under {culture}");
            // the Set value (KnFdate has no declared kind and the Format yyyy-MM-dd) and the value of the Where
            update.Split(',').Should().BeEquivalentTo(new[] { "2000-01-01", putText }, $"Update.Where of {key} in {zone} under {culture}");

            var check = k[0] switch
            {
                "KnFnone (no kind, no Format)" => attr.SfAttrs.ConditionCheck("p").Where(x => x.KnFnone == v),
                "KuFnone (Utc)" => attr.SfAttrs.ConditionCheck("p").Where(x => x.KuFnone == v),
                "KlFnone (Local)" => attr.SfAttrs.ConditionCheck("p").Where(x => x.KlFnone == v),
                "KsFnone (Unspecified declared)" => attr.SfAttrs.ConditionCheck("p").Where(x => x.KsFnone == v),
                "KuFdate (Utc, Format yyyy-MM-dd)" => attr.SfAttrs.ConditionCheck("p").Where(x => x.KuFdate == v),
                "KuFo (Utc, Format o)" => attr.SfAttrs.ConditionCheck("p").Where(x => x.KuFo == v),
                _ => throw new InvalidOperationException(k[0]),
            };
            await DynamoDbTransactions.Write.Add(check).ExecuteAsync().ConfigureAwait(false);
            Texts(transaction().TransactItems.Single().ConditionCheck.ExpressionAttributeValues).Should().Be(putText, $"ConditionCheck.Where of {key} in {zone} under {culture}");
        }).ConfigureAwait(false);
    }

    // P7: the typed Delete and Update overloads of a bare DateTime key write the key like the typed Get overload (B1): the declared kind converts.
    [ZoneTheory]
    [MemberData(nameof(B1Rows))]
    public void TypedDeleteAndUpdate_OfABareDateTimeKey_WriteTheKeyOfTheTypedGet(string zone, string key, string expected)
    {
        var typedGet = expected.Split('\t').Single(c => c.StartsWith("typed Get ", StringComparison.Ordinal))["typed Get ".Length..];
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(key);
            var table = new SfBareKeyTable(Substitute.For<IAmazonDynamoDB>(), "probe_barekey");
            Av(table.SfBareKeys.Delete(v, "s").ToDeleteItemRequest().Key["pk"]).Should().Be(typedGet, $"typed Delete of {key} in {zone} under {culture}");
            Av(table.SfBareKeys.Update(v, "s").ToUpdateItemRequest().Key["pk"]).Should().Be(typedGet, $"typed Update of {key} in {zone} under {culture}");
        });
    }

    // P3 and P4: a batch write and a transaction write take the item of the Put (and an update of a transaction takes the expression of the
    // update), so the stored text is the text of the mapper (W1) and of the lambda update (C1).
    [ZoneTheory]
    [MemberData(nameof(ZoneAndKind))]
    public async Task BatchAndTransactionWrite_CarryTheTextOfThePutAndOfTheUpdate(string zone, string kind)
    {
        await StoredFormatEnvironment.RunAsync(zone, async culture =>
        {
            var (client, transaction, batch) = Capture();
            var attr = new SfAttrTable(client, "probe_attr");
            var v = StoredFormatEnvironment.ClockValue(kind);
            var entity = SfAttrCombos.Make(v);
            entity.Pk = "p1";
            var fromMapper = SfAttr.ToDynamoDb(entity);

            await DynamoDbBatch.Write.Add(attr.SfAttrs.Put(entity)).ExecuteAsync().ConfigureAwait(false);
            var batchItem = batch().RequestItems["probe_attr"].Single().PutRequest.Item;
            foreach (var combo in SfAttrCombos.All)
            {
                Av(batchItem[combo.Attr]).Should().Be(Av(fromMapper[combo.Attr]), $"batch write {combo.Attr} of a {kind} value in {zone} under {culture}");
            }

            await DynamoDbTransactions.Write.Add(attr.SfAttrs.Put(entity)).Add(attr.SfAttrs.Update("p2").Set(x => new SfAttrUpdateModel { KuFnone = v })).ExecuteAsync().ConfigureAwait(false);
            var items = transaction().TransactItems;
            foreach (var combo in SfAttrCombos.All)
            {
                Av(items[0].Put.Item[combo.Attr]).Should().Be(Av(fromMapper[combo.Attr]), $"transaction write {combo.Attr} of a {kind} value in {zone} under {culture}");
            }
            // the update of the transaction is the text a Put writes for the declared-Utc property (since #378)
            Av(items[1].Update.ExpressionAttributeValues.Single().Value).Should().Be(Av(fromMapper["ku_fnone"]), $"transaction update of a {kind} value in {zone} under {culture}");
        }).ConfigureAwait(false);
    }
}
