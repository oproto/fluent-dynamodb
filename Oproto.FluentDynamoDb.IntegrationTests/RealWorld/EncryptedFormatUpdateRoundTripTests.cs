using System.Text;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #425: <c>Update(...).Set(...)</c> of an <c>[Encrypted]</c> property that declares a <c>Format</c> encrypts the
/// same text as a Put (the invariant text the generated mapper writes and the generated reader parses), not the text of the
/// <c>Format</c>. For every type that accepts a <c>Format</c>, the item is stored with a Put, the property is updated, and the item is
/// read back: the read must return the new value, the plaintext that the update hands to the encryptor and the plaintext of
/// the stored ciphertext must equal what a Put of the same value hands to it. The same holds for a constant, a computed value,
/// <c>IfNotExists</c> and an update inside a transaction. A property that is not encrypted keeps the text of its <c>Format</c>. The
/// items that an older update wrote (the text of the <c>Format</c>) are not readable by the current reader: the last tests
/// count which of them fail and check that the failure holds no plaintext. Runs against DynamoDB Local with an in-memory
/// encryptor under en-US and de-DE.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "EncryptedUpdate")]
public class EncryptedFormatUpdateRoundTripTests : IntegrationTestBase
{
    private sealed record Case(
        string Prop,
        string Attr,
        Action<EncryptedFormatE2eItem> AssignOld,
        Action<EncryptedFormatE2eItem> AssignNew,
        Func<EncryptedFormatE2eTable, string, Task> Update,
        Func<EncryptedFormatE2eItem, object?> Read,
        object Expected,
        string OlderUpdateText,
        object? OlderUpdateReadsAs);

