using System.Security.Cryptography;
using Amazon.DynamoDBv2.Model;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>
/// The search by a blind index against DynamoDB Local with <see cref="KmsBlindIndexHasher"/> behind a substitute KMS client that
/// computes <c>HMAC-SHA-256(directKey, message)</c> (the direct-key vector DK1 of the specification), next to a local hasher
/// that serves the second index of the same source (specification 12, the provider dispatch of a search). No AWS call is made.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexKmsSearchIntegrationTests : IntegrationTestBase
{
    private const string Ssn = "123-45-6789";
    // Vector DK1 of docs/reference/BlindIndexSpecification.md: label ssn_idx, no tenant, direct key = MK1
    private const string Dk1 = "cef44a5b51f6397e12966819a630291c030c8c17044aef47e117ce363a2587d1";
    private const string KeyId = "1234abcd-12ab-34cd-56ef-1234567890ab";
    private static readonly byte[] DirectKey = Convert.FromHexString("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f");
    private static readonly byte[] MasterKey2 = Convert.FromHexString("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f");

    private readonly IAmazonKeyManagementService _kms = Substitute.For<IAmazonKeyManagementService>();
    private readonly List<byte[]> _macMessages = new();
    private BiE2eKmsTable _table = null!;

    public BlindIndexKmsSearchIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _kms.GenerateMacAsync(Arg.Any<GenerateMacRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var message = call.Arg<GenerateMacRequest>().Message.ToArray();
            _macMessages.Add(message);
            return Task.FromResult(new GenerateMacResponse { Mac = new MemoryStream(HMACSHA256.HashData(DirectKey, message)) });
        });
    }

    private string KmsTableName => TableName + "_k";

    public override async Task InitializeAsync()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        await BiE2eKmsTable.CreateTableAsync(DynamoDb, KmsTableName, new TableCreationOptions { WaitForActive = true });
        var options = new FluentDynamoDbOptions()
            .WithEncryption(new BiE2eXorEncryptor())
            .WithBlindIndex(new KmsBlindIndexHasher(_kms, new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyId }), new[] { 1 }))
            .WithBlindIndex("local", new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [2] = MasterKey2 }));
        _table = new BiE2eKmsTable(DynamoDb, KmsTableName, options);
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        try { await DynamoDb.DeleteTableAsync(KmsTableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private async Task<Dictionary<string, AttributeValue>> RawAsync(string pk) =>
        (await DynamoDb.GetItemAsync(new GetItemRequest
        {
            TableName = KmsTableName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } },
            ConsistentRead = true,
        })).Item;

    [Fact]
    public async Task TheKmsIndex_IsSearchedByItsProperty_WithOneGenerateMac_AndTheLocalIndexNeverReachesKms()
    {
        await _table.BiE2eKmsItems.Put(new BiE2eKmsItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        await _table.BiE2eKmsItems.Put(new BiE2eKmsItem { Pk = "p2", Ssn = "987-65-4321" }).PutAsync();
        (await RawAsync("p1"))["ssn_idx"].S.Should().Be(Dk1, "the stored index equals the direct-key vector of the specification");
        _macMessages.Clear();

        var found = await _table.SsnIndex.Query<BiE2eKmsItem>(x => x.SsnIndex == Ssn).ToListAsync();

        var item = found.Should().ContainSingle().Subject;
        item.Pk.Should().Be("p1");
        item.Ssn.Should().Be(Ssn, "the encrypted source still decrypts in the result");
        _macMessages.Should().ContainSingle("one search is one GenerateMac, and the re-check calls no hasher");
        _macMessages[0].Should().Equal(BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", Ssn));
    }

    [Fact]
    public async Task TheLocalIndex_IsSearchedByItsProperty_WithoutAKmsCall_AndTheSourceIsAmbiguous()
    {
        await _table.BiE2eKmsItems.Put(new BiE2eKmsItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        _macMessages.Clear();

        var found = await _table.SsnIndexLocal.Query<BiE2eKmsItem>(x => x.SsnIndexLocal == Ssn).ToListAsync();

        found.Should().ContainSingle().Which.Pk.Should().Be("p1");
        _macMessages.Should().BeEmpty("the index of the provider 'local' never reaches KMS");

        var ambiguous = await Record.ExceptionAsync(() =>
            _table.SsnIndex.Query<BiE2eKmsItem>(x => x.Ssn == Ssn).ToListAsync());
        ambiguous.Should().BeOfType<UnsupportedExpressionException>();
        ambiguous!.Message.Should().Contain("SsnIndex").And.Contain("SsnIndexLocal").And.NotContain(Ssn);
        _macMessages.Should().BeEmpty("the ambiguity is found before any hasher runs");
    }

    [Fact]
    public async Task AKmsFailure_OfASearch_IsASanitizedBlindIndexException_AndNothingIsSent()
    {
        const string marker = "ZQ-marker-ssn/kms";
        await _table.BiE2eKmsItems.Put(new BiE2eKmsItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        _kms.GenerateMacAsync(Arg.Any<GenerateMacRequest>(), Arg.Any<CancellationToken>())
            .Returns<GenerateMacResponse>(_ => throw new AmazonKeyManagementServiceException($"denied for {marker} {Dk1}"));

        var caught = await Record.ExceptionAsync(() =>
            _table.SsnIndex.Query<BiE2eKmsItem>(x => x.SsnIndex == marker).ToListAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught!.InnerException.Should().BeOfType<BlindIndexException>();
        caught.InnerException!.InnerException.Should().BeNull();
        for (Exception? current = caught; current != null; current = current.InnerException)
        {
            current.ToString().Should().NotContain(marker).And.NotContain(Dk1);
        }
    }
}
