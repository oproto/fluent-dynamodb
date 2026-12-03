using System.Globalization;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof of GitHub issue #285 for projections: a projection read through the typed query path maps
/// <see cref="char"/>, <see cref="TimeSpan"/>, their nullable forms and their lists exactly as the entity does.
/// Runs under de-DE against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class CharTimeSpanProjectionE2eTests : ProjectionE2eTestBase
{
    private CharTimeSpanE2eTable _table = null!;

    public CharTimeSpanProjectionE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    protected override async Task CreateAndSeedAsync()
    {
        await CharTimeSpanE2eTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        _table = new CharTimeSpanE2eTable(DynamoDb, TableName, options: null);
    }

    private static CharTimeSpanE2eItem Full(string pk) => new()
    {
        Pk = pk,
        At = -(TimeSpan.FromDays(2) + TimeSpan.FromTicks(7)),
        C = '\0',
        CN = ' ',
        Ts = TimeSpan.MinValue,
        TsN = TimeSpan.MaxValue,
        CList = new List<char> { 'a', ' ', 'ä', '\0' },
        TsList = new List<TimeSpan> { TimeSpan.FromTicks(1), TimeSpan.FromDays(25), TimeSpan.FromTicks(-1), TimeSpan.Zero },
    };

    private static CharTimeSpanE2eItem Sparse(string pk) => new()
    {
        Pk = pk,
        At = TimeSpan.Zero,
        C = 'z',
        Ts = TimeSpan.FromTicks(1),
    };

    // Proves: the projection returns the same char and TimeSpan values as the entity read, with the nullable
    // attributes present and absent.
    [Fact]
    public async Task Projection_CharAndTimeSpan_MatchesEntityRead()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            await _table.CharTimeSpanE2eItems.Put(Full("full")).PutAsync();
            await _table.CharTimeSpanE2eItems.Put(Sparse("sparse")).PutAsync();

            foreach (var pk in new[] { "full", "sparse" })
            {
                var entity = (await _table.CharTimeSpanE2eItems.Query(x => x.Pk == pk).ToListAsync()).Single();
                var view = (await _table.CharTimeSpanE2eItems.Query(x => x.Pk == pk)
                    .ToListAsync<CharTimeSpanE2eItem, CharTimeSpanE2eView>()).Single();
                view.Should().BeEquivalentTo(entity, options => options.WithStrictOrdering(),
                    $"item '{pk}': the projection must read char and TimeSpan like the entity");
            }

            var full = (await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "full")
                .ToListAsync<CharTimeSpanE2eItem, CharTimeSpanE2eView>()).Single();
            full.Should().BeEquivalentTo(Full("full"), options => options.WithStrictOrdering(), "the projection returns what was stored");
            full.C.Should().Be('\0');
            full.CN.Should().Be(' ');
            full.Ts.Should().Be(TimeSpan.MinValue);
            full.TsN.Should().Be(TimeSpan.MaxValue);

            var sparse = (await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "sparse")
                .ToListAsync<CharTimeSpanE2eItem, CharTimeSpanE2eView>()).Single();
            sparse.CN.Should().BeNull();
            sparse.TsN.Should().BeNull();
            sparse.CList.Should().BeEmpty();
            sparse.TsList.Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // Proves: a char filter and a TimeSpan range filter applied to the entity query select the right items
    // before they are projected.
    [Fact]
    public async Task Projection_WithCharAndTimeSpanFilters_SelectsByStoredForm()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            foreach (var (at, c, ts) in new[]
            {
                (TimeSpan.FromDays(-2), 'a', TimeSpan.FromDays(-2)),
                (TimeSpan.Zero, 'z', TimeSpan.Zero),
                (TimeSpan.FromDays(10), 'z', TimeSpan.FromDays(10)),
                (TimeSpan.FromDays(2), 'b', TimeSpan.FromDays(2)),
            })
            {
                await _table.CharTimeSpanE2eItems.Put(new CharTimeSpanE2eItem { Pk = "f", At = at, C = c, Ts = ts }).PutAsync();
            }
            var floor = TimeSpan.FromDays(1);

            var byChar = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "f")
                .WithFilter(x => x.C == 'z')
                .ToListAsync<CharTimeSpanE2eItem, CharTimeSpanE2eView>();
            var byTime = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "f" && x.At > floor)
                .ToListAsync<CharTimeSpanE2eItem, CharTimeSpanE2eView>();
            var byBoth = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "f")
                .WithFilter(x => x.C == 'z' && x.Ts > floor)
                .ToListAsync<CharTimeSpanE2eItem, CharTimeSpanE2eView>();

            byChar.Select(v => v.At).Should().Equal(TimeSpan.Zero, TimeSpan.FromDays(10));
            byTime.Select(v => v.At).Should().Equal(TimeSpan.FromDays(2), TimeSpan.FromDays(10));
            byBoth.Select(v => v.At).Should().Equal(TimeSpan.FromDays(10));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
