using System.Text;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// GitHub issue #425: every async read terminal reads an <c>[Encrypted]</c> property that declares a <c>Format</c> through the same
/// generated read: it parses the text of the Format, and falls back to the invariant text that a Put of an earlier 1.2 build wrote. The terminals are
/// <c>GetItemAsync</c>, query, a projection, batch get, transaction get, PartiQL, <c>OperationContext.DeserializeRawItemAsync</c> and
/// the composite entity assembly. Each is read twice: an item written by this version (the text of the Format) and an item whose
/// encrypted texts are the old invariant ones.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "EncryptedUpdate")]
public class EncryptedFormatReadPathsIntegrationTests : IntegrationTestBase
{
    private static readonly DateOnly Day = new(2025, 3, 4);
    private static readonly DateTime When = new(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Utc);
    private string CompositeTableName => TableName + "_c";
    private MockFieldEncryptor _encryptor = null!;
    private FluentDynamoDbOptions _options = null!;
    private EncryptedFormatE2eTable _table = null!;
    private EncryptedFormatCompositeE2eTable _composite = null!;
    public EncryptedFormatReadPathsIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public static TheoryData<string> Cultures => new() { "en-US", "de-DE" };
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        DynamoDbOperationContext.Clear();
        await EncryptedFormatE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        await EncryptedFormatCompositeE2eTable.CreateTableAsync(DynamoDb, CompositeTableName, new TableCreationOptions { WaitForActive = true });
        _encryptor = new MockFieldEncryptor();
        _options = new FluentDynamoDbOptions().WithEncryption(_encryptor);
        _table = new EncryptedFormatE2eTable(DynamoDb, TableName, _options);
        _composite = new EncryptedFormatCompositeE2eTable(DynamoDb, CompositeTableName, _options);
    }
    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        foreach (var name in new[] { TableName, CompositeTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }
    private static EncryptedFormatE2eItem Item(string pk) => new()
    {
        Pk = pk,
        DateOnlyCompact = Day,
        DateTimeUtc = When,
        IntPadded = 42,
        DecimalGrouped = 1234567.89m,
        LevelNumber = EncryptedFormatE2eLevel.High,
    };
    // pk "new": the encrypted texts are the texts of the Format (what a Put of this version encrypts, see EncryptedFormatUpdateRoundTripTests;
    // written here with the text spelled out, so that the read terminals are checked on their own). pk "old": the invariant text of a Put of
    // an earlier 1.2 build (not 1.1.1, which wrote culture text for dates and numbers: DataMigration group 1).
    private async Task SeedAsync()
    {
        var newTexts = new Dictionary<string, string>
        {
            ["DateOnlyCompact"] = "20250304",
            ["DateTimeUtc"] = "2025-03-04 09:30",
            ["IntPadded"] = "00042",
            ["DecimalGrouped"] = "1,234,567.89",
            ["LevelNumber"] = "1",
        };
        var newTable = new EncryptedFormatE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(new SubstitutingEncryptor(_encryptor, newTexts)));
        await newTable.EncryptedFormatE2eItems.Put(Item("new")).PutAsync();
        var oldTexts = new Dictionary<string, string>
        {
            ["DateOnlyCompact"] = "2025-03-04",
            ["DateTimeUtc"] = "2025-03-04T09:30:15.1230000Z",
            ["IntPadded"] = "42",
            ["DecimalGrouped"] = "1234567.89",
            ["LevelNumber"] = "High",
        };
        var table = new EncryptedFormatE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(new SubstitutingEncryptor(_encryptor, oldTexts)));
        await table.EncryptedFormatE2eItems.Put(Item("old")).PutAsync();
    }
    private static void AssertRead(EncryptedFormatE2eItem? item, string because)
    {
        item.Should().NotBeNull(because);
        item!.DateOnlyCompact.Should().Be(Day, because);
        // "yyyy-MM-dd HH:mm" keeps the minute; the old invariant text keeps the seconds and the milliseconds
        var expected = because.StartsWith("old", StringComparison.Ordinal)
            ? new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Utc)
            : new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
        item.DateTimeUtc.Should().Be(expected, because);
        item.DateTimeUtc.Kind.Should().Be(DateTimeKind.Utc, because);
        item.IntPadded.Should().Be(42, because);
        item.DecimalGrouped.Should().Be(1234567.89m, because);
        item.LevelNumber.Should().Be(EncryptedFormatE2eLevel.High, because);
    }
    private static void AssertSummary(EncryptedFormatE2eSummary? item, string because)
    {
        item.Should().NotBeNull(because);
        item!.DateOnlyCompact.Should().Be(Day, because);
        item.IntPadded.Should().Be(42, because);
        item.DecimalGrouped.Should().Be(1234567.89m, because);
        item.LevelNumber.Should().Be(EncryptedFormatE2eLevel.High, because);
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task GetItemAsync_ReadsTheTextOfTheFormat_AndTheOldText(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        AssertRead(await _table.EncryptedFormatE2eItems.Get("new").GetItemAsync(), "new GetItemAsync");
        AssertRead(await _table.EncryptedFormatE2eItems.Get("old").GetItemAsync(), "old GetItemAsync");
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task Query_ReadsTheTextOfTheFormat_AndTheOldText(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        AssertRead((await _table.EncryptedFormatE2eItems.Query(x => x.Pk == "new").ToListAsync()).Single(), "new Query");
        AssertRead((await _table.EncryptedFormatE2eItems.Query(x => x.Pk == "old").ToListAsync()).Single(), "old Query");
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task Projection_ReadsTheTextOfTheFormat_AndTheOldText(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        foreach (var pk in new[] { "new", "old" })
        {
            var list = await _table.EncryptedFormatE2eItems.Query(x => x.Pk == pk).ToListAsync<EncryptedFormatE2eItem, EncryptedFormatE2eSummary>();
            AssertSummary(list.Single(), $"{pk} projection");
        }
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task BatchGetAndTransactionGet_ReadTheTextOfTheFormat_AndTheOldText(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        var batch = await DynamoDbBatch.Get.Add(_table.EncryptedFormatE2eItems.Get("new")).Add(_table.EncryptedFormatE2eItems.Get("old")).ExecuteAsync();
        AssertRead(await batch.GetItemAsync<EncryptedFormatE2eItem>(0), "new batch");
        AssertRead(await batch.GetItemAsync<EncryptedFormatE2eItem>(1), "old batch");
        var transaction = await DynamoDbTransactions.Get.Add(_table.EncryptedFormatE2eItems.Get("new")).Add(_table.EncryptedFormatE2eItems.Get("old")).ExecuteAsync();
        AssertRead(await transaction.GetItemAsync<EncryptedFormatE2eItem>(0), "new transaction");
        AssertRead(await transaction.GetItemAsync<EncryptedFormatE2eItem>(1), "old transaction");
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task PartiQL_ReadsTheTextOfTheFormat_AndTheOldText(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        foreach (var pk in new[] { "new", "old" })
        {
            var list = await _table.ExecutePartiQL<EncryptedFormatE2eItem>($"SELECT * FROM \"{TableName}\" WHERE pk = {{0}}", pk).ToListAsync();
            AssertRead(list.Single(), $"{pk} PartiQL");
        }
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task OperationContext_DeserializeRawItemAsync_ReadsTheTextOfTheFormat_AndTheOldText(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        foreach (var pk in new[] { "new", "old" })
        {
            await _table.EncryptedFormatE2eItems.Get(pk).GetItemAsync();
            var context = DynamoDbOperationContext.Current!;
            var item = await context.DeserializeRawItemAsync<EncryptedFormatE2eItem>(_options);
            AssertRead(item, $"{pk} DeserializeRawItemAsync");
        }
        await _table.EncryptedFormatE2eItems.Query(x => x.Pk == "old").ToListAsync();
        var many = await DynamoDbOperationContext.Current!.DeserializeRawItemsAsync<EncryptedFormatE2eItem>(_options);
        AssertRead(many.Single(), "old DeserializeRawItemsAsync");
    }
    // Proves: the multi-item mapper of a composite entity reads the encrypted Format property of the parent and of a related child, for an
    // item written by this version and for one with the old invariant text.
    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task CompositeEntity_ReadsTheTextOfTheFormat_AndTheOldText(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var newOptions = new FluentDynamoDbOptions().WithEncryption(new SubstitutingEncryptor(_encryptor,
            new Dictionary<string, string> { ["Day"] = "20250304", ["Quantity"] = "00007" }));
        var newTable = new EncryptedFormatCompositeE2eTable(DynamoDb, CompositeTableName, newOptions);
        await newTable.EncryptedFormatCompositeE2eParents.Put(new EncryptedFormatCompositeE2eParent
        {
            Pk = EncryptedFormatCompositeE2eParent.Keys.Pk("new"), Sk = EncryptedFormatCompositeE2eParent.Keys.Sk("new"), Day = Day,
        }).PutAsync();
        await newTable.EncryptedFormatCompositeE2eLines.Put(new EncryptedFormatCompositeE2eLine
        {
            Pk = EncryptedFormatCompositeE2eLine.Keys.Pk("new"), Sk = "ORDER#new#LINE#1", Quantity = 7,
        }).PutAsync();
        var old = new FluentDynamoDbOptions().WithEncryption(new SubstitutingEncryptor(_encryptor,
            new Dictionary<string, string> { ["Day"] = "2025-03-04", ["Quantity"] = "7" }));
        var oldTable = new EncryptedFormatCompositeE2eTable(DynamoDb, CompositeTableName, old);
        await oldTable.EncryptedFormatCompositeE2eParents.Put(new EncryptedFormatCompositeE2eParent
        {
            Pk = EncryptedFormatCompositeE2eParent.Keys.Pk("old"), Sk = EncryptedFormatCompositeE2eParent.Keys.Sk("old"), Day = Day,
        }).PutAsync();
        await oldTable.EncryptedFormatCompositeE2eLines.Put(new EncryptedFormatCompositeE2eLine
        {
            Pk = EncryptedFormatCompositeE2eLine.Keys.Pk("old"), Sk = "ORDER#old#LINE#1", Quantity = 7,
        }).PutAsync();
        foreach (var id in new[] { "new", "old" })
        {
            var parent = await _composite.EncryptedFormatCompositeE2eParents
                .Query("pk = {0}", EncryptedFormatCompositeE2eParent.Keys.Pk(id))
                .ToCompositeEntityAsync();
            parent.Should().NotBeNull(id);
            parent!.Day.Should().Be(Day, id);
            parent.Lines.Should().ContainSingle().Which.Quantity.Should().Be(7, id);
        }
    }
    /// <summary>Encrypts a given text instead of the plaintext of some fields and passes everything else through.</summary>
    private sealed class SubstitutingEncryptor : IFieldEncryptor
    {
        private readonly IFieldEncryptor _inner;
        private readonly Dictionary<string, string> _substitutes;
        public SubstitutingEncryptor(IFieldEncryptor inner, Dictionary<string, string> substitutes)
        {
            _inner = inner;
            _substitutes = substitutes;
        }
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => _inner.EncryptAsync(_substitutes.TryGetValue(fieldName, out var text) ? Encoding.UTF8.GetBytes(text) : plaintext, fieldName, context, cancellationToken);
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => _inner.DecryptAsync(ciphertext, fieldName, context, cancellationToken);
    }
}
