using System.Security.Cryptography;
using Amazon.DynamoDBv2.Model;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;
/// <summary>
/// The update path (specification 5.5, W5 and W7) with <see cref="KmsBlindIndexHasher"/> behind a substitute KMS client that
/// computes <c>HMAC-SHA-256(directKey, message)</c> (the direct-key vectors DK1 to DK3), next to a local hasher that serves a
/// second index of the same source. The update hash step must call KMS exactly once per KMS index that gets a value, with the
/// resolved key id, <c>HMAC_SHA_256</c> and the specification message, and never for <c>null</c>, <c>Remove()</c> or a value
/// that is empty after normalization. No AWS call is made.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexKmsUpdateTests : BlindIndexUpdateTestBase
{
    private const string KeyId = "1234abcd-12ab-34cd-56ef-1234567890ab";
    private const string Email = "  Alice@Example.COM ";
    private readonly IAmazonKeyManagementService _kms = Substitute.For<IAmazonKeyManagementService>();
    private readonly List<(string KeyId, byte[] Message, MacAlgorithmSpec Algorithm)> _macCalls = new();
    private readonly RecordingLogger _logger = new();
    public BlindIndexKmsUpdateTests()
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
        new FluentDynamoDbOptions().WithEncryption(Encryptor).WithLogger(_logger)
            .WithBlindIndex(new KmsBlindIndexHasher(_kms, new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyId }), new[] { 1 }))
            .WithBlindIndex("local", local ?? new RecordingBlindIndexHasher(LocalWith(2)));
    private static string DirectStored(string id) => BlindIndexVectors.Text(BlindIndexVectors.ById("directKeyVectors", id), "stored")!;
    private static void Tenant(string? tenant) => DynamoDbOperationContext.EncryptionContextId = tenant;
    private static string Local(string? tenant, string index, BlindIndexNormalization normalization, string value) =>
        BlindIndexAlgorithm.ComputeStoredValueAsync(LocalWith(2), tenant, index, normalization, 256, 2, value).GetAwaiter().GetResult()!;
    private string TransactionUpdate() =>
        Render(Transactions.Single().TransactItems.Single().Update.UpdateExpression,
            Transactions.Single().TransactItems.Single().Update.ExpressionAttributeNames,
            Transactions.Single().TransactItems.Single().Update.ExpressionAttributeValues);
    // ----- W5: assigning a value, standalone -----
    [Theory]
    [InlineData(null, "DK1")]
    [InlineData("tenant-a", "DK2")]
    public async Task Update_OfTheSource_SetsTheDirectKeyVector_AndTheLocalIndexItsOwnValue(string? tenant, string vector)
    {
        Tenant(tenant);
        var local = new RecordingBlindIndexHasher(LocalWith(2));
        var table = new BiKmsTable(Client, "t", KmsOptions(local));
        await table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Ssn = Ssn }).UpdateAsync();
        var expectedLocal = Local(tenant, "ssn_idx_local", BlindIndexNormalization.None, Ssn);
        OneUpdate().Should().Be($"SET ssn = <B>, ssn_idx = <S:{DirectStored(vector)}>, ssn_idx_local = <S:{expectedLocal}>");
        expectedLocal.Should().NotBe(DirectStored(vector));
        _macCalls.Should().ContainSingle("one GenerateMac for the one KMS index with a value");
        _macCalls[0].KeyId.Should().Be(KeyId);
        _macCalls[0].Algorithm.Should().Be(MacAlgorithmSpec.HMAC_SHA_256);
        _macCalls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(tenant, "ssn_idx", Ssn));
        local.Calls.Should().ContainSingle("one local call for the local index, and the KMS index did not use it");
        local.Calls[0].KeyVersion.Should().Be(2);
    }
    [Fact]
    public async Task Update_OfTheEmail_SetsTheNormalizedDirectKeyVector_AndLeavesTheSsnIndexesAlone()
    {
        var table = new BiKmsTable(Client, "t", KmsOptions());
        await table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Email = Email }).UpdateAsync();
        OneUpdate().Should().Be($"SET email = <B>, email_idx = <S:{DirectStored("DK3")}>");
        _macCalls.Should().ContainSingle();
        _macCalls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(null, "email_idx", "alice@example.com"));
    }
    [Fact]
    public async Task Update_OfBothSources_CallsKmsOncePerKmsIndex()
    {
        var table = new BiKmsTable(Client, "t", KmsOptions());
        await table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Ssn = Ssn, Email = Email }).UpdateAsync();
        _macCalls.Should().HaveCount(2, "ssn_idx and email_idx, each once");
        _macCalls.Select(c => c.KeyId).Should().OnlyContain(k => k == KeyId);
        var sent = Updates.Single().ExpressionAttributeValues.Values;
        sent.Select(v => v.S).Should().Contain(new[] { DirectStored("DK1"), DirectStored("DK3") });
    }
    // ----- W7: the same in a transaction -----
    [Theory]
    [InlineData(null, "DK1")]
    [InlineData("tenant-a", "DK2")]
    public async Task TransactionUpdate_OfTheSource_SetsTheDirectKeyVector_WithOneKmsCall(string? tenant, string vector)
    {
        Tenant(tenant);
        var table = new BiKmsTable(Client, "t", KmsOptions());
        await DynamoDbTransactions.Write.Add(table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Ssn = Ssn })).ExecuteAsync();
        var expectedLocal = Local(tenant, "ssn_idx_local", BlindIndexNormalization.None, Ssn);
        TransactionUpdate().Should().Be($"SET ssn = <B>, ssn_idx = <S:{DirectStored(vector)}>, ssn_idx_local = <S:{expectedLocal}>");
        _macCalls.Should().ContainSingle("one GenerateMac for the one KMS index");
        _macCalls[0].KeyId.Should().Be(KeyId);
        _macCalls[0].Algorithm.Should().Be(MacAlgorithmSpec.HMAC_SHA_256);
        _macCalls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(tenant, "ssn_idx", Ssn));
    }
    [Fact]
    public async Task TransactionUpdate_OfTheEmail_SetsTheNormalizedDirectKeyVector()
    {
        var table = new BiKmsTable(Client, "t", KmsOptions());
        await DynamoDbTransactions.Write.Add(table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Email = Email })).ExecuteAsync();
        TransactionUpdate().Should().Be($"SET email = <B>, email_idx = <S:{DirectStored("DK3")}>");
        _macCalls.Should().ContainSingle();
    }
    // ----- no value, no KMS call -----
    [Fact]
    public async Task NullRemoveAndAnEmptyNormalizedValue_CallNeitherKmsNorTheLocalHasher()
    {
        var local = new RecordingBlindIndexHasher(LocalWith(2));
        var table = new BiKmsTable(Client, "t", KmsOptions(local));
        await table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Ssn = null }).UpdateAsync();
        await table.BiKmsItems.Update("p2").Set(x => new BiKmsItemUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();
        await table.BiKmsItems.Update("p3").Set(x => new BiKmsItemUpdateModel { Email = "   " }).UpdateAsync();
        await table.BiKmsItems.Update("p4").Set(x => new BiKmsItemUpdateModel { Email = x.Email.NoUpdate(), Ssn = x.Ssn.NoUpdate() }).UpdateAsync();
        Updates.Select(Render).Take(3).Should().Equal(
            "SET ssn = <NULL> REMOVE ssn_idx, ssn_idx_local",
            "REMOVE ssn, ssn_idx, ssn_idx_local",
            "SET email = <B> REMOVE email_idx");
        _macCalls.Should().BeEmpty("no value means no index text, so no GenerateMac");
        local.Calls.Should().BeEmpty();
    }
    [Fact]
    public async Task TransactionUpdate_WithNullRemoveAndAnEmptyNormalizedValue_CallsNoKms()
    {
        var table = new BiKmsTable(Client, "t", KmsOptions());
        await DynamoDbTransactions.Write
            .Add(table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Ssn = null }))
            .Add(table.BiKmsItems.Update("p2").Set(x => new BiKmsItemUpdateModel { Ssn = x.Ssn.Remove() }))
            .Add(table.BiKmsItems.Update("p3").Set(x => new BiKmsItemUpdateModel { Email = "   " }))
            .ExecuteAsync();
        Transactions.Single().TransactItems
            .Select(i => Render(i.Update.UpdateExpression, i.Update.ExpressionAttributeNames, i.Update.ExpressionAttributeValues))
            .Should().Equal("SET ssn = <NULL> REMOVE ssn_idx, ssn_idx_local", "REMOVE ssn, ssn_idx, ssn_idx_local", "SET email = <B> REMOVE email_idx");
        _macCalls.Should().BeEmpty();
    }
    // ----- a KMS failure during an update -----
    private void KmsFails(Exception exception) =>
        _kms.GenerateMacAsync(Arg.Any<GenerateMacRequest>(), Arg.Any<CancellationToken>()).Returns<GenerateMacResponse>(_ => throw exception);
    [Fact]
    public async Task AKmsFailure_DuringAnUpdate_IsASanitizedBlindIndexException_AndNoRequestIsSent()
    {
        var failure = new AmazonKeyManagementServiceException($"denied for {LeakChain.Secret}", new InvalidOperationException($"inner {LeakChain.Secret}"));
        failure.Data["k"] = LeakChain.Secret;
        KmsFails(failure);
        var table = new BiKmsTable(Client, "t", KmsOptions());
        var raw = await Capture(() => table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Ssn = LeakChain.Secret }).ToDynamoDbResponseAsync());
        var typed = await Capture(() => table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Ssn = LeakChain.Secret }).UpdateAsync());
        var transaction = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger)
            .Add(table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Ssn = LeakChain.Secret })).ExecuteAsync());
        raw.Should().BeOfType<BlindIndexException>();
        raw.Message.Should().Contain("the KMS call failed (AmazonKeyManagementServiceException)", "the hasher's own sanitized text names the exception type only");
        raw.InnerException.Should().BeNull();
        raw.Data.Count.Should().Be(0);
        typed.Should().BeOfType<DynamoDbMappingException>();
        typed.InnerException.Should().BeOfType<BlindIndexException>();
        typed.InnerException!.InnerException.Should().BeNull();
        transaction.Should().BeOfType<BlindIndexException>();
        transaction.InnerException.Should().BeNull();
        foreach (var caught in new[] { raw, typed, transaction })
        {
            LeakChain.AssertNoMarker(caught, _logger);
        }
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "no log call receives the exception object");
        Updates.Should().BeEmpty("the hash step failed before any UpdateItem request");
        Transactions.Should().BeEmpty("the hash step failed before any TransactWriteItems request");
        await Client.DidNotReceiveWithAnyArgs().UpdateItemAsync(default!, default);
        await Client.DidNotReceiveWithAnyArgs().TransactWriteItemsAsync(default!, default);
    }
    [Fact]
    public async Task AKmsFailure_OfTheEmailIndex_IsSanitizedAndHoldsNoValue()
    {
        KmsFails(new AmazonKeyManagementServiceException($"denied for {LeakChain.Secret}"));
        var table = new BiKmsTable(Client, "t", KmsOptions());
        var caught = await Capture(() => table.BiKmsItems.Update("p1").Set(x => new BiKmsItemUpdateModel { Email = LeakChain.Secret }).ToDynamoDbResponseAsync());
        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("the KMS call failed (AmazonKeyManagementServiceException)");
        LeakChain.AssertNoMarker(caught, _logger);
        Updates.Should().BeEmpty();
    }
}
