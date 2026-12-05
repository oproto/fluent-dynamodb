using System.Globalization;
using System.Text;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof for issues #277 and #305 against DynamoDB Local: the text of a scalar value that the generated code
/// writes and reads does not depend on the current culture. Covers numbers in <c>N</c> attributes, dates and times in
/// <c>S</c> attributes and the text inside an <c>[Encrypted]</c> value, each written under one culture and read under
/// another (en-US and de-DE). It also builds ciphertext from the OLD culture dependent text with the in-memory encryptor
/// and checks that such a value is rejected with a mapping error and is never read as a different value (decision A2,
/// no fallback to the current culture).
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "InvariantValueText")]
[Trait("Issue", "277")]
[Trait("Issue", "305")]
public class InvariantValueTextRoundTripTests : IntegrationTestBase
{
    private static readonly string[] Cultures = { "en-US", "de-DE" };

    private static readonly DateTime SampleDateTime = new(2024, 12, 25, 14, 30, 45);
    private static readonly DateTimeOffset SampleOffset = new(2024, 12, 25, 14, 30, 45, TimeSpan.FromHours(2));
    private static readonly DateOnly SampleDate = new(2024, 12, 28);
    private static readonly TimeOnly SampleTime = new(14, 30, 45);

    private sealed record Case(
        string Prop,
        string Attr,
        Action<InvariantValueTextE2eItem> Assign,
        Func<InvariantValueTextE2eItem, object?> Read,
        object Expected,
        string InvariantText);

    private static readonly Case[] EncryptedCases =
    {
        new("EncDecimal", "e_decimal", i => i.EncDecimal = 1234.5m, i => i.EncDecimal, 1234.5m, "1234.5"),
        new("EncDecimalN", "e_decimalN", i => i.EncDecimalN = 1234.5m, i => i.EncDecimalN, 1234.5m, "1234.5"),
        new("EncDouble", "e_double", i => i.EncDouble = 3.5, i => i.EncDouble, 3.5, "3.5"),
        new("EncDoubleN", "e_doubleN", i => i.EncDoubleN = 3.5, i => i.EncDoubleN, 3.5, "3.5"),
        new("EncFloat", "e_float", i => i.EncFloat = 3.5f, i => i.EncFloat, 3.5f, "3.5"),
        new("EncFloatN", "e_floatN", i => i.EncFloatN = 3.5f, i => i.EncFloatN, 3.5f, "3.5"),
        new("EncDateTime", "e_dateTime", i => i.EncDateTime = SampleDateTime, i => i.EncDateTime, SampleDateTime,
            "2024-12-25T14:30:45.0000000"),
        new("EncDateTimeN", "e_dateTimeN", i => i.EncDateTimeN = SampleDateTime, i => i.EncDateTimeN, SampleDateTime,
            "2024-12-25T14:30:45.0000000"),
        new("EncDateTimeOffset", "e_dto", i => i.EncDateTimeOffset = SampleOffset, i => i.EncDateTimeOffset, SampleOffset,
            "2024-12-25T14:30:45.0000000+02:00"),
        new("EncDateTimeOffsetN", "e_dtoN", i => i.EncDateTimeOffsetN = SampleOffset, i => i.EncDateTimeOffsetN, SampleOffset,
            "2024-12-25T14:30:45.0000000+02:00"),
        new("EncDateOnly", "e_dateOnly", i => i.EncDateOnly = SampleDate, i => i.EncDateOnly, SampleDate, "2024-12-28"),
        new("EncDateOnlyN", "e_dateOnlyN", i => i.EncDateOnlyN = SampleDate, i => i.EncDateOnlyN, SampleDate, "2024-12-28"),
        new("EncTimeOnly", "e_timeOnly", i => i.EncTimeOnly = SampleTime, i => i.EncTimeOnly, SampleTime, "14:30:45.0000000"),
        new("EncTimeOnlyN", "e_timeOnlyN", i => i.EncTimeOnlyN = SampleTime, i => i.EncTimeOnlyN, SampleTime, "14:30:45.0000000"),
        new("EncInt", "e_int", i => i.EncInt = 42, i => i.EncInt, 42, "42"),
    };

    private static readonly Dictionary<string, Case> EncryptedByName = EncryptedCases.ToDictionary(c => c.Prop);

    public static TheoryData<string, string, string> EncryptedRoundTrips
    {
        get
        {
            var data = new TheoryData<string, string, string>();
            foreach (var c in EncryptedCases)
                foreach (var write in Cultures)
                    foreach (var read in Cultures)
                        data.Add(c.Prop, write, read);
            return data;
        }
    }

