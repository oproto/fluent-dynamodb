using System.Buffers.Binary;
using System.Text;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>
/// The blind index algorithm: normalization, the HMAC message, the truncation and the stored text. The rules are defined by the
/// blind index specification (docs/reference/BlindIndexSpecification.md) independently of .NET, so that a client in another
/// language writes and searches the same text. Static and public because generated code in the consumer's assembly calls it, and
/// because manual queries, writers outside the library, backfill scripts and tests need the same text.
/// </summary>
/// <remarks>
/// Failures are sanitized. A <see cref="BlindIndexException"/> names the index (its attribute name) and the reason, never a value,
/// a tenant id, a key or a tag, and has no inner exception. A cancellation is a bare <see cref="OperationCanceledException"/>.
/// </remarks>
public static class BlindIndexAlgorithm
{
    // The domain constant is the algorithm version: a later algorithm uses another one (specification, 7.3).
    private const string Domain = "oproto.fluentdynamodb.blind-index.v1";
    private const int MinBits = 8;
    private const int MaxBits = 256;
    private const int TagLength = 32;
    private const int MaxContextIdOctets = 512;
    private const int MaxLabelOctets = 255;
    private const int MaxNormalizedValueOctets = 2048;

    // Strict: a lone surrogate throws instead of becoming U+FFFD (Encoding.UTF8 substitutes silently).
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly byte[] DomainBytes = Encoding.ASCII.GetBytes(Domain);

    /// <summary>
    /// Applies a named normalization rule to a value. The rules work on Unicode code points and do not depend on the current culture.
    /// </summary>
    /// <param name="value">The value, or <c>null</c>.</param>
    /// <param name="normalization">The rule.</param>
    /// <returns>The normalized value, or <c>null</c> when <paramref name="value"/> is <c>null</c> or empty after normalization (no index).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="normalization"/> is not one of the five rules.</exception>
    /// <exception cref="BlindIndexException"><paramref name="value"/> is not valid Unicode (a lone surrogate), even when the rule would drop it.</exception>
    public static string? Normalize(string? value, BlindIndexNormalization normalization)
    {
        RequireDefined(normalization);
        if (value is null)
        {
            return null;
        }

        RequireValidUnicode(value, "the value", label: null);
        var normalized = ApplyNormalization(value, normalization);
        return normalized.Length == 0 ? null : normalized;
    }

    /// <summary>
    /// Builds the message that is authenticated: four fields, each a 4-octet big-endian length and the octets, in the order
    /// domain constant, tenant id, index attribute name and normalized value. All text is strict UTF-8.
    /// </summary>
    /// <param name="contextId">The tenant id. <c>null</c>, <c>""</c> and an id of White_Space code points only are the same: none.</param>
    /// <param name="label">The DynamoDB attribute name of the index attribute. At most 255 octets.</param>
    /// <param name="normalizedValue">The normalized value. At most 2048 octets. May be empty (the framing of an empty field).</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> or <paramref name="normalizedValue"/> is <c>null</c>.</exception>
    /// <exception cref="BlindIndexException">An argument is not valid Unicode or is longer than its limit.</exception>
    public static byte[] BuildMessage(string? contextId, string label, string normalizedValue)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(normalizedValue);

