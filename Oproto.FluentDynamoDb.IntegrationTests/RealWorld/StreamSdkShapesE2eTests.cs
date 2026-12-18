using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Streams.Exceptions;
using Oproto.FluentDynamoDb.Streams.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;
using LambdaAttributeValue = Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof of GitHub issue #341: the stream mapper reads a nested <c>[DynamoDbMap]</c> entity, a list of nested
/// entities, a <c>Dictionary&lt;string, int&gt;</c>, a <c>[JsonBlob]</c>, a <c>GeoLocation</c> and the dynamic fields. The item
/// that a Put wrote is read from DynamoDB Local and converted to the Lambda event types, so the generated stream mapper runs on
/// the image that a Lambda handler would receive, and the result is compared with what the entity mapper reads. No AWS call is
/// made.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Issue", "341")]
public class StreamSdkShapesE2eTests : IntegrationTestBase
{
    private readonly string _looseTableName;
    private FluentDynamoDbOptions _options = null!;
    private StreamSdkTable _table = null!;
    private StreamLooseTable _looseTable = null!;

    public StreamSdkShapesE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _looseTableName = TableName + "_l";
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await StreamSdkTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        await StreamLooseTable.CreateTableAsync(DynamoDb, _looseTableName, new TableCreationOptions { WaitForActive = true });
        _options = new FluentDynamoDbOptions().WithSystemTextJson();
        _table = new StreamSdkTable(DynamoDb, TableName, _options);
        _looseTable = new StreamLooseTable(DynamoDb, _looseTableName, _options);
        await _table.StreamSdkItems.Put(NewItem("p1")).PutAsync();
    }

    public override async Task DisposeAsync()
    {
        foreach (var name in new[] { TableName, _looseTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }

        await base.DisposeAsync();
    }

    private static StreamSdkItem NewItem(string pk) => new()
    {
        Pk = pk,
        Name = "Corner Shop",
        Address = new StreamSdkAddress
        {
            Street = "1 Main Street",
            Floor = 3,
            Opened = new DateTime(2024, 12, 28, 14, 30, 45, DateTimeKind.Utc),
            Aliases = new List<string> { "front", "store" },
        },
        Previous = null,
        Wallets = new List<StreamSdkWallet>
        {
            new() { Label = "till", Balance = 1234.5m },
            new() { Label = "safe", Balance = 99999.99m },
        },
        Counts = new Dictionary<string, int> { ["visits"] = 12, ["returns"] = -3 },
        Meta = new StreamSdkMeta { Title = "Opening hours", Revision = 7 },
        Location = new GeoLocation(47.6062, -122.3321),
    };

    private async Task<Dictionary<string, LambdaAttributeValue>> StoredImageAsync(string tableName, string pk)
    {
        var raw = (await DynamoDb.GetItemAsync(tableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
        return raw.ToDictionary(kv => kv.Key, kv => ToLambda(kv.Value));
    }

    private static LambdaAttributeValue ToLambda(AttributeValue value) => new()
    {
        S = value.S,
        N = value.N,
        B = value.B == null ? null : new MemoryStream(value.B.ToArray()),
        BOOL = value.IsBOOLSet ? value.BOOL : null,
        NULL = value.NULL == true ? true : null,
        SS = value.IsSSSet ? value.SS.ToList() : null,
        NS = value.IsNSSet ? value.NS.ToList() : null,
        BS = value.IsBSSet ? value.BS.Select(b => new MemoryStream(b.ToArray())).ToList() : null,
        L = value.IsLSet ? value.L.Select(ToLambda).ToList() : null,
        M = value.IsMSet ? value.M.ToDictionary(kv => kv.Key, kv => ToLambda(kv.Value)) : null,
    };

    private async Task<DynamoDBEvent.DynamodbStreamRecord> RecordAsync(string eventName, string pk = "p1", string? tableName = null)
    {
        var image = await StoredImageAsync(tableName ?? TableName, pk);
        return new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = eventName,
            Dynamodb = new DynamoDBEvent.StreamRecord
            {
                Keys = new Dictionary<string, LambdaAttributeValue> { ["pk"] = image["pk"] },
                NewImage = eventName == "REMOVE" ? null : image,
                OldImage = eventName == "INSERT" ? null : image,
            },
        };
    }

    private static void AssertSame(StreamSdkItem actual, StreamSdkItem expected)
    {
        actual.Pk.Should().Be(expected.Pk);
        actual.Name.Should().Be(expected.Name);
        actual.Address.Street.Should().Be(expected.Address.Street);
        actual.Address.Floor.Should().Be(expected.Address.Floor);
        actual.Address.Opened.Should().Be(expected.Address.Opened);
        actual.Address.Aliases.Should().Equal(expected.Address.Aliases);
        actual.Previous.Should().BeNull();
        actual.Wallets.Select(w => (w.Label, w.Balance)).Should().Equal(expected.Wallets.Select(w => (w.Label, w.Balance)));
        actual.Counts.Should().BeEquivalentTo(expected.Counts);
        actual.Meta!.Title.Should().Be(expected.Meta!.Title);
        actual.Meta.Revision.Should().Be(expected.Meta.Revision);
        // The location is stored as a GeoHash, so the coordinates are those of the cell and not the exact ones
        actual.Location.Latitude.Should().BeApproximately(expected.Location.Latitude, 0.01);
        actual.Location.Longitude.Should().BeApproximately(expected.Location.Longitude, 0.01);
    }

    [Fact]
    public async Task StoredImage_HoldsAMapAListAndAJsonString()
    {
        var image = await StoredImageAsync(TableName, "p1");

        image["address"].M.Should().NotBeNull();
        image["wallets"].L.Should().HaveCount(2);
        image["counts"].M.Should().ContainKey("visits");
        image["meta"].S.Should().Contain("Opening hours");
    }

    [Fact]
    public async Task Process_WithOptions_ReadsWhatTheEntityMapperReads()
    {
        var expected = (await _table.StreamSdkItems.GetAsync("p1"))!;
        StreamSdkItem? inserted = null, oldItem = null, newItem = null, removed = null;

        await (await RecordAsync("INSERT")).Process<StreamSdkItem>().WithOptions(_options)
            .OnInsert((_, item) => { inserted = item; return Task.CompletedTask; }).ProcessAsync();
        await (await RecordAsync("MODIFY")).Process<StreamSdkItem>().WithOptions(_options)
            .OnUpdate((o, n) => { oldItem = o; newItem = n; return Task.CompletedTask; }).ProcessAsync();
        await (await RecordAsync("REMOVE")).Process<StreamSdkItem>().WithOptions(_options)
            .OnDelete((o, _) => { removed = o; return Task.CompletedTask; }).ProcessAsync();

        foreach (var read in new[] { inserted, oldItem, newItem, removed })
        {
            AssertSame(read!, expected);
            // The stream mapper and the entity mapper decode the same cell
            read!.Location.Latitude.Should().Be(expected.Location.Latitude);
            read.Location.Longitude.Should().Be(expected.Location.Longitude);
        }

        AssertSame(expected, NewItem("p1"));
    }

    [Fact]
    public async Task FromStreamImage_WithOptions_ReadsTheNewAndTheOldImage()
    {
        var record = await RecordAsync("MODIFY");

        var fromNew = StreamSdkItem.FromStreamImage(record.Dynamodb, useNewImage: true, _options);
        var fromOld = StreamSdkItem.FromStreamImage(record.Dynamodb, useNewImage: false, _options);

        AssertSame(fromNew!, NewItem("p1"));
        AssertSame(fromOld!, NewItem("p1"));
    }

    [Fact]
    public async Task Process_WithDiscriminatorBuilder_AndWithOptions_ReadsTheEntity()
    {
        StreamSdkItem? result = null;

        await (await RecordAsync("INSERT")).Process()
            .WithDiscriminator("entity_type")
            .WithOptions(_options)
            .For<StreamSdkItem>("SDK_ITEM").OnInsert((_, item) => { result = item; return Task.CompletedTask; })
            .ProcessAsync();

        AssertSame(result!, NewItem("p1"));
    }

    [Fact]
    public async Task TableOnStream_WithOptions_ReadsTheEntity()
    {
        StreamSdkItem? result = null;

        await _table.OnStream(await RecordAsync("INSERT"))
            .WithOptions(_options)
            .For<StreamSdkItem>().OnInsert((_, item) => { result = item; return Task.CompletedTask; })
            .ProcessAsync();

        AssertSame(result!, NewItem("p1"));
    }

    [Fact]
    public async Task Process_WithoutOptions_FailsBecauseTheJsonBlobNeedsASerializer()
    {
        var processor = (await RecordAsync("INSERT")).Process<StreamSdkItem>().OnInsert((_, _) => Task.CompletedTask);

        var act = async () => await processor.ProcessAsync();

        var error = (await act.Should().ThrowAsync<StreamDeserializationException>()).Which;
        error.EntityType.Should().Be(typeof(StreamSdkItem));
        error.ToString().Should().Contain("JSON serializer");
    }

    [Fact]
    public async Task NullAndMissingNestedAttributes_AreReadAsTheEntityMapperReadsThem()
    {
        await _table.StreamSdkItems.Put(new StreamSdkItem { Pk = "bare", Meta = null }).PutAsync();
        var expected = (await _table.StreamSdkItems.GetAsync("bare"))!;
        StreamSdkItem? result = null;

        await (await RecordAsync("INSERT", "bare")).Process<StreamSdkItem>().WithOptions(_options)
            .OnInsert((_, item) => { result = item; return Task.CompletedTask; }).ProcessAsync();

        result!.Meta.Should().BeNull();
        result.Previous.Should().BeNull();
        result.Wallets.Should().BeEmpty();
        result.Counts.Should().BeEmpty();
        result.Address.Street.Should().Be(expected.Address.Street);
    }

    [Fact]
    public async Task DynamicFields_AreCapturedFromTheStreamImage_AsTheEntityMapperCapturesThem()
    {
        await DynamoDb.PutItemAsync(_looseTableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "l1" },
            ["name"] = new() { S = "loose" },
            ["extra_text"] = new() { S = "hello" },
            ["extra_number"] = new() { N = "42.5" },
            ["extra_flag"] = new() { BOOL = true },
            ["extra_tags"] = new() { SS = new List<string> { "a", "b" } },
            ["extra_map"] = new() { M = new Dictionary<string, AttributeValue> { ["inner"] = new() { L = new List<AttributeValue> { new() { N = "1" } } } } },
        });
        var expected = (await _looseTable.StreamLooseItems.GetAsync("l1"))!;
        StreamLooseItem? result = null;

        await (await RecordAsync("INSERT", "l1", _looseTableName)).Process<StreamLooseItem>()
            .OnInsert((_, item) => { result = item; return Task.CompletedTask; }).ProcessAsync();

        result!.Name.Should().Be("loose");
        var names = result.DynamicFields.GetByPrefix("").Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        names.Should().Equal(expected.DynamicFields.GetByPrefix("").Keys.OrderBy(k => k, StringComparer.Ordinal));
        names.Should().Equal("extra_flag", "extra_map", "extra_number", "extra_tags", "extra_text");
        result.DynamicFields.GetString("extra_text").Should().Be("hello");
        result.DynamicFields.GetDouble("extra_number").Should().Be(42.5);
        result.DynamicFields.GetBool("extra_flag").Should().BeTrue();
        result.DynamicFields.GetRaw("extra_tags")!.SS.Should().Equal("a", "b");
        result.DynamicFields.GetRaw("extra_map")!.M["inner"].L.Single().N.Should().Be("1");
        result.DynamicFields.HasChanges.Should().BeFalse();
    }
}
