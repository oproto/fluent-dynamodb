using System.Globalization;
using System.Net;
using System.Text;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using Amazon.Runtime;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Encryption.Kms.UnitTests.BlindIndex;

/// <summary>
/// The failure rules of the KMS hasher (specification 7.4 and 7.8): a key reference that is an alias is rejected, a MAC that is not
/// 32 octets is never used, and every failure of the resolver or of KMS is replaced by a <see cref="BlindIndexException"/> that
/// names the type of the cause only: no value, no tenant id, no key reference, no tag, no message of the cause, no inner exception
/// and no <see cref="Exception.Data"/>. A cancellation is a bare <see cref="OperationCanceledException"/>.
/// In the style of the leak tests of the algorithm core: the marker holds characters outside 0-9a-f ('S', 'Z', 'k', 'q', '-',
/// '/'), so no hex text can contain it by chance. Every scenario runs under en-US and de-DE.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
[Trait("Feature", "ExceptionRedaction")]
public class KmsBlindIndexHasherFailureTests
{
    private const string KeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";
    private const string Value = "SSN-qq7/31-Zk";
    private const string Tenant = "TENANT-qq7/31-Zk";
    private const string KeyMarker = "KEYID-qq7-Zk";
    private static readonly string[] Markers = { Value, Tenant, KeyMarker, "SSN-", "qq7/31", "TENANT-", "KEYID-", "Zk", "qq7" };
    private static readonly string[] Cultures = { "en-US", "de-DE" };

    public static IEnumerable<object[]> CultureCases() => Cultures.Select(c => new object[] { c });