        var labelBytes = EncodeLabel(label);
        var contextBytes = EncodeContextId(CanonicalizeContextId(contextId), label);
        var valueBytes = EncodeNormalizedValue(normalizedValue, label);
        return Frame(contextBytes, labelBytes, valueBytes);
    }

    /// <summary>
    /// Keeps the top <paramref name="bits"/> bits of a tag and writes them as lowercase hexadecimal with exactly
    /// <c>ceil(bits / 4)</c> digits. This is the whole stored text: no version prefix and no separator.
    /// </summary>
    /// <param name="tag">The 32 octets of the HMAC.</param>
    /// <param name="bits">The length, 8 to 256. 256 is the whole tag.</param>
    /// <returns>The stored text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bits"/> is outside 8 to 256.</exception>
    /// <exception cref="ArgumentException"><paramref name="tag"/> is not 32 octets.</exception>
    public static string FormatStoredValue(ReadOnlySpan<byte> tag, int bits)
    {
        RequireBits(bits);
        if (tag.Length != TagLength)
        {
            throw new ArgumentException("The tag must be exactly 32 octets.", nameof(tag));
        }

        var octets = (bits + 7) / 8;
        var shift = 8 * octets - bits;
        var digits = (bits + 3) / 4;

        // The first `octets` octets as a big-endian number, shifted right by `shift` bits.
        Span<byte> value = stackalloc byte[TagLength];
        tag[..octets].CopyTo(value);
        value = value[..octets];
        if (shift > 0)
        {
            for (var i = octets - 1; i >= 0; i--)
            {
                var previous = i > 0 ? value[i - 1] : 0;
                value[i] = (byte)((value[i] >> shift) | (previous << (8 - shift)));
            }
        }

        const string alphabet = "0123456789abcdef";
        Span<char> hex = stackalloc char[2 * TagLength];
        for (var i = 0; i < octets; i++)
        {
            hex[2 * i] = alphabet[value[i] >> 4];
            hex[2 * i + 1] = alphabet[value[i] & 0x0F];
        }

        // 2 * octets - digits is 0 or 1: the leading digit is zero after the shift.
        return new string(hex.Slice(2 * octets - digits, digits));
    }

    /// <summary>
    /// Computes the text that a blind index stores for a value, or <c>null</c> when the value has no index.
    /// </summary>
    /// <remarks>
    /// Checks, in this order, stopping at the first failure: (1) <paramref name="bits"/> and <paramref name="normalization"/>;
    /// (2) the label, the tenant id and the value are valid Unicode and the label and tenant id are within their limits;
    /// (3) the normalizer runs and the normalized value is within its limit; (4) a null value, or one that is empty after
    /// normalization, has no index and the method returns <c>null</c> without calling the hasher; (5) the hasher computes the MAC,
    /// which must be exactly 32 octets. The tenant id is canonicalized once and the hasher receives the canonical id, <c>null</c>
    /// for none.
    /// </remarks>
    /// <param name="hasher">The hasher. It also decides whether the key version is known.</param>
    /// <param name="contextId">The tenant id: the ambient <c>DynamoDbOperationContext.EncryptionContextId</c> in the library.</param>
    /// <param name="label">The DynamoDB attribute name of the index attribute.</param>
    /// <param name="normalization">The normalization rule of the index.</param>
    /// <param name="bits">The truncation length of the index, 8 to 256.</param>
    /// <param name="keyVersion">The key version of the index. There is no active version: the index being written or searched decides.</param>
    /// <param name="value">The source text, un-normalized.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The lowercase hexadecimal stored text, or <c>null</c> when there is no index.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hasher"/> or <paramref name="label"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bits"/> is outside 8 to 256, or <paramref name="normalization"/> is not defined.</exception>
    /// <exception cref="BlindIndexException">An input is invalid or too long, the hasher failed or returned a MAC that is not 32 octets.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled. Never wrapped.</exception>
    public static Task<string?> ComputeStoredValueAsync(
        IBlindIndexHasher hasher,
        string? contextId,
        string label,
        BlindIndexNormalization normalization,
        int bits,
        int keyVersion,
        string? value,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        return ComputeStoredValueAsync(() => hasher, contextId, label, normalization, bits, keyVersion, value, cancellationToken);
    }

    /// <summary>
    /// The same computation, with the hasher obtained only at step (5), after the no-index decision of step (4). The write path
    /// uses it so that a value that has no index needs no registered hasher and no key version (specification 7.8).
    /// </summary>
    internal static async Task<string?> ComputeStoredValueAsync(
        Func<IBlindIndexHasher> resolveHasher,
        string? contextId,
        string label,
        BlindIndexNormalization normalization,
        int bits,
        int keyVersion,
        string? value,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolveHasher);
        ArgumentNullException.ThrowIfNull(label);

        // (1) configuration
        RequireBits(bits);
        RequireDefined(normalization);

        // (2) valid Unicode and limits, before anything is normalized
        var labelBytes = EncodeLabel(label);
        var effectiveContextId = CanonicalizeContextId(contextId);
        var contextBytes = EncodeContextId(effectiveContextId, label);
        if (value is not null)
        {
            RequireValidUnicode(value, "the value", label);
        }

        // (3) and (4) the normalizer, the limit of the normalized value, and no index
        var normalized = value is null ? string.Empty : ApplyNormalization(value, normalization);
        if (normalized.Length == 0)
        {
            return null;
        }

        var valueBytes = EncodeNormalizedValue(normalized, label);

        // (5) the key and the MAC
        var hasher = resolveHasher();
        cancellationToken.ThrowIfCancellationRequested();
        var message = Frame(contextBytes, labelBytes, valueBytes);
        var mac = await ComputeMacAsync(hasher, message, keyVersion, effectiveContextId, label, cancellationToken).ConfigureAwait(false);
        return FormatStoredValue(mac, bits);
    }

    private static async Task<byte[]> ComputeMacAsync(
        IBlindIndexHasher hasher,
        byte[] message,
        int keyVersion,
        string? effectiveContextId,
        string label,
        CancellationToken cancellationToken)
    {
        byte[]? mac;
        try
        {
            var task = hasher.ComputeMacAsync(message, keyVersion, effectiveContextId, cancellationToken)
                ?? throw new BlindIndexException(Describe(label, "the hasher returned no task"));
            mac = await task.ConfigureAwait(false);
        }
        catch (BlindIndexException)
        {
            // Only this library creates one, with a sanitized message.
            throw;
        }
        catch (OperationCanceledException)
        {
            // Bare: no inner exception, and not the message of the cause.
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex)
        {
            // The type of the cause only. Its message, its Data and its inner exceptions may hold a value, a tenant id or a key.
            throw new BlindIndexException(Describe(label, $"the hasher failed ({ex.GetType().Name})"));
        }

        if (mac is null)
        {
            throw new BlindIndexException(Describe(label, "the hasher returned no MAC"));
        }

        if (mac.Length != TagLength)
        {
            throw new BlindIndexException(Describe(label, "the hasher returned a MAC that is not 32 octets"));
        }

        return mac;
    }

    // ---- canonical context id and the validation of the text --------------------------------------------------------------

    /// <summary>
    /// <c>null</c> when the id is null, empty or only code points of the White_Space set of the Trim normalizer, otherwise the id
    /// unchanged (an id with other characters is not trimmed). Every later use takes this value.
    /// </summary>
    internal static string? CanonicalizeContextId(string? contextId)
    {
        if (string.IsNullOrEmpty(contextId))
        {
            return null;
        }

        foreach (var c in contextId)
        {
            if (!IsWhiteSpace(c))
            {
                return contextId;
            }
        }

        return null;
    }

    /// <summary>The strict UTF-8 octets of a canonical tenant id: none is zero octets.</summary>
    internal static byte[] EncodeContextId(string? effectiveContextId, string? label)
    {
        return effectiveContextId is null
            ? Array.Empty<byte>()
            : EncodeLimited(effectiveContextId, MaxContextIdOctets, "the tenant id", label);
    }

    private static byte[] EncodeLabel(string label) =>
        EncodeLimited(label, MaxLabelOctets, "the label", label: null);

    private static byte[] EncodeNormalizedValue(string normalized, string label) =>
        EncodeLimited(normalized, MaxNormalizedValueOctets, "the normalized value", label);

    internal static byte[] FrameKeyDerivationInfo(byte[] keyDomain, byte[] contextBytes) => Concat(Field(keyDomain), Field(contextBytes));

    private static byte[] EncodeLimited(string text, int maxOctets, string what, string? label)
    {
        RequireValidUnicode(text, what, label);

        // every UTF-16 unit is at least one octet, so a longer string is too long without being encoded
        if (text.Length > maxOctets)
        {
            throw new BlindIndexException(Describe(label, $"{what} is longer than {maxOctets} octets in UTF-8"));
        }

        var bytes = StrictUtf8.GetBytes(text);
        if (bytes.Length > maxOctets)
        {
            throw new BlindIndexException(Describe(label, $"{what} is longer than {maxOctets} octets in UTF-8"));
        }

        return bytes;
    }

    private static void RequireValidUnicode(string text, string what, string? label)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                    continue;
                }

                throw new BlindIndexException(Describe(label, $"{what} is not valid Unicode"));
            }

            if (char.IsLowSurrogate(c))
            {
                throw new BlindIndexException(Describe(label, $"{what} is not valid Unicode"));
            }
        }
    }

    // The label is an attribute name and is named in a message only when it is valid and within its limit.
    private static string Describe(string? label, string detail) =>
        label is null ? $"Blind index: {detail}." : $"Blind index '{label}': {detail}.";

    private static void RequireBits(int bits)
    {
        if (bits is < MinBits or > MaxBits)
        {
            throw new ArgumentOutOfRangeException(nameof(bits), "The number of bits must be from 8 to 256.");
        }
    }

    private static void RequireDefined(BlindIndexNormalization normalization)
    {
        if (!Enum.IsDefined(normalization))
        {
            throw new ArgumentOutOfRangeException(nameof(normalization), "The normalization is not one of the defined rules.");
        }
    }

    // ---- message framing ---------------------------------------------------------------------------------------------------

    private static byte[] Frame(byte[] contextBytes, byte[] labelBytes, byte[] valueBytes) =>
        Concat(Field(DomainBytes), Field(contextBytes), Field(labelBytes), Field(valueBytes));

    private static byte[] Field(byte[] octets)
    {
        var field = new byte[4 + octets.Length];
        BinaryPrimitives.WriteUInt32BigEndian(field, (uint)octets.Length);
        octets.CopyTo(field, 4);
        return field;
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(p => p.Length)];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }

        return result;
    }

    // ---- normalizers ---------------------------------------------------------------------------------------------------------

    // The value has been checked to be valid Unicode. Every rule works on UTF-16 units that are code points of the BMP
    // (white space, ASCII letters, ASCII digits), so a surrogate pair is never split or matched.
    private static string ApplyNormalization(string value, BlindIndexNormalization normalization) => normalization switch
    {
        BlindIndexNormalization.None => value,
        BlindIndexNormalization.Trim => TrimWhiteSpace(value),
        BlindIndexNormalization.AsciiLowercase => LowercaseAscii(value),
        BlindIndexNormalization.Email => LowercaseAscii(TrimWhiteSpace(value)),
        BlindIndexNormalization.DigitsOnly => KeepAsciiDigits(value),
        _ => throw new ArgumentOutOfRangeException(nameof(normalization), "The normalization is not one of the defined rules.")
    };

    // The 25 code points of the Unicode White_Space property. Not char.IsWhiteSpace (it differs by platform and version of Unicode)
    // and not string.Trim().
    private static bool IsWhiteSpace(char c) => c is
        (>= '\u0009' and <= '\u000D') or '\u0020' or '\u0085' or '\u00A0' or '\u1680'
        or (>= '\u2000' and <= '\u200A') or '\u2028' or '\u2029' or '\u202F' or '\u205F' or '\u3000';

    private static string TrimWhiteSpace(string value)
    {
        var start = 0;
        var end = value.Length;
        while (start < end && IsWhiteSpace(value[start]))
        {
            start++;
        }

        while (end > start && IsWhiteSpace(value[end - 1]))
        {
            end--;
        }

        return start == 0 && end == value.Length ? value : value.Substring(start, end - start);
    }

    private static string LowercaseAscii(string value)
    {
        var index = 0;
        while (index < value.Length && !(value[index] is >= 'A' and <= 'Z'))
        {
            index++;
        }

        if (index == value.Length)
        {
            return value;
        }

        return string.Create(value.Length, value, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var c = source[i];
                span[i] = c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
            }
        });
    }

    private static string KeepAsciiDigits(string value)
    {
        var count = 0;
        foreach (var c in value)
        {
            if (c is >= '0' and <= '9')
            {
                count++;
            }
        }

        if (count == value.Length)
        {
            return value;
        }

        return string.Create(count, value, static (span, source) =>
        {
            var next = 0;
            foreach (var c in source)
            {
                if (c is >= '0' and <= '9')
                {
                    span[next++] = c;
                }
            }
        });
    }
}
