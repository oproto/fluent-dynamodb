#pragma warning disable SEC001 // the tests use [Encrypted] with an in-memory encryptor, no KMS package
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

public partial class FrBiTable;

[DynamoDbTable(typeof(FrBiTable))]
[Scannable]
public partial class FrBi
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

public sealed class FrXorEncryptor : IFieldEncryptor
{
    public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());
    public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
}

/// <summary>
/// The FluentResults terminals delegate to the core terminals, so a blind index search inherits their rows (specification 5.7):
/// the search by <c>ToListAsyncResult()</c> works, and the terminals that cannot be checked against the decrypted items return a
/// failed result before any request is sent. No result carries the search value.
/// </summary>
public class BlindIndexSearchFailSafeTests
{
    private const string Marker = "ZQ-marker-ssn/987";
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    private FrBiTable Table()
    {
        var master = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        var options = new FluentDynamoDbOptions()
            .WithEncryption(new FrXorEncryptor())
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = master }));
        return new FrBiTable(_client, "t", options);
    }

    [Fact]
    public async Task ToListAsyncResult_OfASearch_SendsOneRequest_AndSucceeds()
    {
        _client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns(new ScanResponse { Items = new() });

        var result = await Table().FrBis.Scan().WithFilter(x => x.Ssn == Marker).ToListAsyncResult();

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        await _client.Received(1).ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACountOfASearch_ReturnsAFailedResult_AndSendsNothing()
    {
        var result = await Table().FrBis.Scan().WithFilter(x => x.Ssn == Marker).Count().ToListAsyncResult();

        result.IsFailed.Should().BeTrue();
        result.Errors.Select(e => e.Message).Should().OnlyContain(m => !m.Contains(Marker));
        await _client.DidNotReceive().ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACompositeResultOfASearch_ReturnsAFailedResult_AndSendsNothing()
    {
        var result = await Table().FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToCompositeEntityListAsyncResult();

        result.IsFailed.Should().BeTrue();
        result.Errors.Select(e => e.Message).Should().OnlyContain(m => !m.Contains(Marker));
        await _client.DidNotReceive().QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AQueryToListAsyncResult_OfASearch_SendsOneRequest_AndSucceeds()
    {
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>()).Returns(new QueryResponse { Items = new() });

        var result = await Table().FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsyncResult();

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        await _client.Received(1).QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AQueryCompositeEntityResult_OfASearch_ReturnsAFailedResult_AndSendsNothing()
    {
        var result = await Table().FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToCompositeEntityAsyncResult();

        result.IsFailed.Should().BeTrue();
        result.Errors.Select(e => e.Message).Should().OnlyContain(m => !m.Contains(Marker));
        await _client.DidNotReceive().QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AScanCompositeListResult_OfASearch_ReturnsAFailedResult_AndSendsNothing()
    {
        var result = await Table().FrBis.Scan().WithFilter(x => x.Ssn == Marker).ToCompositeEntityListAsyncResult();

        result.IsFailed.Should().BeTrue();
        result.Errors.Select(e => e.Message).Should().OnlyContain(m => !m.Contains(Marker));
        await _client.DidNotReceive().ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AQueryCountResult_OfASearch_ReturnsAFailedResult_AndSendsNothing()
    {
        var result = await Table().FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).Count().ToListAsyncResult();

        result.IsFailed.Should().BeTrue();
        result.Errors.Select(e => e.Message).Should().OnlyContain(m => !m.Contains(Marker));
        await _client.DidNotReceive().QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>());
    }
}
