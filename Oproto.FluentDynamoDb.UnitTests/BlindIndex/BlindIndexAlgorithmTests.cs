using System.Globalization;
using System.Numerics;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex;

/// <summary>
/// Behavior of <see cref="BlindIndexAlgorithm"/> beyond the vectors: the normalizers over every code point, the canonical
/// context id, truncation, the order of the checks of the specification (7.8), the check of the hasher result and the replacement
/// of every hasher failure.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexAlgorithmTests
{
    private static readonly int[] TrimmedCodePoints =
    {
        0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x20, 0x85, 0xA0, 0x1680,
        0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007, 0x2008, 0x2009, 0x200A,
        0x2028, 0x2029, 0x202F, 0x205F, 0x3000
    };

    private const string Sentinel = "\ud800"; // a lone high surrogate

    private static LocalBlindIndexHasher NewHasher(bool requireContextId = false) =>
        new(new Dictionary<int, byte[]> { [1] = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray(), [2] = Enumerable.Range(32, 32).Select(i => (byte)i).ToArray() },
            requireContextId);

    private static IEnumerable<string> AllScalarValues()
    {
        for (var cp = 0; cp <= 0x10FFFF; cp++)
        {
            if (cp is >= 0xD800 and <= 0xDFFF) continue;
            yield return char.ConvertFromUtf32(cp);
        }
    }

    // ---- normalizers ----------------------------------------------------------------------------------------------

    [Fact]
    public void Trim_RemovesExactlyThe25WhiteSpaceCodePoints_AtBothEnds()
    {
        TrimmedCodePoints.Should().HaveCount(25);
        foreach (var s in AllScalarValues())
        {
            var cp = char.ConvertToUtf32(s, 0);
            var normalized = BlindIndexAlgorithm.Normalize(s + "a" + s, BlindIndexNormalization.Trim);
            normalized.Should().Be(TrimmedCodePoints.Contains(cp) ? "a" : s + "a" + s, $"U+{cp:X4}");
        }
    }

    [Fact]
    public void Trim_DoesNotRemoveInnerWhiteSpace_AndRepeats()
    {
        BlindIndexAlgorithm.Normalize(" \u00a0 a b \u3000\t", BlindIndexNormalization.Trim).Should().Be("a b");
        // U+001C to U+001F are removed by Python str.strip and are not White_Space
        BlindIndexAlgorithm.Normalize("\u001fa\u001f", BlindIndexNormalization.Trim).Should().Be("\u001fa\u001f");
        // U+200B (zero width space) and U+FEFF are not White_Space
        BlindIndexAlgorithm.Normalize("\u200ba\ufeff", BlindIndexNormalization.Trim).Should().Be("\u200ba\ufeff");
    }

    [Fact]
    public void AsciiLowercase_ChangesExactly26CodePoints()
    {
        var changed = 0;
        foreach (var s in AllScalarValues())
        {
            var cp = char.ConvertToUtf32(s, 0);
            var normalized = BlindIndexAlgorithm.Normalize(s, BlindIndexNormalization.AsciiLowercase);
            if (normalized != s)
            {
                changed++;
                cp.Should().BeInRange('A', 'Z');
                normalized.Should().Be(char.ConvertFromUtf32(cp + 32));
            }
        }
        changed.Should().Be(26);
    }

    [Fact]
    public void DigitsOnly_KeepsExactly10CodePoints()
    {
        var kept = 0;
        foreach (var s in AllScalarValues())
        {
            var normalized = BlindIndexAlgorithm.Normalize(s, BlindIndexNormalization.DigitsOnly);
            if (normalized != null)
            {
                kept++;
                normalized.Should().Be(s);
                s[0].Should().BeInRange('0', '9');
            }
        }
        kept.Should().Be(10);
    }

    [Fact]
    public void Normalizers_FollowTheDefinitions()
    {
        BlindIndexAlgorithm.Normalize("Ä", BlindIndexNormalization.AsciiLowercase).Should().Be("Ä", "no Unicode case mapping");
        BlindIndexAlgorithm.Normalize("ÄÖ@Example.COM", BlindIndexNormalization.Email).Should().Be("ÄÖ@example.com");
        BlindIndexAlgorithm.Normalize("  Alice@Example.COM ", BlindIndexNormalization.Email).Should().Be("alice@example.com");
        BlindIndexAlgorithm.Normalize("a+b.c@x.org", BlindIndexNormalization.Email).Should().Be("a+b.c@x.org", "nothing else: no plus-address handling, no dot removal");
        BlindIndexAlgorithm.Normalize("123-45-6789", BlindIndexNormalization.DigitsOnly).Should().Be("123456789");
        BlindIndexAlgorithm.Normalize("1\u0661\uff12", BlindIndexNormalization.DigitsOnly).Should().Be("1", "other decimal digits are dropped");
        BlindIndexAlgorithm.Normalize("Jos\u00e9", BlindIndexNormalization.None).Should().Be("Jos\u00e9");
        BlindIndexAlgorithm.Normalize("Jose\u0301", BlindIndexNormalization.None).Should().Be("Jose\u0301", "no Unicode normalization form is applied");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Normalizers_DoNotDependOnTheCurrentCulture(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            // under tr-TR a culture-sensitive lowercase would turn 'I' into U+0131
            BlindIndexAlgorithm.Normalize("TITLE I\u0130", BlindIndexNormalization.AsciiLowercase).Should().Be("title i\u0130");
            BlindIndexAlgorithm.Normalize(" MAIL@X.COM ", BlindIndexNormalization.Email).Should().Be("mail@x.com");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData(BlindIndexNormalization.None)]
    [InlineData(BlindIndexNormalization.Trim)]
    [InlineData(BlindIndexNormalization.AsciiLowercase)]
    [InlineData(BlindIndexNormalization.Email)]
    [InlineData(BlindIndexNormalization.DigitsOnly)]
    public void EveryNormalizer_IsIdempotent(BlindIndexNormalization normalization)
    {
        foreach (var input in new[] { "  Alice@Example.COM ", "123-45-6789", "\u00a0 x \u3000", "Ä\u0661ö1", "plain", "a  b" })
        {
            var once = BlindIndexAlgorithm.Normalize(input, normalization);
            var twice = BlindIndexAlgorithm.Normalize(once, normalization);
            twice.Should().Be(once);
        }
    }

    [Fact]
    public void Normalize_NullEmptyAndNormalizedEmpty_AreNull()
    {
        BlindIndexAlgorithm.Normalize(null, BlindIndexNormalization.None).Should().BeNull();
        BlindIndexAlgorithm.Normalize("", BlindIndexNormalization.None).Should().BeNull();
        BlindIndexAlgorithm.Normalize(" \t\u3000", BlindIndexNormalization.Trim).Should().BeNull();
        BlindIndexAlgorithm.Normalize("n/a", BlindIndexNormalization.DigitsOnly).Should().BeNull();
        BlindIndexAlgorithm.Normalize(" ", BlindIndexNormalization.None).Should().Be(" ", "None does not trim");
    }

    [Fact]
    public void Normalize_LoneSurrogate_IsAnError_EvenWhenTheNormalizerWouldDropIt()
    {
        foreach (var normalization in Enum.GetValues<BlindIndexNormalization>())
        {
            var act = () => BlindIndexAlgorithm.Normalize("1" + Sentinel, normalization);
            act.Should().Throw<BlindIndexException>();
        }
        var low = () => BlindIndexAlgorithm.Normalize("\udc00", BlindIndexNormalization.None);
        low.Should().Throw<BlindIndexException>();
        // a valid surrogate pair is a valid scalar value
        BlindIndexAlgorithm.Normalize("\ud83d\ude00", BlindIndexNormalization.None).Should().Be("\ud83d\ude00");
    }

    [Fact]
    public void Normalize_UndefinedNormalizer_IsRejected()
    {
        var act = () => BlindIndexAlgorithm.Normalize("x", (BlindIndexNormalization)99);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // ---- the message ------------------------------------------------------------------------------------------------

    [Fact]
    public void BuildMessage_UsesTheCanonicalContextId()
    {
        var none = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "x");
        BlindIndexAlgorithm.BuildMessage("", "ssn_idx", "x").Should().Equal(none);
        BlindIndexAlgorithm.BuildMessage(" \t\u00a0\u3000", "ssn_idx", "x").Should().Equal(none);
        BlindIndexAlgorithm.BuildMessage(" a ", "ssn_idx", "x").Should().NotEqual(none, "an id with other characters is not trimmed");
        BlindIndexAlgorithm.BuildMessage(" a ", "ssn_idx", "x").Should().NotEqual(BlindIndexAlgorithm.BuildMessage("a", "ssn_idx", "x"));
    }

    [Fact]
    public void BuildMessage_LimitsAreInUtf8Octets_NotCharacters()
    {
        // 256 two-octet characters are 512 octets: accepted. 257 are 514: rejected.
        BlindIndexAlgorithm.BuildMessage(new string('é', 256), "l", "x").Should().NotBeEmpty();
        var context = () => BlindIndexAlgorithm.BuildMessage(new string('é', 257), "l", "x");
        context.Should().Throw<BlindIndexException>();
        BlindIndexAlgorithm.BuildMessage(null, new string('l', 255), "x").Should().NotBeEmpty();
        var label = () => BlindIndexAlgorithm.BuildMessage(null, new string('l', 256), "x");
        label.Should().Throw<BlindIndexException>();
        BlindIndexAlgorithm.BuildMessage(null, "l", new string('a', 2048)).Should().HaveCount(4 + 36 + 4 + 4 + 1 + 4 + 2048);
        var value = () => BlindIndexAlgorithm.BuildMessage(null, "l", new string('a', 2049));
        value.Should().Throw<BlindIndexException>();
        // the whole message of the largest valid input is 2867 octets, below the 4096 octets of kms:GenerateMac
        BlindIndexAlgorithm.BuildMessage(new string('c', 512), new string('l', 255), new string('a', 2048)).Should().HaveCount(2867);
    }

    [Fact]
    public void BuildMessage_InvalidUnicode_IsAnError_InEveryField()
    {
        ((Action)(() => BlindIndexAlgorithm.BuildMessage(Sentinel, "l", "x"))).Should().Throw<BlindIndexException>();
        ((Action)(() => BlindIndexAlgorithm.BuildMessage(null, "l" + Sentinel, "x"))).Should().Throw<BlindIndexException>();
        ((Action)(() => BlindIndexAlgorithm.BuildMessage(null, "l", "x" + Sentinel))).Should().Throw<BlindIndexException>();
        ((Action)(() => BlindIndexAlgorithm.BuildMessage(null, null!, "x"))).Should().Throw<ArgumentNullException>();
        ((Action)(() => BlindIndexAlgorithm.BuildMessage(null, "l", null!))).Should().Throw<ArgumentNullException>();
    }

    // ---- truncation and text ------------------------------------------------------------------------------------------

    private static byte[] Tag(int seed) => Enumerable.Range(0, 32).Select(i => (byte)((i * 37 + seed * 11 + 5) & 0xFF)).ToArray();

    [Fact]
    public void FormatStoredValue_EveryLength_IsTheTopBitsOfTheTag_AsLowercaseHexWithoutPrefix()
    {
        foreach (var seed in new[] { 0, 1, 7, 200 })
        {
            var tag = Tag(seed);
            var full = new BigInteger(tag, isUnsigned: true, isBigEndian: true);
            for (var bits = 8; bits <= 256; bits++)
            {
                var text = BlindIndexAlgorithm.FormatStoredValue(tag, bits);

                text.Should().HaveLength((bits + 3) / 4, $"bits {bits}");
                text.Should().MatchRegex("^[0-9a-f]+$", $"bits {bits}");
                BigInteger.Parse("0" + text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
                    .Should().Be(full >> (256 - bits), $"bits {bits}: the top {bits} bits of the tag");
            }
        }
    }

    [Fact]
    public void FormatStoredValue_ShorterTexts_ArePrefixesOfTheFullText_WhenWholeHexDigits()
    {
        var tag = Tag(3);
        var full = BlindIndexAlgorithm.FormatStoredValue(tag, 256);
        full.Should().HaveLength(64);
        for (var bits = 8; bits <= 256; bits += 4)
        {
            full.Should().StartWith(BlindIndexAlgorithm.FormatStoredValue(tag, bits));
        }
    }

    [Theory]
    [InlineData(7)]
    [InlineData(257)]
    [InlineData(0)]
    [InlineData(-1)]
    public void FormatStoredValue_BitsOutsideTheRange_IsRejected(int bits)
    {
        var act = () => BlindIndexAlgorithm.FormatStoredValue(Tag(0), bits);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    public void FormatStoredValue_ATagThatIsNot32Octets_IsRejected(int length)
    {
        var act = () => BlindIndexAlgorithm.FormatStoredValue(new byte[length], 256);
        act.Should().Throw<ArgumentException>();
    }

    // ---- ComputeStoredValueAsync ---------------------------------------------------------------------------------

    private static Task<string?> Compute(IBlindIndexHasher hasher, string? contextId = null, string label = "ssn_idx",
        BlindIndexNormalization normalization = BlindIndexNormalization.None, int bits = 256, int keyVersion = 1,
        string? value = "123-45-6789", CancellationToken ct = default) =>
        BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, contextId, label, normalization, bits, keyVersion, value, ct);

    [Fact]
    public async Task EachOfLabelContextAndKeyVersion_ChangesTheDigest()
    {
        var hasher = NewHasher();
        var baseline = await Compute(hasher);

        (await Compute(hasher, label: "other_idx")).Should().NotBe(baseline);
        (await Compute(hasher, contextId: "tenant-a")).Should().NotBe(baseline);
        (await Compute(hasher, keyVersion: 2)).Should().NotBe(baseline);
        (await Compute(hasher, value: "123-45-6780")).Should().NotBe(baseline);
    }

    [Fact]
    public async Task TwoKeyVersions_GiveTwoUnrelatedTextsOfTheSameShape_WithoutAVersionPrefix()
    {
        var hasher = NewHasher();
        var v1 = await Compute(hasher, keyVersion: 1);
        var v2 = await Compute(hasher, keyVersion: 2);

        v1.Should().MatchRegex("^[0-9a-f]{64}$");
        v2.Should().MatchRegex("^[0-9a-f]{64}$");
        v1.Should().NotBe(v2);
        v1![..8].Should().NotBe(v2![..8]);
    }

    [Fact]
    public async Task NullEmptyAndWhiteSpaceOnlyContextIds_GiveTheSameDigest_AndTheHasherReceivesNull()
    {
        var recording = new RecordingBlindIndexHasher(NewHasher());

        var results = new[]
        {
            await Compute(recording, contextId: null),
            await Compute(recording, contextId: ""),
            await Compute(recording, contextId: " "),
            await Compute(recording, contextId: " \t\u00a0\u3000\u2028")
        };

        results.Distinct().Should().HaveCount(1);
        recording.Calls.Should().HaveCount(4).And.OnlyContain(c => c.EffectiveContextId == null);
    }

    [Fact]
    public async Task AContextIdWithOtherCharacters_IsPassedUnchanged()
    {
        var recording = new RecordingBlindIndexHasher(NewHasher());

        await Compute(recording, contextId: " tenant-a ");

        recording.Calls.Single().EffectiveContextId.Should().Be(" tenant-a ");
    }

    [Fact]
    public async Task RequireContextId_RejectsNullEmptyAndWhiteSpaceOnly_AndAcceptsATenant()
    {
        var hasher = NewHasher(requireContextId: true);

        foreach (var context in new string?[] { null, "", " ", "\t\u3000" })
        {
            var act = () => Compute(hasher, contextId: context);
            await act.Should().ThrowAsync<BlindIndexException>();
        }
        (await Compute(hasher, contextId: "tenant-a")).Should().NotBeNull();
    }

    [Fact]
    public async Task RequireContextId_DoesNotRejectAnEmptyValue_BecauseNoKeyIsNeeded()
    {
        (await Compute(NewHasher(requireContextId: true), contextId: null, value: "")).Should().BeNull();
    }

    // ---- order of the checks (7.8) --------------------------------------------------------------------------------------

    [Fact]
    public async Task Order_BitsIsCheckedFirst()
    {
        var hasher = new RecordingBlindIndexHasher(NewHasher());
        // an invalid context id, an invalid label and an invalid value as well: bits still decides
        var act = () => Compute(hasher, contextId: Sentinel, label: new string('l', 300), bits: 7, value: Sentinel);
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        var none = () => Compute(hasher, bits: 257, value: null);
        await none.Should().ThrowAsync<ArgumentOutOfRangeException>("bits is checked even when the value would give no index");
        hasher.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Order_ContextLabelAndValueAreValidated_BeforeNoIndex()
    {
        var hasher = new RecordingBlindIndexHasher(NewHasher());

        // a null or empty value would be "no index", but an invalid context id or label is an error first
        foreach (var act in new Func<Task>[]
        {
            () => Compute(hasher, contextId: new string('c', 513), value: null),
            () => Compute(hasher, contextId: Sentinel, value: ""),
            () => Compute(hasher, label: new string('l', 256), value: ""),
            () => Compute(hasher, label: "l" + Sentinel, value: null),
            () => Compute(hasher, value: Sentinel),
            () => Compute(hasher, normalization: BlindIndexNormalization.DigitsOnly, value: "1" + Sentinel)
        })
        {
            await act.Should().ThrowAsync<BlindIndexException>();
        }
        hasher.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Order_TheNormalizedLimitComesAfterTheNormalizer_AndBeforeNoIndex()
    {
        var hasher = new RecordingBlindIndexHasher(NewHasher());

        // a 2049-octet raw value that DigitsOnly reduces to nothing is no index, not an error
        (await Compute(hasher, normalization: BlindIndexNormalization.DigitsOnly, value: new string('a', 5000))).Should().BeNull();
        // 2048 digits plus junk is accepted, 2049 digits is an error
        (await Compute(hasher, normalization: BlindIndexNormalization.DigitsOnly, value: new string('1', 2048) + "xx")).Should().NotBeNull();
        var act = () => Compute(hasher, normalization: BlindIndexNormalization.DigitsOnly, value: new string('1', 2049));
        await act.Should().ThrowAsync<BlindIndexException>();
        hasher.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task NoIndex_NeverObtainsAKey_EvenWhenTheHasherWouldFail()
    {
        var failing = new DelegateBlindIndexHasher((_, _, _, _) => throw new InvalidOperationException("must not be called"));

        (await Compute(failing, value: null)).Should().BeNull();
        (await Compute(failing, value: "")).Should().BeNull();
        (await Compute(failing, normalization: BlindIndexNormalization.Trim, value: "  ")).Should().BeNull();
        failing.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task ARejectedKeyVersion_IsNotAnErrorForNoIndex_ButIsOneWhenAKeyIsNeeded()
    {
        var hasher = NewHasher();

        (await Compute(hasher, keyVersion: 0, value: null)).Should().BeNull("the key is obtained in the last step");
        var act = () => Compute(hasher, keyVersion: 0);
        await act.Should().ThrowAsync<BlindIndexException>();
        var unknown = () => Compute(hasher, keyVersion: 3);
        await unknown.Should().ThrowAsync<BlindIndexException>();
        var negative = () => Compute(hasher, keyVersion: -1);
        await negative.Should().ThrowAsync<BlindIndexException>();
    }

    [Fact]
    public async Task Arguments_AreChecked()
    {
        var nullHasher = () => Compute(null!);
        await nullHasher.Should().ThrowAsync<ArgumentNullException>();
        var nullLabel = () => Compute(NewHasher(), label: null!);
        await nullLabel.Should().ThrowAsync<ArgumentNullException>();
        var undefined = () => Compute(NewHasher(), normalization: (BlindIndexNormalization)99);
        await undefined.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    // ---- the result of the hasher -----------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    public async Task AMacThatIsNot32Octets_IsRejected_AndNeverUsed(int length)
    {
        var mac = Enumerable.Range(0, length).Select(i => (byte)(0xA0 + i)).ToArray();
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(mac));

        var act = () => Compute(hasher);

        var thrown = await act.Should().ThrowAsync<BlindIndexException>();
        if (length > 0)
        {
            thrown.Which.Message.Should().NotContain(BlindIndexVectors.Lower(mac));
        }
        thrown.Which.InnerException.Should().BeNull();
    }

    [Fact]
    public async Task ANullMac_IsRejected()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult<byte[]>(null!));

        var act = () => Compute(hasher);

        await act.Should().ThrowAsync<BlindIndexException>();
    }

    [Fact]
    public async Task ANullTask_IsRejected()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => null!);

        var act = () => Compute(hasher);

        await act.Should().ThrowAsync<BlindIndexException>();
    }

    [Fact]
    public async Task EveryHasherFailure_IsReplacedBySanitizedBlindIndexException()
    {
        var failures = new Func<Exception>[]
        {
            () => new InvalidOperationException("secret-text 123-45-6789"),
            () => new AggregateException(new InvalidOperationException("inner 123-45-6789")),
            () => new ArgumentOutOfRangeException("keyVersion", "bad 123-45-6789"),
            () => new KeyNotFoundException("missing 123-45-6789")
        };
        foreach (var make in failures)
        {
            // thrown synchronously, and thrown inside the returned task
            foreach (var hasher in new[]
            {
                new DelegateBlindIndexHasher((_, _, _, _) => throw make()),
                new DelegateBlindIndexHasher((_, _, _, _) => Task.FromException<byte[]>(make())),
                new DelegateBlindIndexHasher(async (_, _, _, _) => { await Task.Yield(); throw make(); })
            })
            {
                var act = () => Compute(hasher);

                var thrown = (await act.Should().ThrowAsync<BlindIndexException>()).Which;
                thrown.InnerException.Should().BeNull();
                thrown.Data.Count.Should().Be(0);
                thrown.Message.Should().NotContain("123-45-6789").And.NotContain("secret-text").And.NotContain("missing");
                thrown.Message.Should().Contain("ssn_idx", "the message names the index");
                thrown.Message.Should().Contain(make().GetType().Name, "and the type of the cause");
            }
        }
    }

    [Fact]
    public async Task ABlindIndexExceptionOfTheHasher_PassesThroughUnchanged()
    {
        // LocalBlindIndexHasher(requireContextId) throws it; its message must stay
        var act = () => Compute(NewHasher(requireContextId: true), contextId: null);

        var thrown = (await act.Should().ThrowAsync<BlindIndexException>()).Which;
        thrown.Message.Should().Contain("tenant id is required");
    }

    [Fact]
    public async Task Cancellation_IsABareOperationCanceledException_NeverWrapped()
    {
        var failing = new DelegateBlindIndexHasher((_, _, _, _) =>
            throw new OperationCanceledException("cause message 123-45-6789", new InvalidOperationException("inner 123-45-6789")));

        var act = () => Compute(failing);

        var thrown = (await act.Should().ThrowAsync<OperationCanceledException>()).Which;
        thrown.Should().NotBeAssignableTo<BlindIndexException>();
        thrown.InnerException.Should().BeNull();
        thrown.Message.Should().NotContain("123-45-6789");
        thrown.Data.Count.Should().Be(0);
    }

    [Fact]
    public async Task ACancelledTask_OfTheHasher_IsABareOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var hasher = new DelegateBlindIndexHasher((_, _, _, ct) => Task.FromCanceled<byte[]>(ct));

        var act = () => Compute(hasher, ct: cts.Token);

        var thrown = (await act.Should().ThrowAsync<OperationCanceledException>()).Which;
        thrown.InnerException.Should().BeNull();
    }

    [Fact]
    public async Task ACancelledToken_StopsBeforeTheHasherIsCalled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var hasher = new RecordingBlindIndexHasher(NewHasher());

        var act = () => Compute(hasher, ct: cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        hasher.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task TheMessageThatTheHasherReceives_IsTheMessageOfTheSpecification()
    {
        var recording = new RecordingBlindIndexHasher(NewHasher());

        await Compute(recording, contextId: "tenant-a", label: "email_idx", normalization: BlindIndexNormalization.Email, value: " A@B.C ");

        recording.Calls.Single().Message.Should().Equal(BlindIndexAlgorithm.BuildMessage("tenant-a", "email_idx", "a@b.c"));
    }

    [Fact]
    public async Task ComputeStoredValue_IsDeterministic()
    {
        var hasher = NewHasher();

        (await Compute(hasher)).Should().Be(await Compute(hasher));
    }
}
