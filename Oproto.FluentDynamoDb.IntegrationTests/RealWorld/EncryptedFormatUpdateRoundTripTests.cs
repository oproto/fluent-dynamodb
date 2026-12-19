using System.Text;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #425: a <c>Format</c> on an <c>[Encrypted]</c> property is applied before the value is encrypted, in a Put and in
/// <c>Update(...).Set(...)</c>: both encrypt the text of the <c>Format</c> (what a property that is not encrypted stores), and the
/// reader parses it, then falls back to the invariant text that a Put of an earlier 1.2 build wrote (1.1.1 wrote culture text for dates and numbers, DataMigration group 1). For every type, the item is stored
/// with a Put, the property is updated, and the item is read back: the plaintext that the update hands to the encryptor and the
/// plaintext of the stored ciphertext must equal what a Put of the same value hands to it, and equal the text of the Format. The
/// same holds for a constant, a computed value, <c>IfNotExists</c> and an update inside a transaction. Items that an older version
/// wrote (a Put without the Format, an update with it) are read back, a text that matches neither form is rejected without
/// holding it, and the async read terminals (query, projection, batch, transaction, PartiQL, operation context, composite) share
/// the generated read. A property that is not encrypted keeps the text of its <c>Format</c>. Runs against DynamoDB Local with an
/// in-memory encryptor under en-US and de-DE.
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
        string Text,
        object? ReadBack,
        string OldPutText,
        object OldPutReadBack,
        string OlderUpdateText,
        bool Original = true);
    private static readonly DateTime OldDateTime = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly DateTime NewDateTime = new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Utc).AddTicks(4567);
    private static readonly DateTime NewClock = new DateTime(2025, 3, 4, 9, 30, 15, DateTimeKind.Unspecified).AddTicks(1234567);
    private static readonly DateTime NewLocal = DateTime.SpecifyKind(new DateTime(2025, 3, 4, 9, 30, 0), DateTimeKind.Local);
    private static readonly DateTimeOffset OldOffset = new(2024, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly DateTimeOffset NewOffset = new(2025, 3, 4, 9, 30, 15, 123, TimeSpan.FromMinutes(330));
    private static readonly DateOnly OldDate = new(2024, 1, 2);
    private static readonly DateOnly NewDate = new(2025, 3, 4);
    private static readonly TimeOnly OldTime = new(1, 2, 3);
    private static readonly Guid OldGuid = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid NewGuid = new("6f9619ff-8b86-d011-b42d-00c04fc964ff");
    private static readonly TimeOnly NewTime = new TimeOnly(14, 30, 45, 123).Add(TimeSpan.FromTicks(4567));
    private static readonly string FloatText = 1.25f.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
    private const string Secret = "SECRET-12/28/1990-9f3";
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
    // Text: what a Put and an update encrypt now. ReadBack: what a read of that text returns (a value that the Format keeps; null
    // when the text cannot be read back: hexadecimal with a letter, as on a plain property).
    // OldPutText / OldPutReadBack: the invariant text that a Put of an earlier 1.2 build encrypted (an invariant-form compatibility case, not a 1.1.1 sample), and what the fallback reads from it.
    // OlderUpdateText: what Update(...).Set(...) of 1.1.1 and earlier 1.2 builds wrote (the Format applied to the new value).
    private static IEnumerable<Case> BuildCases()
    {
        var newDateTime = NewDateTime;
        var newOffset = NewOffset;
        var newDate = NewDate;
        var newTime = NewTime;
        var newInt = 1234567;
        var newPadded = 42;
        var newLong = 255L;
        var newLongDigits = 4096L;
        var newDecimal = 1234567.891m;
        var newRounded = 12345.6789m;
        var newDouble = 12345.6789d;
        var newFloat = 1.25f;
        var newLevel = EncryptedFormatE2eLevel.High;
        var newGuid = NewGuid;
        var newLocal = NewLocal;
        var newText = "abc";
        const string fullUtc = "2025-03-04T09:30:15.1234567Z";
        yield return new("DateTimeDate", "e_dateTimeDate", i => i.DateTimeDate = OldDateTime, i => i.DateTimeDate = NewDateTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeDate = newDateTime }).UpdateAsync(),
            i => i.DateTimeDate, "2025-03-04", new DateTime(2025, 3, 4), fullUtc, NewClock, "2025-03-04");
        yield return new("DateTimeUtc", "e_dateTimeUtc", i => i.DateTimeUtc = OldDateTime, i => i.DateTimeUtc = NewDateTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeUtc = newDateTime }).UpdateAsync(),
            i => i.DateTimeUtc, "2025-03-04 09:30", new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc), fullUtc, NewDateTime, "2025-03-04 09:30");
        yield return new("DateTimeMinuteN", "e_dateTimeMinuteN", i => i.DateTimeMinuteN = OldDateTime, i => i.DateTimeMinuteN = NewDateTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeMinuteN = newDateTime }).UpdateAsync(),
            i => i.DateTimeMinuteN, "2025-03-04 09:30", new DateTime(2025, 3, 4, 9, 30, 0), fullUtc, NewClock, "2025-03-04 09:30");
        yield return new("DateTimeZ", "e_dateTimeZ", i => i.DateTimeZ = OldDateTime, i => i.DateTimeZ = NewDateTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeZ = newDateTime }).UpdateAsync(),
            i => i.DateTimeZ, "2025-03-04T09:30:15.123Z", new DateTime(2025, 3, 4, 9, 30, 15, 123), fullUtc, NewClock, "2025-03-04T09:30:15.123Z");
        yield return new("Offset", "e_offset", i => i.Offset = OldOffset, i => i.Offset = NewOffset,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { Offset = newOffset }).UpdateAsync(),
            i => i.Offset, "2025-03-04 09:30 +05:30", new DateTimeOffset(2025, 3, 4, 9, 30, 0, TimeSpan.FromMinutes(330)),
            "2025-03-04T09:30:15.1230000+05:30", NewOffset, "2025-03-04 09:30 +05:30");
        yield return new("DateOnlyCompact", "e_dateOnly", i => i.DateOnlyCompact = OldDate, i => i.DateOnlyCompact = NewDate,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateOnlyCompact = newDate }).UpdateAsync(),
            i => i.DateOnlyCompact, "20250304", NewDate, "2025-03-04", NewDate, "20250304");
        yield return new("TimeOnlyMinute", "e_timeOnly", i => i.TimeOnlyMinute = OldTime, i => i.TimeOnlyMinute = NewTime,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { TimeOnlyMinute = newTime }).UpdateAsync(),
            i => i.TimeOnlyMinute, "14:30", new TimeOnly(14, 30), "14:30:45.1234567", NewTime, "14:30");
        yield return new("IntGrouped", "e_intGrouped", i => i.IntGrouped = 7, i => i.IntGrouped = 1234567,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { IntGrouped = newInt }).UpdateAsync(),
            i => i.IntGrouped, "1,234,567", 1234567, "1234567", 1234567, "1,234,567");
        yield return new("IntPadded", "e_intPadded", i => i.IntPadded = 7, i => i.IntPadded = 42,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { IntPadded = newPadded }).UpdateAsync(),
            i => i.IntPadded, "00042", 42, "42", 42, "00042");
        // Hexadecimal with a letter cannot be read back, as on a plain property (the text of the old Put, "255", still reads)
        yield return new("LongHex", "e_longHex", i => i.LongHex = 1L, i => i.LongHex = 255L,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { LongHex = newLong }).UpdateAsync(),
            i => i.LongHex, "FF", null, "255", 255L, "FF");
        yield return new("DecimalGrouped", "e_decimalGrouped", i => i.DecimalGrouped = 1m, i => i.DecimalGrouped = 1234567.891m,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DecimalGrouped = newDecimal }).UpdateAsync(),
            i => i.DecimalGrouped, "1,234,567.89", 1234567.89m, "1234567.891", 1234567.891m, "1,234,567.89");
        yield return new("DecimalRounded", "e_decimalRounded", i => i.DecimalRounded = 1m, i => i.DecimalRounded = 12345.6789m,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DecimalRounded = newRounded }).UpdateAsync(),
            i => i.DecimalRounded, "12345.68", 12345.68m, "12345.6789", 12345.6789m, "12345.68");
        yield return new("DecimalGroupedN", "e_decimalGroupedN", i => i.DecimalGroupedN = 1m, i => i.DecimalGroupedN = 1234567.891m,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DecimalGroupedN = newDecimal }).UpdateAsync(),
            i => i.DecimalGroupedN, "1,234,567.89", 1234567.89m, "1234567.891", 1234567.891m, "1,234,567.89");
        yield return new("DoubleExp", "e_doubleExp", i => i.DoubleExp = 1d, i => i.DoubleExp = 12345.6789d,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DoubleExp = newDouble }).UpdateAsync(),
            i => i.DoubleExp, "1.235E+004", 12350d, "12345.6789", 12345.6789d, "1.235E+004");
        yield return new("FloatRounded", "e_floatRounded", i => i.FloatRounded = 1f, i => i.FloatRounded = 1.25f,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { FloatRounded = newFloat }).UpdateAsync(),
            i => i.FloatRounded, FloatText, float.Parse(FloatText, System.Globalization.CultureInfo.InvariantCulture), "1.25", 1.25f, FloatText);
        yield return new("LevelNumber", "e_levelNumber", i => i.LevelNumber = EncryptedFormatE2eLevel.Low, i => i.LevelNumber = EncryptedFormatE2eLevel.High,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { LevelNumber = newLevel }).UpdateAsync(),
            i => i.LevelNumber, "1", EncryptedFormatE2eLevel.High, "High", EncryptedFormatE2eLevel.High, "1");
        // Guid has no Format on a plain property: the Format "N" is ignored (the Put text has hyphens), and the 32 digits that an older
        // update wrote still parse
        yield return new("GuidN", "e_guidN", i => i.GuidN = OldGuid, i => i.GuidN = NewGuid,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { GuidN = newGuid }).UpdateAsync(),
            i => i.GuidN, NewGuid.ToString(), NewGuid, NewGuid.ToString(), NewGuid, "6f9619ff8b86d011b42d00c04fc964ff");
        // Added by the rework
        yield return new("LongHexDigits", "e_longHexDigits", i => i.LongHexDigits = 1L, i => i.LongHexDigits = 4096L,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { LongHexDigits = newLongDigits }).UpdateAsync(),
            i => i.LongHexDigits, "1000", 1000L, "4096", 4096L, "1000", Original: false);   // 4096 is written as the hexadecimal text 1000 and reads as the number 1000
        yield return new("DateOnlyDotted", "e_dateOnlyDotted", i => i.DateOnlyDotted = OldDate, i => i.DateOnlyDotted = NewDate,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateOnlyDotted = newDate }).UpdateAsync(),
            i => i.DateOnlyDotted, "04.03.2025", NewDate, "2025-03-04", NewDate, "04.03.2025", Original: false);
        // A Format with the shape of the old text and permuted fields: the old text reads under the Format (the 3rd of April)
        yield return new("DateOnlyDayFirstIso", "e_dateOnlyDayFirstIso", i => i.DateOnlyDayFirstIso = OldDate, i => i.DateOnlyDayFirstIso = NewDate,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateOnlyDayFirstIso = newDate }).UpdateAsync(),
            i => i.DateOnlyDayFirstIso, "2025-04-03", NewDate, "2025-03-04", new DateOnly(2025, 4, 3), "2025-04-03", Original: false);
        yield return new("DateTimeLocal", "e_dateTimeLocal", i => i.DateTimeLocal = NewLocal.AddDays(-1), i => i.DateTimeLocal = NewLocal,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { DateTimeLocal = newLocal }).UpdateAsync(),
            i => i.DateTimeLocal, "2025-03-04 09:30", NewLocal, NewLocal.ToString("O", System.Globalization.CultureInfo.InvariantCulture), NewLocal, "2025-03-04 09:30", Original: false);
        yield return new("TextX", "e_textX", i => i.TextX = "old", i => i.TextX = "abc",
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { TextX = newText }).UpdateAsync(),
            i => i.TextX, "abc", "abc", "abc", "abc", "abc", Original: false);
        yield return new("LevelX", "e_levelX", i => i.LevelX = EncryptedFormatE2eLevel.Low, i => i.LevelX = EncryptedFormatE2eLevel.High,
            (t, pk) => t.EncryptedFormatE2eItems.Update(pk).Set(x => new EncryptedFormatE2eItemUpdateModel { LevelX = newLevel }).UpdateAsync(),
            i => i.LevelX, "High", EncryptedFormatE2eLevel.High, "High", EncryptedFormatE2eLevel.High, "00000001", Original: false);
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

    private async Task AssertReadsBackAsync(EncryptedFormatE2eTable table, string pk, Case c, object? expected, string because)
    {
        if (expected == null)
        {
            var failure = await Record.ExceptionAsync(() => table.EncryptedFormatE2eItems.Get(pk).GetItemAsync());
            failure.Should().BeOfType<DynamoDbMappingException>($"{c.Prop}: {because}");
            return;
        }
        var read = await table.EncryptedFormatE2eItems.Get(pk).GetItemAsync();
        c.Read(read!).Should().Be(expected, $"{c.Prop}: {because}");
    }
    // Proves: a Put encrypts the text of the Format (what a property that is not encrypted stores), the stored ciphertext decrypts to
    // it, and the read parses it: the value that the Format keeps comes back (a rounded number, a date without its time).
    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task Put_EncryptedPropertyWithAFormat_EncryptsTheTextOfTheFormat(string name, string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Cases[name];
        var encryptor = new MockFieldEncryptor();
        var table = TableWith(encryptor);
        var item = new EncryptedFormatE2eItem { Pk = "put" };
        c.AssignNew(item);
        await table.EncryptedFormatE2eItems.Put(item).PutAsync();
        PlaintextOf(encryptor, c.Prop).Should().Be(c.Text, $"the Put of {c.Prop} must encrypt the text of the Format");
        (await DecryptedAsync(encryptor, c.Prop, (await StoredAsync("put"))[c.Attr])).Should().Be(c.Text);
        await AssertReadsBackAsync(table, "put", c, c.ReadBack, $"must read back the text {c.Text}");
    }
    // Proves: Put, then Update().Set(new value) (a captured value), then a read returns the value, the plaintext that the
    // update encrypts equals the plaintext that a Put of the same value encrypts, and it is the text of the Format.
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
        putText.Should().Be(c.Text);
        var stored = (await StoredAsync("upd"))[c.Attr];
        stored.B.Should().NotBeNull($"{c.Prop} is [Encrypted]");
        (await DecryptedAsync(updateEncryptor, c.Prop, stored)).Should().Be(putText);
        await AssertReadsBackAsync(table, "upd", c, c.ReadBack, "must read back the updated value");
    }
    // Proves: an item that a Put of an earlier 1.2 build wrote (the invariant text, no Format; 1.1.1 culture text is DataMigration group 1) reads through the fallback, as the value that the
    // reader made of it before. DateOnlyDayFirstIso is the pinned case where the text has the shape of the Format with permuted fields.
    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task ItemWrittenByAnOlderPut_ReadsThroughTheFallback(string name, string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Cases[name];
        var inner = new MockFieldEncryptor();
        var item = new EncryptedFormatE2eItem { Pk = "older" };
        c.AssignNew(item);
        await TableWith(new SubstitutingEncryptor(inner, c.Prop, c.OldPutText)).EncryptedFormatE2eItems.Put(item).PutAsync();
        (await DecryptedAsync(inner, c.Prop, (await StoredAsync("older"))[c.Attr])).Should().Be(c.OldPutText);
        await AssertReadsBackAsync(TableWith(inner), "older", c, c.OldPutReadBack, $"the old text {c.OldPutText} must read");
    }
    // Proves: an item that an older Update wrote (the text of the Format applied to the new value) reads now when that text matches the
    // Format of the property: 16 of the 17 formats that threw before. The 3 rounded numbers read their rounded value, as they were
    // stored. Hexadecimal text with a letter ("FF") still throws, and the failure holds no plaintext.
    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task ItemWrittenByAnOlderUpdate_ReadsWhenTheTextMatchesTheFormat(string name, string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Cases[name];
        var inner = new MockFieldEncryptor();
        var item = new EncryptedFormatE2eItem { Pk = "older" };
        c.AssignNew(item);
        await TableWith(new SubstitutingEncryptor(inner, c.Prop, c.OlderUpdateText)).EncryptedFormatE2eItems.Put(item).PutAsync();
        var table = TableWith(inner);
        await AssertReadsBackAsync(table, "older", c, c.ReadBack, $"the text {c.OlderUpdateText} of an older update");
        if (c.ReadBack == null)
        {
            var failure = await Record.ExceptionAsync(() => table.EncryptedFormatE2eItems.Get("older").GetItemAsync());
            ChainStrings(failure!).Should().NotContain(t => t.Contains(c.OlderUpdateText + "\"") || t.Contains($"'{c.OlderUpdateText}'"));
        }
    }
    // Proves: a text that matches neither the Format nor the invariant form is rejected, and the exception chain holds no part of it.
    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task ATextOfNeitherForm_IsRejected_WithoutTheText(string name, string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Cases[name];
        if (c.Prop == "TextX")
            return;   // a string reads any text
        foreach (var text in new[] { Secret, "1234,5", "01/02/2024 10:00:00" })
        {
            var inner = new MockFieldEncryptor();
            var item = new EncryptedFormatE2eItem { Pk = "bad" };
            c.AssignNew(item);
            await TableWith(new SubstitutingEncryptor(inner, c.Prop, text)).EncryptedFormatE2eItems.Put(item).PutAsync();
            var failure = await Record.ExceptionAsync(() => TableWith(inner).EncryptedFormatE2eItems.Get("bad").GetItemAsync());
            failure.Should().BeOfType<DynamoDbMappingException>($"{c.Prop} must not read '{text.Length}' characters of another text");
            ChainStrings(failure!).Should().NotContain(t => t.Contains("SECRET-") || t.Contains("12/28/1990") || t.Contains("1234,5") || t.Contains("01/02/2024"),
                $"the failure for {c.Prop} must not hold the decrypted text");
        }
    }
    // Proves: a constant, a computed value and IfNotExists write the text of the Format (as a Put), in one update that mixes several types.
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
            Pk = "ref", DateOnlyCompact = NewDate, IntGrouped = 1234567, DecimalRounded = 12345.6789m, DateTimeDate = NewDateTime, DateOnlyDotted = NewDate,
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
            DateOnlyDotted = x.DateOnlyDotted.IfNotExists(NewDate),                  // IfNotExists on a missing attribute
            IntPadded = 42,                                                          // constant
        }).UpdateAsync();

        foreach (var prop in new[] { "DateOnlyCompact", "IntGrouped", "DecimalRounded", "DateTimeDate", "DateOnlyDotted", "IntPadded" })
        {
            PlaintextOf(encryptor, prop).Should().Be(PlaintextOf(putEncryptor, prop), prop);
        }

        var read = (await table.EncryptedFormatE2eItems.Get("forms").GetItemAsync())!;
        read.DateOnlyCompact.Should().Be(NewDate);
        read.IntGrouped.Should().Be(1234567);
        read.DecimalRounded.Should().Be(12345.68m, "F2 rounds on a plain property as well");
        read.DateTimeDate.Should().Be(new DateTime(2025, 3, 4), "yyyy-MM-dd keeps the date");
        read.DateOnlyDotted.Should().Be(NewDate);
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
        read.DateTimeDate.Should().Be(new DateTime(2025, 3, 4));
        read.DateOnlyCompact.Should().Be(NewDate);
        read.DecimalGrouped.Should().Be(1234567.89m);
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
            read!.Stamp.Should().Be(new DateTime(2025, 3, 4), "yyyy-MM-dd keeps the date");
            putText.Should().Be("2025-03-04");
        }
        finally
        {
            try { await DynamoDb.DeleteTableAsync(computedTableName); }
            catch (ResourceNotFoundException) { }
        }
    }

    // Proves: encrypted computed-field sources of a number, DateOnly, enum and decimal type with a Format are written by the
    // computed-field path with the text that a Put encrypts, and the item reads back.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task Update_EncryptedComputedFieldSourcesOfOtherTypes_WriteWhatAPutWrites(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var mixedTableName = TableName + "-mixed";
        await EncryptedFormatComputedMixedE2eTable.CreateTableAsync(DynamoDb, mixedTableName, new TableCreationOptions { WaitForActive = true });
        try
        {
            var putEncryptor = new MockFieldEncryptor();
            var putTable = new EncryptedFormatComputedMixedE2eTable(DynamoDb, mixedTableName, new FluentDynamoDbOptions().WithEncryption(putEncryptor));
            await putTable.EncryptedFormatComputedMixedE2eItems.Put(new EncryptedFormatComputedMixedE2eItem
            {
                Pk = "ref", Count = 42, Day = NewDate, Level = EncryptedFormatE2eLevel.High, Amount = 1234567.89m
            }).PutAsync();
            var encryptor = new MockFieldEncryptor();
            var table = new EncryptedFormatComputedMixedE2eTable(DynamoDb, mixedTableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
            await table.EncryptedFormatComputedMixedE2eItems.Put(new EncryptedFormatComputedMixedE2eItem
            {
                Pk = "upd", Count = 1, Day = OldDate, Level = EncryptedFormatE2eLevel.Low, Amount = 1m
            }).PutAsync();
            encryptor.EncryptCalls.Clear();
            var day = NewDate;
            var amount = 1234567.89m;
            await table.EncryptedFormatComputedMixedE2eItems.Update("upd")
                .Set(x => new EncryptedFormatComputedMixedE2eItemUpdateModel { Count = 42, Day = day, Level = EncryptedFormatE2eLevel.High, Amount = amount })
                .UpdateAsync();
            foreach (var prop in new[] { "Count", "Day", "Level", "Amount" })
            {
                PlaintextOf(encryptor, prop).Should().Be(PlaintextOf(putEncryptor, prop), $"the computed-field path must encrypt the text that a Put encrypts for {prop}");
            }
            PlaintextOf(encryptor, "Count").Should().Be("00042");
            PlaintextOf(encryptor, "Day").Should().Be("04.03.2025");
            PlaintextOf(encryptor, "Level").Should().Be("1");
            PlaintextOf(encryptor, "Amount").Should().Be("1,234,567.89");
            var key = (await DynamoDb.GetItemAsync(mixedTableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "upd" } })).Item["mix_key"].S;
            var refKey = (await DynamoDb.GetItemAsync(mixedTableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "ref" } })).Item["mix_key"].S;
            key.Should().Be(refKey, "the recomputed key is the key of a Put");
            var read = await table.EncryptedFormatComputedMixedE2eItems.Get("upd").GetItemAsync();
            read!.Count.Should().Be(42);
            read.Day.Should().Be(NewDate);
            read.Level.Should().Be(EncryptedFormatE2eLevel.High);
            read.Amount.Should().Be(1234567.89m);
        }
        finally
        {
            try { await DynamoDb.DeleteTableAsync(mixedTableName); }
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

    // Proves: of the 17 formats of the first version of these tests, the text of an older update reads for 16 (13 the value of the
    // Format, 3 a rounded number) and throws for one (hexadecimal with a letter). Before the rework 11 threw and 6 read a value.
    [Fact]
    public void OlderUpdateText_ReadsForSixteenOfSeventeenProperties()
    {
        var original = Cases.Values.Where(c => c.Original).ToList();
        original.Should().HaveCount(17);
        original.Count(c => c.ReadBack == null).Should().Be(1);
        original.Count(c => c.ReadBack != null).Should().Be(16);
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
