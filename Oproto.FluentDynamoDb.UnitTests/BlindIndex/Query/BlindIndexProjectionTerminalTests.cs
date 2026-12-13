using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;
/// <summary>
/// The projection terminals with a blind index search (specification 5.7): a projection that lists the source property of the
/// searched index answers it, with one request and the same re-check as the entity; a projection that does not is rejected
/// before any request, naming the projection and the property.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexProjectionTerminalTests : BlindIndexQueryTestBase
{
    private const string Value = "ZQ-proj-ssn/654";
    private const string Other = "987-65-4321";
    private BiqTable Table(IBlindIndexHasher? hasher = null) => new(Client, "t", Options(hasher));
    private async Task AddAsync(BiqTable table, string pk, string? ssn) =>
        Stored.Add(await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = pk, Ssn = ssn, Label = "l-" + pk }).PutAsync()));
    [Fact]
    public async Task AProjectionOfTheSource_ReturnsTheDecryptedSource_AndRequestsOnlyTheProjectedAttributes()
    {
        var table = Table();
        await AddAsync(table, "p1", Value);
        var result = await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Value).ToListAsync<Biq, BiqSummary>();
        var summary = result.Should().ContainSingle().Subject;
        summary.Pk.Should().Be("p1");
        summary.Ssn.Should().Be(Value, "the projected encrypted source is decrypted, and the re-check read it");
        var search = Searches.Should().ContainSingle().Subject;
        search.Projection.Should().NotBeNull();
        search.Names.Values.Should().Contain("pk").And.Contain("ssn").And.NotContain("label").And.NotContain("email");
    }
    [Fact]
    public void TheMetadataOfAGeneratedProjection_CarriesTheReverseLinkOfTheSource_AndNeverTheIndexProperty()
    {
        // specification 5.8: whether the projection metadata emits the reverse link was unverified; the translator relies on it
        var metadata = BiqSummary.GetEntityMetadata();
        var source = metadata.Properties.Single(p => p.PropertyName == "Ssn");
        source.BoundBlindIndexes.Should().ContainSingle().Which.Label.Should().Be("ssn_idx");
        metadata.Properties.Should().NotContain(p => p.BlindIndex != null, "BIDX011: a projection cannot contain the index property");
        metadata.Indexes.Single(i => i.IndexName == "ssn-index").PartitionKeyAttributeName.Should().Be("ssn_idx");
        BiqSummary.ProjectedAttributeNames.Should().BeEquivalentTo("pk", "ssn");
        (new BiqSummary() is IBlindIndexSource).Should().BeTrue();
        BiqLabelOnly.GetEntityMetadata().Properties.Should().NotContain(p => p.BoundBlindIndexes != null);
        (typeof(IBlindIndexSource).IsAssignableFrom(typeof(BiqLabelOnly))).Should().BeFalse();
    }
    [Fact]
    public async Task AProjectionTypedSearch_ByGsi_IsAKeyConditionOfTheIndexAttribute()
    {
        var table = Table();
        await AddAsync(table, "p1", Value);
        var result = await table.SsnIndex.Query<BiqSummary>(x => x.Ssn == Value).ToListAsync();
        result.Should().ContainSingle().Which.Ssn.Should().Be(Value);
        var search = Searches.Should().ContainSingle().Subject;
        search.IndexName.Should().Be("ssn-index");
        search.KeyCondition.Should().NotBeNull();
        search.Names.Values.Should().Contain("ssn_idx");
        ValueSentFor(search, "ssn_idx").Should().Be(Stored[0]["ssn_idx"].S, "the same stored text as the entity's write");
    }
    [Fact]
    public async Task AProjectionTypedSearch_OnTheBaseTable_IsNotAKeyCondition_AsForTheEntity()
    {
        var table = Table();
        var onEntity = Record.Exception(() => table.Biqs.Query().Where(x => x.Ssn == Value));
        var onProjection = Record.Exception(() => new QueryRequestBuilder<BiqSummary>(Client, Options()).ForTable("t").Where(x => x.Ssn == Value));
        onEntity.Should().BeOfType<InvalidKeyExpressionException>();
        onProjection.Should().BeOfType<InvalidKeyExpressionException>("the index attribute is not a key of the table, for a projection as for the entity");
        onProjection!.ToString().Should().NotContain(Value);
        await Task.CompletedTask;
    }
    [Fact]
    public async Task AProjectionTypedFilterSearch_ReChecksTheItems()
    {
        var table = Table();
        await AddAsync(table, "true", Value);
        await AddAsync(table, "false", Other);
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };
        var result = await table.Biqs.Query(x => x.Pk == "p").ToListAsync<Biq, BiqSummary>();
        result.Should().HaveCount(2, "without a search nothing is checked");
        Searches.Clear();
        var builder = new QueryRequestBuilder<BiqSummary>(Client, Options()).ForTable("t")
            .UsingIndex("ssn-index").Where(x => x.Ssn == Value);
        (await builder.ToListAsync()).Should().ContainSingle().Which.Pk.Should().Be("true");
    }
    [Fact]
    public async Task TheSearchHashesOncePerCall_AndOneBuilderRunsUnderTwoTenants()
    {
        var hasher = new RecordingBlindIndexHasher(LocalWith(1));
        var table = Table(hasher);
        UseTenantOf("V02");
        await AddAsync(table, "a", Input("V02"));
        UseTenantOf("V03");
        await AddAsync(table, "b", Input("V03"));
        hasher.Calls.Clear();
        var builder = table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Input("V02"));
        UseTenantOf("V02");
        await builder.ToListAsync<Biq, BiqSummary>();
        UseTenantOf("V03");
        await builder.ToListAsync<Biq, BiqSummary>();
        hasher.Calls.Should().HaveCount(2, "one hash per predicate per terminal call");
        SearchCount.Should().Be(2);
        ValueSentFor(Searches[0], "ssn_idx").Should().Be(Stored("V02"));
        ValueSentFor(Searches[1], "ssn_idx").Should().NotBe(ValueSentFor(Searches[0], "ssn_idx"), "the second call hashes under the tenant of its moment");
        Record.Exception(() => builder.ToQueryRequest()).Should().BeOfType<InvalidOperationException>("the builder's own placeholder is untouched");
    }
    [Fact]
    public async Task AShortPage_KeepsTheServersCountAndContinuationKey_WithOneRequest()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(Enumerable.Repeat((byte)0x7E, 32).ToArray()));
        var table = Table(hasher);
        await AddAsync(table, "false", Other);
        var next = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "false" } };
        NextLastEvaluatedKey = next;
        ServerCount = 1;
        var builder = table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Value).Take(1);
        (await builder.ToListAsync<Biq, BiqSummary>()).Should().BeEmpty("the only item was a false positive");
        SearchCount.Should().Be(1, "no request fills the page");
        builder.Response!.LastEvaluatedKey.Should().BeEquivalentTo(next);
        builder.Response.ResultCount.Should().Be(1, "DynamoDB's count, before the re-check");
    }
    [Fact]
    public async Task RawItems_HoldTheSurvivorsOnly_ForAProjectionTerminal()
    {
        var table = Table();
        await AddAsync(table, "true", Value);
        await AddAsync(table, "false", Other);
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };
        List<BiqSummary> result = null!;
        var context = (await OperationContextCapture.CaptureAsync(async () =>
            result = await table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Value).ToListAsync<Biq, BiqSummary>()))!;
        result.Should().ContainSingle();
        context.RawItems.Should().ContainSingle().Which["pk"].S.Should().Be("true");
        context.ItemCount.Should().Be(2, "DynamoDB's count");
        context.ScannedCount.Should().Be(2);
    }
    [Fact]
    public async Task ADiscriminatedProjection_SkipsOtherTypes_AndReChecksTheRest()
    {
        var table = new BiqDiscTable(Client, "t", Options());
        Stored.Add(await StoredItemAsync(() => table.BiqDiscs.Put(new BiqDisc { Pk = "true", Ssn = Value }).PutAsync()));
        Stored.Add(await StoredItemAsync(() => table.BiqDiscs.Put(new BiqDisc { Pk = "false", Ssn = Other }).PutAsync()));
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };
        var result = await table.BiqDiscs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Value).ToDiscriminatedListAsync<BiqDisc, BiqDiscSummary>();
        result.Should().ContainSingle().Which.Pk.Should().Be("true");
        Searches.Single().Projection.Should().NotBeNull();
    }
    [Fact]
    public async Task AProjectionWithoutTheSource_NamesTheProjectionTheTerminalAndTheProperty_AndSendsNothing()
    {
        var table = Table();
        var failure = await Capture(() => table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Value).ToListAsync<Biq, BiqLabelOnly>());
        failure.Should().BeOfType<InvalidOperationException>();
        failure.Message.Should().Contain("ToListAsync() of a projection").And.Contain("BiqLabelOnly").And.Contain("'Ssn'").And.Contain("ssn_idx");
        failure.ToString().Should().NotContain(Value);
        Searches.Should().BeEmpty();
        // the same builder still answers with the entity, or with a projection that lists the source
        (await table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Value).ToListAsync<Biq, BiqSummary>()).Should().BeEmpty();
        SearchCount.Should().Be(1);
    }
    [Fact]
    public async Task AProjectionThatListsTheSourceButCannotGiveItsText_FailsClosed_BeforeARequest()
    {
        var table = Table();
        var failure = await Capture(() => table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Value).ToListAsync<Biq, BiqNoInterface>());
        failure.Should().BeOfType<InvalidOperationException>();
        failure.Message.Should().Contain("BiqNoInterface").And.Contain("IBlindIndexSource").And.Contain("blind index");
        failure.ToString().Should().NotContain(Value);
        Searches.Should().BeEmpty();
    }
    [Fact]
    public async Task ADefaultProjection_IsNotLeftOnTheBuilder_AfterARejectionOrASearch()
    {
        var table = Table();
        var builder = table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Value);
        await Capture(() => builder.ToListAsync<Biq, BiqLabelOnly>());
        await builder.ToListAsync<Biq, BiqSummary>();
        await builder.ToListAsync();
        Searches.Should().HaveCount(2);
        Searches[0].Projection.Should().NotBeNull();
        Searches[1].Projection.Should().BeNull("the entity terminal reads whole items");
    }
    // ----- the run-time counterpart of BIDX010: the index must project the source -----
    private Task<List<StubSummary<TMode>>> SearchStub<TMode>() where TMode : IStubIndexProjection =>
        new QueryRequestBuilder<StubSummary<TMode>>(Client, Options()).ForTable("t").UsingIndex("ssn-index")
            .Where(x => x.Ssn == "plain-text").ToListAsync();
    [Fact]
    public async Task AnIndexThatProjectsEverything_OrTheSource_AnswersTheSearch()
    {
        Stored.Add(new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p" } });
        (await SearchStub<StubAll>()).Should().ContainSingle();
        (await SearchStub<StubIncludeWithSource>()).Should().ContainSingle();
        SearchCount.Should().Be(2);
    }
    [Fact]
    public async Task AKeysOnlyIndex_OrAnIncludeIndexWithoutTheSource_RejectsTheSearch_BeforeARequest()
    {
        foreach (var failure in new[]
        {
            await Capture(() => SearchStub<StubKeysOnly>()),
            await Capture(() => SearchStub<StubIncludeWithoutSource>()),
        })
        {
            failure.Should().BeOfType<InvalidOperationException>();
            failure.Message.Should().Contain("ssn-index").And.Contain("'Ssn'").And.Contain("ssn_idx").And.Contain("does not project");
            failure.ToString().Should().NotContain("plain-text");
        }
        Searches.Should().BeEmpty();
    }
    [Fact]
    public void TheIndexProjectionCheck_ReadsTheNamedIndex_IgnoringCase_AndSkipsWhatItCannotSee()
    {
        var predicate = new BlindIndexSearchPredicate(":p0",
            new BlindIndexMetadata { Label = "ssn_idx", SourcePropertyName = "Ssn" }, "ssn", "x", "x");
        var predicates = new List<BlindIndexSearchPredicate> { predicate };
        EntityMetadata Metadata(Metadata.ProjectionType type, params string[] projected) => new()
        {
            Indexes = new[] { new IndexMetadata { IndexName = "Ssn-Index", ProjectionType = type, ProjectedProperties = projected } },
        };
        var keysOnly = Metadata(Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly, "pk");
        Record.Exception(() => BlindIndexSearch.EnsureIndexProjectsSource(keysOnly, "ssn-index", predicates, "ToListAsync()"))
            .Should().BeOfType<InvalidOperationException>("the name is matched ignoring case");
        BlindIndexSearch.EnsureIndexProjectsSource(keysOnly, null, predicates, "ToListAsync()");
        BlindIndexSearch.EnsureIndexProjectsSource(keysOnly, "another-index", predicates, "ToListAsync()");
        BlindIndexSearch.EnsureIndexProjectsSource(null, "ssn-index", predicates, "ToListAsync()");
        BlindIndexSearch.EnsureIndexProjectsSource(Metadata(Oproto.FluentDynamoDb.Metadata.ProjectionType.Include, "ssn"), "ssn-index", predicates, "ToListAsync()");
        BlindIndexSearch.EnsureIndexProjectsSource(Metadata(Oproto.FluentDynamoDb.Metadata.ProjectionType.All), "ssn-index", predicates, "ToListAsync()");
        Record.Exception(() => BlindIndexSearch.EnsureIndexProjectsSource(
                Metadata(Oproto.FluentDynamoDb.Metadata.ProjectionType.Include, "label"), "ssn-index", predicates, "ToListAsync()"))
            .Should().BeOfType<InvalidOperationException>();
    }
}
/// <summary>How a stub index projects: the four settings that the run-time check reads.</summary>
public interface IStubIndexProjection
{
    static abstract Metadata.ProjectionType Type { get; }
    static abstract string[] Projected { get; }
}
public sealed class StubAll : IStubIndexProjection
{
    public static Metadata.ProjectionType Type => Metadata.ProjectionType.All;
    public static string[] Projected => Array.Empty<string>();
}
public sealed class StubKeysOnly : IStubIndexProjection
{
    public static Metadata.ProjectionType Type => Metadata.ProjectionType.KeysOnly;
    public static string[] Projected => new[] { "pk", "ssn_idx" };
}
public sealed class StubIncludeWithSource : IStubIndexProjection
{
    public static Metadata.ProjectionType Type => Metadata.ProjectionType.Include;
    public static string[] Projected => new[] { "pk", "ssn_idx", "ssn" };
}
public sealed class StubIncludeWithoutSource : IStubIndexProjection
{
    public static Metadata.ProjectionType Type => Metadata.ProjectionType.Include;
    public static string[] Projected => new[] { "pk", "ssn_idx", "label" };
}
/// <summary>
/// A hand-written projection with the metadata of an entity that has one bound index (<c>ssn_idx</c>, source <c>ssn</c>) and a
/// GSI whose projection a test chooses. It stands for generated code that the build would have rejected (BIDX010).
/// </summary>
public sealed class StubSummary<TMode> : IProjectionModel<StubSummary<TMode>>, IBlindIndexSource
    where TMode : IStubIndexProjection
{
    public string? Ssn { get; set; }
    public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "ssn" };
    public string? GetBlindIndexSourceText(string indexAttributeName) => Ssn;
    public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
        where TSelf : IReadOnlyEntity => (TSelf)(object)new StubSummary<TMode> { Ssn = "plain-text" };
    public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;
    public static Metadata.EntityMetadata GetEntityMetadata() => new()
    {
        TableName = "t",
        PartitionKeyAttributeName = "pk",
        Properties = new[]
        {
            new Metadata.PropertyMetadata { PropertyName = "Pk", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
            new Metadata.PropertyMetadata
            {
                PropertyName = "Ssn", AttributeName = "ssn", PropertyType = typeof(string), IsEncrypted = true,
                BoundBlindIndexes = new[] { new Metadata.BlindIndexMetadata { Label = "ssn_idx", SourcePropertyName = "Ssn" } },
            },
        },
        Indexes = new[]
        {
            new Metadata.IndexMetadata
            {
                IndexName = "ssn-index", PartitionKeyProperty = "SsnIndex", PartitionKeyAttributeName = "ssn_idx",
                ProjectionType = TMode.Type, ProjectedProperties = TMode.Projected,
            },
        },
    };
}
/// <summary>A projection that lists the source but does not implement <see cref="IBlindIndexSource"/>.</summary>
public sealed class BiqNoInterface : IProjectionModel<BiqNoInterface>
{
    public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "ssn" };
    public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
        where TSelf : IReadOnlyEntity => (TSelf)(object)new BiqNoInterface();
    public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;
    public static Metadata.EntityMetadata GetEntityMetadata() => Biq.GetEntityMetadata();
}
