using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// Failures of the write path itself (the hasher, the configuration, the value): the exception and the log hold neither the
/// marker value nor a tag, whichever write path raised it, and no request reaches the SDK.
/// The marker has characters outside 0-9a-f, so it can never be mistaken for a tag.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexWriteFailureLeakTests : BlindIndexWriteTestBase
{
    private const string Marker = LeakChain.Secret;
    private readonly RecordingLogger _logger = new();

    private BiPlainTable Table(IBlindIndexHasher? hasher, bool withHasher = true)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor).WithLogger(_logger);
        if (withHasher)
        {
            options = options.WithBlindIndex(hasher!);
        }
        return new BiPlainTable(Client, "t", options);
    }

    private static DelegateBlindIndexHasher Throwing(Func<Exception> make) =>
        new((_, _, _, _) => throw make());

    public static IEnumerable<object[]> HasherFailures() => new[]
    {
        new object[] { "message" },
        new object[] { "data" },
        new object[] { "inner" },
        new object[] { "aggregate" },
        new object[] { "nullMac" },
        new object[] { "shortMac" },
    };

    private static DelegateBlindIndexHasher HasherFailing(string kind) => kind switch
    {
        "message" => Throwing(() => new InvalidOperationException($"kms said {Marker}")),
        "data" => Throwing(() => { var e = new Exception("x"); e.Data["k"] = Marker; return e; }),
        "inner" => Throwing(() => new Exception("outer", new Exception(Marker))),
        "aggregate" => Throwing(() => new AggregateException(new Exception(Marker))),
        "nullMac" => new((_, _, _, _) => Task.FromResult<byte[]>(null!)),
        "shortMac" => new((_, _, _, _) => Task.FromResult(new byte[16])),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private async Task<Exception> Capture(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { return ex; }
        throw new Xunit.Sdk.XunitException("The operation did not fail.");
    }

    private void AssertSanitized(Exception caught)
    {
        LeakChain.AssertNoMarker(caught, _logger, Marker);
        _logger.Entries.Should().OnlyContain(e => e.Exception == null || !LeakChain.ChainStrings(e.Exception).Any(s => s.Text.Contains("SECRET-")));
        Client.ReceivedCalls().Should().BeEmpty("a failed hash means no request is sent");
    }

    // ----- the hasher fails: BlindIndexException, no cause message, through every write path -----

    [Theory]
    [MemberData(nameof(HasherFailures))]
    public async Task ToDynamoDbResponseAsync_ReplacesAHasherFailure_WithABlindIndexException(string kind)
    {
        var table = Table(HasherFailing(kind));

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("'ssn_idx'");
        caught.InnerException.Should().BeNull();
        caught.Data.Count.Should().Be(0);
        AssertSanitized(caught);
    }

    [Theory]
    [MemberData(nameof(HasherFailures))]
    public async Task TypedPutAsync_WrapsTheSanitizedException(string kind)
    {
        var table = Table(HasherFailing(kind));

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker }).PutAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        AssertSanitized(caught);
    }

    [Theory]
    [MemberData(nameof(HasherFailures))]
    public async Task TransactionAndBatch_ThrowTheSanitizedExceptionBeforeAnyRequest(string kind)
    {
        var table = Table(HasherFailing(kind));

        var transaction = await Capture(() => DynamoDbTransactions.Write.Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker })).ExecuteAsync());
        var batch = await Capture(() => DynamoDbBatch.Write.Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker })).ExecuteAsync());

        transaction.Should().BeOfType<BlindIndexException>();
        batch.Should().BeOfType<BlindIndexException>();
        AssertSanitized(transaction);
        AssertSanitized(batch);
    }

    [Fact]
    public async Task ACancelledHasher_IsABareOperationCanceledException_WithoutTheCauseMessage()
    {
        var table = Table(Throwing(() => new OperationCanceledException($"cancelled {Marker}")));

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<OperationCanceledException>();
        caught.InnerException.Should().BeNull();
        AssertSanitized(caught);
    }

    [Fact]
    public async Task ALoneSurrogateInTheSource_IsABlindIndexException_WithoutTheValue()
    {
        var table = Table(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker + "\ud800" }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("not valid Unicode");
        AssertSanitized(caught);
    }

    [Fact]
    public async Task AnOverLongSource_IsABlindIndexException_WithoutTheValue()
    {
        var table = Table(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker + new string('a', 2100) }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        AssertSanitized(caught);
    }

    [Fact]
    public async Task AnOverLongTenantId_IsABlindIndexException_WithoutTheTenantId()
    {
        var table = Table(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));
        Oproto.FluentDynamoDb.Context.DynamoDbOperationContext.EncryptionContextId = Marker + new string('t', 600);

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        AssertSanitized(caught);
    }

    [Fact]
    public async Task ARequiredTenantIdThatIsMissing_IsABlindIndexException()
    {
        var table = Table(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys(), requireContextId: true));

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().NotContain(Marker);
        AssertSanitized(caught);
    }

    // ----- configuration errors: InvalidOperationException that names the index and the provider only -----

    [Fact]
    public async Task NoHasherRegistered_IsAnInvalidOperationException_ThatNamesTheIndexAndWithBlindIndex()
    {
        var table = Table(null, withHasher: false);

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<InvalidOperationException>();
        caught.Message.Should().Contain("'ssn_idx'").And.Contain("default").And.Contain("WithBlindIndex");
        AssertSanitized(caught);
    }

    [Fact]
    public async Task AnUnregisteredProvider_IsAnInvalidOperationException_ThatNamesTheProvider()
    {
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor).WithBlindIndex(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));
        var table = new BiProviderTable(Client, "t", options);

        var caught = await Capture(() => table.BiProviders.Put(new BiProvider { Pk = "p1", Ssn = Marker }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<InvalidOperationException>();
        caught.Message.Should().Contain("'ssn_idx'").And.Contain("'unregistered'");
        AssertSanitized(caught);
    }

    [Fact]
    public async Task AKeyVersionThatTheHasherDoesNotOffer_IsAnInvalidOperationException_ThatNamesTheVersion()
    {
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor).WithBlindIndex(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));
        var table = new BiUnknownVersionTable(Client, "t", options);

        var caught = await Capture(() => table.BiUnknownVersions.Put(new BiUnknownVersion { Pk = "p1", Ssn = Marker }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<InvalidOperationException>();
        caught.Message.Should().Contain("'ssn_idx'").And.Contain("key version 9");
        AssertSanitized(caught);
    }

    [Fact]
    public async Task NoEncryptor_KeepsItsExistingError_BeforeTheHasherRuns()
    {
        var recorder = new RecordingBlindIndexHasher(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));
        var options = new FluentDynamoDbOptions().WithBlindIndex(recorder).WithLogger(_logger);
        var table = new BiPlainTable(Client, "t", options);

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Marker }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<InvalidOperationException>();
        caught.Message.Should().Contain("no IFieldEncryptor is configured");
        recorder.Calls.Should().BeEmpty();
        AssertSanitized(caught);
    }

    [Fact]
    public async Task AHasherFailureOnTheSecondIndex_LeavesTheItemUnwritten()
    {
        var failing = new DelegateBlindIndexHasher((_, _, _, _) => throw new Exception(Marker), new[] { 2 });
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor).WithLogger(_logger)
            .WithBlindIndex(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()))
            .WithBlindIndex("local", failing);
        var table = new BiRotationTable(Client, "t", options);

        var caught = await Capture(() => table.BiRotations.Put(new BiRotation { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("'ssn_idx2'");
        AssertSanitized(caught);
    }
}
