using System.Globalization;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// Proves that a value assigned to an <c>[Encrypted]</c> property through <c>Update(...).Set(...)</c> is encrypted
/// for every scalar type, not only string. The stored attribute must be ciphertext (B), never the typed N, S or BOOL,
/// the plaintext handed to the encryptor must equal what a Put hands to it, and the generated read mapper must
/// decrypt it back to the assigned value. Runs under the invariant culture and de-DE. Runs against DynamoDB Local
/// with an in-memory encryptor, no AWS call is made.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "EncryptedUpdate")]
public class EncryptedUpdateRoundTripTests : IntegrationTestBase
{
    private sealed record Case(
        string Prop,
        string Attr,
        Action<EncryptedScalarsE2eItem> Assign,
        Func<EncryptedScalarsE2eTable, string, Task> Update,
        Func<EncryptedScalarsE2eItem, object?> Read,
        object Expected);

    private static readonly Guid SampleGuid = Guid.Parse("3f2504e0-4f89-41d3-9a0c-0305e82c3301");
    private static readonly DateTime SampleDateTime = new(2024, 12, 25, 14, 30, 45);
    private static readonly DateTimeOffset SampleOffset = new(2024, 12, 25, 14, 30, 45, TimeSpan.FromHours(2));
    private static readonly DateOnly SampleDate = new(2024, 12, 28);
    private static readonly TimeOnly SampleTime = new(14, 30);
    // Negative, with days, hours and ticks: the stored text must be the signed tick count.
    private static readonly TimeSpan SampleSpan = -(TimeSpan.FromDays(2) + TimeSpan.FromHours(3) + TimeSpan.FromTicks(7));

    // Date and time values are already strings in an update (ISO 8601, lossless and culture independent), so the
    // update keeps that text. The generated read mapper parses it in any culture. Every other type must equal a Put.
    private static readonly Dictionary<string, string> IsoText = new()
    {
        ["DateTimeV"] = "2024-12-25T14:30:45.0000000",
        ["DateTimeN"] = "2024-12-25T14:30:45.0000000",
        ["DateTimeOffsetV"] = "2024-12-25T14:30:45.0000000+02:00",
        ["DateTimeOffsetN"] = "2024-12-25T14:30:45.0000000+02:00",
        ["DateOnlyV"] = "2024-12-28",
        ["DateOnlyN"] = "2024-12-28",
        ["TimeOnlyV"] = "14:30:00.0000000",
        ["TimeOnlyN"] = "14:30:00.0000000",
    };

    private static readonly Dictionary<string, Case> Cases = BuildCases().ToDictionary(c => c.Prop);

