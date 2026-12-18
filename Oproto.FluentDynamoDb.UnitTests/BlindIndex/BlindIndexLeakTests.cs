using System.Globalization;
using System.Text;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex;

/// <summary>
/// The algorithm must never put a value, a tenant id, a key or a tag into an exception (the rule of #349, #350 and #375). In the
/// style of EncryptionFailurePathLeakTests: a marker that holds characters outside 0-9a-f ('S', 'Z', 'k', 'q', '-', '/'), so no
/// hex text (a tag, a key, a GUID) can contain it by chance, is used as the value, as the tenant id and as the bytes of a key,
/// and every string of the exception chain is searched: <c>Message</c>, <c>ToString()</c>, <c>Data</c>, every inner and every
/// <see cref="AggregateException"/> member. The tags and the derived keys that the cases compute are searched as hex as well.
/// Every case runs under en-US and de-DE.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
[Trait("Feature", "ExceptionRedaction")]
public class BlindIndexLeakTests
{
    private const string Value = "SSN-qq7/31-Zk";
    private const string Tenant = "TENANT-qq7/31-Zk";
    private static readonly string[] Markers = { Value, Tenant, "SSN-", "qq7/31", "TENANT-", "Zk" };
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

    private static LocalBlindIndexHasher NewHasher(bool requireContextId = false) =>
        new(new Dictionary<int, byte[]> { [1] = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray() }, requireContextId);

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

    private static Exception Catch(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new InvalidOperationException("The operation did not fail.");
    }

