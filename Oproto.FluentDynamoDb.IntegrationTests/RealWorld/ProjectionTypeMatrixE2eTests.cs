using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof of GitHub issues #246 and #269: a projection read through the typed query path maps
/// every property type exactly as the entity does, and a <see cref="DateTime"/> keeps its clock time and
/// <see cref="DateTimeKind"/>. Runs against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class ProjectionTypeMatrixE2eTests : ProjectionE2eTestBase
{
    private ProjectionE2eTypeTable _typeTable = null!;

    public ProjectionTypeMatrixE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    protected override async Task CreateAndSeedAsync()
    {
        await ProjectionE2eTypeTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        _typeTable = new ProjectionE2eTypeTable(DynamoDb, TableName, options: null);
    }

    private static ProjectionE2eTypeItem FullItem(string pk) => new()
    {
        Pk = pk,
        Flag = true,
        FlagN = true,
        Byte = 7,
        SByte = -3,
        Short = -300,
        UShort = 300,
        Int = -5,
        IntN = 6,
        UInt = 5,
        Long = -5_000_000_000,
        ULong = 5_000_000_000,
        Float = 1.5f,
        Double = 2.25,
        Decimal = 3.75m,
        DecimalN = 4.75m,
        Color = ProjectionE2eColor.Green,
        ColorN = ProjectionE2eColor.Blue,
        Text = "abc",
        Guid = Guid.Parse("11111111-2222-3333-4444-555555555555"),
        GuidN = Guid.Parse("66666666-7777-8888-9999-000000000000"),
        DateOnly = new DateOnly(2024, 6, 1),
        DateOnlyFormatted = new DateOnly(2024, 6, 1),
        TimeOnly = new TimeOnly(10, 30, 15),
        TimeOnlyFormatted = new TimeOnly(10, 30), // "h:mm tt" keeps no seconds
        DateTimeOffset = new DateTimeOffset(2024, 6, 1, 10, 30, 0, TimeSpan.FromHours(2)),
        DateTime = new DateTime(2024, 6, 1, 10, 30, 0),
        DateTimeUtc = new DateTime(2024, 6, 1, 10, 30, 0, DateTimeKind.Utc),
        DateTimeFormatted = new DateTime(2024, 6, 1, 10, 30, 0),
        DateTimeN = new DateTime(2024, 6, 2, 8, 0, 0),
        DateTimeNullableUtc = new DateTime(2024, 6, 2, 8, 0, 0, DateTimeKind.Utc),
        Tags = new List<string> { "a", "b" },
        Numbers = new List<int> { 1, 2 },
        TagSet = new HashSet<string> { "x", "y" },
        NumberSet = new HashSet<int> { 3, 4 },
        Dictionary = new Dictionary<string, string> { ["k"] = "v" },
        Address = new ProjectionE2eAddress { Street = "Main", Zip = 12345 },
        Addresses = new List<ProjectionE2eAddress>
        {
            new() { Street = "A", Zip = 1 },
            new() { Street = "B", Zip = 2 }
        },
        ExpiresAt = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    // The required value-type attributes are present, every nullable one is absent.
    private static ProjectionE2eTypeItem SparseItem(string pk)
    {
        var item = FullItem(pk);
        item.FlagN = null;
        item.IntN = null;
        item.DecimalN = null;
        item.ColorN = null;
        item.GuidN = null;
        item.DateTimeN = null;
        item.DateTimeNullableUtc = null;
        return item;
    }

    // Proves: reading through the typed query path (ToListAsync<TEntity, TResult>) gives the same value for
    // every property type as reading the entity, with the attributes present and with nullable ones absent.
    [Fact]
    public async Task Projection_TypeMatrix_MatchesEntityRead()
    {
        await _typeTable.ProjectionE2eTypeItems.Put(FullItem("full")).PutAsync();
        await _typeTable.ProjectionE2eTypeItems.Put(SparseItem("sparse")).PutAsync();

        foreach (var pk in new[] { "full", "sparse" })
        {
            var entity = (await _typeTable.ProjectionE2eTypeItems.Query(x => x.Pk == pk).ToListAsync()).Single();
            var summary = (await _typeTable.ProjectionE2eTypeItems.Query(x => x.Pk == pk)
                .ToListAsync<ProjectionE2eTypeItem, ProjectionE2eTypeSummary>()).Single();

            summary.Should().BeEquivalentTo(entity, $"item '{pk}': the projection must read every type like the entity");
            summary.DateTime.Ticks.Should().Be(entity.DateTime.Ticks);
        }

        var expected = FullItem("full");
        var full = (await _typeTable.ProjectionE2eTypeItems.Query(x => x.Pk == "full")
            .ToListAsync<ProjectionE2eTypeItem, ProjectionE2eTypeSummary>()).Single();
        full.Should().BeEquivalentTo(expected, "the projection returns what was stored");
        var sparse = (await _typeTable.ProjectionE2eTypeItems.Query(x => x.Pk == "sparse")
            .ToListAsync<ProjectionE2eTypeItem, ProjectionE2eTypeSummary>()).Single();
        sparse.IntN.Should().BeNull();
        sparse.DateTimeN.Should().BeNull();
        sparse.ColorN.Should().BeNull();
    }

    // Proves #269: the projection returns the same clock time and DateTimeKind as the entity, whatever the
    // zone of the test process (the suite also runs under TZ=UTC and TZ=America/Los_Angeles).
    [Fact]
    public async Task Projection_DateTime_KindAndValueMatchEntity()
    {
        await _typeTable.ProjectionE2eTypeItems.Put(FullItem("dt")).PutAsync();

        var entity = (await _typeTable.ProjectionE2eTypeItems.Query(x => x.Pk == "dt").ToListAsync()).Single();
        var summary = (await _typeTable.ProjectionE2eTypeItems.Query(x => x.Pk == "dt")
            .ToListAsync<ProjectionE2eTypeItem, ProjectionE2eTypeSummary>()).Single();

        var clockTime = new DateTime(2024, 6, 1, 10, 30, 0);
        var laterClockTime = new DateTime(2024, 6, 2, 8, 0, 0);
        var pairs = new (string Name, DateTime Entity, DateTime Projection, DateTimeKind Kind, DateTime Expected)[]
        {
            ("DateTime", entity.DateTime, summary.DateTime, DateTimeKind.Unspecified, clockTime),
            ("DateTimeUtc", entity.DateTimeUtc, summary.DateTimeUtc, DateTimeKind.Utc, clockTime),
            ("DateTimeFormatted", entity.DateTimeFormatted, summary.DateTimeFormatted, DateTimeKind.Unspecified, clockTime),
            ("DateTimeN", entity.DateTimeN!.Value, summary.DateTimeN!.Value, DateTimeKind.Unspecified, laterClockTime),
            ("DateTimeNullableUtc", entity.DateTimeNullableUtc!.Value, summary.DateTimeNullableUtc!.Value, DateTimeKind.Utc, laterClockTime),
            ("ExpiresAt", entity.ExpiresAt, summary.ExpiresAt, DateTimeKind.Utc, new DateTime(2030, 1, 1)),
        };

        foreach (var (name, fromEntity, fromProjection, kind, expected) in pairs)
        {
            fromProjection.Ticks.Should().Be(fromEntity.Ticks, $"{name}: the projection value equals the entity value");
            fromProjection.Kind.Should().Be(fromEntity.Kind, $"{name}: the projection kind equals the entity kind");
            fromProjection.Ticks.Should().Be(expected.Ticks, $"{name}: the stored clock time is not shifted");
            fromProjection.Kind.Should().Be(kind, $"{name}: the declared kind is applied");
        }
    }
}
