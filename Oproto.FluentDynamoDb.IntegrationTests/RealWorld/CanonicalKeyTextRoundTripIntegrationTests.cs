using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issues #295 and #304 against DynamoDB Local: an entity with computed keys of one component type is written
/// with <c>Put</c>, then found, updated and deleted through the typed overloads, which build the key text with the
/// generated <c>Keys.Pk/Sk</c>. The stored key text must be the canonical text, equal to that lookup text, whatever
/// culture is current. Every test runs under en-US, de-DE, en-GB, sv-SE, th-TH and fi-FI (DateTime also ar-SA and
/// fa-IR), with the same culture for the write and the lookup. See <see cref="CanonicalKeyTextConsistencyTests"/> for
/// the text-level assertions and the entity families.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "CanonicalKeyText")]
public partial class CanonicalKeyTextRoundTripIntegrationTests : IntegrationTestBase
{
    public CanonicalKeyTextRoundTripIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    /// <summary>One entity family: how to put an item, how to use the typed overloads and how to read an item by its raw key text.</summary>
    private sealed record EntityCase(
        Func<Task> CreateTable,
        Func<Task> Put,
        Func<Task<string?>> TypedGetNote,
        Func<Task> TypedUpdate,
        Func<Task> TypedDelete,
        Func<(string Pk, string Sk)> BuilderKeys,
        string ExpectedPk,
        string ExpectedSk,
        Func<string, string, Task<object?>> RawGet);

    // The ar-SA and fa-IR cultures only run for DateTime, the type whose text depends on the calendar.
    private static bool DateTimeOnlyCulture(string culture, string entity) =>
        culture is not ("ar-SA" or "fa-IR") || entity.StartsWith("DateTime.", StringComparison.Ordinal);

    public static IEnumerable<object[]> OldTextCases() =>
        from old in CanonicalKeyTextConsistencyTests.OldTextCases
        from culture in (old.Name.StartsWith("DateTime.", StringComparison.Ordinal)
            ? CanonicalKeyTextConsistencyTests.DateTimeCultures
            : CanonicalKeyTextConsistencyTests.BaseCultures)
        select new object[] { culture, old.Name };

    public static IEnumerable<object[]> OffsetCultures() =>
        from culture in CanonicalKeyTextConsistencyTests.BaseCultures
        select new object[] { culture };

    private async Task<List<Dictionary<string, AttributeValue>>> ScanAsync() =>
        (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items;

    // Proves: the key text the mapper stored in DynamoDB is the canonical text and the text Keys.Pk and Keys.Sk build.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task StoredKeyTextIsTheCanonicalText(string culture, string entity)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(entity);
        await c.CreateTable();
        await c.Put();

        var stored = (await ScanAsync()).Should().ContainSingle().Subject;
        var built = c.BuilderKeys();

        stored["pk"].S.Should().Be(c.ExpectedPk);
        stored["sk"].S.Should().Be(c.ExpectedSk);
        built.Pk.Should().Be(c.ExpectedPk);
        built.Sk.Should().Be(c.ExpectedSk);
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

    // Proves: the typed Update overload, guarded by IfExists, updates the item that Put wrote.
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

    // Proves: an item whose key holds text of an older version (written under a culture) is rejected with the mapping
    // error (DynamoDbMappingException wrapping the FormatException) and never read as another value. The raw item is put
    // with the AWS SDK, the other key of the item is the canonical text.
    [Theory]
    [MemberData(nameof(OldTextCases))]
    public async Task ItemWithOldCultureKeyText_IsRejectedWithAMappingErrorAndNeverMisread(string culture, string caseName)
    {
        var old = CanonicalKeyTextConsistencyTests.OldTextCases.Single(o => o.Name == caseName);
        var entity = string.Join('.', caseName.Split('.').Take(2));
        var c = Resolve(entity);
        var (pk, sk) = old.KeyAttribute == "pk" ? (old.OldKeyText, c.ExpectedSk) : (c.ExpectedPk, old.OldKeyText);
        await c.CreateTable();
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = pk },
            ["sk"] = new() { S = sk },
            ["note"] = new() { S = "old" },
        });

        using var _ = new CurrentCultureScope(culture);
        var act = async () => await c.RawGet(pk, sk);

        var ex = (await act.Should().ThrowAsync<DynamoDbMappingException>(
            $"'{old.OldKeyText}' is not the canonical text and must not be read as another value")).Which;
        ex.ToString().Should().Contain("FormatException");
    }

    // Proves (issue #304): a DateTimeOffset key identifies an instant. The same instant at another offset builds the
    // same key text, so the typed Get finds the item that was written at offset -06:00.
    [Theory]
    [MemberData(nameof(OffsetCultures))]
    public async Task DateTimeOffset_TheSameInstantAtAnotherOffsetFindsTheItem(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var table = new KeyTextCanonDateTimeOffsetATable(DynamoDb, TableName, options: null);
        var items = table.KeyTextCanonDateTimeOffsetAItems;
        await CreateTableAsync<KeyTextCanonDateTimeOffsetAItem>();
        var written = new DateTimeOffset(2025, 3, 4, 9, 30, 0, 123, TimeSpan.FromHours(-6));
        var other = new DateTimeOffset(2024, 12, 25, 14, 30, 45, 456, TimeSpan.FromMinutes(330));
        await items.PutAsync(new KeyTextCanonDateTimeOffsetAItem { Val = written, Marker = "alpha", Other = other, Tag = "beta", Note = "stored" });

        var atPlus2 = await items.Get(written.ToOffset(TimeSpan.FromHours(2)), "alpha", other.ToOffset(TimeSpan.FromHours(-3)), "beta").GetItemAsync();
        var atUtc = await items.Get(written.ToUniversalTime(), "alpha", other.ToUniversalTime(), "beta").GetItemAsync();

        atPlus2.Should().NotBeNull();
        atUtc.Should().NotBeNull();
        atPlus2!.Val.UtcTicks.Should().Be(written.UtcTicks, "the key stores the instant");
        atPlus2.Val.Offset.Should().Be(TimeSpan.Zero, "the key does not keep the offset");
        (await ScanAsync()).Should().ContainSingle().Which["pk"].S.Should().Be("2025-03-04T15:30:00.123Z#alpha");
    }
}