    // Old text that an earlier version wrote for an encrypted value under a culture whose text is not the invariant text.
    // Each one must fail to read under every culture and must never be read as another value (for example "3,5" as 35).
    public static TheoryData<string, string, string> OldTextRejected
    {
        get
        {
            var rows = new (string Prop, string OldText)[]
            {
                ("EncDecimal", "3,5"),                      // de-DE decimal
                ("EncDecimal", "1.234,5"),                  // de-DE decimal with a thousands separator
                ("EncDouble", "3,5"),                       // de-DE double
                ("EncFloat", "3,5"),                        // de-DE float
                ("EncDateTime", "25.12.2024 14:30:45"),     // de-DE
                ("EncDateTime", "12/25/2024 14:30:45"),     // en-US
                ("EncDateTime", "01/02/2024 10:00:00"),     // en-GB, reads as another date in en-US
                ("EncDateTimeOffset", "25.12.2024 14:30:45 +02:00"),
                ("EncDateTimeOffset", "12/25/2024 14:30:45 +02:00"),
                ("EncDateOnly", "28.12.2024"),
                ("EncDateOnly", "12/28/2024"),
                ("EncDateOnly", "01/02/2024"),
                ("EncTimeOnly", "14:30"),                   // the old Put text had no seconds
                ("EncTimeOnly", "2:30 PM"),
            };
            var data = new TheoryData<string, string, string>();
            foreach (var (prop, text) in rows)
                foreach (var read in Cultures)
                    data.Add(prop, text, read);
            return data;
        }
    }

    // Old text that is the same as the invariant text, so an item written by an older version under en-US (or any
    // culture with a decimal point) keeps reading.
    public static TheoryData<string, string, string> OldTextIdentical
    {
        get
        {
            var rows = new (string Prop, string OldText)[]
            {
                ("EncDecimal", "1234.5"),
                ("EncDouble", "3.5"),
                ("EncFloat", "3.5"),
                ("EncInt", "42"),
            };
            var data = new TheoryData<string, string, string>();
            foreach (var (prop, text) in rows)
                foreach (var read in Cultures)
                    data.Add(prop, text, read);
            return data;
        }
    }

    public InvariantValueTextRoundTripTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InvariantValueTextE2eTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    // The entity declares [Encrypted] properties too, so every table needs an encryptor. The plain tests never read them.
    private readonly MockFieldEncryptor Encryptor = new();

