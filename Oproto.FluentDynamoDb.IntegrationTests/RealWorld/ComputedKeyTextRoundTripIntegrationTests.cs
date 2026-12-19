using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #326 against DynamoDB Local: an entity with a computed key that uses a <c>Format</c> is written with
/// <c>Put</c>, then found, updated and deleted through the typed overloads, which build the key text with the
/// generated <c>Keys.Pk/Sk</c>. The stored key text must equal that lookup text. Every test runs under en-US, de-DE and
/// en-GB, with the same culture for the write and the lookup. See <see cref="ComputedKeyTextConsistencyTests"/> for the
/// text-level assertions that need no DynamoDB.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ComputedKeyText")]
public class ComputedKeyTextRoundTripIntegrationTests : IntegrationTestBase
{
    private static readonly DateTime Day = new(2024, 12, 25, 14, 30, 45, 123, DateTimeKind.Utc);
    private static readonly DateTime InvoiceDate = new(2024, 3, 4, 9, 5, 6, 7, DateTimeKind.Utc);
    private const string Marker = "alpha";

    public ComputedKeyTextRoundTripIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    /// <summary>One entity type: how to put an item and how to use the typed overloads on it.</summary>
    private sealed record EntityCase(
        Func<Task> CreateTable,
        Func<Task> Put,
        Func<Task<string?>> TypedGetNote,
        Func<Task> TypedUpdate,
        Func<Task> TypedDelete,
        Func<(string Pk, string Sk)> BuilderKeys);

    public static IEnumerable<object[]> Cases() =>
        from culture in new[] { "en-US", "de-DE", "en-GB" }
        from entity in new[]
        {
            "DateTimeA.PkFmt.SkFmtMix", "DateTimeB.PkFmtMix.SkFmt", "DateTimeSeparator", "Invariant.PkFmt.SkFmtMix", "Decimal.PkFmtMix.SkFmt"
        }
        select new object[] { culture, entity };