    private static void AssertNoMarker(Exception exception, string scenario, params string[] extra)
    {
        var all = Markers.Concat(extra).ToArray();
        var hits = LeakChain.ChainStrings(exception)
            .Where(entry => all.Any(m => entry.Text.Contains(m, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => $"{entry.Where}: {entry.Text}")
            .ToList();
        hits.Should().BeEmpty($"{scenario}: no value, tenant id, key or tag may reach the exception");
    }

    private static void AssertSanitized(Exception exception)
    {
        exception.Should().BeOfType<BlindIndexException>();
        exception.InnerException.Should().BeNull("a BlindIndexException has no inner exception");
        exception.Data.Count.Should().Be(0, "a BlindIndexException has no Data");
    }

    private static Task<string?> Compute(IBlindIndexHasher hasher, string? contextId, string? value,
        BlindIndexNormalization normalization = BlindIndexNormalization.None) =>
        BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, contextId, "ssn_idx", normalization, 256, 1, value);

    // ---- the input is invalid ------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task InvalidUnicodeAndTooLongInputs_LeakNothing(string culture)
    {
        var hasher = new RecordingBlindIndexHasher(NewHasher());
        var scenarios = new (string Name, Func<Task> Act)[]
        {
            ("value with a lone surrogate", () => InCulture(culture, () => Compute(hasher, Tenant, Value + "\ud800"))),
            ("value with a lone low surrogate, DigitsOnly", () => InCulture(culture, () => Compute(hasher, Tenant, Value + "\udc00", BlindIndexNormalization.DigitsOnly))),
            ("tenant id with a lone surrogate", () => InCulture(culture, () => Compute(hasher, Tenant + "\ud800", Value))),
            ("tenant id over 512 octets", () => InCulture(culture, () => Compute(hasher, Tenant + new string('c', 600), Value))),
            ("value over 2048 octets", () => InCulture(culture, () => Compute(hasher, Tenant, string.Concat(Enumerable.Repeat(Value, 200))))),
            ("tenant id over 512 octets, empty value", () => InCulture(culture, () => Compute(hasher, Tenant + new string('c', 600), null)))
        };

        foreach (var (name, act) in scenarios)
        {
            var thrown = await CatchAsync(act);
            AssertSanitized(thrown);
            AssertNoMarker(thrown, $"{name}, {culture}");
        }
        hasher.Calls.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public void NormalizeAndBuildMessage_WithInvalidInput_LeakNothing(string culture)
    {
        var scenarios = new (string Name, Action Act)[]
        {
            ("Normalize", () => InCulture(culture, () => BlindIndexAlgorithm.Normalize(Value + "\ud800", BlindIndexNormalization.Email))),
            ("BuildMessage value", () => InCulture(culture, () => BlindIndexAlgorithm.BuildMessage(Tenant, "ssn_idx", Value + "\ud800"))),
            ("BuildMessage tenant", () => InCulture(culture, () => BlindIndexAlgorithm.BuildMessage(Tenant + "\udc00", "ssn_idx", Value))),
            ("BuildMessage long value", () => InCulture(culture, () => BlindIndexAlgorithm.BuildMessage(Tenant, "ssn_idx", string.Concat(Enumerable.Repeat(Value, 200)))))
        };

        foreach (var (name, act) in scenarios)
        {
            var thrown = Catch(act);
            AssertSanitized(thrown);
            AssertNoMarker(thrown, $"{name}, {culture}");
        }
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ANonRecognizedLabel_IsNeverEchoedWhenItIsInvalid(string culture)
    {
        // the label is an attribute name and may be named in a message, but not when it is not valid or too long
        var invalid = "idx" + Value + "\ud800";
        var tooLong = Value + new string('l', 300);

        foreach (var label in new[] { invalid, tooLong })
        {
            var thrown = await CatchAsync(() => InCulture(culture, () =>
                BlindIndexAlgorithm.ComputeStoredValueAsync(NewHasher(), Tenant, label, BlindIndexNormalization.None, 256, 1, "x")));
            AssertSanitized(thrown);
            AssertNoMarker(thrown, $"label, {culture}");
        }
    }

    // ---- the hasher fails ---------------------------------------------------------------------------------------------

    private sealed class LeakyException : Exception
    {
        public LeakyException(string text, Exception? inner = null) : base(text, inner)
        {
            Data[text] = text;
            Data["value"] = text;
        }

        public override string ToString() => "LeakyException: " + Message;
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task AHasherThatFailsWithTheValueEverywhere_LeaksNothing(string culture)
    {
        var failures = new Func<Exception>[]
        {
            () => new LeakyException($"failed for {Value} of {Tenant}"),
            () => new LeakyException("outer", new InvalidOperationException($"inner {Value} {Tenant}")),
            () => new AggregateException(new LeakyException($"agg {Value}"), new InvalidOperationException(Tenant)),
            () => new InvalidOperationException(Value) { Data = { [Tenant] = Value } },
            () => new ArgumentOutOfRangeException("keyVersion", $"{Value} {Tenant}")
        };
        foreach (var make in failures)
        {
            foreach (var hasher in new IBlindIndexHasher[]
            {
                new DelegateBlindIndexHasher((_, _, _, _) => throw make()),
                new DelegateBlindIndexHasher((_, _, _, _) => Task.FromException<byte[]>(make())),
                new DelegateBlindIndexHasher(async (_, _, _, _) => { await Task.Yield(); throw make(); })
            })
            {
                var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher, Tenant, Value)));

                AssertSanitized(thrown);
                AssertNoMarker(thrown, $"hasher failure {make().GetType().Name}, {culture}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ACancelledHasher_LeaksNothing_AndIsNotWrapped(string culture)
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) =>
            throw new OperationCanceledException($"cancelled {Value} {Tenant}", new LeakyException(Value)));

        var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher, Tenant, Value)));

        thrown.Should().BeOfType<OperationCanceledException>();
        thrown.InnerException.Should().BeNull();
        AssertNoMarker(thrown, $"cancelled hasher, {culture}");
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task AnInvalidMac_IsNeitherEchoedNorUsed(string culture)
    {
        // a MAC whose bytes spell the marker, and a MAC of 33 octets: the hex of either must not be in the exception
        var spelled = Encoding.ASCII.GetBytes(Value + Tenant).Take(33).ToArray();
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(spelled));

        var thrown = await CatchAsync(() => InCulture(culture, () => Compute(hasher, Tenant, Value)));

