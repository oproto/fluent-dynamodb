using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>
/// An independent recomputation of the stored text of a blind index, written from the published algorithm in
/// <c>docs/reference/BlindIndexSpecification.md</c> and from the BCL only (no reference to any Oproto type), so a test can compare the
/// text that the library stored with an implementation that shares no code with it. This file is also linked into the AOT test
/// project, so keep it free of reflection, culture-dependent formatting and LINQ.
/// </summary>
internal static class SpecVector
{
    /// <summary>MK1 of the specification vectors: the octets 0x00 to 0x1f. Master key of key version 1 (and the raw key of DK1 to DK3).</summary>
    public static readonly byte[] Mk1 = Convert.FromHexString("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f");

    /// <summary>MK2 of the specification vectors: the octets 0x20 to 0x3f. Master key of key version 2.</summary>
    public static readonly byte[] Mk2 = Convert.FromHexString("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f");

    private const string Domain = "oproto.fluentdynamodb.blind-index.v1";
    private const string DomainKey = "oproto.fluentdynamodb.blind-index.key.v1";

    // The 25 code points of the White_Space property that Trim removes (specification, Normalization). All are in the BMP.
    private static readonly char[] WhiteSpace = BuildWhiteSpace();

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static char[] BuildWhiteSpace()
    {
        var list = new List<char>();
        for (var c = 0x0009; c <= 0x000D; c++) list.Add((char)c);
        list.Add((char)0x0020);
        list.Add((char)0x0085);
        list.Add((char)0x00A0);
        list.Add((char)0x1680);
        for (var c = 0x2000; c <= 0x200A; c++) list.Add((char)c);
        list.Add((char)0x2028);
        list.Add((char)0x2029);
        list.Add((char)0x202F);
        list.Add((char)0x205F);
        list.Add((char)0x3000);
        return list.ToArray();
    }

    private static bool IsWhiteSpace(char c) => Array.IndexOf(WhiteSpace, c) >= 0;

    /// <summary>The stored text for a master key (profile L: a key derived per tenant), or <c>null</c> when the value has no index.</summary>
    /// <param name="masterKey">The master key of the key version.</param>
    /// <param name="contextId">The tenant id, or <c>null</c>.</param>
    /// <param name="label">The index attribute name.</param>
    /// <param name="normalizer"><c>None</c>, <c>Trim</c>, <c>AsciiLowercase</c>, <c>Email</c> or <c>DigitsOnly</c>.</param>
    /// <param name="bits">8 to 256.</param>
    /// <param name="input">The source value, or <c>null</c>.</param>
    public static string? Stored(byte[] masterKey, string? contextId, string label, string normalizer, int bits, string? input)
    {
        var message = BuildMessage(contextId, label, normalizer, input);
        if (message == null)
        {
            return null;
        }
        var info = Concat(Field(StrictUtf8.GetBytes(DomainKey)), Field(StrictUtf8.GetBytes(EffectiveContext(contextId))));
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 32, new byte[32], info);
        return Truncate(HMACSHA256.HashData(key, message), bits);
    }

    /// <summary>The stored text for a raw key used as it is (profile K, the vectors DK1 to DK3), or <c>null</c> when the value has no index.</summary>
    public static string? DirectKeyStored(byte[] rawKey, string? contextId, string label, string normalizer, int bits, string? input)
    {
        var message = BuildMessage(contextId, label, normalizer, input);
        return message == null ? null : Truncate(HMACSHA256.HashData(rawKey, message), bits);
    }

    /// <summary>The octets of the message <c>M</c>, or <c>null</c> when the value has no index.</summary>
    public static byte[]? BuildMessage(string? contextId, string label, string normalizer, string? input)
    {
        if (input == null)
        {
            return null;
        }
        var normalized = Normalize(normalizer, input);
        if (normalized.Length == 0)
        {
            return null;
        }
        return Concat(
            Field(StrictUtf8.GetBytes(Domain)),
            Field(StrictUtf8.GetBytes(EffectiveContext(contextId))),
            Field(StrictUtf8.GetBytes(label)),
            Field(StrictUtf8.GetBytes(normalized)));
    }

    /// <summary>The effective context id: none (the empty text) for null, empty or an id of White_Space code points only.</summary>
    public static string EffectiveContext(string? contextId)
    {
        if (string.IsNullOrEmpty(contextId))
        {
            return string.Empty;
        }
        foreach (var c in contextId)
        {
            if (!IsWhiteSpace(c))
            {
                return contextId;
            }
        }
        return string.Empty;
    }

    private static string Normalize(string normalizer, string value)
    {
        switch (normalizer)
        {
            case "None":
                return value;
            case "Trim":
                return Trim(value);
            case "AsciiLowercase":
                return AsciiLowercase(value);
            case "Email":
                return AsciiLowercase(Trim(value));
            case "DigitsOnly":
                var digits = new StringBuilder(value.Length);
                foreach (var c in value)
                {
                    if (c >= '0' && c <= '9')
                    {
                        digits.Append(c);
                    }
                }
                return digits.ToString();
            default:
                throw new ArgumentException("Unknown normalizer: " + normalizer, nameof(normalizer));
        }
    }

    private static string Trim(string value)
    {
        var start = 0;
        var end = value.Length;
        while (start < end && IsWhiteSpace(value[start])) start++;
        while (end > start && IsWhiteSpace(value[end - 1])) end--;
        return value.Substring(start, end - start);
    }

    private static string AsciiLowercase(string value)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] >= 'A' && chars[i] <= 'Z')
            {
                chars[i] = (char)(chars[i] + 32);
            }
        }
        return new string(chars);
    }

    private static byte[] Field(byte[] content)
    {
        var field = new byte[4 + content.Length];
        BinaryPrimitives.WriteUInt32BigEndian(field, (uint)content.Length);
        content.CopyTo(field, 4);
        return field;
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var length = 0;
        foreach (var part in parts)
        {
            length += part.Length;
        }
        var result = new byte[length];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }
        return result;
    }

    // The top `bits` bits of the 32-octet tag as an integer, as lowercase hex padded to ceil(bits / 4) digits.
    private static string Truncate(byte[] tag, int bits)
    {
        var number = new BigInteger(tag, isUnsigned: true, isBigEndian: true) >> (256 - bits);
        var digits = (bits + 3) / 4;
        var hex = number.ToString("x", CultureInfo.InvariantCulture).TrimStart('0');
        return hex.PadLeft(digits, '0');
    }
}
