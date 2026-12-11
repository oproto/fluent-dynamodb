using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Encryption.Kms.UnitTests.BlindIndex;

/// <summary>
/// The two shipped resolvers of profile K: one key id per key version (the documented default) and one key id per
/// (key version, tenant), used with <see cref="KmsBlindIndexHasher"/>.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class KmsBlindIndexResolverTests
{
    private const string KeyV1 = "1234abcd-12ab-34cd-56ef-1234567890ab";
    private const string KeyV2 = "2234abcd-12ab-34cd-56ef-1234567890ab";
    private const string KeyTenantA = "aaaaaaaa-12ab-34cd-56ef-1234567890ab";
    private const string KeyTenantB = "bbbbbbbb-12ab-34cd-56ef-1234567890ab";
    private const string Marker = "KEYID-qq7-Zk";

    // ---- KmsKeyPerVersionResolver (the default) --------------------------------------------------------------------------

    [Fact]
    public async Task PerVersion_ReturnsTheKeyIdOfTheVersion_WhateverTheTenant()
    {
        var resolver = new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyV1, [2] = KeyV2 });

        (await resolver.ResolveKeyIdAsync(1, null)).Should().Be(KeyV1);
        (await resolver.ResolveKeyIdAsync(1, "tenant-a")).Should().Be(KeyV1);
        (await resolver.ResolveKeyIdAsync(1, "tenant-b")).Should().Be(KeyV1, "one key per key version: the tenant is only in the message");
        (await resolver.ResolveKeyIdAsync(2, "tenant-a")).Should().Be(KeyV2);
    }

    [Fact]
    public async Task PerVersion_AnUnknownVersion_IsASanitizedFailure()
    {
        var resolver = new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyV1 });

        var act = () => resolver.ResolveKeyIdAsync(2, "tenant-qq7-Zk");

        var thrown = (await act.Should().ThrowAsync<BlindIndexException>()).Which;
        thrown.Message.Should().Contain("2").And.NotContain("tenant").And.NotContain(KeyV1);
        thrown.InnerException.Should().BeNull();
    }

    [Fact]
    public async Task PerVersion_ACancelledToken_IsAnOperationCanceledException()
    {
        var resolver = new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyV1 });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => resolver.ResolveKeyIdAsync(1, null, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task PerVersion_CopiesTheDictionary()
    {
        var map = new Dictionary<int, string> { [1] = KeyV1 };
        var resolver = new KmsKeyPerVersionResolver(map);

        map[1] = KeyV2;
        map[2] = KeyV2;

        (await resolver.ResolveKeyIdAsync(1, null)).Should().Be(KeyV1);
        var act = () => resolver.ResolveKeyIdAsync(2, null);
        await act.Should().ThrowAsync<BlindIndexException>();
    }

    [Fact]
    public void PerVersion_RejectsAnInvalidMap()
    {
        ((Action)(() => new KmsKeyPerVersionResolver(null!))).Should().Throw<ArgumentNullException>().WithParameterName("keyIdByVersion");
        ((Action)(() => new KmsKeyPerVersionResolver(new Dictionary<int, string>()))).Should().Throw<ArgumentException>().WithParameterName("keyIdByVersion");
        ((Action)(() => new KmsKeyPerVersionResolver(new Dictionary<int, string> { [0] = KeyV1 }))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => new KmsKeyPerVersionResolver(new Dictionary<int, string> { [-1] = KeyV1 }))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = null! }))).Should().Throw<ArgumentException>();
        ((Action)(() => new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = "" }))).Should().Throw<ArgumentException>();
        ((Action)(() => new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = "  " }))).Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("alias/" + Marker)]
    [InlineData("arn:aws:kms:us-east-1:123456789012:alias/" + Marker)]
    public void PerVersion_RejectsAnAlias_AtConstruction_WithoutEchoingIt(string alias)
    {
        var act = () => new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyV1, [2] = alias });

        var thrown = act.Should().Throw<ArgumentException>().Which;
        thrown.Message.Should().Contain("alias").And.Contain("2").And.NotContain(Marker);
    }

    // ---- KmsKeyPerTenantResolver --------------------------------------------------------------------------------------------

    private static KmsKeyPerTenantResolver PerTenant(Dictionary<int, string>? fallback = null) =>
        new((version, tenant) => (version, tenant) switch
        {
            (1, "tenant-a") => KeyTenantA,
            (1, "tenant-b") => KeyTenantB,
            _ => null
        }, fallback);

    [Fact]
    public async Task PerTenant_ReturnsTheKeyOfTheTenant()
    {
        var resolver = PerTenant();

        (await resolver.ResolveKeyIdAsync(1, "tenant-a")).Should().Be(KeyTenantA);
        (await resolver.ResolveKeyIdAsync(1, "tenant-b")).Should().Be(KeyTenantB);
    }

    [Fact]
    public async Task PerTenant_ATenantWithoutAKey_GetsTheFallbackOfTheVersion_WhenThereIsOne()
    {
        var resolver = PerTenant(new Dictionary<int, string> { [1] = KeyV1, [2] = KeyV2 });

        (await resolver.ResolveKeyIdAsync(1, "tenant-z")).Should().Be(KeyV1);
        (await resolver.ResolveKeyIdAsync(1, null)).Should().Be(KeyV1, "no tenant: the function is asked with null and has no entry");
        (await resolver.ResolveKeyIdAsync(2, "tenant-a")).Should().Be(KeyV2);
    }

    [Fact]
    public async Task PerTenant_ATenantWithoutAKey_AndNoFallback_IsASanitizedFailure()
    {
        var resolver = PerTenant();

        var act = () => resolver.ResolveKeyIdAsync(1, "tenant-qq7-Zk");

        var thrown = (await act.Should().ThrowAsync<BlindIndexException>()).Which;
        thrown.Message.Should().NotContain("tenant").And.NotContain("qq7");
        thrown.InnerException.Should().BeNull();
        thrown.Data.Count.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task PerTenant_ABlankKeyIdFromTheFunction_IsNotAKey(string? answer)
    {
        var resolver = new KmsKeyPerTenantResolver((_, _) => answer, new Dictionary<int, string> { [1] = KeyV1 });

        (await resolver.ResolveKeyIdAsync(1, "tenant-a")).Should().Be(KeyV1);
    }

    [Fact]
    public async Task PerTenant_TheFunction_GetsTheKeyVersionAndTheTenantAsGiven()
    {
        var seen = new List<(int, string?)>();
        var resolver = new KmsKeyPerTenantResolver((version, tenant) =>
        {
            seen.Add((version, tenant));
            return KeyV1;
        });

        await resolver.ResolveKeyIdAsync(3, "tenant-a");
        await resolver.ResolveKeyIdAsync(1, null);

        seen.Should().Equal((3, "tenant-a"), (1, (string?)null));
    }

    [Fact]
    public void PerTenant_RejectsAnInvalidConfiguration()
    {
        ((Action)(() => new KmsKeyPerTenantResolver(null!))).Should().Throw<ArgumentNullException>().WithParameterName("keyIdFor");
        ((Action)(() => new KmsKeyPerTenantResolver((_, _) => KeyV1, new Dictionary<int, string> { [0] = KeyV1 }))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => new KmsKeyPerTenantResolver((_, _) => KeyV1, new Dictionary<int, string> { [1] = "" }))).Should().Throw<ArgumentException>();
        ((Action)(() => new KmsKeyPerTenantResolver((_, _) => KeyV1, new Dictionary<int, string> { [1] = "alias/" + Marker })))
            .Should().Throw<ArgumentException>().Which.Message.Should().NotContain(Marker);
        ((Action)(() => new KmsKeyPerTenantResolver((_, _) => KeyV1, new Dictionary<int, string>()))).Should().NotThrow("an empty fallback is no fallback");
    }

    [Fact]
    public async Task PerTenant_CopiesTheFallback()
    {
        var fallback = new Dictionary<int, string> { [1] = KeyV1 };
        var resolver = new KmsKeyPerTenantResolver((_, _) => null, fallback);

        fallback[1] = KeyV2;

        (await resolver.ResolveKeyIdAsync(1, "tenant-a")).Should().Be(KeyV1);
    }

    // ---- both resolvers with the hasher -------------------------------------------------------------------------------------------

    [Fact]
    public async Task PerTenant_WithTheHasher_UsesAKeyPerTenant_SoTheSameValueHasADifferentMacPerTenant()
    {
        var kms = new FakeKms()
            .WithKey(KeyTenantA, new byte[32].Select((_, i) => (byte)(i + 1)).ToArray())
            .WithKey(KeyTenantB, new byte[32].Select((_, i) => (byte)(i + 2)).ToArray())
            .WithKey(KeyV1, new byte[32].Select((_, i) => (byte)(i + 3)).ToArray());
        var hasher = new KmsBlindIndexHasher(kms.Client, PerTenant(new Dictionary<int, string> { [1] = KeyV1 }), new[] { 1 });

        var a = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");
        var b = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-b", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");
        var other = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-z", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");
        var none = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");

        new[] { a, b, other }.Should().OnlyHaveUniqueItems();
        other.Should().NotBe(none, "both use the fallback key, and the message holds the tenant");
        kms.Calls.Select(c => c.KeyId).Should().Equal(KeyTenantA, KeyTenantB, KeyV1, KeyV1);
    }

    [Fact]
    public async Task PerVersion_WithTheHasher_OneSharedKey_TheTenantIsOnlyInTheMessage()
    {
        var kms = new FakeKms().WithKey(KeyV1, KmsVectors.DirectKey());
        var hasher = new KmsBlindIndexHasher(kms.Client, new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = KeyV1 }), new[] { 1 });

        var a = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");
        var b = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-b", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");

        a.Should().NotBe(b, "the message holds the tenant");
        kms.Calls.Select(c => c.KeyId).Distinct().Should().Equal(KeyV1);
        a.Should().Be(KmsVectors.Hex(KmsVectors.ById("directKeyVectors", "DK2"), "stored"));
    }

    [Fact]
    public async Task PerTenant_AFunctionThatThrows_IsSanitizedByTheHasher()
    {
        var kms = new FakeKms().WithKey(KeyV1, KmsVectors.DirectKey());
        var resolver = new KmsKeyPerTenantResolver((_, tenant) => throw new LeakyException($"directory failure for {tenant} {Marker}"));
        var hasher = new KmsBlindIndexHasher(kms.Client, resolver, new[] { 1 });

        var act = () => BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-qq7-Zk", "ssn_idx", BlindIndexNormalization.None, 256, 1, "x");

        var thrown = (await act.Should().ThrowAsync<BlindIndexException>()).Which;
        thrown.Message.Should().Contain(nameof(LeakyException)).And.NotContain("qq7").And.NotContain(Marker);
        thrown.InnerException.Should().BeNull();
        thrown.Data.Count.Should().Be(0);
        kms.Calls.Should().BeEmpty();
    }
}
