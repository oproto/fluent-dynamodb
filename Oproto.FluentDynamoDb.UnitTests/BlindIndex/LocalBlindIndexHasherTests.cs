using System.Security.Cryptography;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex;

/// <summary>
/// <see cref="LocalBlindIndexHasher"/> (profile L): one test per row of the validation table of the specification (7.8) that
/// concerns it, and the behavior of <see cref="IBlindIndexHasher.ComputeMacAsync"/>.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class LocalBlindIndexHasherTests
{
    private static byte[] Key(byte seed, int length = 32) => Enumerable.Range(0, length).Select(i => (byte)(seed + i)).ToArray();

    private static readonly byte[] Message = BlindIndexAlgorithm.BuildMessage("tenant-a", "ssn_idx", "123456789");

    private static LocalBlindIndexHasher Dictionary(bool requireContextId = false) =>
        new(new Dictionary<int, byte[]> { [1] = Key(1), [2] = Key(2) }, requireContextId);

    // ---- dictionary constructor ---------------------------------------------------------------------------------

    [Fact]
    public void DictionaryConstructor_KeyVersionsAreTheKeysOfTheDictionary_InAscendingOrder_AndImmutable()
    {
        var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [5] = Key(1), [2] = Key(2), [9] = Key(3) });

        hasher.KeyVersions.Should().Equal(2, 5, 9);
        var list = (IList<int>)hasher.KeyVersions;
        var add = () => list.Add(1);
        add.Should().Throw<NotSupportedException>();
        hasher.KeyVersions.Should().BeSameAs(hasher.KeyVersions, "the same snapshot every time");
    }

    [Fact]
    public void DictionaryConstructor_NullDictionary_IsRejected()
    {
        var act = () => new LocalBlindIndexHasher((IReadOnlyDictionary<int, byte[]>)null!);
        act.Should().Throw<ArgumentNullException>().WithParameterName("masterKeysByVersion");
    }

    [Fact]
    public void DictionaryConstructor_EmptyDictionary_IsRejected()
    {
        var act = () => new LocalBlindIndexHasher(new Dictionary<int, byte[]>());
        act.Should().Throw<ArgumentException>().WithParameterName("masterKeysByVersion");
    }

    [Fact]
    public void DictionaryConstructor_NullKey_IsRejected()
    {
        var act = () => new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = null! });
        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(31)]
    public void DictionaryConstructor_KeyShorterThan32Octets_IsRejected(int length)
    {
        var act = () => new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = Key(1, length) });
        act.Should().Throw<ArgumentException>().WithParameterName("masterKeysByVersion");
    }

    [Theory]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(64)]
    public void DictionaryConstructor_KeyOf32OrMoreOctets_IsAccepted(int length)
    {
        var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = Key(1, length) });
        hasher.KeyVersions.Should().Equal(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void DictionaryConstructor_KeyVersionOutsideTheRange_IsRejected(int version)
    {
        var act = () => new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [version] = Key(1) });
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task DictionaryConstructor_KeyVersionIntMaxValue_IsAccepted()
    {
        var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [int.MaxValue] = Key(1) });

        hasher.KeyVersions.Should().Equal(int.MaxValue);
        (await hasher.ComputeMacAsync(Message, int.MaxValue, null)).Should().HaveCount(32);
    }

    [Fact]
    public async Task DictionaryConstructor_CopiesTheKeysAndTheDictionary()
    {
        var key = Key(1);
        var source = new Dictionary<int, byte[]> { [1] = key };
        var hasher = new LocalBlindIndexHasher(source);
        var before = await hasher.ComputeMacAsync(Message, 1, "tenant-a");

        Array.Clear(key);                       // the caller changes its array
        source[2] = Key(2);                     // and its dictionary
        source.Remove(1);

        hasher.KeyVersions.Should().Equal(1);
        (await hasher.ComputeMacAsync(Message, 1, "tenant-a")).Should().Equal(before);
        var unknown = () => hasher.ComputeMacAsync(Message, 2, "tenant-a");
        await unknown.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    // ---- function constructor -----------------------------------------------------------------------------------

    [Fact]
    public void FunctionConstructor_ChecksItsArguments_FromTheArgumentsOnly()
    {
        var calls = 0;
        Func<int, CancellationToken, Task<byte[]>> provider = (_, _) => { calls++; return Task.FromResult(Key(1)); };

        ((Action)(() => new LocalBlindIndexHasher(null!, new[] { 1 }))).Should().Throw<ArgumentNullException>().WithParameterName("masterKeyProvider");
        ((Action)(() => new LocalBlindIndexHasher(provider, null!))).Should().Throw<ArgumentNullException>().WithParameterName("keyVersions");
        ((Action)(() => new LocalBlindIndexHasher(provider, Array.Empty<int>()))).Should().Throw<ArgumentException>().WithParameterName("keyVersions");
        ((Action)(() => new LocalBlindIndexHasher(provider, new[] { 1, 2, 1 }))).Should().Throw<ArgumentException>().WithParameterName("keyVersions");
        ((Action)(() => new LocalBlindIndexHasher(provider, new[] { 0 }))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => new LocalBlindIndexHasher(provider, new[] { 1, -3 }))).Should().Throw<ArgumentOutOfRangeException>();
        var ok = new LocalBlindIndexHasher(provider, new[] { 3, 1 });
        ok.KeyVersions.Should().Equal(3, 1);
        calls.Should().Be(0, "the constructor cannot prove resolvability and does not call the provider");
    }

    [Fact]
    public async Task FunctionConstructor_CopiesTheVersionList()
    {
        var versions = new List<int> { 1 };
        var hasher = new LocalBlindIndexHasher((_, _) => Task.FromResult(Key(1)), versions);

        versions.Add(2);
        versions.Clear();

        hasher.KeyVersions.Should().Equal(1);
        (await hasher.ComputeMacAsync(Message, 1, null)).Should().HaveCount(32);
        var act = () => hasher.ComputeMacAsync(Message, 2, null);
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task FunctionConstructor_GivesTheSameMacAsTheDictionaryConstructor_AndPassesVersionAndToken()
    {
        var seen = new List<(int Version, CancellationToken Token)>();
        using var cts = new CancellationTokenSource();
        var hasher = new LocalBlindIndexHasher((version, ct) => { seen.Add((version, ct)); return Task.FromResult(Key((byte)version)); }, new[] { 1, 2 });

        var viaFunction = await hasher.ComputeMacAsync(Message, 2, "tenant-a", cts.Token);

        viaFunction.Should().Equal(await Dictionary().ComputeMacAsync(Message, 2, "tenant-a"));
        seen.Should().ContainSingle().Which.Should().Be((2, cts.Token));
    }

    [Fact]
    public async Task FunctionConstructor_DoesNotModifyTheKeyArrayThatTheProviderReturns()
    {
        var key = Key(7);
        var snapshot = key.ToArray();
        var hasher = new LocalBlindIndexHasher((_, _) => Task.FromResult(key), new[] { 1 });

        await hasher.ComputeMacAsync(Message, 1, null);
        await hasher.ComputeMacAsync(Message, 1, "tenant-a");

        key.Should().Equal(snapshot);
    }

    [Fact]
    public async Task FunctionConstructor_ProviderIsCalledPerUse()
    {
        var calls = 0;
        var hasher = new LocalBlindIndexHasher((_, _) => { calls++; return Task.FromResult(Key(1)); }, new[] { 1 });

        await hasher.ComputeMacAsync(Message, 1, null);
        await hasher.ComputeMacAsync(Message, 1, null);

        calls.Should().Be(2);
    }

    [Fact]
    public async Task FunctionConstructor_ANullKey_AKeyUnder32Octets_AndAFailure_AreBlindIndexExceptions()
    {
        foreach (var provider in new Func<int, CancellationToken, Task<byte[]>>[]
        {
            (_, _) => Task.FromResult<byte[]>(null!),
            (_, _) => null!,
            (_, _) => Task.FromResult(Key(1, 31)),
            (_, _) => Task.FromResult(Array.Empty<byte>()),
            (_, _) => throw new InvalidOperationException("vault says secret-token-123"),
            (_, _) => Task.FromException<byte[]>(new InvalidOperationException("vault says secret-token-123")),
            async (_, _) => { await Task.Yield(); throw new AggregateException(new InvalidOperationException("vault says secret-token-123")); }
        })
        {
            var hasher = new LocalBlindIndexHasher(provider, new[] { 1 });

            var act = () => hasher.ComputeMacAsync(Message, 1, null);

            var thrown = (await act.Should().ThrowAsync<BlindIndexException>()).Which;
            thrown.InnerException.Should().BeNull();
            thrown.Data.Count.Should().Be(0);
            thrown.Message.Should().NotContain("secret-token-123");
        }
    }

    [Fact]
    public async Task FunctionConstructor_ACancelledProvider_IsABareOperationCanceledException()
    {
        var hasher = new LocalBlindIndexHasher(
            (_, _) => throw new OperationCanceledException("cancelled with secret-token-123", new InvalidOperationException("secret-token-123")),
            new[] { 1 });

        var act = () => hasher.ComputeMacAsync(Message, 1, null);

        var thrown = (await act.Should().ThrowAsync<OperationCanceledException>()).Which;
        thrown.Should().NotBeAssignableTo<BlindIndexException>();
        thrown.InnerException.Should().BeNull();
        thrown.Message.Should().NotContain("secret-token-123");
    }

    // ---- ComputeMacAsync ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public async Task ComputeMac_AKeyVersionThatIsNotInTheSet_IsRejected_AndTheProviderIsNotCalled(int version)
    {
        var calls = 0;
        var hasher = new LocalBlindIndexHasher((_, _) => { calls++; return Task.FromResult(Key(1)); }, new[] { 1, 2 });

        var act = () => hasher.ComputeMacAsync(Message, version, null);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("keyVersion");
        calls.Should().Be(0);
    }

    [Fact]
    public async Task ComputeMac_Is32Octets_AndDiffersPerVersionAndTenant()
    {
        var hasher = Dictionary();

        var a1 = await hasher.ComputeMacAsync(Message, 1, "tenant-a");

        a1.Should().HaveCount(32);
        (await hasher.ComputeMacAsync(Message, 2, "tenant-a")).Should().NotEqual(a1);
        (await hasher.ComputeMacAsync(Message, 1, "tenant-b")).Should().NotEqual(a1);
        (await hasher.ComputeMacAsync(Message, 1, null)).Should().NotEqual(a1);
    }

    [Fact]
    public async Task ComputeMac_IsHmacSha256OfTheHkdfDerivedKey()
    {
        var masterKey = Key(1);
        var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey });
        var info = LocalBlindIndexHasher.BuildKeyDerivationInfo("tenant-a");
        var derived = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 32, new byte[32], info);

        (await hasher.ComputeMacAsync(Message, 1, "tenant-a")).Should().Equal(HMACSHA256.HashData(derived, Message));
    }

    [Fact]
    public async Task ComputeMac_TheMasterKeyIsNeverUsedAsTheHmacKey()
    {
        var masterKey = Key(1);
        var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey });

        (await hasher.ComputeMacAsync(Message, 1, null)).Should().NotEqual(HMACSHA256.HashData(masterKey, Message));
    }

    [Fact]
    public async Task ComputeMac_NonCanonicalContextIds_AreTreatedAsNone()
    {
        var hasher = Dictionary();
        var none = await hasher.ComputeMacAsync(Message, 1, null);

        (await hasher.ComputeMacAsync(Message, 1, "")).Should().Equal(none);
        (await hasher.ComputeMacAsync(Message, 1, " \t\u3000")).Should().Equal(none);
    }

    [Fact]
    public async Task ComputeMac_RequireContextId_RejectsNoTenant_InEveryForm()
    {
        var hasher = Dictionary(requireContextId: true);

        foreach (var context in new string?[] { null, "", " ", "\u00a0\u3000" })
        {
            var act = () => hasher.ComputeMacAsync(Message, 1, context);
            var thrown = (await act.Should().ThrowAsync<BlindIndexException>()).Which;
            thrown.Message.Should().Contain("tenant id is required");
        }
        (await hasher.ComputeMacAsync(Message, 1, "tenant-a")).Should().HaveCount(32);
    }

    [Fact]
    public async Task ComputeMac_ContextIdThatIsNotValidUnicodeOrTooLong_IsABlindIndexException()
    {
        var hasher = Dictionary();

        var surrogate = () => hasher.ComputeMacAsync(Message, 1, "\udc00");
        await surrogate.Should().ThrowAsync<BlindIndexException>();
        var tooLong = () => hasher.ComputeMacAsync(Message, 1, new string('c', 513));
        await tooLong.Should().ThrowAsync<BlindIndexException>();
        (await hasher.ComputeMacAsync(Message, 1, new string('c', 512))).Should().HaveCount(32);
    }

    [Fact]
    public async Task ComputeMac_ACancelledToken_StopsBeforeTheProviderIsCalled()
    {
        var calls = 0;
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var hasher = new LocalBlindIndexHasher((_, _) => { calls++; return Task.FromResult(Key(1)); }, new[] { 1 });

        var act = () => hasher.ComputeMacAsync(Message, 1, null, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        calls.Should().Be(0);
    }

    [Fact]
    public async Task ComputeMac_IsSafeToCallConcurrently()
    {
        var hasher = Dictionary();
        var expected = await hasher.ComputeMacAsync(Message, 1, "tenant-a");

        var results = await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => Task.Run(() => hasher.ComputeMacAsync(Message, 1, "tenant-a"))));

        results.Should().OnlyContain(r => r.SequenceEqual(expected));
    }

    [Fact]
    public async Task ComputeMac_DoesNotChangeTheMessage()
    {
        var message = Message.ToArray();

        await Dictionary().ComputeMacAsync(message, 1, "tenant-a");

        message.Should().Equal(Message);
    }
}
