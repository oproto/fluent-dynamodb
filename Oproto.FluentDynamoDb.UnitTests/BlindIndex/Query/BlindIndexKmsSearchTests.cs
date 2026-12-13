using System.Security.Cryptography;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

/// <summary>
/// The search path with <see cref="KmsBlindIndexHasher"/> behind a substitute KMS client that computes
/// <c>HMAC-SHA-256(directKey, message)</c> (the direct-key vectors DK1 to DK3), next to a local hasher that serves the second
/// index of the same source (specification 12, the provider dispatch of a search). No AWS call is made.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexKmsSearchTests : BlindIndexQueryTestBase
{
    private const string KeyId = "1234abcd-12ab-34cd-56ef-1234567890ab";
    private const string Marker = "ZQ-marker-ssn/kms";

    private readonly IAmazonKeyManagementService _kms = Substitute.For<IAmazonKeyManagementService>();
    private readonly List<(string KeyId, byte[] Message, MacAlgorithmSpec Algorithm)> _macCalls = new();
    private readonly RecordingBlindIndexHasher _local = new(LocalWith(2));
    private readonly RecordingLogger _logger = new();

    public BlindIndexKmsSearchTests()
    {
        var key = BlindIndexVectors.DirectKey();
        _kms.GenerateMacAsync(Arg.Any<GenerateMacRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var request = call.Arg<GenerateMacRequest>();
            var message = request.Message.ToArray();
            _macCalls.Add((request.KeyId, message, request.MacAlgorithm));
            return Task.FromResult(new GenerateMacResponse { Mac = new MemoryStream(HMACSHA256.HashData(key, message)) });
        });
    }

    private BiKmsTable Table() => new(Client, "t", KmsOptions().WithLogger(_logger));

    private FluentDynamoDbOptions KmsOptions() =>
        new FluentDynamoDbOptions().WithEncryption(Encryptor)
            .WithBlindIndex(new KmsBlindIndexHasher(_kms, new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyId }), new[] { 1 }))
            .WithBlindIndex("local", _local);

    private static string DirectStored(string id) => BlindIndexVectors.Text(BlindIndexVectors.ById("directKeyVectors", id), "stored")!;

    private async Task AddAsync(BiKmsTable table, BiKmsItem item)
    {
        Stored.Add(await StoredItemAsync(() => table.BiKmsItems.Put(item).PutAsync()));
        _macCalls.Clear();
        _local.Calls.Clear();
    }

    [Fact]
    public async Task SearchByTheKmsIndexProperty_SendsTheDirectKeyVector_WithOneGenerateMac_AndNoLocalCall()
    {
        var table = Table();
        await AddAsync(table, new BiKmsItem { Pk = "p1", Ssn = Ssn });

        var found = await table.BiKmsItems.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndex == Ssn).ToListAsync();

        found.Should().ContainSingle().Which.Ssn.Should().Be(Ssn, "the encrypted source still decrypts in the result");
        ValueSentFor(Searches.Single(), "ssn_idx").Should().Be(DirectStored("DK1"));
        _macCalls.Should().ContainSingle("one GenerateMac for one search, and the re-check calls no hasher");
        _macCalls[0].KeyId.Should().Be(KeyId);
        _macCalls[0].Algorithm.Should().Be(MacAlgorithmSpec.HMAC_SHA_256);
        _macCalls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", Ssn));
        _local.Calls.Should().BeEmpty("the local provider serves the other index only");
    }

    [Fact]
    public async Task SearchByTheLocalIndexProperty_UsesTheLocalHasherOnly_AndTheSourceIsAmbiguous()
    {
        var table = Table();
        await AddAsync(table, new BiKmsItem { Pk = "p1", Ssn = Ssn });

        var found = await table.BiKmsItems.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndexLocal == Ssn).ToListAsync();

        found.Should().ContainSingle();
        var expected = await BlindIndexAlgorithm.ComputeStoredValueAsync(LocalWith(2), null, "ssn_idx_local", BlindIndexNormalization.None, 256, 2, Ssn);
        ValueSentFor(Searches.Single(), "ssn_idx_local").Should().Be(expected);
        _local.Calls.Should().ContainSingle();
        _local.Calls[0].KeyVersion.Should().Be(2);
        _macCalls.Should().BeEmpty("a local index never reaches KMS");

        var ambiguous = await Capture(() => table.BiKmsItems.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToListAsync());
        ambiguous.Should().BeOfType<UnsupportedExpressionException>();
        ambiguous.Message.Should().Contain("SsnIndex").And.Contain("SsnIndexLocal").And.NotContain(Ssn);
        _macCalls.Should().BeEmpty("the ambiguity is found before any hasher runs");
        _local.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task SearchForATenant_SendsTheTenantVector()
    {
        var table = Table();
        Oproto.FluentDynamoDb.Context.DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await AddAsync(table, new BiKmsItem { Pk = "p1", Ssn = Ssn });

        var found = await table.BiKmsItems.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndex == Ssn).ToListAsync();

        found.Should().ContainSingle();
        ValueSentFor(Searches.Single(), "ssn_idx").Should().Be(DirectStored("DK2"));
        _macCalls.Should().ContainSingle();
        _macCalls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage("tenant-a", "ssn_idx", Ssn));
    }

    [Fact]
    public async Task SearchByTheEmailSource_SendsTheNormalizedDirectKeyVector()
    {
        var table = Table();
        await AddAsync(table, new BiKmsItem { Pk = "p1", Email = "  Alice@Example.COM " });

        var found = await table.BiKmsItems.Query(x => x.Pk == "p1").WithFilter(x => x.Email == "alice@example.com").ToListAsync();

        found.Should().ContainSingle();
        ValueSentFor(Searches.Single(), "email_idx").Should().Be(DirectStored("DK3"));
        _macCalls.Should().ContainSingle();
    }

    [Fact]
    public async Task AStaleKmsIndex_IsDroppedByTheReCheck_WithoutAnotherKmsCall()
    {
        var table = Table();
        await AddAsync(table, new BiKmsItem { Pk = "p1", Ssn = Ssn });
        Stored[0]["ssn"] = Clone(await StoredItemAsync(() => table.BiKmsItems.Put(new BiKmsItem { Pk = "p1", Ssn = "987-65-4321" }).PutAsync()))["ssn"];
        _macCalls.Clear();

        var found = await table.BiKmsItems.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndex == Ssn).ToListAsync();

        found.Should().BeEmpty("the stored index is the old value's, the decrypted source is not the search value");
        _macCalls.Should().ContainSingle("only the search itself calls KMS");
    }

    [Fact]
    public async Task AKmsFailure_IsASanitizedBlindIndexException_AndNoRequestIsSent()
    {
        var table = Table();
        _kms.GenerateMacAsync(Arg.Any<GenerateMacRequest>(), Arg.Any<CancellationToken>())
            .Returns<GenerateMacResponse>(_ => throw new AmazonKeyManagementServiceException($"denied for {Marker} {DirectStored("DK1")}"));

        var caught = await Capture(() => table.BiKmsItems.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndex == Marker).ToListAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        caught.InnerException!.InnerException.Should().BeNull();
        LeakChain.AssertNoMarker(caught, _logger, Marker, DirectStored("DK1"));
        Searches.Should().BeEmpty("no request is sent when the hash cannot be computed");
    }
}