    public static TheoryData<string, string> CaseNames
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var culture in new[] { "", "de-DE" })
                foreach (var name in Cases.Keys)
                    data.Add(name, culture);
            return data;
        }
    }

    private static IEnumerable<Case> BuildCases()
    {
        yield return new("IntV", "e_int", i => i.IntV = 42,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { IntV = 42 }).UpdateAsync(),
            i => i.IntV, 42);
        yield return new("IntN", "e_intN", i => i.IntN = 42,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { IntN = 42 }).UpdateAsync(),
            i => i.IntN, 42);
        yield return new("LongV", "e_long", i => i.LongV = 5_000_000_000L,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { LongV = 5_000_000_000L }).UpdateAsync(),
            i => i.LongV, 5_000_000_000L);
        yield return new("LongN", "e_longN", i => i.LongN = 5_000_000_000L,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { LongN = 5_000_000_000L }).UpdateAsync(),
            i => i.LongN, 5_000_000_000L);
        yield return new("DecimalV", "e_decimal", i => i.DecimalV = 1234.5m,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DecimalV = 1234.5m }).UpdateAsync(),
            i => i.DecimalV, 1234.5m);
        yield return new("DecimalN", "e_decimalN", i => i.DecimalN = 1234.5m,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DecimalN = 1234.5m }).UpdateAsync(),
            i => i.DecimalN, 1234.5m);
        yield return new("DoubleV", "e_double", i => i.DoubleV = 2.5,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DoubleV = 2.5 }).UpdateAsync(),
            i => i.DoubleV, 2.5);
        yield return new("DoubleN", "e_doubleN", i => i.DoubleN = 2.5,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DoubleN = 2.5 }).UpdateAsync(),
            i => i.DoubleN, 2.5);
        yield return new("BoolV", "e_bool", i => i.BoolV = true,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { BoolV = true }).UpdateAsync(),
            i => i.BoolV, true);
        yield return new("BoolN", "e_boolN", i => i.BoolN = true,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { BoolN = true }).UpdateAsync(),
            i => i.BoolN, true);
        yield return new("DateTimeV", "e_dateTime", i => i.DateTimeV = SampleDateTime,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DateTimeV = SampleDateTime }).UpdateAsync(),
            i => i.DateTimeV, SampleDateTime);
        yield return new("DateTimeN", "e_dateTimeN", i => i.DateTimeN = SampleDateTime,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DateTimeN = SampleDateTime }).UpdateAsync(),
            i => i.DateTimeN, SampleDateTime);
        yield return new("DateTimeOffsetV", "e_dto", i => i.DateTimeOffsetV = SampleOffset,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DateTimeOffsetV = SampleOffset }).UpdateAsync(),
            i => i.DateTimeOffsetV, SampleOffset);
        yield return new("DateTimeOffsetN", "e_dtoN", i => i.DateTimeOffsetN = SampleOffset,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DateTimeOffsetN = SampleOffset }).UpdateAsync(),
            i => i.DateTimeOffsetN, SampleOffset);
        yield return new("GuidV", "e_guid", i => i.GuidV = SampleGuid,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { GuidV = SampleGuid }).UpdateAsync(),
            i => i.GuidV, SampleGuid);
        yield return new("GuidN", "e_guidN", i => i.GuidN = SampleGuid,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { GuidN = SampleGuid }).UpdateAsync(),
            i => i.GuidN, SampleGuid);
        yield return new("DateOnlyV", "e_dateOnly", i => i.DateOnlyV = SampleDate,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DateOnlyV = SampleDate }).UpdateAsync(),
            i => i.DateOnlyV, SampleDate);
        yield return new("DateOnlyN", "e_dateOnlyN", i => i.DateOnlyN = SampleDate,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { DateOnlyN = SampleDate }).UpdateAsync(),
            i => i.DateOnlyN, SampleDate);
        yield return new("TimeOnlyV", "e_timeOnly", i => i.TimeOnlyV = SampleTime,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { TimeOnlyV = SampleTime }).UpdateAsync(),
            i => i.TimeOnlyV, SampleTime);
        yield return new("TimeOnlyN", "e_timeOnlyN", i => i.TimeOnlyN = SampleTime,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { TimeOnlyN = SampleTime }).UpdateAsync(),
            i => i.TimeOnlyN, SampleTime);
        yield return new("CharV", "e_char", i => i.CharV = 'z',
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { CharV = 'z' }).UpdateAsync(),
            i => i.CharV, 'z');
        yield return new("CharN", "e_charN", i => i.CharN = 'z',
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { CharN = 'z' }).UpdateAsync(),
            i => i.CharN, 'z');
        yield return new("TimeSpanV", "e_timeSpan", i => i.TimeSpanV = SampleSpan,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { TimeSpanV = SampleSpan }).UpdateAsync(),
            i => i.TimeSpanV, SampleSpan);
        yield return new("TimeSpanN", "e_timeSpanN", i => i.TimeSpanN = SampleSpan,
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { TimeSpanN = SampleSpan }).UpdateAsync(),
            i => i.TimeSpanN, SampleSpan);
        yield return new("StringV", "e_string", i => i.StringV = "secret",
            (t, pk) => t.EncryptedScalarsE2eItems.Update(pk).Set(x => new EncryptedScalarsE2eItemUpdateModel { StringV = "secret" }).UpdateAsync(),
            i => i.StringV, "secret");
    }

    public EncryptedUpdateRoundTripTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await EncryptedScalarsE2eTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private EncryptedScalarsE2eTable TableWith(MockFieldEncryptor encryptor)
        => new(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));

    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task Update_EncryptedProperty_StoresCiphertextThatTheGeneratedReadDecrypts(string name, string culture)
    {
        var c = Cases[name];
        var previous = CultureInfo.CurrentCulture;
        if (culture.Length > 0)
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            // What a Put hands to the encryptor for this value.
            var putEncryptor = new MockFieldEncryptor();
            var putItem = new EncryptedScalarsE2eItem { Pk = "put" };
            c.Assign(putItem);
            await TableWith(putEncryptor).EncryptedScalarsE2eItems.Put(putItem).PutAsync();
            var putPlaintext = putEncryptor.EncryptCalls.Single(e => e.FieldName == c.Prop).Plaintext;

            // The update of the same value.
            var updateEncryptor = new MockFieldEncryptor();
            var table = TableWith(updateEncryptor);
            await c.Update(table, "upd");

            var raw = (await DynamoDb.GetItemAsync(TableName,
                new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "upd" } })).Item[c.Attr];
            raw.B.Should().NotBeNull($"{c.Prop} is [Encrypted], so the update must store ciphertext");
            raw.N.Should().BeNull();
            raw.S.Should().BeNull();
            raw.BOOL.Should().BeNull();
            raw.NULL.Should().NotBe(true);

            var updatePlaintext = updateEncryptor.EncryptCalls.Single(e => e.FieldName == c.Prop).Plaintext;
            if (IsoText.TryGetValue(c.Prop, out var iso))
                System.Text.Encoding.UTF8.GetString(updatePlaintext).Should().Be(iso);
            else
                updatePlaintext.Should().Equal(putPlaintext, "the update must encrypt the same text a Put encrypts");

            var read = await table.EncryptedScalarsE2eItems.Get("upd").GetItemAsync();
            c.Read(read!).Should().Be(c.Expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // The transaction write builder encrypts the update's parameters through the same path.
    [Fact]
    public async Task TransactionUpdate_EncryptedNumberAndTimeSpan_StoreCiphertext()
    {
        var encryptor = new MockFieldEncryptor();
        var table = TableWith(encryptor);

        await DynamoDbTransactions.Write
            .Add(table.EncryptedScalarsE2eItems.Update("txn")
                .Set(x => new EncryptedScalarsE2eItemUpdateModel { IntV = 42, TimeSpanV = SampleSpan }))
            .ExecuteAsync();

        var item = (await DynamoDb.GetItemAsync(TableName,
            new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "txn" } })).Item;
        item["e_int"].B.Should().NotBeNull();
        item["e_int"].N.Should().BeNull();
        item["e_timeSpan"].B.Should().NotBeNull();
        item["e_timeSpan"].N.Should().BeNull();
        var read = await table.EncryptedScalarsE2eItems.Get("txn").GetItemAsync();
        read!.IntV.Should().Be(42);
        read.TimeSpanV.Should().Be(SampleSpan);
    }

    // A null assignment is a DynamoDB NULL, not a plaintext value, and ordinary updates are unchanged.
    [Fact]
    public async Task Update_EncryptedNullableAssignedNull_StoresNull()
    {
        var table = TableWith(new MockFieldEncryptor());
        await table.EncryptedScalarsE2eItems.Update("nul")
            .Set(x => new EncryptedScalarsE2eItemUpdateModel { TimeSpanN = null, IntN = null })
            .UpdateAsync();

        var item = (await DynamoDb.GetItemAsync(TableName,
            new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "nul" } })).Item;
        item["e_timeSpanN"].NULL.Should().BeTrue();
        item["e_intN"].NULL.Should().BeTrue();
    }
}
