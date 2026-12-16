using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #431 with DynamoDB Local: a <c>Format</c> on a <c>short</c>, <c>byte</c>, <c>sbyte</c>, <c>ushort</c>, <c>uint</c> or
/// <c>ulong</c> property (also nullable) did not compile. Now a Put stores the formatted text in <c>S</c>, a Get, a query, a projection and
/// a scan read it back, an Update sets it formatted and a lambda condition finds it by value. The values are the edges of each type, and
/// the tests run under de-DE (the stored text and the parse use the invariant culture).
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "FormattedSmallNumber")]
public class FormattedSmallNumberE2eTests : IntegrationTestBase
{
    private FormattedSmallNumberE2eTable _table = null!;

    public FormattedSmallNumberE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await FormattedSmallNumberE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _table = new FormattedSmallNumberE2eTable(DynamoDb, TableName, options: null);
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private static FormattedSmallNumberE2eItem Edges(string pk) => new()
    {
        Pk = pk,
        ShortD5 = short.MinValue, ByteD5 = byte.MaxValue, SbyteD5 = sbyte.MinValue,
        UshortN0 = ushort.MaxValue, UintN0 = uint.MaxValue, UlongZero = ulong.MaxValue,
        ShortN = short.MaxValue, ByteN = byte.MinValue, SbyteN = sbyte.MaxValue,
        UshortN = ushort.MinValue, UintN = uint.MinValue, UlongN = ulong.MinValue,
        IntD5 = int.MaxValue,
    };

