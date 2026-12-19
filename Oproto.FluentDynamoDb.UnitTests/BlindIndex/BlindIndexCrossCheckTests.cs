using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex;

/// <summary>
/// Recomputes every vector with <see cref="HMACSHA256"/> and <see cref="HKDF"/> directly, with its own framing and its own
/// truncation, and none of the library's blind index code, so that the vectors test the algorithm and not the helper
/// (the other two checks of the vectors are the Python and Node.js programs that produced and re-computed them).
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexCrossCheckTests
{
    public static IEnumerable<object[]> IndexedStoredValues() => BlindIndexVectors.IndexedStoredValueIds();
    public static IEnumerable<object[]> DirectKey() => BlindIndexVectors.DirectKeyIds();
    public static IEnumerable<object[]> Kdf() => BlindIndexVectors.KdfIds();

    private static byte[] Field(byte[] bytes)
    {
        var field = new byte[4 + bytes.Length];
        BinaryPrimitives.WriteUInt32BigEndian(field, (uint)bytes.Length);
        bytes.CopyTo(field, 4);
        return field;
    }

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    // The strict encoding of the specification: a lone surrogate throws instead of becoming U+FFFD.
    private static readonly UTF8Encoding Strict = new(false, true);

    private static byte[] Utf8(string? text) => text == null ? Array.Empty<byte>() : Strict.GetBytes(text);

    private static string? Canonical(string? contextId) =>
        string.IsNullOrEmpty(contextId) || contextId.All(c => c is (>= '\t' and <= '\r') or ' ' or '\u0085' or '\u00A0' or '\u1680'
            or (>= '\u2000' and <= '\u200A') or '\u2028' or '\u2029' or '\u202F' or '\u205F' or '\u3000') ? null : contextId;

    private static string Normalize(string input, string normalizer)
    {
        static string Trim(string s) => s.Trim(
            '\t', '\n', '\v', '\f', '\r', ' ', '\u0085', '\u00A0', '\u1680', '\u2000', '\u2001', '\u2002', '\u2003', '\u2004',
            '\u2005', '\u2006', '\u2007', '\u2008', '\u2009', '\u200A', '\u2028', '\u2029', '\u202F', '\u205F', '\u3000');
        static string Lower(string s) => new(s.Select(c => c is >= 'A' and <= 'Z' ? (char)(c + 32) : c).ToArray());
        return normalizer switch
        {
            "None" => input,
            "Trim" => Trim(input),
            "AsciiLowercase" => Lower(input),
            "Email" => Lower(Trim(input)),
            "DigitsOnly" => new string(input.Where(c => c is >= '0' and <= '9').ToArray()),
            _ => throw new InvalidOperationException(normalizer)
        };
    }

    private static byte[] Message(string? contextId, string label, string normalized) => Concat(
        Field(Encoding.ASCII.GetBytes("oproto.fluentdynamodb.blind-index.v1")),
        Field(Utf8(Canonical(contextId))),
        Field(Utf8(label)),
        Field(Utf8(normalized)));

    private static byte[] DerivedKey(byte[] masterKey, string? contextId)
    {
        var info = Concat(Field(Encoding.ASCII.GetBytes("oproto.fluentdynamodb.blind-index.key.v1")), Field(Utf8(Canonical(contextId))));
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 32, new byte[32], info);
    }

    // Truncation through a big integer: the first ceil(bits/8) octets as a big-endian number, shifted right, as lowercase hex.
    private static string Truncated(byte[] tag, int bits)
    {
        var n = (bits + 7) / 8;
        var value = new BigInteger(tag.Take(n).ToArray(), isUnsigned: true, isBigEndian: true) >> (8 * n - bits);
        var digits = (bits + 3) / 4;
        var hex = value.ToString("x", System.Globalization.CultureInfo.InvariantCulture).TrimStart('0');
        return hex.PadLeft(digits, '0');
    }

    [Theory]
    [MemberData(nameof(IndexedStoredValues))]
    public void StoredValueVector_IsReproducedByTheBcl(string id)
    {
        var v = BlindIndexVectors.ById("vectors", id);
        var contextId = BlindIndexVectors.Text(v, "contextId");
        var normalized = Normalize(BlindIndexVectors.Text(v, "input")!, BlindIndexVectors.Text(v, "normalizer")!);
        var message = Message(contextId, BlindIndexVectors.Text(v, "label")!, normalized);
        var key = DerivedKey(BlindIndexVectors.MasterKey(v.GetProperty("keyVersion").GetInt32()), contextId);

        BlindIndexVectors.Lower(Utf8(normalized)).Should().Be(BlindIndexVectors.Hex(v, "normalizedUtf8Hex"));
        BlindIndexVectors.Lower(message).Should().Be(BlindIndexVectors.Hex(v, "messageHex"));
        BlindIndexVectors.Lower(key).Should().Be(BlindIndexVectors.Hex(v, "effectiveKeyHex"));
        var tag = HMACSHA256.HashData(key, message);
        BlindIndexVectors.Lower(tag).Should().Be(BlindIndexVectors.Hex(v, "tagHex"));
        Truncated(tag, v.GetProperty("bits").GetInt32()).Should().Be(BlindIndexVectors.Hex(v, "stored"));
    }

    [Theory]
    [MemberData(nameof(DirectKey))]
    public void DirectKeyVector_IsReproducedByTheBcl(string id)
    {
        var v = BlindIndexVectors.ById("directKeyVectors", id);
        var normalized = Normalize(BlindIndexVectors.Text(v, "input")!, BlindIndexVectors.Text(v, "normalizer")!);
        var message = Message(BlindIndexVectors.Text(v, "contextId"), BlindIndexVectors.Text(v, "label")!, normalized);

        BlindIndexVectors.Lower(message).Should().Be(BlindIndexVectors.Hex(v, "messageHex"));
        var tag = HMACSHA256.HashData(BlindIndexVectors.DirectKey(), message);
        BlindIndexVectors.Lower(tag).Should().Be(BlindIndexVectors.Hex(v, "tagHex"));
        Truncated(tag, v.GetProperty("bits").GetInt32()).Should().Be(BlindIndexVectors.Hex(v, "stored"));
    }

    [Theory]
    [MemberData(nameof(Kdf))]
    public void KeyDerivationVector_IsReproducedByTheBcl(string id)
    {
        var v = BlindIndexVectors.ById("kdfVectors", id);
        var contextId = BlindIndexVectors.Text(v, "contextId");

        BlindIndexVectors.Lower(DerivedKey(BlindIndexVectors.MasterKey(v.GetProperty("keyVersion").GetInt32()), contextId))
            .Should().Be(BlindIndexVectors.Hex(v, "effectiveKeyHex"));
    }

    // The stored text is the hex of the tag and nothing else: no version prefix, lowercase, ceil(bits/4) digits.
    [Theory]
    [MemberData(nameof(IndexedStoredValues))]
    public void StoredText_IsLowercaseHexOfTheTagOnly(string id)
    {
        var v = BlindIndexVectors.ById("vectors", id);
        var stored = BlindIndexVectors.Hex(v, "stored");
        var bits = v.GetProperty("bits").GetInt32();

        stored.Should().MatchRegex("^[0-9a-f]+$");
        stored.Length.Should().Be((bits + 3) / 4);
        if (bits % 4 == 0)
        {
            // a whole number of hex digits: the text is the first digits of the tag (V05 is a3663 of a3663c...)
            BlindIndexVectors.Hex(v, "tagHex").Should().StartWith(stored);
        }
    }
}