    private InvariantValueTextE2eTable TableWith(MockFieldEncryptor encryptor)
        => new(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));

    private async Task<Dictionary<string, AttributeValue>> RawItemAsync(string pk)
        => (await DynamoDb.GetItemAsync(TableName,
            new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;

    private static CultureScope UseCulture(string name) => new(CultureInfo.GetCultureInfo(name));

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

        public CultureScope(CultureInfo culture)
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }

    // ----- Plain number attributes (N) -----

    [Theory]
    [InlineData("en-US", "de-DE")]
    [InlineData("de-DE", "en-US")]
    [InlineData("de-DE", "de-DE")]
    [InlineData("en-US", "en-US")]
    public async Task PlainNumbers_WrittenUnderOneCulture_ReadUnderAnotherCultureAsTheSameValue(string write, string read)
    {
        var pk = $"plain-{write}-{read}";
        using (UseCulture(write))
        {
            await TableWith(Encryptor).InvariantValueTextE2eItems.Put(new InvariantValueTextE2eItem
            {
                Pk = pk,
                PlainDecimal = 3.5m,
                PlainDecimalN = 1234.567m,
                PlainDouble = 3.5,
                PlainDoubleN = -0.1,
                PlainFloat = 3.5f,
                PlainFloatN = 1234.5f,
                PlainInt = 42,
            }).PutAsync();
        }

        var raw = await RawItemAsync(pk);
        raw["p_decimal"].N.Should().Be("3.5");
        raw["p_decimalN"].N.Should().Be("1234.567");
        raw["p_double"].N.Should().Be("3.5");
        raw["p_doubleN"].N.Should().Be("-0.1");
        raw["p_float"].N.Should().Be("3.5");
        raw["p_floatN"].N.Should().Be("1234.5");
        raw["p_int"].N.Should().Be("42");

        using (UseCulture(read))
        {
            var item = await TableWith(Encryptor).InvariantValueTextE2eItems.Get(pk).GetItemAsync();
            item.Should().NotBeNull();
            item!.PlainDecimal.Should().Be(3.5m, "3.5 must not be read as 35 under a decimal comma culture");
            item.PlainDecimalN.Should().Be(1234.567m);
            item.PlainDouble.Should().Be(3.5);
            item.PlainDoubleN.Should().Be(-0.1);
            item.PlainFloat.Should().Be(3.5f);
            item.PlainFloatN.Should().Be(1234.5f);
            item.PlainInt.Should().Be(42);
        }
    }

    [Fact]
    public async Task PlainNumbers_StoredByAnotherClient_AreReadWithTheDecimalPointUnderDeDe()
    {
        // What any other client stores for a number: an N attribute with a decimal point.
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "foreign" },
            ["p_decimal"] = new() { N = "3.5" },
            ["p_double"] = new() { N = "3.5" },
            ["p_float"] = new() { N = "3.5" },
        });

        using var _ = UseCulture("de-DE");
        var item = await TableWith(Encryptor).InvariantValueTextE2eItems.Get("foreign").GetItemAsync();
        item!.PlainDecimal.Should().Be(3.5m);
        item.PlainDouble.Should().Be(3.5);
        item.PlainFloat.Should().Be(3.5f);
    }

    // ----- Plain date and time attributes (S) -----

    [Theory]
    [InlineData("en-US", "de-DE")]
    [InlineData("de-DE", "en-US")]
    public async Task PlainDatesAndTimes_StoreTheSameTextUnderEveryCultureAndRoundTrip(string write, string read)
    {
        var pk = $"dates-{write}-{read}";
        using (UseCulture(write))
        {
            await TableWith(Encryptor).InvariantValueTextE2eItems.Put(new InvariantValueTextE2eItem
            {
                Pk = pk,
                PlainDateTime = SampleDateTime,
                PlainDateTimeOffset = SampleOffset,
                PlainDateOnly = SampleDate,
                PlainTimeOnly = SampleTime,
            }).PutAsync();
        }

        var raw = await RawItemAsync(pk);
        raw["p_dateTime"].S.Should().Be("2024-12-25T14:30:45.0000000");
        raw["p_dto"].S.Should().Be("2024-12-25T14:30:45.0000000+02:00");
        raw["p_dateOnly"].S.Should().Be("2024-12-28");
        raw["p_timeOnly"].S.Should().Be("14:30:45.0000000");

        using (UseCulture(read))
        {
            var item = await TableWith(Encryptor).InvariantValueTextE2eItems.Get(pk).GetItemAsync();
            item!.PlainDateTime.Should().Be(SampleDateTime);
            item.PlainDateTimeOffset.Should().Be(SampleOffset);
            item.PlainDateOnly.Should().Be(SampleDate);
            item.PlainTimeOnly.Should().Be(SampleTime);
        }
    }

    // ----- Encrypted scalars written by this version -----

    [Theory]
    [MemberData(nameof(EncryptedRoundTrips))]
    public async Task EncryptedScalar_WrittenUnderOneCulture_ReadsUnderAnotherCultureAndEncryptsTheInvariantText(
        string prop, string write, string read)
    {
        var c = EncryptedByName[prop];
        var encryptor = new MockFieldEncryptor();
        var pk = $"enc-{prop}-{write}-{read}";

        using (UseCulture(write))
        {
            var item = new InvariantValueTextE2eItem { Pk = pk };
            c.Assign(item);
            await TableWith(encryptor).InvariantValueTextE2eItems.Put(item).PutAsync();
        }

        var plaintext = encryptor.EncryptCalls.Single(e => e.FieldName == c.Prop).Plaintext;
        Encoding.UTF8.GetString(plaintext).Should().Be(c.InvariantText);
        var raw = await RawItemAsync(pk);
        raw[c.Attr].B.Should().NotBeNull();
        raw[c.Attr].N.Should().BeNull();
        raw[c.Attr].S.Should().BeNull();

        using (UseCulture(read))
        {
            var loaded = await TableWith(encryptor).InvariantValueTextE2eItems.Get(pk).GetItemAsync();
            c.Read(loaded!).Should().Be(c.Expected);
        }
    }

    // ----- Encrypted scalars whose ciphertext is built from the OLD text -----

    private async Task<string> PutOldTextAsync(MockFieldEncryptor encryptor, Case c, string oldText)
    {
        var pk = $"old-{c.Prop}-{Guid.NewGuid():N}";
        var cipher = await encryptor.EncryptAsync(Encoding.UTF8.GetBytes(oldText), c.Prop,
            new FieldEncryptionContext { ContextId = null }, CancellationToken.None);
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = pk },
            [c.Attr] = new() { B = new MemoryStream(cipher) },
        });
        return pk;
    }

    [Theory]
    [MemberData(nameof(OldTextRejected))]
    public async Task EncryptedScalar_WithOldCultureText_IsRejectedWithAMappingErrorAndNeverMisread(
        string prop, string oldText, string read)
    {
        var c = EncryptedByName[prop];
        var encryptor = new MockFieldEncryptor();
        var pk = await PutOldTextAsync(encryptor, c, oldText);

        using var _ = UseCulture(read);
        var act = async () => await TableWith(encryptor).InvariantValueTextE2eItems.Get(pk).GetItemAsync();

        var ex = (await act.Should().ThrowAsync<DynamoDbMappingException>(
            $"'{oldText}' is not the invariant text of {prop}, and must not be read as another value")).Which;
        ex.ToString().Should().Contain("FormatException");
    }

    [Theory]
    [MemberData(nameof(OldTextIdentical))]
    public async Task EncryptedScalar_WithOldTextThatEqualsTheInvariantText_StillReads(
        string prop, string oldText, string read)
    {
        var c = EncryptedByName[prop];
        var encryptor = new MockFieldEncryptor();
        var pk = await PutOldTextAsync(encryptor, c, oldText);

        using var _ = UseCulture(read);
        var loaded = await TableWith(encryptor).InvariantValueTextE2eItems.Get(pk).GetItemAsync();
        c.Read(loaded!).Should().Be(c.Expected);
    }
}