    private async Task<Dictionary<string, AttributeValue>> StoredAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } }).ConfigureAwait(false)).Item;

    // Proves (DynamoDB Local, #431): a Put stores the formatted text in S for the six types, not nullable and nullable, and a Get, a query,
    // a projection query and a scan return the values that were put. The same text is written under de-DE.
    [Fact]
    public async Task Put_StoresTheFormattedText_AndEveryReadReturnsTheValues()
    {
        using var _ = new CurrentCultureScope("de-DE");
        await _table.FormattedSmallNumberE2eItems.Put(Edges("edge")).PutAsync();
        var stored = await StoredAsync("edge");
        stored["short_d5"].S.Should().Be("-32768");
        stored["byte_d5"].S.Should().Be("00255");
        stored["sbyte_d5"].S.Should().Be("-00128");
        stored["ushort_n0"].S.Should().Be("65,535");
        stored["uint_n0"].S.Should().Be("4,294,967,295");
        stored["ulong_zero"].S.Should().Be("18446744073709551615");
        stored["short_n"].S.Should().Be("32767");
        stored["byte_n"].S.Should().Be("00000");
        stored["sbyte_n"].S.Should().Be("00127");
        stored["ushort_n"].S.Should().Be("0");
        stored["uint_n"].S.Should().Be("0");
        stored["ulong_n"].S.Should().Be("0");
        stored["int_d5"].S.Should().Be("2147483647");
        stored.Values.Should().OnlyContain(v => v.N == null);
        var expected = Edges("edge");
        (await _table.FormattedSmallNumberE2eItems.Get("edge").GetItemAsync()).Should().BeEquivalentTo(expected);
        (await _table.FormattedSmallNumberE2eItems.GetAsync("edge")).Should().BeEquivalentTo(expected);
        (await _table.FormattedSmallNumberE2eItems.Query(x => x.Pk == "edge").ToListAsync()).Single().Should().BeEquivalentTo(expected);
        (await _table.FormattedSmallNumberE2eItems.Scan().ToListAsync()).Single().Should().BeEquivalentTo(expected);
        var view = (await _table.FormattedSmallNumberE2eItems.Query(x => x.Pk == "edge")
            .ToListAsync<FormattedSmallNumberE2eItem, FormattedSmallNumberE2eView>()).Single();
        view.Should().BeEquivalentTo(expected);
        view.UlongZero.Should().Be(ulong.MaxValue);
        view.SbyteD5.Should().Be(sbyte.MinValue);
    }

    // Proves (DynamoDB Local, #431): a nullable property that is null is not written and reads back as null, in the entity and the projection.
    [Fact]
    public async Task NullableProperties_AreNotWrittenWhenNull_AndReadBackAsNull()
    {
        using var _ = new CurrentCultureScope("de-DE");
        var item = Edges("sparse");
        item.ShortN = null; item.ByteN = null; item.SbyteN = null; item.UshortN = null; item.UintN = null; item.UlongN = null;
        await _table.FormattedSmallNumberE2eItems.Put(item).PutAsync();
        (await StoredAsync("sparse")).Keys.Should().NotContain(new[] { "short_n", "byte_n", "sbyte_n", "ushort_n", "uint_n", "ulong_n" });
        (await _table.FormattedSmallNumberE2eItems.GetAsync("sparse")).Should().BeEquivalentTo(item);
        (await _table.FormattedSmallNumberE2eItems.Query(x => x.Pk == "sparse")
            .ToListAsync<FormattedSmallNumberE2eItem, FormattedSmallNumberE2eView>()).Single().Should().BeEquivalentTo(item);
    }

    // Proves (DynamoDB Local, #431): an Update with a lambda sets the six types formatted, the same text as a Put, and reads back.
    [Fact]
    public async Task Update_SetsTheFormattedText_ForTheSixTypes()
    {
        using var _ = new CurrentCultureScope("de-DE");
        await _table.FormattedSmallNumberE2eItems.Put(new FormattedSmallNumberE2eItem { Pk = "upd" }).PutAsync();
        await _table.FormattedSmallNumberE2eItems.Update("upd").Set(x => new FormattedSmallNumberE2eItemUpdateModel
        {
            ShortD5 = short.MinValue, ByteD5 = byte.MaxValue, SbyteD5 = sbyte.MinValue,
            UshortN0 = ushort.MaxValue, UintN0 = uint.MaxValue, UlongZero = ulong.MaxValue,
            ShortN = short.MaxValue, ByteN = 7, SbyteN = -7, UshortN = 1234, UintN = 1234567, UlongN = 5,
        }).UpdateAsync();
        var stored = await StoredAsync("upd");
        stored["short_d5"].S.Should().Be("-32768");
        stored["byte_d5"].S.Should().Be("00255");
        stored["sbyte_d5"].S.Should().Be("-00128");
        stored["ushort_n0"].S.Should().Be("65,535");
        stored["uint_n0"].S.Should().Be("4,294,967,295");
        stored["ulong_zero"].S.Should().Be("18446744073709551615");
        stored["short_n"].S.Should().Be("32767");
        stored["byte_n"].S.Should().Be("00007");
        stored["sbyte_n"].S.Should().Be("-00007");
        stored["ushort_n"].S.Should().Be("1,234");
        stored["uint_n"].S.Should().Be("1,234,567");
        stored["ulong_n"].S.Should().Be("5");
        var read = await _table.FormattedSmallNumberE2eItems.GetAsync("upd");
        read!.ShortD5.Should().Be(short.MinValue);
        read.ByteD5.Should().Be(byte.MaxValue);
        read.SbyteD5.Should().Be(sbyte.MinValue);
        read.UshortN0.Should().Be(ushort.MaxValue);
        read.UintN0.Should().Be(uint.MaxValue);
        read.UlongZero.Should().Be(ulong.MaxValue);
        read.ShortN.Should().Be(short.MaxValue);
        read.ByteN.Should().Be(7);
        read.SbyteN.Should().Be(-7);
        read.UshortN.Should().Be(1234);
        read.UintN.Should().Be(1234567);
        read.UlongN.Should().Be(5);
    }

    // Proves (DynamoDB Local, #431): a lambda filter and a lambda condition compare a formatted uint and ulong column (not nullable and
    // nullable) with the formatted value, so the item that holds the value is found and the other is not. The short, byte, sbyte and
    // ushort columns are the subject of the next test (#436).
    [Fact]
    public async Task FilterAndCondition_FindTheItemByValue_ForUintAndUlong()
    {
        using var _ = new CurrentCultureScope("de-DE");
        await _table.FormattedSmallNumberE2eItems.Put(Edges("a")).PutAsync();
        await _table.FormattedSmallNumberE2eItems.Put(new FormattedSmallNumberE2eItem { Pk = "b", UintN0 = 1, UlongZero = 1, UintN = 1234567, UlongN = 5 }).PutAsync();
        async Task<List<string>> FindAsync(System.Linq.Expressions.Expression<Func<FormattedSmallNumberE2eItem, bool>> filter) =>
            (await _table.FormattedSmallNumberE2eItems.Scan().WithFilter(filter).ToListAsync()).Select(x => x.Pk).ToList();
        uint uintValue = uint.MaxValue;
        ulong ulongValue = ulong.MaxValue;
        uint? uintMaybe = 1234567;
        ulong? ulongMaybe = 5;
        (await FindAsync(x => x.UintN0 == uintValue)).Should().Equal("a");
        (await FindAsync(x => x.UlongZero == ulongValue)).Should().Equal("a");
        (await FindAsync(x => x.UintN0 == uintMaybe)).Should().BeEmpty("uint? value against the 4,294,967,295 and 1 that are stored");
        (await FindAsync(x => x.UintN == uintMaybe)).Should().Equal("b");
        (await FindAsync(x => x.UlongN == ulongMaybe)).Should().Equal("b");
        (await FindAsync(x => x.UintN0 != uintValue)).Should().Equal("b");
        // A condition of an Update uses the same translation
        await _table.FormattedSmallNumberE2eItems.Update("a")
            .Set(x => new FormattedSmallNumberE2eItemUpdateModel { UintN = 9 })
            .Where(x => x.UintN0 == uintValue && x.UlongZero == ulongValue)
            .UpdateAsync();
        (await StoredAsync("a"))["uint_n"].S.Should().Be("9");
    }

    private async Task<List<string>> FindAsync(System.Linq.Expressions.Expression<Func<FormattedSmallNumberE2eItem, bool>> filter) =>
        (await _table.FormattedSmallNumberE2eItems.Scan().WithFilter(filter).ToListAsync()).Select(x => x.Pk).OrderBy(x => x, StringComparer.Ordinal).ToList();

    private async Task PutTwoItemsAsync()
    {
        await _table.FormattedSmallNumberE2eItems.Put(new FormattedSmallNumberE2eItem
        {
            Pk = "a", ShortD5 = 7, ByteD5 = 200, SbyteD5 = -7, UshortN0 = 65535, IntD5 = 12,
            ShortN = 7, ByteN = 200, SbyteN = -7, UshortN = 65535,
        }).PutAsync();
        await _table.FormattedSmallNumberE2eItems.Put(new FormattedSmallNumberE2eItem
        {
            Pk = "b", ShortD5 = 8, ByteD5 = 3, SbyteD5 = 5, UshortN0 = 1234, IntD5 = 13,
            ShortN = 8, ByteN = 3, SbyteN = 5, UshortN = 1234,
        }).PutAsync();
    }

    // Proves (DynamoDB Local, #436): a lambda filter on a short, byte, sbyte and ushort column (not nullable and nullable) finds the item by
    // value for ==, !=, a range operator, a short or int value, a nullable value and an int constant. The compiler widens the property to int in
    // these comparisons, and the translator sent the number in N where the column holds the formatted text in S, so nothing matched.
    [Fact]
    public async Task Filter_FindsTheItemByValue_ForShortByteSbyteAndUshort()
    {
        using var _ = new CurrentCultureScope("de-DE");
        await PutTwoItemsAsync();
        short s = 7; byte b = 200; sbyte sb = -7; ushort us = 65535;
        short? sMaybe = 7; byte? bMaybe = 200; sbyte? sbMaybe = -7; ushort? usMaybe = 65535;
        var number = 7;
        long wide = 12;
        (await FindAsync(x => x.ShortD5 == s)).Should().Equal("a");
        (await FindAsync(x => x.ShortD5 == number)).Should().Equal("a", "an int variable");
        (await FindAsync(x => x.ShortD5 == 7)).Should().Equal("a", "an int constant");
        (await FindAsync(x => x.ShortD5 == sMaybe)).Should().Equal("a");
        (await FindAsync(x => x.ShortD5 != s)).Should().Equal("b");
        (await FindAsync(x => x.ShortD5 >= s)).Should().Equal("a", "b", "00007 and 00008 order as text");
        (await FindAsync(x => x.ShortD5 > s)).Should().Equal("b");
        (await FindAsync(x => x.ShortD5 < 8)).Should().Equal("a");
        (await FindAsync(x => x.ByteD5 == b)).Should().Equal("a");
        (await FindAsync(x => x.ByteD5 == bMaybe)).Should().Equal("a");
        (await FindAsync(x => x.ByteD5 != 200)).Should().Equal("b");
        (await FindAsync(x => x.SbyteD5 == sb)).Should().Equal("a");
        (await FindAsync(x => x.SbyteD5 == sbMaybe)).Should().Equal("a");
        (await FindAsync(x => x.SbyteD5 == 5)).Should().Equal("b");
        (await FindAsync(x => x.UshortN0 == us)).Should().Equal("a");
        (await FindAsync(x => x.UshortN0 == usMaybe)).Should().Equal("a");
        (await FindAsync(x => x.UshortN0 == 1234)).Should().Equal("b");
        (await FindAsync(x => x.ShortN == s)).Should().Equal("a");
        (await FindAsync(x => x.ShortN == sMaybe)).Should().Equal("a");
        (await FindAsync(x => x.ShortN == number)).Should().Equal("a");
        (await FindAsync(x => x.ByteN == b)).Should().Equal("a");
        (await FindAsync(x => x.ByteN == bMaybe)).Should().Equal("a");
        (await FindAsync(x => x.SbyteN == sb)).Should().Equal("a");
        (await FindAsync(x => x.SbyteN == sbMaybe)).Should().Equal("a");
        (await FindAsync(x => x.UshortN == us)).Should().Equal("a");
        (await FindAsync(x => x.UshortN == usMaybe)).Should().Equal("a");
        (await FindAsync(x => x.UshortN != usMaybe)).Should().Equal("b");
        (await FindAsync(x => x.IntD5 == wide)).Should().Equal("a", "an int column compared with a long");
        (await FindAsync(x => x.ShortD5.Between((short)7, (short)7))).Should().Equal("a");
        (await FindAsync(x => x.ShortD5 == s || x.UshortN0 == 1234)).Should().Equal("a", "b");
    }

    // Proves (DynamoDB Local, #436): the lambda condition of Update, Put and Delete finds the item the same way: the write happens when the
    // condition holds and fails with the conditional check when the value is another one.
    [Fact]
    public async Task Where_OfUpdatePutAndDelete_FindsTheItemByValue()
    {
        using var _ = new CurrentCultureScope("de-DE");
        await PutTwoItemsAsync();
        short s = 7; sbyte? sbMaybe = -7; ushort us = 65535; var number = 200;
        await _table.FormattedSmallNumberE2eItems.Update("a")
            .Set(x => new FormattedSmallNumberE2eItemUpdateModel { IntD5 = 99 })
            .Where(x => x.ShortD5 == s && x.SbyteN == sbMaybe && x.UshortN0 == us && x.ByteD5 == number)
            .UpdateAsync();
        (await StoredAsync("a"))["int_d5"].S.Should().Be("00099");
        await FluentActions.Awaiting(() => _table.FormattedSmallNumberE2eItems.Update("b")
                .Set(x => new FormattedSmallNumberE2eItemUpdateModel { IntD5 = 98 })
                .Where(x => x.ShortD5 == s)
                .UpdateAsync())
            .Should().ThrowAsync<ConditionalCheckFailedException>();
        await _table.FormattedSmallNumberE2eItems
            .Put(new FormattedSmallNumberE2eItem { Pk = "a", ShortD5 = 1 })
            .Where(x => x.ShortD5 == s && x.UshortN == us)
            .PutAsync();
        (await StoredAsync("a"))["short_d5"].S.Should().Be("00001");
        await _table.FormattedSmallNumberE2eItems.Delete("b").Where(x => x.ByteD5 == 3 && x.ShortN == 8).DeleteAsync();
        ((await StoredAsync("b")) ?? new Dictionary<string, AttributeValue>()).Should().BeEmpty();
    }

    // Proves (DynamoDB Local, #436): a value that does not fit the column type is rejected before any request, and a filter on a column
    // without a match returns nothing.
    [Fact]
    public async Task AValueOutsideTheColumnType_IsRejected_BeforeARequest()
    {
        await PutTwoItemsAsync();
        var tooBig = 70000;
        Record.Exception(() => _table.FormattedSmallNumberE2eItems.Scan().WithFilter(x => x.ShortD5 == tooBig))
            .Should().BeOfType<Oproto.FluentDynamoDb.Expressions.ExpressionTranslationException>();
        (await FindAsync(x => x.ShortD5 == 9)).Should().BeEmpty();
    }

    // Proves (DynamoDB Local, #436): a ushort partition key and an sbyte sort key with a Format are S attributes, and a key condition with
    // the typed values finds the items (it failed with "Condition parameter type does not match schema type" before the fix).
    [Fact]
    public async Task KeyCondition_OnAFormattedUshortAndSbyteKey_FindsTheItems()
    {
        using var _ = new CurrentCultureScope("de-DE");
        await FormattedSmallNumberKeyE2eTable.CreateTableAsync(DynamoDb, TableName + "-keys", new TableCreationOptions { WaitForActive = true });
        try
        {
            var table = new FormattedSmallNumberKeyE2eTable(DynamoDb, TableName + "-keys", options: null);
            foreach (sbyte sk in new sbyte[] { 1, 5, 9 })
            {
                await table.FormattedSmallNumberKeyE2eItems.Put(new FormattedSmallNumberKeyE2eItem { Pk = 7, Sk = sk, V = sk }).PutAsync();
            }
            await table.FormattedSmallNumberKeyE2eItems.Put(new FormattedSmallNumberKeyE2eItem { Pk = 8, Sk = 5, V = 50 }).PutAsync();
            ushort us = 7; sbyte low = 5;
            (await table.FormattedSmallNumberKeyE2eItems.Query(x => x.Pk == us && x.Sk >= low).ToListAsync()).Select(x => x.Sk).Should().Equal(5, 9);
            (await table.FormattedSmallNumberKeyE2eItems.Query(x => x.Pk == 7 && x.Sk == 1).ToListAsync()).Select(x => x.V).Should().Equal(1);
            (await table.FormattedSmallNumberKeyE2eItems.Query(x => x.Pk == us).WithFilter(x => x.V == 9).ToListAsync()).Select(x => x.Sk).Should().Equal(9);
            (await table.FormattedSmallNumberKeyE2eItems.Query(x => x.Pk == us && x.Sk.Between((sbyte)2, (sbyte)9)).ToListAsync()).Select(x => x.Sk).Should().Equal(5, 9);
        }
        finally
        {
            try { await DynamoDb.DeleteTableAsync(TableName + "-keys"); }
            catch (ResourceNotFoundException) { }
        }
    }
}