    private static T InCulture<T>(string culture, Func<T> action)
    {
        var current = CultureInfo.CurrentCulture;
        var ui = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = current;
            CultureInfo.CurrentUICulture = ui;
        }
    }

    private static async Task<Exception> CatchAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            return ex;
        }

        throw new InvalidOperationException("The operation did not fail.");
    }

    private static void AssertNoMarker(Exception exception, string scenario, params string[] extra)
    {
        var all = Markers.Concat(extra).Where(m => m.Length > 0).ToArray();
        var hits = LeakChain.ChainStrings(exception)
            .Where(entry => all.Any(m => entry.Text.Contains(m, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => $"{entry.Where}: {entry.Text}")
            .ToList();
        hits.Should().BeEmpty($"{scenario}: no value, tenant id, key reference, key or tag may reach the exception");
    }

    private static void AssertSanitized(Exception exception)
    {
        exception.Should().BeOfType<BlindIndexException>();
        exception.InnerException.Should().BeNull("a BlindIndexException has no inner exception");
        exception.Data.Count.Should().Be(0, "a BlindIndexException has no Data");
    }

    private static Task<string?> Compute(IBlindIndexHasher hasher, string? tenant = Tenant, CancellationToken token = default) =>
        BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, tenant, "ssn_idx", BlindIndexNormalization.None, 256, 1, Value, token);

    private static KmsBlindIndexHasher NewHasher(FakeKms kms, Func<int, string?, string>? resolve = null, bool requireContextId = false) =>
        new(kms.Client, new DelegateKeyResolver(resolve ?? ((_, _) => KeyArn)), new[] { 1 }, requireContextId);

    private static FakeKms NewKms() => new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());

    private static readonly byte[] Message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "x");

    // ---- an alias is not a fixed key (BI-P3-005) ----------------------------------------------------------------------

    public static IEnumerable<object[]> Aliases() => new[]
    {
        new object[] { "alias/" + KeyMarker },
        new object[] { "alias/ssn-key" },
        new object[] { "arn:aws:kms:us-east-1:123456789012:alias/" + KeyMarker },
        new object[] { "arn:aws-cn:kms:cn-north-1:123456789012:alias/ssn-key" },
        new object[] { "arn:aws-us-gov:kms:us-gov-west-1:123456789012:alias/ssn-key" }
    };

    [Theory]
    [MemberData(nameof(Aliases))]
    public async Task AnAliasFromTheResolver_IsRejected_WithoutACallToKms(string alias)
    {
        foreach (var culture in Cultures)
        {
            var kms = NewKms();
            var hasher = NewHasher(kms, (_, _) => alias);

            var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher)));

            AssertSanitized(thrown);
            thrown.Message.Should().Contain("alias").And.Contain("key id or key ARN");
            AssertNoMarker(thrown, $"alias, {culture}", alias);
            kms.Calls.Should().BeEmpty("a retargetable alias must never reach KMS");
        }
    }

    [Theory]
    [InlineData("1234abcd-12ab-34cd-56ef-1234567890ab")]
    [InlineData("mrk-1234abcd12ab34cd56ef1234567890ab")]
    [InlineData("arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab")]
    [InlineData("arn:aws:kms:us-east-1:123456789012:key/mrk-1234abcd12ab34cd56ef1234567890ab")]
    public async Task AKeyIdOrAKeyArn_IsAccepted(string keyId)
    {
        var kms = new FakeKms().WithKey(keyId, KmsVectors.DirectKey());
        var hasher = NewHasher(kms, (_, _) => keyId);

        var mac = await hasher.ComputeMacAsync(Message, 1, null);

        mac.Should().HaveCount(32);
        kms.Calls.Should().ContainSingle().Which.KeyId.Should().Be(keyId);
    }

    [Fact]
    public async Task OnlyTheTwoAliasShapesAreChecked_AnyOtherKeyReferenceIsLeftToKms()
    {
        // not alias shapes: KMS decides. The library checks nothing else about the reference.
        var kms = new FakeKms();
        kms.Override = (_, _) => throw new NotFoundException("no such key");

        foreach (var reference in new[] { "not-a-key", "alias", "key/alias/x", "arn:aws:kms:us-east-1:123456789012:key/alias/x", "arn:aws:s3:::bucket" })
        {
            var hasher = NewHasher(kms, (_, _) => reference);

            var thrown = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, null));

            AssertSanitized(thrown);
            thrown.Message.Should().Contain(nameof(NotFoundException), "the call reached KMS, which rejected the reference");
        }

        kms.Calls.Should().HaveCount(5);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ANullOrBlankKeyReference_IsRejected_WithoutACallToKms(string? reference)
    {
        var kms = NewKms();
        var hasher = new KmsBlindIndexHasher(
            kms.Client, new DelegateKeyResolver((_, _, _) => Task.FromResult(reference!)), new[] { 1 });

        var thrown = await CatchAsync(() => Compute(hasher));

        AssertSanitized(thrown);
        AssertNoMarker(thrown, "blank key reference");
        kms.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task AResolverThatReturnsNoTask_IsRejected()
    {
        var kms = NewKms();
        var hasher = new KmsBlindIndexHasher(kms.Client, new DelegateKeyResolver((_, _, _) => null!), new[] { 1 });

        var thrown = await CatchAsync(() => Compute(hasher));

        AssertSanitized(thrown);
        kms.Calls.Should().BeEmpty();
    }

    // ---- the resolver fails -------------------------------------------------------------------------------------------

    private static IEnumerable<Func<Exception>> Failures() => new Func<Exception>[]
    {
        () => new LeakyException($"failed for {Value} of {Tenant} with {KeyMarker}"),
        () => new LeakyException("outer", new InvalidOperationException($"inner {Value} {Tenant} {KeyMarker}")),
        () => new AggregateException(new LeakyException($"agg {Value}"), new InvalidOperationException(Tenant)),
        () => new InvalidOperationException(Value) { Data = { [Tenant] = KeyMarker } },
        () => new AmazonKeyManagementServiceException(
            $"KMS says {Value} {Tenant} {KeyMarker}", new LeakyException(Value), ErrorType.Sender, "ThrottlingException", "req-" + Tenant, HttpStatusCode.BadRequest),
        () => new AmazonKeyManagementServiceException(
            $"KMS says {Value}", ErrorType.Unknown, "InternalFailure", "req-" + KeyMarker, HttpStatusCode.InternalServerError),
        () => new NotFoundException($"key {KeyMarker} not found for {Tenant}"),
        () => new DisabledException($"key {KeyMarker} is disabled"),
        () => new KeyUnavailableException($"key {KeyMarker} unavailable"),
        () => new InvalidKeyUsageException($"{KeyMarker} is not an HMAC key: {Value}"),
        () => new KMSInternalException($"{Value}"),
        () => new HttpRequestException($"connection to {KeyMarker} failed for {Tenant}"),
        () => new TimeoutException(Value)
    };

    public static IEnumerable<object[]> FailureIndexes() =>
        Enumerable.Range(0, Failures().Count()).SelectMany(i => Cultures.Select(c => new object[] { i, c }));

    [Theory]
    [MemberData(nameof(FailureIndexes))]
    public async Task AResolverThatFails_LeaksNothing_AndNamesTheTypeOfTheCause(int index, string culture)
    {
        var make = Failures().ElementAt(index);
        var causeType = make().GetType().Name;
        var resolvers = new IKmsBlindIndexKeyResolver[]
        {
            new DelegateKeyResolver((_, _, _) => throw make()),
            new DelegateKeyResolver((_, _, _) => Task.FromException<string>(make())),
            new DelegateKeyResolver(async (_, _, _) => { await Task.Yield(); throw make(); })
        };

        foreach (var resolver in resolvers)
        {
            var kms = NewKms();
            var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1 });

            var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher)));

            AssertSanitized(thrown);
            thrown.Message.Should().Contain("resolver").And.Contain(causeType);
            AssertNoMarker(thrown, $"resolver failure {causeType}, {culture}");
            kms.Calls.Should().BeEmpty();
        }
    }

    // ---- KMS fails -----------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(FailureIndexes))]
    public async Task KmsThatFails_LeaksNothing_AndNamesTheTypeOfTheCause(int index, string culture)
    {
        var make = Failures().ElementAt(index);
        var causeType = make().GetType().Name;
        var deliveries = new Func<GenerateMacRequest, CancellationToken, Task<GenerateMacResponse>>[]
        {
            (_, _) => throw make(),
            (_, _) => Task.FromException<GenerateMacResponse>(make()),
            async (_, _) => { await Task.Yield(); throw make(); }
        };

        foreach (var delivery in deliveries)
        {
            var kms = NewKms();
            kms.Override = delivery;
            var hasher = NewHasher(kms);

            var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher)));

            AssertSanitized(thrown);
            thrown.Message.Should().Contain("KMS").And.Contain(causeType);
            AssertNoMarker(thrown, $"KMS failure {causeType}, {culture}", Convert.ToHexString(KmsVectors.DirectKey()));
            kms.Calls.Should().ContainSingle("the library does not retry a failed call (the SDK has its own retry policy)");
        }
    }

    // ---- a BlindIndexException from a dependency is replaced like any other exception ----------------------------------------
    // A caller can get a public BlindIndexException from a failing blind index call and attach text to Data, Source and HelpLink
    // (all settable on Exception). One that crosses the resolver or the KMS boundary must not reach the caller as it is.
    private static async Task<BlindIndexException> ObtainPublicBlindIndexExceptionAsync()
    {
        var thrown = await CatchAsync(() => Compute(NewHasher(NewKms(), requireContextId: true), tenant: null));
        var exception = thrown.Should().BeOfType<BlindIndexException>().Subject;
        exception.Data["value"] = $"{Value} {Tenant} {KeyMarker}";
        exception.Source = Value;
        exception.HelpLink = Tenant;
        return exception;
    }
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ABlindIndexExceptionFromTheResolver_IsReplaced_NotRethrown(string culture)
    {
        var carrier = await ObtainPublicBlindIndexExceptionAsync();
        var resolvers = new IKmsBlindIndexKeyResolver[]
        {
            new DelegateKeyResolver((_, _, _) => throw carrier),
            new DelegateKeyResolver((_, _, _) => Task.FromException<string>(carrier)),
            new DelegateKeyResolver(async (_, _, _) => { await Task.Yield(); throw carrier; })
        };
        foreach (var resolver in resolvers)
        {
            var kms = NewKms();
            var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1 });
            var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher)));
            thrown.Should().NotBeSameAs(carrier);
            AssertSanitized(thrown);
            thrown.Source.Should().NotBe(Value);
            thrown.HelpLink.Should().BeNull();
            thrown.Message.Should().Contain("resolver").And.Contain(nameof(BlindIndexException));
            AssertNoMarker(thrown, $"BlindIndexException from the resolver, {culture}");
            kms.Calls.Should().BeEmpty();
        }
    }
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ABlindIndexExceptionFromKms_IsReplaced_NotRethrown(string culture)
    {
        var carrier = await ObtainPublicBlindIndexExceptionAsync();
        var deliveries = new Func<GenerateMacRequest, CancellationToken, Task<GenerateMacResponse>>[]
        {
            (_, _) => throw carrier,
            (_, _) => Task.FromException<GenerateMacResponse>(carrier),
            async (_, _) => { await Task.Yield(); throw carrier; }
        };
        foreach (var delivery in deliveries)
        {
            var kms = NewKms();
            kms.Override = delivery;
            var hasher = NewHasher(kms);
            var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher)));
            thrown.Should().NotBeSameAs(carrier);
            AssertSanitized(thrown);
            thrown.Source.Should().NotBe(Value);
            thrown.HelpLink.Should().BeNull();
            thrown.Message.Should().Contain("KMS").And.Contain(nameof(BlindIndexException));
            AssertNoMarker(thrown, $"BlindIndexException from KMS, {culture}");
        }
    }
    [Fact]
    public async Task ABlindIndexExceptionFromADependency_NeverReachesTheLoggerOfTheOptions()
    {
        var logger = Substitute.For<IDynamoDbLogger>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        var carrier = await ObtainPublicBlindIndexExceptionAsync();
        var failingKms = NewKms();
        failingKms.Override = (_, _) => throw carrier;
        var options = new FluentDynamoDbOptions()
            .WithLogger(logger)
            .WithBlindIndex("resolver", new KmsBlindIndexHasher(NewKms().Client, new DelegateKeyResolver((_, _, _) => throw carrier), new[] { 1 }))
            .WithBlindIndex("kms", NewHasher(failingKms));
        var fromResolver = await CatchAsync(() => Compute(options.GetBlindIndexHasher("resolver")!));
        var fromKms = await CatchAsync(() => Compute(options.GetBlindIndexHasher("kms")!));
        AssertSanitized(fromResolver);
        AssertSanitized(fromKms);
        var logged = logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name != nameof(IDynamoDbLogger.IsEnabled))
            .SelectMany(call => call.GetArguments())
            .SelectMany(arg => arg is object?[] items ? items : new[] { arg })
            .Select(arg => arg?.ToString() ?? string.Empty)
            .ToList();
        logged.Should().NotContain(text => Markers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)));
    }
    [Fact]
    public async Task Throttling_IsASanitizedFailure_ThatTheCallerCanTellFromABadConfiguration()
    {
        var kms = NewKms();
        kms.Override = (_, _) => throw new AmazonKeyManagementServiceException(
            "Rate exceeded", ErrorType.Sender, "ThrottlingException", "0123-request", HttpStatusCode.BadRequest);
        var hasher = NewHasher(kms);

        var thrown = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, null));

        AssertSanitized(thrown);
        thrown.Message.Should().Contain(nameof(AmazonKeyManagementServiceException));
        thrown.Message.Should().NotContain("Rate exceeded").And.NotContain("0123-request");
        kms.Calls.Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task KmsFailure_ThroughTheAlgorithm_IsTheSameSanitizedException(string culture)
    {
        var kms = NewKms();
        kms.Override = (_, _) => throw new LeakyException($"{Value} {Tenant} {KeyMarker}");
        var hasher = NewHasher(kms);

        var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher)));

        AssertSanitized(thrown);
        AssertNoMarker(thrown, $"through the algorithm, {culture}");
    }

    // ---- the MAC must be 32 octets ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(48)]
    [InlineData(64)]
    public async Task AMacThatIsNot32Octets_IsRejected_AndNeverEchoed(int length)
    {
        var spelled = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(Value + Tenant, 4)).PadRight(70, 'Z')).Take(length).ToArray();
        var kms = NewKms();
        kms.Override = (_, _) => Task.FromResult(FakeKms.ResponseWithMac(spelled));
        var hasher = NewHasher(kms);

        var direct = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, Tenant));
        var viaAlgorithm = await CatchAsync(() => Compute(hasher));

        foreach (var thrown in new[] { direct, viaAlgorithm })
        {
            AssertSanitized(thrown);
            thrown.Message.Should().Contain("32 octets");
            AssertNoMarker(thrown, $"MAC of {length} octets", Convert.ToHexString(spelled));
        }
    }

    [Fact]
    public async Task AMacOf32Octets_IsReturnedAsItIs()
    {
        var mac = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var kms = NewKms();
        kms.Override = (_, _) => Task.FromResult(FakeKms.ResponseWithMac(mac));
        var hasher = NewHasher(kms);

        var result = await hasher.ComputeMacAsync(Message, 1, null);

        result.Should().Equal(mac);
    }

    [Fact]
    public async Task ANullResponse_OrNoMac_IsRejected()
    {
        foreach (var response in new GenerateMacResponse?[] { null, new GenerateMacResponse(), FakeKms.ResponseWithMac(null) })
        {
            var kms = NewKms();
            kms.Override = (_, _) => Task.FromResult(response!);
            var hasher = NewHasher(kms);

            var thrown = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, null));

            AssertSanitized(thrown);
            thrown.Message.Should().Contain("MAC");
        }
    }

    [Fact]
    public async Task AClientThatReturnsNoTask_IsRejected()
    {
        var kms = NewKms();
        kms.Override = (_, _) => null!;
        var hasher = NewHasher(kms);

        var thrown = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, null));

        AssertSanitized(thrown);
    }

    // ---- cancellation --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ACancelledToken_EndsTheOperation_BeforeAnyCall()
    {
        var kms = NewKms();
        var resolver = new DelegateKeyResolver((_, _) => KeyArn);
        var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1 });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var direct = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, null, cts.Token));
        var viaAlgorithm = await CatchAsync(() => Compute(hasher, Tenant, cts.Token));

        direct.Should().BeAssignableTo<OperationCanceledException>();
        viaAlgorithm.Should().BeAssignableTo<OperationCanceledException>();
        kms.Calls.Should().BeEmpty();
        resolver.Calls.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task KmsCancelled_ByTheTokenOfTheCaller_IsABareOperationCanceledException(string culture)
    {
        using var cts = new CancellationTokenSource();
        var kms = NewKms();
        kms.Override = async (_, token) =>
        {
            cts.Cancel();
            await Task.Yield();
            throw new OperationCanceledException($"cancelled {Value} {Tenant}", new LeakyException(KeyMarker), token);
        };
        var hasher = NewHasher(kms);

        var direct = await CatchAsync(() => InCulture(culture, () => hasher.ComputeMacAsync(Message, 1, Tenant, cts.Token)));

        direct.GetType().Should().Be(typeof(OperationCanceledException), "never wrapped, never a BlindIndexException");
        direct.InnerException.Should().BeNull();
        direct.Data.Count.Should().Be(0);
        AssertNoMarker(direct, $"cancelled KMS call, {culture}");
    }

    [Fact]
    public async Task KmsCancelledMidFlight_ByTheToken_IsABareOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        var kms = NewKms();
        kms.Override = async (_, token) =>
        {
            cts.CancelAfter(20);
            await Task.Delay(Timeout.Infinite, token); // TaskCanceledException when the token is cancelled
            return null!;
        };
        var hasher = NewHasher(kms);

        var thrown = await CatchAsync(() => Compute(hasher, Tenant, cts.Token));

        thrown.GetType().Should().Be(typeof(OperationCanceledException));
        thrown.InnerException.Should().BeNull();
        AssertNoMarker(thrown, "cancelled mid-flight");
    }

    [Fact]
    public async Task AResolverCancelled_ByTheToken_IsABareOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        var hasher = new KmsBlindIndexHasher(
            NewKms().Client,
            new DelegateKeyResolver((_, _, token) =>
            {
                cts.Cancel();
                throw new OperationCanceledException($"cancelled {Value}", new LeakyException(Tenant), token);
            }),
            new[] { 1 });

        var thrown = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, Tenant, cts.Token));

        thrown.GetType().Should().Be(typeof(OperationCanceledException));
        thrown.InnerException.Should().BeNull();
        AssertNoMarker(thrown, "cancelled resolver");
    }

    [Fact]
    public async Task ATimeoutOfTheClient_WhileTheTokenIsNotCancelled_IsAFailureOfKms_NotACancellation()
    {
        // The AWS SDK reports an HTTP timeout as a TaskCanceledException although nobody cancelled the operation.
        var kms = NewKms();
        kms.Override = (_, _) => throw new TaskCanceledException($"timed out {Value} {Tenant}");
        var hasher = NewHasher(kms);

        var thrown = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, Tenant, CancellationToken.None));

        AssertSanitized(thrown);
        thrown.Message.Should().Contain(nameof(TaskCanceledException));
        AssertNoMarker(thrown, "timeout");
    }

    [Fact]
    public async Task ATimeoutOfTheResolver_WhileTheTokenIsNotCancelled_IsAFailureOfTheResolver()
    {
        var hasher = new KmsBlindIndexHasher(
            NewKms().Client, new DelegateKeyResolver((_, _, _) => throw new TaskCanceledException(Value)), new[] { 1 });

        var thrown = await CatchAsync(() => hasher.ComputeMacAsync(Message, 1, Tenant));

        AssertSanitized(thrown);
        thrown.Message.Should().Contain("resolver");
        AssertNoMarker(thrown, "resolver timeout");
    }

    // ---- other inputs ---------------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ARejectedKeyVersion_NamesNoValueAndNoTenant(string culture)
    {
        var hasher = NewHasher(NewKms());

        var direct = await CatchAsync(() => InCulture(culture, () => hasher.ComputeMacAsync(Message, 7, Tenant)));
        var viaAlgorithm = await CatchAsync(() => InCulture(culture, () =>
            BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, Tenant, "ssn_idx", BlindIndexNormalization.None, 256, 7, Value)));

        direct.Should().BeOfType<ArgumentOutOfRangeException>();
        AssertNoMarker(direct, $"key version, {culture}");
        AssertSanitized(viaAlgorithm);
        AssertNoMarker(viaAlgorithm, $"key version through the algorithm, {culture}");
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ATenantThatIsRequiredAndMissing_NamesNoValue(string culture)
    {
        var hasher = NewHasher(NewKms(), requireContextId: true);

        var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher, tenant: null)));

        AssertSanitized(thrown);
        AssertNoMarker(thrown, $"required tenant, {culture}");
    }

    // ---- a logger sees nothing ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ARecordingLogger_OfTheOptions_NeverReceivesAValueATenantAKeyReferenceOrATag()
    {
        var logger = Substitute.For<IDynamoDbLogger>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        var failing = NewKms();
        failing.Override = (_, _) => throw new LeakyException($"{Value} {Tenant} {KeyMarker}");
        var ok = NewKms();
        var options = new FluentDynamoDbOptions()
            .WithLogger(logger)
            .WithBlindIndex("ok", NewHasher(ok))
            .WithBlindIndex("failing", NewHasher(failing))
            .WithBlindIndex("alias", NewHasher(NewKms(), (_, _) => "alias/" + KeyMarker));

        var stored = await Compute(options.GetBlindIndexHasher("ok")!);
        await CatchAsync(() => Compute(options.GetBlindIndexHasher("failing")!));
        await CatchAsync(() => Compute(options.GetBlindIndexHasher("alias")!));

        var logged = logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name != nameof(IDynamoDbLogger.IsEnabled))
            .SelectMany(call => call.GetArguments())
            .SelectMany(arg => arg is object?[] items ? items : new[] { arg })
            .Select(arg => arg?.ToString() ?? string.Empty)
            .ToList();
        logged.Should().NotContain(text => Markers.Concat(new[] { stored! }).Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)));
    }
}
