using System.Text;
using System.Text.Json;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex;

/// <summary>
/// The 1.2 conformance set of the blind index specification (section "Test vectors"): V01 to V23, KD1 to KD6, DK1 to DK3 and
/// E01 to E08 of <c>test-vectors.json</c>, run through the library's own code. The cross-check against the BCL is in
/// <see cref="BlindIndexCrossCheckTests"/>. <c>futureNormalizerVectors</c> are not part of the conformance set and are never read.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexConformanceTests
{
    // The 25 code points of the White_Space property that Trim removes (specification, normalization).
    private static readonly int[] WhiteSpace =
    {
        0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x20, 0x85, 0xA0, 0x1680,
        0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007, 0x2008, 0x2009, 0x200A,
        0x2028, 0x2029, 0x202F, 0x205F, 0x3000
    };

    private static string? CanonicalContext(string? contextId) =>
        string.IsNullOrEmpty(contextId) || contextId.All(c => WhiteSpace.Contains(c)) ? null : contextId;

    public static IEnumerable<object[]> StoredValues() => BlindIndexVectors.StoredValueIds();
    public static IEnumerable<object[]> IndexedStoredValues() => BlindIndexVectors.IndexedStoredValueIds();
    public static IEnumerable<object[]> NoIndexValues() => BlindIndexVectors.NoIndexIds();
    public static IEnumerable<object[]> Kdf() => BlindIndexVectors.KdfIds();
    public static IEnumerable<object[]> DirectKey() => BlindIndexVectors.DirectKeyIds();
    public static IEnumerable<object[]> Errors() => BlindIndexVectors.ErrorIds();

    [Fact]
    public void ConformanceSet_HasTheDocumentedVectors()
    {
        BlindIndexVectors.Set("vectors").Select(v => v.GetProperty("id").GetString())
            .Should().Equal(Enumerable.Range(1, 23).Select(i => $"V{i:D2}"));
        BlindIndexVectors.Set("kdfVectors").Select(v => v.GetProperty("id").GetString())
            .Should().Equal(Enumerable.Range(1, 6).Select(i => $"KD{i}"));
        BlindIndexVectors.Set("directKeyVectors").Select(v => v.GetProperty("id").GetString())
            .Should().Equal("DK1", "DK2", "DK3");
        BlindIndexVectors.Set("errorVectors").Select(v => v.GetProperty("id").GetString())
            .Should().Equal(Enumerable.Range(1, 8).Select(i => $"E{i:D2}"));
    }

    // 1.2 has exactly five normalizers. Adding one (the future Nfkc) must make someone wire futureNormalizerVectors in.
    [Fact]
    public void BlindIndexNormalization_HasExactlyTheFiveNormalizersOfVersion12()
    {
        Enum.GetNames<BlindIndexNormalization>()
            .Should().BeEquivalentTo("None", "Trim", "AsciiLowercase", "Email", "DigitsOnly");
        ((int)BlindIndexNormalization.None).Should().Be(0);
        ((int)BlindIndexNormalization.Trim).Should().Be(1);
        ((int)BlindIndexNormalization.AsciiLowercase).Should().Be(2);
        ((int)BlindIndexNormalization.Email).Should().Be(3);
        ((int)BlindIndexNormalization.DigitsOnly).Should().Be(4);
    }

    // ---- stored-value vectors V01 to V23: every step -------------------------------------------------------------

    [Theory]
    [MemberData(nameof(StoredValues))]
    public void StoredValueVector_Normalize_GivesTheNormalizedUtf8(string id)
    {
        var v = BlindIndexVectors.ById("vectors", id);
        var normalization = Enum.Parse<BlindIndexNormalization>(BlindIndexVectors.Text(v, "normalizer")!);

        var normalized = BlindIndexAlgorithm.Normalize(BlindIndexVectors.Text(v, "input"), normalization);

        if (v.GetProperty("stored").ValueKind == JsonValueKind.Null)
        {
            normalized.Should().BeNull($"{id} is empty after normalization: no index");
        }
        else
        {
            BlindIndexVectors.Lower(Encoding.UTF8.GetBytes(normalized!)).Should().Be(BlindIndexVectors.Hex(v, "normalizedUtf8Hex"));
        }
    }

    [Theory]
    [MemberData(nameof(IndexedStoredValues))]
    public void StoredValueVector_BuildMessage_GivesTheMessage(string id)
    {
        var v = BlindIndexVectors.ById("vectors", id);
        var normalized = Encoding.UTF8.GetString(Convert.FromHexString(BlindIndexVectors.Hex(v, "normalizedUtf8Hex")));

        var message = BlindIndexAlgorithm.BuildMessage(
            BlindIndexVectors.Text(v, "contextId"), BlindIndexVectors.Text(v, "label")!, normalized);

        BlindIndexVectors.Lower(message).Should().Be(BlindIndexVectors.Hex(v, "messageHex"));
    }

    [Theory]
    [MemberData(nameof(IndexedStoredValues))]
    public async Task StoredValueVector_LocalHasher_GivesTheTag(string id)
    {
        var v = BlindIndexVectors.ById("vectors", id);
        var keyVersion = v.GetProperty("keyVersion").GetInt32();
        var hasher = new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys());
        var message = Convert.FromHexString(BlindIndexVectors.Hex(v, "messageHex"));
        var canonical = CanonicalContext(BlindIndexVectors.Text(v, "contextId"));

        var tag = await hasher.ComputeMacAsync(message, keyVersion, canonical);

        BlindIndexVectors.Lower(tag).Should().Be(BlindIndexVectors.Hex(v, "tagHex"));
        BlindIndexVectors.Lower(LocalBlindIndexHasher.DeriveEffectiveKey(BlindIndexVectors.MasterKey(keyVersion), canonical))
            .Should().Be(BlindIndexVectors.Hex(v, "effectiveKeyHex"));
    }

    [Theory]
    [MemberData(nameof(IndexedStoredValues))]
    public void StoredValueVector_FormatStoredValue_GivesTheStoredText(string id)
    {
        var v = BlindIndexVectors.ById("vectors", id);
        var tag = Convert.FromHexString(BlindIndexVectors.Hex(v, "tagHex"));
        var bits = v.GetProperty("bits").GetInt32();

        var stored = BlindIndexAlgorithm.FormatStoredValue(tag, bits);

        stored.Should().Be(BlindIndexVectors.Hex(v, "stored"));
        stored.Length.Should().Be((bits + 3) / 4, "the text has exactly ceil(bits / 4) digits and no prefix");
    }

    [Theory]
    [MemberData(nameof(IndexedStoredValues))]
    public async Task StoredValueVector_ComputeStoredValue_GivesTheStoredText_AndTheHasherGetsTheCanonicalContext(string id)
    {
        var v = BlindIndexVectors.ById("vectors", id);
        var contextId = BlindIndexVectors.Text(v, "contextId");
        var keyVersion = v.GetProperty("keyVersion").GetInt32();
        var hasher = new RecordingBlindIndexHasher(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));

        var stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher, contextId, BlindIndexVectors.Text(v, "label")!,
            Enum.Parse<BlindIndexNormalization>(BlindIndexVectors.Text(v, "normalizer")!),
            v.GetProperty("bits").GetInt32(), keyVersion, BlindIndexVectors.Text(v, "input"));

        stored.Should().Be(BlindIndexVectors.Hex(v, "stored"));
        var call = hasher.Calls.Should().ContainSingle().Subject;
        call.KeyVersion.Should().Be(keyVersion);
        call.EffectiveContextId.Should().Be(CanonicalContext(contextId), "the hasher receives the canonical context id, null for none");
        BlindIndexVectors.Lower(call.Message).Should().Be(BlindIndexVectors.Hex(v, "messageHex"));
    }

    // "No index": null result, and the hasher is not called (no key is derived and no HMAC is computed).
    [Theory]
    [MemberData(nameof(NoIndexValues))]
    public async Task NoIndexVector_ReturnsNull_AndDoesNotCallTheHasher(string id)
    {
        var v = BlindIndexVectors.ById("vectors", id);
        var hasher = new RecordingBlindIndexHasher(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));

        var stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher, BlindIndexVectors.Text(v, "contextId"), BlindIndexVectors.Text(v, "label")!,
            Enum.Parse<BlindIndexNormalization>(BlindIndexVectors.Text(v, "normalizer")!),
            v.GetProperty("bits").GetInt32(), v.GetProperty("keyVersion").GetInt32(), BlindIndexVectors.Text(v, "input"));

        stored.Should().BeNull();
        hasher.Calls.Should().BeEmpty();
    }

    [Fact]
    public void NoIndexVectors_AreV18AndV20()
    {
        BlindIndexVectors.NoIndexIds().Select(a => (string)a[0]).Should().Equal("V18", "V20");
    }

    // V19 (null) and V23 (white space only) are the same as V01 (empty): the three context ids select the same key.
    [Fact]
    public void NullEmptyAndWhiteSpaceOnlyContextIds_GiveTheSameDigest()
    {
        var v01 = BlindIndexVectors.Hex(BlindIndexVectors.ById("vectors", "V01"), "stored");
        BlindIndexVectors.Hex(BlindIndexVectors.ById("vectors", "V19"), "stored").Should().Be(v01);
        BlindIndexVectors.Hex(BlindIndexVectors.ById("vectors", "V23"), "stored").Should().Be(v01);
        BlindIndexVectors.Hex(BlindIndexVectors.ById("kdfVectors", "KD1"), "effectiveKeyHex")
            .Should().Be(BlindIndexVectors.Hex(BlindIndexVectors.ById("kdfVectors", "KD2"), "effectiveKeyHex"));
    }

    // ---- key derivation vectors KD1 to KD6 -----------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Kdf))]
    public void KeyDerivationVector_GivesTheInfoAndTheEffectiveKey(string id)
    {
        var v = BlindIndexVectors.ById("kdfVectors", id);
        var canonical = CanonicalContext(BlindIndexVectors.Text(v, "contextId"));
        var masterKey = Convert.FromHexString(BlindIndexVectors.Hex(v, "masterKeyHex"));
        masterKey.Should().Equal(BlindIndexVectors.MasterKey(v.GetProperty("keyVersion").GetInt32()));

        BlindIndexVectors.Lower(LocalBlindIndexHasher.BuildKeyDerivationInfo(canonical)).Should().Be(BlindIndexVectors.Hex(v, "infoHex"));
        BlindIndexVectors.Lower(LocalBlindIndexHasher.DeriveEffectiveKey(masterKey, canonical)).Should().Be(BlindIndexVectors.Hex(v, "effectiveKeyHex"));
    }

    // ---- direct-key vectors DK1 to DK3 (profile K stand-in: a raw key, no derivation) ---------------------------------

    [Theory]
    [MemberData(nameof(DirectKey))]
    public async Task DirectKeyVector_GivesTheStoredText(string id)
    {
        var v = BlindIndexVectors.ById("directKeyVectors", id);
        BlindIndexVectors.Hex(v, "effectiveKeyHex").Should().Be(BlindIndexVectors.Lower(BlindIndexVectors.DirectKey()));
        var hasher = new DirectKeyBlindIndexHasher(BlindIndexVectors.DirectKey());

        var stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher, BlindIndexVectors.Text(v, "contextId"), BlindIndexVectors.Text(v, "label")!,
            Enum.Parse<BlindIndexNormalization>(BlindIndexVectors.Text(v, "normalizer")!),
            v.GetProperty("bits").GetInt32(), v.GetProperty("keyVersion").GetInt32(), BlindIndexVectors.Text(v, "input"));

        stored.Should().Be(BlindIndexVectors.Hex(v, "stored"));
        BlindIndexVectors.Lower(BlindIndexAlgorithm.BuildMessage(
                BlindIndexVectors.Text(v, "contextId"), BlindIndexVectors.Text(v, "label")!,
                BlindIndexAlgorithm.Normalize(BlindIndexVectors.Text(v, "input"), Enum.Parse<BlindIndexNormalization>(BlindIndexVectors.Text(v, "normalizer")!))!))
            .Should().Be(BlindIndexVectors.Hex(v, "messageHex"));
    }

    // ---- error vectors E01 to E08 -----------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Errors))]
    public async Task ErrorVector_Fails_AndTheHasherIsNotCalled(string id)
    {
        var v = BlindIndexVectors.ById("errorVectors", id);
        v.GetProperty("expect").GetString().Should().Be("error");
        var hasher = new RecordingBlindIndexHasher(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));

        var act = () => BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher, BlindIndexVectors.Text(v, "contextId"), BlindIndexVectors.Text(v, "label")!,
            Enum.Parse<BlindIndexNormalization>(BlindIndexVectors.Text(v, "normalizer")!),
            v.GetProperty("bits").GetInt32(), v.GetProperty("keyVersion").GetInt32(), BlindIndexVectors.Text(v, "input"));

        if (id is "E07" or "E08")
        {
            // bits outside 8 to 256 is a configuration error
            await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        }
        else
        {
            var thrown = await act.Should().ThrowAsync<BlindIndexException>();
            thrown.Which.InnerException.Should().BeNull();
            thrown.Which.Data.Count.Should().Be(0);
        }
        hasher.Calls.Should().BeEmpty();
    }

    // ---- primitive vector P01: the framing of an empty value field only ---------------------------------------------

    [Fact]
    public void PrimitiveVector_P01_FramesAnEmptyValueField()
    {
        var p = BlindIndexVectors.ById("primitiveVectors", "P01");

        var message = BlindIndexAlgorithm.BuildMessage(BlindIndexVectors.Text(p, "contextId"), BlindIndexVectors.Text(p, "label")!, string.Empty);

        BlindIndexVectors.Lower(message).Should().Be(BlindIndexVectors.Hex(p, "messageHex"));
        BlindIndexVectors.Lower(System.Security.Cryptography.HMACSHA256.HashData(Convert.FromHexString(BlindIndexVectors.Hex(p, "effectiveKeyHex")), message))
            .Should().Be(BlindIndexVectors.Hex(p, "tagHex"));
    }
}