    private static readonly DateTime OldDateTime = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly DateTime NewDateTime = new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Utc).AddTicks(4567);
    private static readonly DateTimeOffset OldOffset = new(2024, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly DateTimeOffset NewOffset = new(2025, 3, 4, 9, 30, 15, 123, TimeSpan.FromMinutes(330));
    private static readonly DateOnly OldDate = new(2024, 1, 2);
    private static readonly DateOnly NewDate = new(2025, 3, 4);
    private static readonly TimeOnly OldTime = new(1, 2, 3);
    private static readonly Guid OldGuid = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid NewGuid = new("6f9619ff-8b86-d011-b42d-00c04fc964ff");
    private static readonly TimeOnly NewTime = new TimeOnly(14, 30, 45, 123).Add(TimeSpan.FromTicks(4567));

    private static readonly Dictionary<string, Case> Cases = BuildCases().ToDictionary(c => c.Prop);

    public static TheoryData<string, string> CaseNames
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var culture in new[] { "en-US", "de-DE" })
                foreach (var name in Cases.Keys)
                    data.Add(name, culture);
            return data;
        }
    }

    // OlderUpdateText: what Update(...).Set(...) wrote before the fix (the Format applied to the new value, invariant culture).
    // OlderUpdateReadsAs: null when the current reader throws for that text, else the value it returns (the same, a rounded one or another).
    private static IEnumerable<Case> BuildCases()
    {
        var newDateTime = NewDateTime;
        var newOffset = NewOffset;
        var newDate = NewDate;
        var newTime = NewTime;
        var newInt = 1234567;
        var newPadded = 42;
        var newLong = 255L;
        var newDecimal = 1234567.891m;
        var newRounded = 12345.6789m;
        var newDouble = 12345.6789d;
        var newFloat = 1.25f;
        var newLevel = EncryptedFormatE2eLevel.High;
        var newGuid = NewGuid;

        yield return new("DateTimeDate", "e_dateTimeDate", i => i.DateTimeDate = OldDateTime, i => i.DateTimeDate = NewDateTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeDate = newDateTime }).UpdateAsync(),
            i => i.DateTimeDate, NewDateTime, "2025-03-04", null);
        yield return new("DateTimeUtc", "e_dateTimeUtc", i => i.DateTimeUtc = OldDateTime, i => i.DateTimeUtc = NewDateTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeUtc = newDateTime }).UpdateAsync(),
            i => i.DateTimeUtc, NewDateTime, "2025-03-04 09:30", null);
        yield return new("DateTimeMinuteN", "e_dateTimeMinuteN", i => i.DateTimeMinuteN = OldDateTime, i => i.DateTimeMinuteN = NewDateTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeMinuteN = newDateTime }).UpdateAsync(),
            i => i.DateTimeMinuteN, NewDateTime, "2025-03-04 09:30", null);
        yield return new("DateTimeZ", "e_dateTimeZ", i => i.DateTimeZ = OldDateTime, i => i.DateTimeZ = NewDateTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeZ = newDateTime }).UpdateAsync(),
            i => i.DateTimeZ, NewDateTime, "2025-03-04T09:30:15.123Z", null);
        yield return new("Offset", "e_offset", i => i.Offset = OldOffset, i => i.Offset = NewOffset,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { Offset = newOffset }).UpdateAsync(),
            i => i.Offset, NewOffset, "2025-03-04 09:30 +05:30", null);
        yield return new("DateOnlyCompact", "e_dateOnly", i => i.DateOnlyCompact = OldDate, i => i.DateOnlyCompact = NewDate,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateOnlyCompact = newDate }).UpdateAsync(),
            i => i.DateOnlyCompact, NewDate, "20250304", null);
        yield return new("TimeOnlyMinute", "e_timeOnly", i => i.TimeOnlyMinute = OldTime, i => i.TimeOnlyMinute = NewTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { TimeOnlyMinute = newTime }).UpdateAsync(),
            i => i.TimeOnlyMinute, NewTime, "14:30", null);
        yield return new("IntGrouped", "e_intGrouped", i => i.IntGrouped = 7, i => i.IntGrouped = 1234567,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { IntGrouped = newInt }).UpdateAsync(),
            i => i.IntGrouped, 1234567, "1,234,567", null);
        yield return new("IntPadded", "e_intPadded", i => i.IntPadded = 7, i => i.IntPadded = 42,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { IntPadded = newPadded }).UpdateAsync(),
            i => i.IntPadded, 42, "00042", 42);
        yield return new("LongHex", "e_longHex", i => i.LongHex = 1L, i => i.LongHex = 255L,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { LongHex = newLong }).UpdateAsync(),
            i => i.LongHex, 255L, "FF", null);
        yield return new("DecimalGrouped", "e_decimalGrouped", i => i.DecimalGrouped = 1m, i => i.DecimalGrouped = 1234567.891m,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DecimalGrouped = newDecimal }).UpdateAsync(),
            i => i.DecimalGrouped, 1234567.891m, "1,234,567.89", null);
        yield return new("DecimalRounded", "e_decimalRounded", i => i.DecimalRounded = 1m, i => i.DecimalRounded = 12345.6789m,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DecimalRounded = newRounded }).UpdateAsync(),
            i => i.DecimalRounded, 12345.6789m, "12345.68", 12345.68m);
        yield return new("DecimalGroupedN", "e_decimalGroupedN", i => i.DecimalGroupedN = 1m, i => i.DecimalGroupedN = 1234567.891m,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DecimalGroupedN = newDecimal }).UpdateAsync(),
            i => i.DecimalGroupedN, 1234567.891m, "1,234,567.89", null);
        yield return new("DoubleExp", "e_doubleExp", i => i.DoubleExp = 1d, i => i.DoubleExp = 12345.6789d,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DoubleExp = newDouble }).UpdateAsync(),
            i => i.DoubleExp, 12345.6789d, "1.235E+004", 12350d);
        yield return new("FloatRounded", "e_floatRounded", i => i.FloatRounded = 1f, i => i.FloatRounded = 1.25f,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { FloatRounded = newFloat }).UpdateAsync(),
            i => i.FloatRounded, 1.25f, "1.2", 1.2f);
        yield return new("LevelNumber", "e_levelNumber", i => i.LevelNumber = EncryptedFormatE2eLevel.Low, i => i.LevelNumber = EncryptedFormatE2eLevel.High,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { LevelNumber = newLevel }).UpdateAsync(),
            i => i.LevelNumber, EncryptedFormatE2eLevel.High, "1", EncryptedFormatE2eLevel.High);
        // Format "N": the update wrote 32 digits, a Put writes Guid.ToString() with hyphens. Guid.TryParse reads both.
        yield return new("GuidN", "e_guidN", i => i.GuidN = OldGuid, i => i.GuidN = NewGuid,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { GuidN = newGuid }).UpdateAsync(),
            i => i.GuidN, NewGuid, "6f9619ff8b86d011b42d00c04fc964ff", NewGuid);
    }

    public EncryptedFormatUpdateRoundTripTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await EncryptedFormatE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private EncryptedFormatE2eTable TableWith(IFieldEncryptor encryptor)
        => new(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));

    private async Task<Dictionary<string, AttributeValue>> StoredAsync(string pk)
        => (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;

    private static string PlaintextOf(MockFieldEncryptor encryptor, string prop)
        => Encoding.UTF8.GetString(encryptor.EncryptCalls.Single(e => e.FieldName == prop).Plaintext);

    private static async Task<string> DecryptedAsync(MockFieldEncryptor encryptor, string prop, AttributeValue stored)
    {
        var call = encryptor.EncryptCalls.First(e => e.FieldName == prop);
        return Encoding.UTF8.GetString(await encryptor.DecryptAsync(stored.B.ToArray(), prop, call.Context));
    }

    // Proves: Put, then Update().Set(new value) (a captured value), then a read returns the new value, the plaintext that the
    // update encrypts equals the plaintext that a Put of the same value encrypts, and the stored ciphertext decrypts to it.
    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task Update_EncryptedPropertyWithAFormat_WritesWhatAPutWrites(string name, string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Cases[name];

        // What a Put hands to the encryptor for the new value
        var putEncryptor = new MockFieldEncryptor();
        var reference = new EncryptedFormatE2eItem { Pk = "ref" };
        c.AssignNew(reference);
        await TableWith(putEncryptor).EncryptedFormatE2eItems.Put(reference).PutAsync();
        var putText = PlaintextOf(putEncryptor, c.Prop);

        // Put with the old value, then update to the new value
        var updateEncryptor = new MockFieldEncryptor();
        var table = TableWith(updateEncryptor);
        var original = new EncryptedFormatE2eItem { Pk = "upd" };
        c.AssignOld(original);
        await table.EncryptedFormatE2eItems.Put(original).PutAsync();
        updateEncryptor.EncryptCalls.Clear();
        await c.Update(table, "upd");

        PlaintextOf(updateEncryptor, c.Prop).Should().Be(putText, $"the update of {c.Prop} must encrypt the text that a Put encrypts");
        var stored = (await StoredAsync("upd"))[c.Attr];
        stored.B.Should().NotBeNull($"{c.Prop} is [Encrypted]");
        (await DecryptedAsync(updateEncryptor, c.Prop, stored)).Should().Be(putText);

        var read = await table.EncryptedFormatE2eItems.Get("upd").GetItemAsync();
        c.Read(read!).Should().Be(c.Expected, $"{c.Prop} must read back as the updated value");
    }

    // Proves: a constant, a computed value and IfNotExists write the text of a Put, in one update that mixes several types.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task Update_ConstantComputedAndIfNotExistsValues_WriteWhatAPutWrites(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var baseDate = new DateOnly(2025, 3, 3);
        var baseInt = 1234566;

        var putEncryptor = new MockFieldEncryptor();
        await TableWith(putEncryptor).EncryptedFormatE2eItems.Put(new EncryptedFormatE2eItem
        {
            Pk = "ref", DateOnlyCompact = NewDate, IntGrouped = 1234567, DecimalRounded = 12345.6789m, DateTimeDate = NewDateTime, LongHex = 255L,
            IntPadded = 42,
        }).PutAsync();

        var encryptor = new MockFieldEncryptor();
        var table = TableWith(encryptor);
        await table.EncryptedFormatE2eItems.Update("forms").Set(x => new EncryptedFormatE2eItemUpdateModel
        {
            DateOnlyCompact = baseDate.AddDays(1),                                   // computed
            IntGrouped = Math.Max(baseInt, 1234567),                                 // computed
            DecimalRounded = 12345.6789m,                                            // constant
            DateTimeDate = new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Utc).AddTicks(4567), // constant and computed
            LongHex = x.LongHex.IfNotExists(255L),                                   // IfNotExists on a missing attribute
            IntPadded = 42,                                                          // constant
        }).UpdateAsync();

        foreach (var prop in new[] { "DateOnlyCompact", "IntGrouped", "DecimalRounded", "DateTimeDate", "LongHex", "IntPadded" })
        {
            PlaintextOf(encryptor, prop).Should().Be(PlaintextOf(putEncryptor, prop), prop);
        }

        var read = (await table.EncryptedFormatE2eItems.Get("forms").GetItemAsync())!;
        read.DateOnlyCompact.Should().Be(NewDate);
        read.IntGrouped.Should().Be(1234567);
        read.DecimalRounded.Should().Be(12345.6789m);
        read.DateTimeDate.Should().Be(NewDateTime);
        read.LongHex.Should().Be(255L);
        read.IntPadded.Should().Be(42);

        // IfNotExists on an attribute that exists keeps the stored value and encrypts the text of a Put for the default
        await table.EncryptedFormatE2eItems.Update("forms").Set(x => new EncryptedFormatE2eItemUpdateModel
        {
            DateOnlyCompact = x.DateOnlyCompact.IfNotExists(new DateOnly(2000, 1, 1)),
        }).UpdateAsync();
        (await table.EncryptedFormatE2eItems.Get("forms").GetItemAsync())!.DateOnlyCompact.Should().Be(NewDate);
    }

    // Proves: an update inside a transaction (and the update builder it wraps) writes the text of a Put.
    [Fact]
    public async Task TransactionUpdate_EncryptedPropertiesWithAFormat_WriteWhatAPutWrites()
    {
        var newDateTime = NewDateTime;
        var newDate = NewDate;
        var newDecimal = 1234567.891m;
        var putEncryptor = new MockFieldEncryptor();
        await TableWith(putEncryptor).EncryptedFormatE2eItems.Put(new EncryptedFormatE2eItem
        {
            Pk = "ref", DateTimeDate = NewDateTime, DateOnlyCompact = NewDate, DecimalGrouped = 1234567.891m,
        }).PutAsync();

        var encryptor = new MockFieldEncryptor();
        var table = TableWith(encryptor);
        await DynamoDbTransactions.Write
            .Add(table.EncryptedFormatE2eItems.Update("txn").Set(x => new EncryptedFormatE2eItemUpdateModel
            {
                DateTimeDate = newDateTime, DateOnlyCompact = newDate, DecimalGrouped = newDecimal,
            }))
            .ExecuteAsync();

        foreach (var prop in new[] { "DateTimeDate", "DateOnlyCompact", "DecimalGrouped" })
        {
            PlaintextOf(encryptor, prop).Should().Be(PlaintextOf(putEncryptor, prop), prop);
        }
        var read = (await table.EncryptedFormatE2eItems.Get("txn").GetItemAsync())!;
        read.DateTimeDate.Should().Be(NewDateTime);
        read.DateOnlyCompact.Should().Be(NewDate);
        read.DecimalGrouped.Should().Be(1234567.891m);
    }

    // Proves: an [Encrypted] DateTime with a Format that is the source of a computed non-key field is written by the computed-field
    // path of the translator, and that path writes the text of a Put too: the plaintext equals the Put's, the item reads back as the
    // new value, and the recomputed key equals the key a Put stores.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task Update_EncryptedComputedFieldSourceWithAFormat_WritesWhatAPutWrites(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var computedTableName = TableName + "-computed";
        await EncryptedFormatComputedE2eTable.CreateTableAsync(DynamoDb, computedTableName, new TableCreationOptions { WaitForActive = true });
        try
        {
            var putEncryptor = new MockFieldEncryptor();
            var putTable = new EncryptedFormatComputedE2eTable(DynamoDb, computedTableName, new FluentDynamoDbOptions().WithEncryption(putEncryptor));
            await putTable.EncryptedFormatComputedE2eItems.Put(new EncryptedFormatComputedE2eItem { Pk = "ref", Stamp = NewDateTime, Marker = "m" }).PutAsync();
            var putText = PlaintextOf(putEncryptor, "Stamp");
            var encryptor = new MockFieldEncryptor();
            var table = new EncryptedFormatComputedE2eTable(DynamoDb, computedTableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
            await table.EncryptedFormatComputedE2eItems.Put(new EncryptedFormatComputedE2eItem { Pk = "upd", Stamp = OldDateTime, Marker = "old" }).PutAsync();
            encryptor.EncryptCalls.Clear();
            var stamp = NewDateTime;
            var marker = "m";
            await table.EncryptedFormatComputedE2eItems.Update("upd")
                .Set(x => new EncryptedFormatComputedE2eItemUpdateModel { Stamp = stamp, Marker = marker }).UpdateAsync();
            PlaintextOf(encryptor, "Stamp").Should().Be(putText, "the computed-field path must encrypt the text that a Put encrypts");
            var items = new Dictionary<string, Dictionary<string, AttributeValue>>();
            foreach (var pk in new[] { "ref", "upd" })
            {
                items[pk] = (await DynamoDb.GetItemAsync(computedTableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
            }
            items["upd"]["day_key"].S.Should().Be(items["ref"]["day_key"].S, "the recomputed key is the key of a Put");
            (await DecryptedAsync(encryptor, "Stamp", items["upd"]["e_stamp"])).Should().Be(putText);
            var read = await table.EncryptedFormatComputedE2eItems.Get("upd").GetItemAsync();
            read!.Stamp.Should().Be(NewDateTime);
        }
        finally
        {
            try { await DynamoDb.DeleteTableAsync(computedTableName); }
            catch (ResourceNotFoundException) { }
        }
    }

    // Proves (control): a property that is not encrypted keeps the text of its Format, in a Put and in an update, so the two
    // store the same attribute value there.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task Update_PropertyThatIsNotEncrypted_StoresTheTextOfItsFormatLikeAPut(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var table = TableWith(new MockFieldEncryptor());
        var date = NewDateTime;
        var padded = 42;
        await table.EncryptedFormatE2eItems.Put(new EncryptedFormatE2eItem { Pk = "put", PlainDate = NewDateTime, PlainPadded = 42 }).PutAsync();
        await table.EncryptedFormatE2eItems.Update("upd")
            .Set(x => new EncryptedFormatE2eItemUpdateModel { PlainDate = date, PlainPadded = padded }).UpdateAsync();

        var put = await StoredAsync("put");
        var upd = await StoredAsync("upd");
        upd["plain_date"].S.Should().Be("2025-03-04").And.Be(put["plain_date"].S);
        upd["plain_padded"].S.Should().Be("00042").And.Be(put["plain_padded"].S);
    }

    // Proves: the text that an older update wrote (the text of the Format) is not what the current reader parses. Of the 17
    // encrypted properties, 11 throw a DynamoDbMappingException and 6 read a value (the number of an enum, a padded number, a Guid without
    // hyphens, a rounded number, an exponent text and a rounded float). The failure holds no plaintext: not the text of the Format, not the invariant text, in the
    // message, ToString(), Data, the mapping context or any inner exception.
    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task ItemWrittenByAnOlderUpdate_IsNotReadableByTheReader_AndTheFailureHoldsNoPlaintext(string name, string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Cases[name];
        var inner = new MockFieldEncryptor();
        var seeding = new SubstitutingEncryptor(inner, c.Prop, c.OlderUpdateText);
        var item = new EncryptedFormatE2eItem { Pk = "older" };
        c.AssignNew(item);
        await TableWith(seeding).EncryptedFormatE2eItems.Put(item).PutAsync();

        (await DecryptedAsync(inner, c.Prop, (await StoredAsync("older"))[c.Attr])).Should().Be(c.OlderUpdateText);

        var table = TableWith(inner);
        var failure = await Record.ExceptionAsync(() => table.EncryptedFormatE2eItems.Get("older").GetItemAsync());
        if (c.OlderUpdateReadsAs != null)
        {
            failure.Should().BeNull($"{c.Prop}: the reader accepts the text {c.OlderUpdateText}");
            var read = c.Read((await table.EncryptedFormatE2eItems.Get("older").GetItemAsync())!);
            read.Should().Be(c.OlderUpdateReadsAs, $"{c.Prop}: the value that the reader makes of {c.OlderUpdateText}");
        }
        else
        {
            failure.Should().BeOfType<DynamoDbMappingException>($"{c.Prop}: the reader does not accept the text {c.OlderUpdateText}");
            var putEncryptor = new MockFieldEncryptor();
            var reference = new EncryptedFormatE2eItem { Pk = "ref" };
            c.AssignNew(reference);
            await TableWith(putEncryptor).EncryptedFormatE2eItems.Put(reference).PutAsync();
            var putText = PlaintextOf(putEncryptor, c.Prop);
            var chain = ChainStrings(failure!).ToList();
            foreach (var marker in new[] { c.OlderUpdateText, putText })
            {
                chain.Should().NotContain(s => s.Contains(marker), $"the failure for {c.Prop} must not hold the text '{marker}'");
            }
        }
    }

    // Proves: the re-write job of DataMigration.md works. The item that an older update wrote is written again with an update (the
    // value comes from the application, or is parsed from the decrypted text of the Format), and it reads as the value afterwards.
    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task ItemWrittenByAnOlderUpdate_IsReadableAgainWhenAnUpdateWritesItAgain(string name, string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Cases[name];
        var inner = new MockFieldEncryptor();
        var item = new EncryptedFormatE2eItem { Pk = "older" };
        c.AssignOld(item);
        await TableWith(new SubstitutingEncryptor(inner, c.Prop, c.OlderUpdateText)).EncryptedFormatE2eItems.Put(item).PutAsync();

        var table = TableWith(inner);
        await c.Update(table, "older");

        c.Read((await table.EncryptedFormatE2eItems.Get("older").GetItemAsync())!).Should().Be(c.Expected);
    }

    // Proves: the count in the comment of the test above (11 fail, 6 read a value).
    [Fact]
    public void OlderUpdateText_ThrowsForElevenOfSeventeenProperties()
    {
        Cases.Values.Count(c => c.OlderUpdateReadsAs == null).Should().Be(11);
        Cases.Values.Count(c => c.OlderUpdateReadsAs != null).Should().Be(6);
        Cases.Should().HaveCount(17);
    }

    private static IEnumerable<string> ChainStrings(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Exception>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var ex = pending.Pop();
            if (!seen.Add(ex)) continue;
            yield return ex.GetType().Name;
            yield return ex.Message;
            yield return ex.ToString();
            foreach (System.Collections.DictionaryEntry entry in ex.Data)
                yield return $"{entry.Key}={entry.Value}";
            if (ex is DynamoDbMappingException mapping)
            {
                foreach (var kvp in mapping.Context)
                    yield return $"{kvp.Key}={kvp.Value}";
                foreach (var kvp in mapping.DynamoDbItem ?? new Dictionary<string, AttributeValue>())
                    yield return kvp.Value.B != null ? Encoding.UTF8.GetString(kvp.Value.B.ToArray()) : kvp.Value.S ?? kvp.Value.N ?? string.Empty;
            }
            if (ex is AggregateException aggregate)
                foreach (var e in aggregate.InnerExceptions) pending.Push(e);
            if (ex.InnerException != null) pending.Push(ex.InnerException);
        }
    }

    /// <summary>Encrypts <c>substitute</c> instead of the plaintext of one field and passes everything else through.</summary>
    private sealed class SubstitutingEncryptor : IFieldEncryptor
    {
        private readonly IFieldEncryptor _inner;
        private readonly string _fieldName;
        private readonly string _substitute;

        public SubstitutingEncryptor(IFieldEncryptor inner, string fieldName, string substitute)
        {
            _inner = inner;
            _fieldName = fieldName;
            _substitute = substitute;
        }

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => _inner.EncryptAsync(fieldName == _fieldName ? Encoding.UTF8.GetBytes(_substitute) : plaintext, fieldName, context, cancellationToken);

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => _inner.DecryptAsync(ciphertext, fieldName, context, cancellationToken);
    }
}
