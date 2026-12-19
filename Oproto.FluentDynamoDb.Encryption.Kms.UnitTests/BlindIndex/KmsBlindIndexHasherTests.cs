using Amazon.KeyManagementService;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Encryption.Kms.UnitTests.BlindIndex;

/// <summary>A resolver whose answer is a delegate, and that records what it was asked.</summary>
internal sealed class DelegateKeyResolver : IKmsBlindIndexKeyResolver
{
    private readonly Func<int, string?, CancellationToken, Task<string>> _resolve;

    public DelegateKeyResolver(Func<int, string?, CancellationToken, Task<string>> resolve) => _resolve = resolve;

    public DelegateKeyResolver(Func<int, string?, string> resolve)
        : this((version, tenant, _) => Task.FromResult(resolve(version, tenant)))
    {
    }

    public List<(int KeyVersion, string? Tenant)> Calls { get; } = new();

    public Task<string> ResolveKeyIdAsync(int keyVersion, string? effectiveContextId, CancellationToken cancellationToken = default)
    {
        Calls.Add((keyVersion, effectiveContextId));
        return _resolve(keyVersion, effectiveContextId, cancellationToken);
    }
}

/// <summary>
/// <see cref="KmsBlindIndexHasher"/> (profile K of the blind index specification): the MAC comes from KMS <c>GenerateMac</c> over
/// the message that <see cref="BlindIndexAlgorithm"/> builds. The vectors of the specification are computed through a substitute
/// KMS client whose keys hold the key material of the vectors.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class KmsBlindIndexHasherTests
{
    private const string KeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";
    private const string OtherKeyId = "9876fedc-98ba-76dc-54fe-0987654321ba";

    private static KmsBlindIndexHasher NewHasher(FakeKms kms, string keyId = KeyArn, bool requireContextId = false, params int[] versions) =>
        new(kms.Client, new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = keyId }), versions.Length == 0 ? new[] { 1 } : versions, requireContextId);

    // ---- the vectors of the specification ---------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(KmsVectors.DirectKeyIds), MemberType = typeof(KmsVectors))]
    public async Task DirectKeyVectors_ComputedThroughKms_EqualTheVector(string id)
    {
        var vector = KmsVectors.ById("directKeyVectors", id);
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms);

        var stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher,
            KmsVectors.Text(vector, "contextId"),
            KmsVectors.Text(vector, "label")!,
            KmsVectors.Normalization(vector),
            vector.GetProperty("bits").GetInt32(),
            vector.GetProperty("keyVersion").GetInt32(),
            KmsVectors.Text(vector, "input"));

        stored.Should().Be(KmsVectors.Hex(vector, "stored"));
        var call = kms.Calls.Should().ContainSingle().Subject;
        call.KeyId.Should().Be(KeyArn);
        call.MacAlgorithm.Should().Be(MacAlgorithmSpec.HMAC_SHA_256);
        Convert.ToHexString(call.Message).ToLowerInvariant().Should().Be(KmsVectors.Hex(vector, "messageHex"));
    }

    [Theory]
    [MemberData(nameof(KmsVectors.IndexedIds), MemberType = typeof(KmsVectors))]
    public async Task StoredValueVectors_WithAKmsKeyPerKeyVersionAndTenant_EqualTheVector(string id)
    {
        // A deployment whose KMS keys hold the effective keys of profile L gets the same text: the message and the HMAC are the same.
        var vector = KmsVectors.ById("vectors", id);
        var kms = new FakeKms();
        foreach (var ((version, tenant), material) in KmsVectors.EffectiveKeys())
        {
            kms.WithKey(KeyIdFor(version, tenant), material);
        }

        var resolver = new DelegateKeyResolver((version, tenant) => KeyIdFor(version, tenant));
        var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1, 2 });

        var stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher,
            KmsVectors.Text(vector, "contextId"),
            KmsVectors.Text(vector, "label")!,
            KmsVectors.Normalization(vector),
            vector.GetProperty("bits").GetInt32(),
            vector.GetProperty("keyVersion").GetInt32(),
            KmsVectors.Text(vector, "input"));

        stored.Should().Be(KmsVectors.Hex(vector, "stored"));
        var call = kms.Calls.Should().ContainSingle().Subject;
        Convert.ToHexString(call.Message).ToLowerInvariant().Should().Be(KmsVectors.Hex(vector, "messageHex"));
        resolver.Calls.Should().ContainSingle().Which.KeyVersion.Should().Be(vector.GetProperty("keyVersion").GetInt32());
    }

    private static string KeyIdFor(int version, string? tenant) => $"key-v{version}-{tenant ?? "none"}";

    [Theory]
    [InlineData("V18")]
    [InlineData("V20")]
    public async Task NoIndexVectors_NeverCallKms(string id)
    {
        var vector = KmsVectors.ById("vectors", id);
        var kms = new FakeKms();
        var hasher = NewHasher(kms);

        var stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher, KmsVectors.Text(vector, "contextId"), KmsVectors.Text(vector, "label")!, KmsVectors.Normalization(vector), 256, 1,
            KmsVectors.Text(vector, "input"));

        stored.Should().BeNull();
        kms.Calls.Should().BeEmpty();
    }

    // ---- what is sent to KMS ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task ComputeMacAsync_SendsTheMessageUnchanged_WithHmacSha256_AndTheTokenOfTheCaller()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms);
        var message = BlindIndexAlgorithm.BuildMessage("tenant-a", "ssn_idx", "123456789");
        using var cts = new CancellationTokenSource();

        var mac = await hasher.ComputeMacAsync(message, 1, "tenant-a", cts.Token);

        mac.Should().HaveCount(32);
        var call = kms.Calls.Should().ContainSingle().Subject;
        call.Message.Should().Equal(message);
        call.KeyId.Should().Be(KeyArn);
        call.MacAlgorithm.Should().Be(MacAlgorithmSpec.HMAC_SHA_256);
        call.Token.Should().Be(cts.Token);
    }

    [Fact]
    public async Task ComputeMacAsync_KeepsNoReferenceToTheCallersMessage()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms);
        var message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "123456789");
        var copy = message.ToArray();

        var first = await hasher.ComputeMacAsync(message, 1, null);
        Array.Clear(message); // the caller reuses its buffer
        var second = await hasher.ComputeMacAsync(copy, 1, null);

        second.Should().Equal(first);
        kms.Calls[0].Message.Should().Equal(copy, "the request held its own copy, taken before the call");
    }

    [Fact]
    public async Task ComputeMacAsync_ReturnsACopy_ThatTheCallerMayChange()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms);
        var message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "123456789");

        var first = await hasher.ComputeMacAsync(message, 1, null);
        var expected = first.ToArray();
        Array.Clear(first);
        var second = await hasher.ComputeMacAsync(message, 1, null);

        second.Should().Equal(expected);
    }

    [Fact]
    public async Task OneCallToKms_PerMac_AndNoRetryByTheLibrary()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms);

        await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, "123456789");
        await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, "123456789");

        kms.Calls.Should().HaveCount(2, "the library does not cache a MAC");
    }

    [Fact]
    public async Task EachKeyVersion_UsesTheKeyIdOfTheResolver()
    {
        var kms = new FakeKms().WithKey(KeyArn, new byte[32]).WithKey(OtherKeyId, KmsVectors.DirectKey());
        var resolver = new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyArn, [2] = OtherKeyId });
        var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1, 2 });
        var message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "123456789");

        var v1 = await hasher.ComputeMacAsync(message, 1, null);
        var v2 = await hasher.ComputeMacAsync(message, 2, null);

        v1.Should().NotEqual(v2);
        kms.Calls.Select(c => c.KeyId).Should().Equal(KeyArn, OtherKeyId);
    }

    // ---- the tenant -------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" \t\u00A0\u3000")]
    public async Task ANullEmptyOrWhiteSpaceTenant_IsNoTenant_ForTheResolver(string? tenant)
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var resolver = new DelegateKeyResolver((_, _) => KeyArn);
        var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1 });
        var message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "123456789");

        await hasher.ComputeMacAsync(message, 1, tenant);

        resolver.Calls.Should().ContainSingle().Which.Tenant.Should().BeNull();
    }

    [Fact]
    public async Task ATenantWithOtherCharacters_IsPassedUnchanged()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var resolver = new DelegateKeyResolver((_, _) => KeyArn);
        var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1 });
        var message = BlindIndexAlgorithm.BuildMessage(" tenant ", "ssn_idx", "123456789");

        await hasher.ComputeMacAsync(message, 1, " tenant ");

        resolver.Calls.Should().ContainSingle().Which.Tenant.Should().Be(" tenant ");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task RequireContextId_RejectsNoTenant_BeforeAnyCall(string? tenant)
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var resolver = new DelegateKeyResolver((_, _) => KeyArn);
        var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1 }, requireContextId: true);
        var message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "123456789");

        var act = () => hasher.ComputeMacAsync(message, 1, tenant);

        (await act.Should().ThrowAsync<BlindIndexException>()).Which.Message.Should().Contain("tenant id is required");
        kms.Calls.Should().BeEmpty();
        resolver.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RequireContextId_AcceptsATenant()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms, requireContextId: true);
        var message = BlindIndexAlgorithm.BuildMessage("tenant-a", "ssn_idx", "123456789");

        var mac = await hasher.ComputeMacAsync(message, 1, "tenant-a");

        mac.Should().HaveCount(32);
    }

    // ---- key versions and constructor ------------------------------------------------------------------------------------

    [Fact]
    public void KeyVersions_AreAnImmutableCopy_InTheGivenOrder()
    {
        var versions = new List<int> { 2, 1 };
        var hasher = new KmsBlindIndexHasher(new FakeKms().Client, new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyArn, [2] = KeyArn }), versions);

        versions.Add(3);

        hasher.KeyVersions.Should().Equal(2, 1);
        hasher.KeyVersions.Should().BeSameAs(hasher.KeyVersions);
    }

    [Fact]
    public async Task AKeyVersionThatIsNotInTheSet_IsRejected_AndNothingIsCalled()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var resolver = new DelegateKeyResolver((_, _) => KeyArn);
        var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1 });
        var message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "123456789");

        foreach (var version in new[] { 2, 0, -1, int.MinValue })
        {
            var act = () => hasher.ComputeMacAsync(message, version, null);
            await act.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("keyVersion");
        }

        kms.Calls.Should().BeEmpty();
        resolver.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_RejectsNullArguments()
    {
        var kms = new FakeKms().Client;
        var resolver = new DelegateKeyResolver((_, _) => KeyArn);

        ((Action)(() => new KmsBlindIndexHasher(null!, resolver, new[] { 1 }))).Should().Throw<ArgumentNullException>().WithParameterName("kms");
        ((Action)(() => new KmsBlindIndexHasher(kms, null!, new[] { 1 }))).Should().Throw<ArgumentNullException>().WithParameterName("keyResolver");
        ((Action)(() => new KmsBlindIndexHasher(kms, resolver, null!))).Should().Throw<ArgumentNullException>().WithParameterName("keyVersions");
    }

    [Fact]
    public void Constructor_RejectsAnEmptyDuplicateOrOutOfRangeKeyVersionList()
    {
        var kms = new FakeKms().Client;
        var resolver = new DelegateKeyResolver((_, _) => KeyArn);

        ((Action)(() => new KmsBlindIndexHasher(kms, resolver, Array.Empty<int>()))).Should().Throw<ArgumentException>().WithParameterName("keyVersions");
        ((Action)(() => new KmsBlindIndexHasher(kms, resolver, new[] { 1, 1 }))).Should().Throw<ArgumentException>().WithParameterName("keyVersions");
        ((Action)(() => new KmsBlindIndexHasher(kms, resolver, new[] { 0 }))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("keyVersions");
        ((Action)(() => new KmsBlindIndexHasher(kms, resolver, new[] { -3 }))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => new KmsBlindIndexHasher(kms, resolver, new[] { int.MaxValue }))).Should().NotThrow();
    }

    [Fact]
    public void Constructor_DoesNotCallTheResolverOrKms()
    {
        var kms = new FakeKms();
        var resolver = new DelegateKeyResolver((_, _) => throw new InvalidOperationException("must not be called"));

        _ = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1, 2 });

        resolver.Calls.Should().BeEmpty();
        kms.Calls.Should().BeEmpty();
    }

    // ---- the message limit of KMS -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(4097)]
    public async Task AMessageOutsideTheLimitsOfKms_IsRejected_WithoutACall(int length)
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms);

        var act = () => hasher.ComputeMacAsync(new byte[length], 1, null);

        await act.Should().ThrowAsync<BlindIndexException>();
        kms.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task AMessageOf4096Octets_IsSent()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms);

        await hasher.ComputeMacAsync(new byte[4096], 1, null);

        kms.Calls.Should().ContainSingle().Which.Message.Should().HaveCount(4096);
    }

    // ---- registration as a named provider ---------------------------------------------------------------------------------

    [Fact]
    public async Task TheHasher_IsRegisteredAsANamedProvider_AndAsTheDefault()
    {
        var kms = new FakeKms().WithKey(KeyArn, KmsVectors.DirectKey());
        var hasher = NewHasher(kms, versions: new[] { 1, 2 });

        var options = new FluentDynamoDbOptions().WithBlindIndex("kms-ssn", hasher);
        var withDefault = options.WithBlindIndex(hasher);

        options.GetBlindIndexHasher("kms-ssn").Should().BeSameAs(hasher);
        options.GetBlindIndexHasher(null).Should().BeNull();
        withDefault.BlindIndexHasher.Should().BeSameAs(hasher);
        withDefault.GetBlindIndexHasher("kms-ssn").Should().BeSameAs(hasher);
        var stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            options.GetBlindIndexHasher("kms-ssn")!, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");
        stored.Should().Be(KmsVectors.Hex(KmsVectors.ById("directKeyVectors", "DK1"), "stored"));
    }
}
