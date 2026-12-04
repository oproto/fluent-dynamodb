using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.Requests.Extensions;

/// <summary>
/// Reproduction for GitHub issue #276. <see cref="DynamoDbOperationContext.EncryptionContextId"/> lives inside the
/// <see cref="OperationContextData"/> held by <see cref="DynamoDbOperationContext.Current"/>. A terminal that replaces
/// <c>Current</c> with a new <see cref="OperationContextData"/> before it hydrates, drops the id, so the generated
/// decrypt hands <c>FieldEncryptionContext.ContextId == null</c> to the <see cref="Providers.Encryption.IFieldEncryptor"/>.
/// Each test sets the ambient id, runs one entity terminal against a fake client and checks the context id that
/// the recording encryptor received. The projection terminals are the control: they already pass.
/// </summary>
[Trait("Category", "Encryption")]
[Trait("Issue", "276")]
[Collection("OperationContext")]
public class EntityTerminalEncryptionContextTests
{
    private const string ContextId = "tenant-a";

    private readonly RecordingFieldEncryptor _encryptor = new();
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private readonly FluentDynamoDbOptions _options;
    private readonly CtxIdTable _table;
    private readonly CtxIdCompositeTable _compositeTable;

    public EntityTerminalEncryptionContextTests()
    {
        _options = new FluentDynamoDbOptions().WithEncryption(_encryptor);
        _table = new CtxIdTable(_client, "ctxid-items", _options);
        _compositeTable = new CtxIdCompositeTable(_client, "ctxid-composite", _options);
    }

    // The ambient id is set inside each test method, so it flows into the awaited terminal call.
    private static void SetAmbientId()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
    }

    private static Dictionary<string, AttributeValue> CipherItem(string pk = "p1") => new()
    {
        ["pk"] = new AttributeValue { S = pk },
        ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
    };

    private static List<Dictionary<string, AttributeValue>> CompositeItems() => new()
    {
        new()
        {
            ["pk"] = new AttributeValue { S = "CUSTOMER#c1" },
            ["sk"] = new AttributeValue { S = "CUSTOMER#c1" },
            ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        },
        new()
        {
            ["pk"] = new AttributeValue { S = "CUSTOMER#c1" },
            ["sk"] = new AttributeValue { S = "CUSTOMER#c1#NOTE#n1" },
            ["note_text"] = new AttributeValue { B = new MemoryStream(new byte[] { 4, 5, 6 }) },
        },
    };

    private void QueryReturns(params Dictionary<string, AttributeValue>[] items)
        => _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(new QueryResponse { Items = items.ToList(), Count = items.Length, ScannedCount = items.Length });

    private void ScanReturns(params Dictionary<string, AttributeValue>[] items)
        => _client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ScanResponse { Items = items.ToList(), Count = items.Length, ScannedCount = items.Length });

    private void AssertDecryptsSawTheAmbientId(int expectedCalls = 1)
    {
        // A failure message lists the ContextId of every decrypt call, null shown as "<null>".
        _encryptor.DecryptContextIds.Should().HaveCount(expectedCalls);
        _encryptor.DecryptContextIds.Should().OnlyContain(id => id == ContextId);
    }

    // ----- Read side: entity terminals -----

    [Fact]
    public async Task GetItemAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetItemResponse { Item = CipherItem() });

        var item = await _table.CtxIdItems.Get("p1").GetItemAsync();

        item.Should().NotBeNull();
        AssertDecryptsSawTheAmbientId();
    }

    [Fact]
    public async Task QueryToListAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        QueryReturns(CipherItem());

        var items = await _table.CtxIdItems.Query("pk = {0}", "p1").ToListAsync();

        items.Should().ContainSingle();
        AssertDecryptsSawTheAmbientId();
    }

    [Fact]
    public async Task QueryToListAsync_WithoutAmbientEncryptionContextId_DeliversNullToTheEncryptor()
    {
        DynamoDbOperationContext.Clear();
        QueryReturns(CipherItem());

        var items = await _table.CtxIdItems.Query("pk = {0}", "p1").ToListAsync();

        items.Should().ContainSingle();
        _encryptor.DecryptCalls.Should().ContainSingle();
        _encryptor.DecryptCalls[0].Context.ContextId.Should().BeNull();
    }

    [Fact]
    public async Task ScanToListAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        ScanReturns(CipherItem());

        var items = await _table.CtxIdItems.Scan().ToListAsync();

        items.Should().ContainSingle();
        AssertDecryptsSawTheAmbientId();
    }

    [Fact]
    public async Task QueryToCompositeEntityAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        QueryReturns(CompositeItems().ToArray());

        var customer = await _compositeTable.CtxIdCustomers.Query("pk = {0}", "CUSTOMER#c1").ToCompositeEntityAsync();

        customer.Should().NotBeNull();
        AssertDecryptsSawTheAmbientId(expectedCalls: 2);
    }

    [Fact]
    public async Task QueryToCompositeEntityListAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        QueryReturns(CompositeItems().ToArray());

        var customers = await _compositeTable.CtxIdCustomers.Query("pk = {0}", "CUSTOMER#c1").ToCompositeEntityListAsync();

        customers.Should().ContainSingle();
        AssertDecryptsSawTheAmbientId(expectedCalls: 2);
    }

    [Fact]
    public async Task ScanToCompositeEntityListAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        ScanReturns(CompositeItems().ToArray());
        var scan = new ScanRequestBuilder<CtxIdCustomer>(_client, _options).ForTable("ctxid-composite");

        var customers = await scan.ToCompositeEntityListAsync();

        customers.Should().ContainSingle();
        AssertDecryptsSawTheAmbientId(expectedCalls: 2);
    }

    // ----- Read side: projection terminals (control, already correct since PR #287) -----

    [Fact]
    public async Task QueryToListAsyncOfEntityAndProjection_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        QueryReturns(CipherItem());

        var items = await _table.CtxIdItems.Query("pk = {0}", "p1").ToListAsync<CtxIdItem, CtxIdItemSummary>();

        items.Should().ContainSingle();
        AssertDecryptsSawTheAmbientId();
    }

    [Fact]
    public async Task QueryToListAsyncOfProjection_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        QueryReturns(CipherItem());
        var query = new QueryRequestBuilder<CtxIdItemSummary>(_client, _options)
            .ForTable("ctxid-items")
            .SetConditionExpression("pk = :pk");

        var items = await query.ToListAsync();

        items.Should().ContainSingle();
        AssertDecryptsSawTheAmbientId();
    }

    // ----- Write side: encryption must receive the id as well -----

    [Fact]
    public async Task PutAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>()).Returns(new PutItemResponse());

        await _table.CtxIdItems.Put(new CtxIdItem { Pk = "p1", Ssn = "123-45-6789" }).PutAsync();

        _encryptor.EncryptContextIds.Should().Equal(ContextId);
    }

    [Fact]
    public async Task UpdateAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>()).Returns(new UpdateItemResponse());

        await _table.CtxIdItems.Update("p1")
            .Set(x => new CtxIdItemUpdateModel { Ssn = "123-45-6789" })
            .UpdateAsync();

        _encryptor.EncryptContextIds.Should().Equal(ContextId);
    }
}
