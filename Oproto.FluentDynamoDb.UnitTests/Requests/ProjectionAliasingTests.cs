using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;
using KeysOnlyRuntimeEntity = Oproto.FluentDynamoDb.UnitTests.Storage.KeysOnlyRuntimeEntity;

namespace Oproto.FluentDynamoDb.UnitTests.Requests;

/// <summary>
/// Invariants of the lazy aliasing of generated projection names (projection redesign stage 4, #265):
/// names are aliased when the request is built, a manual projection or a raw request projection always wins,
/// and no unused <c>ExpressionAttributeNames</c> are ever sent.
/// The mock client snapshots the request at call time, because <c>ToQueryRequest()</c> mutates the same instance later.
/// </summary>
[Collection("OperationContext")]
public class ProjectionAliasingTests
{
    private sealed record Sent(string? ProjectionExpression, Dictionary<string, string>? Names, Select? Select, string? KeyCondition, string? Filter);

    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private readonly List<Sent> _sent = new();

    public ProjectionAliasingTests()
    {
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var r = call.Arg<QueryRequest>();
                _sent.Add(new Sent(
                    r.ProjectionExpression,
                    r.ExpressionAttributeNames == null ? null : new Dictionary<string, string>(r.ExpressionAttributeNames),
                    r.Select,
                    r.KeyConditionExpression,
                    r.FilterExpression));
                return new QueryResponse { Items = new List<Dictionary<string, AttributeValue>>(), Count = 0 };
            });
    }

    private QueryRequestBuilder<KeysOnlyRuntimeEntity> Builder() =>
        new QueryRequestBuilder<KeysOnlyRuntimeEntity>(_client).ForTable("t").SetConditionExpression("pk = :pk");

    // 1. Every generated name is aliased, and the names map holds exactly the used aliases.

    [Fact]
    public async Task ReservedHyphenatedAndDottedNames_AreAliased_AndNamesMapHoldsExactlyTheAliases()
    {
        await Builder().ToListAsync<KeysOnlyRuntimeEntity, ReservedNamesProjection>();

        var sent = _sent.Should().ContainSingle().Subject;
        sent.ProjectionExpression.Should().Be("#proj0, #proj1, #proj2, #proj3, #proj4");
        sent.Names.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["#proj0"] = "status",
            ["#proj1"] = "name",
            ["#proj2"] = "type",
            ["#proj3"] = "user-name",
            ["#proj4"] = "a.b",
        });
        foreach (var attribute in new[] { "status", "name", "type", "user-name", "a.b" })
        {
            sent.ProjectionExpression.Should().NotContain(attribute);
        }
        sent.Select.Should().Be(Select.SPECIFIC_ATTRIBUTES);
    }

    // 2. ToQueryRequest() is idempotent.

    [Fact]
    public void ToQueryRequest_CalledRepeatedly_IsIdempotent()
    {
        var builder = Builder().WithDefaultProjection(ReservedNamesProjection.ProjectedAttributeNames);

        var first = builder.ToQueryRequest();
        var expression = first.ProjectionExpression;
        var names = new Dictionary<string, string>(first.ExpressionAttributeNames);

        builder.ToQueryRequest();
        var third = builder.ToQueryRequest();

        third.ProjectionExpression.Should().Be(expression);
        third.ExpressionAttributeNames.Should().BeEquivalentTo(names);
        third.ExpressionAttributeNames.Should().HaveCount(5);
        third.Select.Should().Be(Select.SPECIFIC_ATTRIBUTES);
    }

    // 3. A manual projection wins, set before or after a build, and leaves no unused names.

    [Fact]
    public async Task ManualProjection_SetBeforeTheTerminal_ReplacesTheDefault_AndLeavesNoUnusedNames()
    {
        await Builder()
            .WithProjection("pk, #s")
            .WithAttribute("#s", "status")
            .ToListAsync<KeysOnlyRuntimeEntity, ReservedNamesProjection>();

        var sent = _sent.Should().ContainSingle().Subject;
        sent.ProjectionExpression.Should().Be("pk, #s");
        sent.Names.Should().BeEquivalentTo(new Dictionary<string, string> { ["#s"] = "status" });
    }

    [Fact]
    public void ManualProjection_SetAfterADefaultWasBuilt_RemovesEveryAlias()
    {
        var builder = Builder().WithDefaultProjection(ReservedNamesProjection.ProjectedAttributeNames);
        builder.ToQueryRequest().ExpressionAttributeNames.Should().HaveCount(5);

        builder.WithProjection("pk, #s").WithAttribute("#s", "status");
        var request = builder.ToQueryRequest();

        request.ProjectionExpression.Should().Be("pk, #s");
        request.ExpressionAttributeNames.Should().BeEquivalentTo(new Dictionary<string, string> { ["#s"] = "status" });
    }

    [Fact]
    public void ManualProjection_WithoutOtherNames_LeavesExpressionAttributeNamesNull()
    {
        var builder = Builder().WithDefaultProjection(ReservedNamesProjection.ProjectedAttributeNames);
        builder.ToQueryRequest();

        builder.WithProjection("pk");
        var request = builder.ToQueryRequest();

        request.ProjectionExpression.Should().Be("pk");
        request.ExpressionAttributeNames.Should().BeNull("DynamoDB rejects an empty ExpressionAttributeNames map");
    }

    [Fact]
    public void ManualProjection_BeatsTheDefault_WhenTheDefaultIsSetAfterwards()
    {
        var request = Builder()
            .WithProjection("pk")
            .WithDefaultProjection(ReservedNamesProjection.ProjectedAttributeNames)
            .ToQueryRequest();

        request.ProjectionExpression.Should().Be("pk");
        request.ExpressionAttributeNames.Should().BeNull();
    }

    // 4. A raw SDK request keeps its projection.

    [Fact]
    public async Task RawRequestWithProjection_IsSentUnchanged_ByAProjectionTerminal()
    {
        var raw = new QueryRequest
        {
            TableName = "t",
            KeyConditionExpression = "pk = :pk",
            ProjectionExpression = "x",
            ExpressionAttributeNames = new Dictionary<string, string> { ["#x"] = "y" },
        };

        await new QueryRequestBuilder<KeysOnlyRuntimeEntity>(_client).WithRequest(raw)
            .ToListAsync<KeysOnlyRuntimeEntity, ReservedNamesProjection>();

        var sent = _sent.Should().ContainSingle().Subject;
        sent.ProjectionExpression.Should().Be("x");
        sent.Names.Should().BeEquivalentTo(new Dictionary<string, string> { ["#x"] = "y" });
    }

    [Fact]
    public async Task RawRequestWithoutProjection_KeepsItsNames_AndGetsTheDefaultAliases()
    {
        var raw = new QueryRequest
        {
            TableName = "t",
            KeyConditionExpression = "#p = :pk",
            ExpressionAttributeNames = new Dictionary<string, string> { ["#p"] = "pk" },
        };

        await new QueryRequestBuilder<KeysOnlyRuntimeEntity>(_client).WithRequest(raw)
            .ToListAsync<KeysOnlyRuntimeEntity, OtherProjection>();

        var sent = _sent.Should().ContainSingle().Subject;
        sent.ProjectionExpression.Should().Be("#proj0, #proj1");
        sent.Names.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["#p"] = "pk",
            ["#proj0"] = "pk",
            ["#proj1"] = "kind",
        });
    }

    [Fact]
    public void WithRequest_AfterADefaultWasBuilt_ForgetsTheOldAliases()
    {
        var builder = Builder().WithDefaultProjection(ReservedNamesProjection.ProjectedAttributeNames);
        builder.ToQueryRequest();

        var raw = new QueryRequest
        {
            TableName = "t",
            KeyConditionExpression = "pk = :pk",
            ProjectionExpression = "own",
        };
        var request = builder.WithRequest(raw).ToQueryRequest();

        request.ProjectionExpression.Should().Be("own");
        request.ExpressionAttributeNames.Should().BeNull();
    }

    // 5. Reuse: the last terminal wins, and an entity terminal gets no projection.

    [Fact]
    public async Task OneBuilderForTwoResultTypes_SendsTheSecondTypesProjection()
    {
        var builder = Builder();

        await builder.ToListAsync<KeysOnlyRuntimeEntity, ReservedNamesProjection>();
        await builder.ToListAsync<KeysOnlyRuntimeEntity, OtherProjection>();

        _sent.Should().HaveCount(2);
        _sent[0].ProjectionExpression.Should().Be("#proj0, #proj1, #proj2, #proj3, #proj4");
        _sent[1].ProjectionExpression.Should().Be("#proj0, #proj1");
        _sent[1].Names.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["#proj0"] = "pk",
            ["#proj1"] = "kind",
        }, "the first type's aliases must not leak into the second request");
    }

    [Fact]
    public async Task EntityTerminalAfterAProjectionTerminal_SendsNoProjectionAndNoProjNames()
    {
        var builder = Builder();
        await builder.ToListAsync<KeysOnlyRuntimeEntity, ReservedNamesProjection>();

        await builder.ToDynamoDbResponseAsync();

        _sent.Should().HaveCount(2);
        _sent[1].ProjectionExpression.Should().BeNull();
        _sent[1].Select.Should().BeNull();
        _sent[1].Names.Should().BeNull();
    }

    // 6. No collision with the translator's #attrN or a user alias named #proj0.

    [Fact]
    public async Task TranslatorNames_AndUserAliases_NeverCollideWithProjectionAliases()
    {
        await new QueryRequestBuilder<KeysOnlyRuntimeEntity>(_client)
            .ForTable("t")
            .Where(x => x.Pk == "a")
            .WithFilter(x => x.Title == "t")
            .WithAttribute("#proj0", "pk")
            .ToListAsync<KeysOnlyRuntimeEntity, OtherProjection>();

        var sent = _sent.Should().ContainSingle().Subject;
        sent.KeyCondition.Should().Contain("#attr0");
        sent.Filter.Should().Contain("#attr1");
        // The user's #proj0 stays, the counter skips it.
        sent.ProjectionExpression.Should().Be("#proj1, #proj2");
        sent.Names.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["#attr0"] = "pk",
            ["#attr1"] = "title",
            ["#proj0"] = "pk",
            ["#proj1"] = "pk",
            ["#proj2"] = "kind",
        });
    }

    [Fact]
    public void BuildingTwice_DoesNotMutateTheBuildersOwnNameMap()
    {
        var builder = Builder().WithAttribute("#u", "user");
        builder.WithDefaultProjection(OtherProjection.ProjectedAttributeNames);

        builder.ToQueryRequest();
        builder.WithDefaultProjection(null);
        var request = builder.ToQueryRequest();

        request.ExpressionAttributeNames.Should().BeEquivalentTo(new Dictionary<string, string> { ["#u"] = "user" });
        request.ProjectionExpression.Should().BeNull();
    }

    // 7. Select, empty and null names, invalid names, duplicates.

    [Fact]
    public void Count_BeforeTheDefault_IsRestoredWhenTheDefaultIsCleared()
    {
        var builder = Builder().Count().WithDefaultProjection(OtherProjection.ProjectedAttributeNames);

        builder.ToQueryRequest().Select.Should().Be(Select.SPECIFIC_ATTRIBUTES);

        builder.WithDefaultProjection(null);
        var request = builder.ToQueryRequest();
        request.Select.Should().Be(Select.COUNT);
        request.ProjectionExpression.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NullOrEmptyNames_RequestNothing_AndLeaveSelectUntouched(bool useNull)
    {
        var builder = Builder();
        builder.WithDefaultProjection(useNull ? null : Array.Empty<string>());

        var request = builder.ToQueryRequest();

        request.ProjectionExpression.Should().BeNull();
        request.Select.Should().BeNull();
        request.ExpressionAttributeNames.Should().BeNull();
    }

    [Fact]
    public async Task NullOrEmptyElement_ThrowsArgumentException_WrappedWithTheTypeName()
    {
        var act = () => Builder().ToListAsync<KeysOnlyRuntimeEntity, BadNameProjection>();

        var ex = (await act.Should().ThrowAsync<DynamoDbMappingException>()).Which;
        ex.Message.Should().Contain(nameof(BadNameProjection));
        ex.InnerException.Should().BeOfType<ArgumentException>().Which.Message.Should().Contain("index 1");
        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task DuplicateNames_AreRequestedOnce()
    {
        await Builder().ToListAsync<KeysOnlyRuntimeEntity, DuplicateNamesProjection>();

        var sent = _sent.Should().ContainSingle().Subject;
        sent.ProjectionExpression.Should().Be("#proj0, #proj1");
        sent.Names.Should().BeEquivalentTo(new Dictionary<string, string> { ["#proj0"] = "pk", ["#proj1"] = "kind" });
    }

    [Fact]
    public void ProjectionAliasing_SkipsPlaceholdersAlreadyInUse_AndCountsOnlyUsedOnes()
    {
        var aliases = new Dictionary<string, string>();

        var expression = ProjectionAliasing.Build(
            new[] { "a", "b", "a" },
            new Dictionary<string, string> { ["#proj1"] = "x" },
            aliases);

        expression.Should().Be("#proj0, #proj2");
        aliases.Should().BeEquivalentTo(new Dictionary<string, string> { ["#proj0"] = "a", ["#proj2"] = "b" });
    }

    // 8. The index's typed Query<T>() path sends no projection of its own.

    [Fact]
    public async Task IndexQueryOfProjection_RequestsTheProjection_AndIndexQueryOfEntity_RequestsNothing()
    {
        var table = Substitute.For<IDynamoDbTable>();
        table.DynamoDbClient.Returns(_client);
        table.Name.Returns("t");
        table.GetOptions().Returns(new FluentDynamoDbOptions());
        var index = new DynamoDbIndex(table, "idx");

        await index.Query<OtherProjection>("pk = {0}", "a").ToListAsync();
        await index.Query<KeysOnlyRuntimeEntity>("pk = {0}", "a").ToDynamoDbResponseAsync();

        _sent.Should().HaveCount(2);
        _sent[0].ProjectionExpression.Should().Be("#proj0, #proj1");
        _sent[1].ProjectionExpression.Should().BeNull();
        _sent[1].Names.Should().BeNull();
    }

    // Hand-written projection types (the generated ones are covered by the generator and e2e tests).

    internal class ReservedNamesProjection : IReadOnlyEntity, IProjectionModel<ReservedNamesProjection>
    {
        public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "status", "name", "type", "user-name", "a.b" };
        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity => (TSelf)(object)new ReservedNamesProjection();
        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;
        public static global::Oproto.FluentDynamoDb.Metadata.EntityMetadata GetEntityMetadata() => KeysOnlyRuntimeEntity.GetEntityMetadata();
    }

    internal class OtherProjection : IReadOnlyEntity, IProjectionModel<OtherProjection>
    {
        public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "kind" };
        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity => (TSelf)(object)new OtherProjection();
        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;
        public static global::Oproto.FluentDynamoDb.Metadata.EntityMetadata GetEntityMetadata() => KeysOnlyRuntimeEntity.GetEntityMetadata();
    }

    internal class BadNameProjection : IReadOnlyEntity, IProjectionModel<BadNameProjection>
    {
        public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "" };
        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity => (TSelf)(object)new BadNameProjection();
        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;
        public static global::Oproto.FluentDynamoDb.Metadata.EntityMetadata GetEntityMetadata() => KeysOnlyRuntimeEntity.GetEntityMetadata();
    }

    internal class DuplicateNamesProjection : IReadOnlyEntity, IProjectionModel<DuplicateNamesProjection>
    {
        public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "pk", "kind" };
        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity => (TSelf)(object)new DuplicateNamesProjection();
        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;
        public static global::Oproto.FluentDynamoDb.Metadata.EntityMetadata GetEntityMetadata() => KeysOnlyRuntimeEntity.GetEntityMetadata();
    }
}