    private EntityCase Resolve(string entity)
    {
        switch (entity)
        {
            case "DateTimeA.PkFmt.SkFmtMix":
            {
                var table = new KeyTextDateTimeATable(DynamoDb, TableName, options: null);
                var items = table.KeyTextDateTimeAItems;
                return new EntityCase(
                    () => CreateTableAsync<KeyTextDateTimeAItem>(),
                    () => items.PutAsync(new KeyTextDateTimeAItem { Day = Day, Marker = Marker, InvoiceDate = InvoiceDate, LineNumber = 7, Note = "stored" }),
                    async () => (await items.Get(Day, Marker, InvoiceDate, 7).GetItemAsync())?.Note,
                    () => items.Update(Day, Marker, InvoiceDate, 7).IfExists()
                        .Set(x => new KeyTextDateTimeAItemUpdateModel { Note = "updated" }).UpdateAsync(),
                    () => items.DeleteAsync(Day, Marker, InvoiceDate, 7, KeyCondition.MustExist),
                    () => (KeyTextDateTimeAItem.Keys.Pk(Day, Marker), KeyTextDateTimeAItem.Keys.Sk(InvoiceDate, 7)));
            }
            case "DateTimeB.PkFmtMix.SkFmt":
            {
                var table = new KeyTextDateTimeBTable(DynamoDb, TableName, options: null);
                var items = table.KeyTextDateTimeBItems;
                return new EntityCase(
                    () => CreateTableAsync<KeyTextDateTimeBItem>(),
                    () => items.PutAsync(new KeyTextDateTimeBItem { Day = Day, Marker = Marker, InvoiceDate = InvoiceDate, LineNumber = 7, Note = "stored" }),
                    async () => (await items.Get(InvoiceDate, 7, Day, Marker).GetItemAsync())?.Note,
                    () => items.Update(InvoiceDate, 7, Day, Marker).IfExists()
                        .Set(x => new KeyTextDateTimeBItemUpdateModel { Note = "updated" }).UpdateAsync(),
                    () => items.DeleteAsync(InvoiceDate, 7, Day, Marker, KeyCondition.MustExist),
                    () => (KeyTextDateTimeBItem.Keys.Pk(InvoiceDate, 7), KeyTextDateTimeBItem.Keys.Sk(Day, Marker)));
            }
            case "DateTimeSeparator":
            {
                var table = new KeyTextDateTimeSeparatorTable(DynamoDb, TableName, options: null);
                var items = table.KeyTextDateTimeSeparatorItems;
                return new EntityCase(
                    () => CreateTableAsync<KeyTextDateTimeSeparatorItem>(),
                    () => items.PutAsync(new KeyTextDateTimeSeparatorItem { Day = Day, Marker = Marker, InvoiceDate = InvoiceDate, LineNumber = 7, Note = "stored" }),
                    async () => (await items.Get(Day, Marker, InvoiceDate, 7).GetItemAsync())?.Note,
                    () => items.Update(Day, Marker, InvoiceDate, 7).IfExists()
                        .Set(x => new KeyTextDateTimeSeparatorItemUpdateModel { Note = "updated" }).UpdateAsync(),
                    () => items.DeleteAsync(Day, Marker, InvoiceDate, 7, KeyCondition.MustExist),
                    () => (KeyTextDateTimeSeparatorItem.Keys.Pk(Day, Marker), KeyTextDateTimeSeparatorItem.Keys.Sk(InvoiceDate, 7)));
            }
            case "Invariant.PkFmt.SkFmtMix":
            {
                var table = new KeyTextInvariantTable(DynamoDb, TableName, options: null);
                var items = table.KeyTextInvariantItems;
                return new EntityCase(
                    () => CreateTableAsync<KeyTextInvariantItem>(),
                    () => items.PutAsync(new KeyTextInvariantItem { Count = 1234567, Marker = Marker, Label = "beta", Seq = 7, Note = "stored" }),
                    async () => (await items.Get(1234567, Marker, "beta", 7).GetItemAsync())?.Note,
                    () => items.Update(1234567, Marker, "beta", 7).IfExists()
                        .Set(x => new KeyTextInvariantItemUpdateModel { Note = "updated" }).UpdateAsync(),
                    () => items.DeleteAsync(1234567, Marker, "beta", 7, KeyCondition.MustExist),
                    () => (KeyTextInvariantItem.Keys.Pk(1234567, Marker), KeyTextInvariantItem.Keys.Sk("beta", 7)));
            }
            case "Decimal.PkFmtMix.SkFmt":
            {
                var table = new KeyTextDecimalTable(DynamoDb, TableName, options: null);
                var items = table.KeyTextDecimalItems;
                return new EntityCase(
                    () => CreateTableAsync<KeyTextDecimalItem>(),
                    () => items.PutAsync(new KeyTextDecimalItem { Amount = 1234.5m, Seq = 7, Price = 99.25m, Marker = Marker, Note = "stored" }),
                    async () => (await items.Get(1234.5m, 7, 99.25m, Marker).GetItemAsync())?.Note,
                    () => items.Update(1234.5m, 7, 99.25m, Marker).IfExists()
                        .Set(x => new KeyTextDecimalItemUpdateModel { Note = "updated" }).UpdateAsync(),
                    () => items.DeleteAsync(1234.5m, 7, 99.25m, Marker, KeyCondition.MustExist),
                    () => (KeyTextDecimalItem.Keys.Pk(1234.5m, 7), KeyTextDecimalItem.Keys.Sk(99.25m, Marker)));
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(entity), entity, null);
        }
    }

    private async Task<List<Dictionary<string, AttributeValue>>> ScanAsync() =>
        (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items;

    // Proves: the key text the mapper stored in DynamoDB is the text Keys.Pk and Keys.Sk build for the lookup.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task StoredKeyTextEqualsTheBuilderText(string culture, string entity)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(entity);
        await c.CreateTable();
        await c.Put();

        var stored = (await ScanAsync()).Should().ContainSingle().Subject;
        var built = c.BuilderKeys();

        stored["pk"].S.Should().Be(built.Pk);
        stored["sk"].S.Should().Be(built.Sk);
    }

    // Proves: the typed Get overload finds the item that Put wrote.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task TypedGetFindsTheItemThatPutWrote(string culture, string entity)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(entity);
        await c.CreateTable();
        await c.Put();

        var note = await c.TypedGetNote();

        note.Should().Be("stored");
    }

    // Proves: the typed Update overload, guarded by IfExists, updates the item that Put wrote instead of failing or
    // creating a second item.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task TypedUpdateFindsTheItemThatPutWrote(string culture, string entity)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(entity);
        await c.CreateTable();
        await c.Put();

        await c.TypedUpdate();

        (await ScanAsync()).Should().ContainSingle().Which["note"].S.Should().Be("updated");
    }

    // Proves: the typed Delete overload, guarded by MustExist, removes the item that Put wrote.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task TypedDeleteFindsTheItemThatPutWrote(string culture, string entity)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(entity);
        await c.CreateTable();
        await c.Put();

        await c.TypedDelete();

        (await ScanAsync()).Should().BeEmpty();
    }
}
