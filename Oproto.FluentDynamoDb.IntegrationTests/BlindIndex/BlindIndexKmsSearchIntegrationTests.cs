using Oproto.FluentDynamoDb.Attributes;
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

    // ----- PR 7: switching from KMS to the local hasher -----
    // The KMS key cannot be exported, so no local hasher can reproduce a KMS-written text. A switch is a new index property
    // (another attribute, a new key version) and a rehash of every item: the application's put-back loop.

    private const string V01 = "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860";

    private FluentDynamoDbOptions SwitchOptions(bool kms, bool local)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(new BiE2eXorEncryptor());
        if (kms)
        {
            options = options.WithBlindIndex(new KmsBlindIndexHasher(_kms, new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyId }), new[] { 1 }));
        }
        if (local)
        {
            options = options.WithBlindIndex("local", new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [2] = MasterKey2 }));
        }
        return options;
    }

    private async Task<List<string>> MissingTheLocalIndexAsync() =>
        (await DynamoDb.ScanAsync(new ScanRequest
        {
            TableName = KmsTableName,
            FilterExpression = "attribute_type(#src, :b) AND attribute_not_exists(#idx)",
            ExpressionAttributeNames = new() { ["#src"] = "ssn", ["#idx"] = "ssn_idx_local" },
            ExpressionAttributeValues = new() { [":b"] = new() { S = "B" } },
        })).Items.Select(i => i["pk"].S).OrderBy(p => p, StringComparer.Ordinal).ToList();

    [Fact]
    public async Task TheSameInputAndTheSameKeyBytes_GiveDifferentText_UnderTheKmsAndTheLocalProfile()
    {
        // the vector literals: DK1 (direct key, the KMS profile) and V01 (master key derived per tenant, the local profile) use the same octets
        Dk1.Should().NotBe(V01);
        SpecVector.DirectKeyStored(SpecVector.Mk1, null, "ssn_idx", "None", 256, Ssn).Should().Be(Dk1);
        SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", "None", 256, Ssn).Should().Be(V01);

        await _table.BiE2eKmsItems.Put(new BiE2eKmsItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        var raw = await RawAsync("p1");
        raw["ssn_idx"].S.Should().Be(SpecVector.DirectKeyStored(SpecVector.Mk1, null, "ssn_idx", "None", 256, Ssn), "the KMS profile");
        raw["ssn_idx_local"].S.Should().Be(SpecVector.Stored(SpecVector.Mk2, null, "ssn_idx_local", "None", 256, Ssn), "the local profile");
        raw["ssn_idx"].S.Should().NotBe(raw["ssn_idx_local"].S, "one input, two different texts");
    }

    [Fact]
    public async Task ALocalHasherWithAnyKnownKey_CannotReproduceTheStoredKmsText()
    {
        await _table.BiE2eKmsItems.Put(new BiE2eKmsItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        var kmsText = (await RawAsync("p1"))["ssn_idx"].S;
        kmsText.Should().Be(Dk1);

        var randomKey = RandomNumberGenerator.GetBytes(32);
        foreach (var key in new[] { DirectKey, MasterKey2, randomKey })
        {
            var local = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = key });
            var text = await BlindIndexAlgorithm.ComputeStoredValueAsync(local, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, Ssn);
            text.Should().NotBe(kmsText, "the local profile derives its key with HKDF, so even the very key bytes that the KMS test key holds give another text");
        }
        // so a search by a local hasher never finds an item that only has the KMS text
        var local1 = new BiE2eKmsOnlyTable(DynamoDb, KmsTableName, new FluentDynamoDbOptions().WithEncryption(new BiE2eXorEncryptor())
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = DirectKey })));
        (await local1.BiE2eKmsOnlyItems.Scan().WithFilter(x => x.SsnIndex == Ssn).ToListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task TheKmsWrittenItems_AreMissedByTheLocalIndex_UntilThePutBackLoopWritesIt()
    {
        var kmsOnly = new BiE2eKmsOnlyTable(DynamoDb, KmsTableName, SwitchOptions(kms: true, local: false));
        await kmsOnly.BiE2eKmsOnlyItems.Put(new BiE2eKmsOnlyItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        (await RawAsync("p1")).Should().NotContainKey("ssn_idx_local");

        var before = await _table.SsnIndexLocal.Query<BiE2eKmsItem>(x => x.SsnIndexLocal == Ssn).ToListAsync();
        var item = await _table.BiE2eKmsItems.Get("p1").GetItemAsync();
        await _table.BiE2eKmsItems.Put(item!).PutAsync();
        var after = await _table.SsnIndexLocal.Query<BiE2eKmsItem>(x => x.SsnIndexLocal == Ssn).ToListAsync();

        before.Should().BeEmpty("the item has no local index yet");
        after.Should().ContainSingle().Which.Pk.Should().Be("p1");
        (await RawAsync("p1"))["ssn_idx"].S.Should().Be(Dk1, "the KMS text is rewritten with the same value");
    }

    [Fact]
    public async Task TheSwitchFromKmsToLocal_EndToEnd()
    {
        // before: KMS only
        var kmsOnly = new BiE2eKmsOnlyTable(DynamoDb, KmsTableName, SwitchOptions(kms: true, local: false));
        await kmsOnly.BiE2eKmsOnlyItems.Put(new BiE2eKmsOnlyItem { Pk = "k1", Ssn = Ssn }).PutAsync();
        await kmsOnly.BiE2eKmsOnlyItems.Put(new BiE2eKmsOnlyItem { Pk = "k2", Ssn = "987-65-4321" }).PutAsync();

        // both declared: one Put is one GenerateMac plus one local HMAC, and both attributes arrive in one request
        var counting = RequestCountingDynamoDb.Wrap(DynamoDb);
        var both = new BiE2eKmsTable(counting, KmsTableName, SwitchOptions(kms: true, local: true));
        _macMessages.Clear();
        await both.BiE2eKmsItems.Put(new BiE2eKmsItem { Pk = "k3", Ssn = Ssn }).PutAsync();
        _macMessages.Should().ContainSingle("one GenerateMac for the KMS index; the local index never reaches KMS");
        counting.CountOf("PutItemAsync").Should().Be(1);
        var k3 = await RawAsync("k3");
        k3["ssn_idx"].S.Should().Be(Dk1);
        k3["ssn_idx_local"].S.Should().Be(SpecVector.Stored(SpecVector.Mk2, null, "ssn_idx_local", "None", 256, Ssn));

        // backfill by put-back
        (await MissingTheLocalIndexAsync()).Should().Equal("k1", "k2");
        foreach (var pk in await MissingTheLocalIndexAsync())
        {
            await both.BiE2eKmsItems.Put((await both.BiE2eKmsItems.Get(pk).GetItemAsync())!).PutAsync();
        }
        (await MissingTheLocalIndexAsync()).Should().BeEmpty();

        // search by the local index: no GenerateMac
        _macMessages.Clear();
        var found = await both.SsnIndexLocal.Query<BiE2eKmsItem>(x => x.SsnIndexLocal == Ssn).ToListAsync();
        found.Select(i => i.Pk).OrderBy(p => p, StringComparer.Ordinal).Should().Equal("k1", "k3");
        _macMessages.Should().BeEmpty("the search by the local index calls no KMS");

        // after: the entity declares only the local index, the KMS hasher is gone
        var localOnly = new BiE2eLocalOnlyTable(DynamoDb, KmsTableName, SwitchOptions(kms: false, local: true));
        _macMessages.Clear();
        await localOnly.BiE2eLocalOnlyItems.Put(new BiE2eLocalOnlyItem { Pk = "k4", Ssn = Ssn }).PutAsync();
        _macMessages.Should().BeEmpty("new Puts make no GenerateMac");
        var k4 = await RawAsync("k4");
        k4.Should().NotContainKey("ssn_idx");
        k4["ssn_idx_local"].S.Should().Be(SpecVector.Stored(SpecVector.Mk2, null, "ssn_idx_local", "None", 256, Ssn));
        (await localOnly.BiE2eLocalOnlyItems.Scan().WithFilter(x => x.SsnIndexLocal == Ssn).ToListAsync())
            .Select(i => i.Pk).OrderBy(p => p, StringComparer.Ordinal).Should().Equal("k1", "k3", "k4");
        _macMessages.Should().BeEmpty();
    }
}