        AssertSanitized(thrown);
        AssertNoMarker(thrown, $"invalid MAC, {culture}", BlindIndexVectors.Lower(spelled), BlindIndexVectors.Lower(spelled.Take(32).ToArray()));
    }

    // ---- LocalBlindIndexHasher --------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task LocalHasher_KeyProblems_LeakNeitherTheKeyBytesNorTheProviderMessage(string culture)
    {
        var keyThatSpellsTheMarker = Encoding.ASCII.GetBytes(Value + Tenant); // 29 octets, short on purpose
        var message = BlindIndexAlgorithm.BuildMessage(Tenant, "ssn_idx", "x");
        var providers = new Func<int, CancellationToken, Task<byte[]>>[]
        {
            (_, _) => Task.FromResult(keyThatSpellsTheMarker),
            (_, _) => throw new LeakyException($"vault failure {Value} {Tenant}"),
            (_, _) => Task.FromException<byte[]>(new LeakyException($"vault failure {Value} {Tenant}", new InvalidOperationException(Tenant))),
            (_, _) => Task.FromResult<byte[]>(null!)
        };

        foreach (var provider in providers)
        {
            var hasher = new LocalBlindIndexHasher(provider, new[] { 1 });

            var thrown = await CatchAsync(() => InCulture(culture, () => hasher.ComputeMacAsync(message, 1, Tenant)));

            AssertSanitized(thrown);
            AssertNoMarker(thrown, $"key provider, {culture}", BlindIndexVectors.Lower(keyThatSpellsTheMarker));
        }
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public void LocalHasher_ConstructorRejections_LeakNoKeyBytes(string culture)
    {
        var keyThatSpellsTheMarker = Encoding.ASCII.GetBytes(Value + Tenant);
        var thrown = Catch(() => InCulture(culture, () =>
            new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = keyThatSpellsTheMarker })));

        thrown.Should().BeAssignableTo<ArgumentException>();
        AssertNoMarker(thrown, $"short key, {culture}", BlindIndexVectors.Lower(keyThatSpellsTheMarker));
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task LocalHasher_ContextIdProblems_LeakNothing(string culture)
    {
        var hasher = NewHasher(requireContextId: true);
        var message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", "x");

        foreach (var context in new string?[] { Tenant + "\ud800", Tenant + new string('c', 600), null })
        {
            var thrown = await CatchAsync(() => InCulture(culture, () => hasher.ComputeMacAsync(message, 1, context)));

            AssertSanitized(thrown);
            AssertNoMarker(thrown, $"context id, {culture}");
        }
    }

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ARejectedKeyVersion_NamesNoValueAndNoTenant(string culture)
    {
        var hasher = NewHasher();
        var message = BlindIndexAlgorithm.BuildMessage(Tenant, "ssn_idx", "x");

        var thrown = await CatchAsync(() => InCulture(culture, () => hasher.ComputeMacAsync(message, 7, Tenant)));

        thrown.Should().BeOfType<ArgumentOutOfRangeException>();
        AssertNoMarker(thrown, $"key version, {culture}");
        var viaAlgorithm = await CatchAsync(() => InCulture(culture, () =>
            BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, Tenant, "ssn_idx", BlindIndexNormalization.None, 256, 7, Value)));
        AssertSanitized(viaAlgorithm);
        AssertNoMarker(viaAlgorithm, $"key version through the algorithm, {culture}");
    }

    // ---- the success path ---------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task TheStoredText_HoldsNoPlaintext_AndTheMessageIsNotTheStoredText(string culture)
    {
        var stored = await InCulture(culture, () => Compute(NewHasher(), Tenant, Value, BlindIndexNormalization.AsciiLowercase));

        stored.Should().MatchRegex("^[0-9a-f]{64}$");
        foreach (var marker in Markers)
        {
            stored!.Should().NotContainEquivalentOf(marker);
        }
    }

    [Fact]
    public void BlindIndexException_CannotBeBuiltWithAnInnerException_NorCarriesData()
    {
        var constructors = typeof(BlindIndexException).GetConstructors(
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        constructors.Should().NotBeEmpty();
        constructors.SelectMany(c => c.GetParameters()).Should().NotContain(p => typeof(Exception).IsAssignableFrom(p.ParameterType),
            "a BlindIndexException keeps no cause");
        typeof(BlindIndexException).IsSealed.Should().BeTrue();
    }
}
