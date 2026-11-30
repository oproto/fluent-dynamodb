using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.UnitTests.Storage;

/// <summary>
/// Runtime tests for typed overloads of an entity whose computed partition key and computed
/// sort key share one source property (the "daily partition" pattern, issue #249).
/// A single <c>DateTime timestamp</c> parameter must feed both keys.
/// </summary>
[Collection("OperationContext")]
public class SharedSourceKeyTypedOverloadTests
{
    private static readonly DateTime Timestamp = new(2024, 12, 25, 14, 30, 45, 123);
    private const string ExpectedPk = "EVENT#2024-12-25";
    private const string ExpectedSk = "14:30:45.123";

    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private GetItemRequest? _getRequest;
    private DeleteItemRequest? _deleteRequest;

    public SharedSourceKeyTypedOverloadTests()
    {
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _getRequest = call.Arg<GetItemRequest>();
                return new GetItemResponse();
            });
        _client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _deleteRequest = call.Arg<DeleteItemRequest>();
                return new DeleteItemResponse();
            });
    }

    private SharedSourceKeyRuntimeTableTable CreateTable() =>
        new(_client, "shared-source-key-runtime", options: null);

    [Fact]
    public void KeysPkAndSk_SameSourceProperty_BuildExpectedValues()
    {
        SharedSourceKeyRuntimeEntity.Keys.Pk(Timestamp).Should().Be(ExpectedPk);
        SharedSourceKeyRuntimeEntity.Keys.Sk(Timestamp).Should().Be(ExpectedSk);
    }

    [Fact]
    public void Get_TypedOverload_ComposesBothKeysFromSingleParameter()
    {
        var request = CreateTable().SharedSourceKeyRuntimeEntitys.Get(Timestamp).ToGetItemRequest();

        request.Key["pk"].S.Should().Be(ExpectedPk);
        request.Key["sk"].S.Should().Be(ExpectedSk);
    }

    [Fact]
    public void Delete_TypedOverload_ComposesBothKeysFromSingleParameter()
    {
        var request = CreateTable().SharedSourceKeyRuntimeEntitys.Delete(Timestamp).ToDeleteItemRequest();

        request.Key["pk"].S.Should().Be(ExpectedPk);
        request.Key["sk"].S.Should().Be(ExpectedSk);
    }

    [Fact]
    public async Task GetAsync_TypedOverload_SendsExpectedKey()
    {
        await CreateTable().SharedSourceKeyRuntimeEntitys.GetAsync(Timestamp);

        _getRequest.Should().NotBeNull();
        _getRequest!.Key["pk"].S.Should().Be(ExpectedPk);
        _getRequest.Key["sk"].S.Should().Be(ExpectedSk);
    }

    [Fact]
    public async Task TableLevelGetAsync_TypedOverload_SendsExpectedKey()
    {
        await CreateTable().GetAsync(Timestamp);

        _getRequest.Should().NotBeNull();
        _getRequest!.Key["pk"].S.Should().Be(ExpectedPk);
        _getRequest.Key["sk"].S.Should().Be(ExpectedSk);
    }

    [Fact]
    public async Task DeleteAsync_TypedOverload_SendsExpectedKey()
    {
        await CreateTable().SharedSourceKeyRuntimeEntitys.DeleteAsync(Timestamp);

        _deleteRequest.Should().NotBeNull();
        _deleteRequest!.Key["pk"].S.Should().Be(ExpectedPk);
        _deleteRequest.Key["sk"].S.Should().Be(ExpectedSk);
    }
}

/// <summary>
/// Entity whose computed PK and computed SK are both built from <see cref="Timestamp"/>.
/// </summary>
[DynamoDbTable(typeof(SharedSourceKeyRuntimeTable))]
public partial class SharedSourceKeyRuntimeEntity
{
    public DateTime Timestamp { get; set; }

    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(Timestamp), Format = "EVENT#{0:yyyy-MM-dd}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed(nameof(Timestamp), Format = "{0:HH:mm:ss.fff}")]
    public string Sk { get; set; } = string.Empty;
}

/// <summary>Type-based table reference for <see cref="SharedSourceKeyRuntimeEntity"/>.</summary>
public partial class SharedSourceKeyRuntimeTable { }
