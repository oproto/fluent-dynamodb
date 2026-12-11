using System.Security.Cryptography;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The write path with <see cref="KmsBlindIndexHasher"/> behind a substitute KMS client that computes
/// <c>HMAC-SHA-256(directKey, message)</c> (the direct-key vectors DK1 to DK3 of the specification), next to a local hasher
/// that serves a second index of the same source. No AWS call is made.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexKmsWriteTests : BlindIndexWriteTestBase
{
    private const string KeyId = "1234abcd-12ab-34cd-56ef-1234567890ab";

    private readonly IAmazonKeyManagementService _kms = Substitute.For<IAmazonKeyManagementService>();
    private readonly List<(string KeyId, byte[] Message, MacAlgorithmSpec Algorithm)> _macCalls = new();

    public BlindIndexKmsWriteTests()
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

    private FluentDynamoDbOptions KmsOptions(RecordingBlindIndexHasher? local = null) =>
        new FluentDynamoDbOptions().WithEncryption(Encryptor)
            .WithBlindIndex(new KmsBlindIndexHasher(_kms, new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyId }), new[] { 1 }))
            .WithBlindIndex("local", local ?? new RecordingBlindIndexHasher(LocalWith(2)));

    private static string DirectStored(string id) => BlindIndexVectors.Text(BlindIndexVectors.ById("directKeyVectors", id), "stored")!;

    [Fact]
    public async Task TheKmsIndex_StoresTheDirectKeyVector_AndTheLocalIndexOfTheSameSourceStoresItsOwnValue()
    {
        var local = new RecordingBlindIndexHasher(LocalWith(2));
        var table = new BiKmsTable(Client, "t", KmsOptions(local));

        await table.BiKmsItems.Put(new BiKmsItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        var item = OnePutItem();
        item["ssn_idx"].S.Should().Be(DirectStored("DK1"));
        var expectedLocal = await BlindIndexAlgorithm.ComputeStoredValueAsync(LocalWith(2), null, "ssn_idx_local", BlindIndexNormalization.None, 256, 2, Ssn);
        item["ssn_idx_local"].S.Should().Be(expectedLocal).And.NotBe(item["ssn_idx"].S);
        item.Should().NotContainKey("email_idx", "a null source has no index");

        _macCalls.Should().ContainSingle("one GenerateMac for the one KMS index with a value");
        _macCalls[0].KeyId.Should().Be(KeyId);
        _macCalls[0].Algorithm.Should().Be(MacAlgorithmSpec.HMAC_SHA_256);
        _macCalls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", Ssn));
        local.Calls.Should().ContainSingle("one local call for the local index, and the KMS index did not use it");
        local.Calls[0].KeyVersion.Should().Be(2);
    }

    [Fact]
    public async Task TheKmsIndex_ForATenant_StoresTheTenantVector()
    {
        DynamoDbOperationContextScope("tenant-a");
        var table = new BiKmsTable(Client, "t", KmsOptions());

        await table.BiKmsItems.Put(new BiKmsItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        OnePutItem()["ssn_idx"].S.Should().Be(DirectStored("DK2"));
        _macCalls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage("tenant-a", "ssn_idx", Ssn));
    }

    [Fact]
    public async Task TheEmailIndex_StoresTheNormalizedDirectKeyVector()
    {
        var table = new BiKmsTable(Client, "t", KmsOptions());

        await table.BiKmsItems.Put(new BiKmsItem { Pk = "p1", Email = "  Alice@Example.COM " }).PutAsync();

        var item = OnePutItem();
        item["email_idx"].S.Should().Be(DirectStored("DK3"));
        item.Should().NotContainKey("ssn_idx");
        _macCalls.Should().ContainSingle();
    }

    [Fact]
    public async Task TransactionAndBatch_CallKmsOncePerIndexWithAValue()
    {
        var table = new BiKmsTable(Client, "t", KmsOptions());
        var entity = () => new BiKmsItem { Pk = "p1", Ssn = Ssn, Email = "  Alice@Example.COM " };

        await DynamoDbTransactions.Write.Add(table.BiKmsItems.Put(entity())).ExecuteAsync();
        await DynamoDbBatch.Write.Add(table.BiKmsItems.Put(entity())).ExecuteAsync();

        _macCalls.Should().HaveCount(4, "two KMS indexes per put, two puts");
        foreach (var item in new[] { OneTransactionItem(), OneBatchItem() })
        {
            item["ssn_idx"].S.Should().Be(DirectStored("DK1"));
            item["email_idx"].S.Should().Be(DirectStored("DK3"));
        }
    }

    [Fact]
    public async Task AKmsFailure_IsASanitizedBlindIndexException_AndNoRequestIsSent()
    {
        _kms.GenerateMacAsync(Arg.Any<GenerateMacRequest>(), Arg.Any<CancellationToken>())
            .Returns<GenerateMacResponse>(_ => throw new AmazonKeyManagementServiceException($"denied for {LeakChain.Secret}"));
        var logger = new RecordingLogger();
        var table = new BiKmsTable(Client, "t", KmsOptions().WithLogger(logger));

        var caught = await Record.ExceptionAsync(() => table.BiKmsItems.Put(new BiKmsItem { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught!.InnerException.Should().BeNull();
        LeakChain.AssertNoMarker(caught, logger);
        Client.ReceivedCalls().Should().BeEmpty();
    }

    private static void DynamoDbOperationContextScope(string tenant) =>
        Oproto.FluentDynamoDb.Context.DynamoDbOperationContext.EncryptionContextId = tenant;
}
