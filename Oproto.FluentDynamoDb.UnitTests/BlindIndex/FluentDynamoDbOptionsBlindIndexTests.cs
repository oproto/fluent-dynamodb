using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex;

/// <summary>
/// The registry of blind index hashers in <see cref="FluentDynamoDbOptions"/> (decision 34): the default provider and named
/// providers, validation, immutability and the key-version snapshot (7.8).
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class FluentDynamoDbOptionsBlindIndexTests
{
    private static LocalBlindIndexHasher Local(params int[] versions) =>
        new(versions.ToDictionary(v => v, v => Enumerable.Range(v, 32).Select(i => (byte)i).ToArray()));

    [Fact]
    public void NewOptions_HaveNoBlindIndexHasher()
    {
        var options = new FluentDynamoDbOptions();

        options.BlindIndexHasher.Should().BeNull();
        options.GetBlindIndexHasher(null).Should().BeNull();
        options.GetBlindIndexHasher("local").Should().BeNull();
    }

    [Fact]
    public void WithBlindIndex_RegistersTheDefaultProvider()
    {
        var hasher = Local(1);

        var options = new FluentDynamoDbOptions().WithBlindIndex(hasher);

        options.BlindIndexHasher.Should().BeSameAs(hasher);
        options.GetBlindIndexHasher(null).Should().BeSameAs(hasher);
        options.GetBlindIndexHasher("local").Should().BeNull("a null name is the default provider only");
    }

    [Fact]
    public void WithBlindIndex_Named_RegistersANamedProvider_NextToTheDefault()
    {
        var kms = Local(1);
        var local = Local(2);

        var options = new FluentDynamoDbOptions().WithBlindIndex(kms).WithBlindIndex("local", local);

        options.GetBlindIndexHasher(null).Should().BeSameAs(kms);
        options.GetBlindIndexHasher("local").Should().BeSameAs(local);
        options.BlindIndexHasher.Should().BeSameAs(kms);
    }

    [Fact]
    public void WithBlindIndex_NamedWithoutADefault_LeavesTheDefaultEmpty()
    {
        var options = new FluentDynamoDbOptions().WithBlindIndex("local", Local(1));

        options.BlindIndexHasher.Should().BeNull();
        options.GetBlindIndexHasher(null).Should().BeNull();
        options.GetBlindIndexHasher("local").Should().NotBeNull();
    }

    [Fact]
    public void WithBlindIndex_NullClearsTheDefaultProvider_UnlikeWithEncryption()
    {
        var options = new FluentDynamoDbOptions().WithBlindIndex(Local(1)).WithBlindIndex("local", Local(2));

        var cleared = options.WithBlindIndex((IBlindIndexHasher?)null);

        cleared.BlindIndexHasher.Should().BeNull();
        cleared.GetBlindIndexHasher("local").Should().NotBeNull("only the default provider is cleared");
        options.BlindIndexHasher.Should().NotBeNull("the options object that was cloned is unchanged");
    }

    [Fact]
    public void WithBlindIndex_ReturnsANewInstance_AndTheOriginalIsUnchanged()
    {
        var original = new FluentDynamoDbOptions().WithBlindIndex(Local(1));
        var replacement = Local(2);

        var changed = original.WithBlindIndex(replacement);
        var named = original.WithBlindIndex("n", Local(3));

        changed.Should().NotBeSameAs(original);
        named.Should().NotBeSameAs(original);
        original.BlindIndexHasher.Should().NotBeSameAs(replacement);
        original.GetBlindIndexHasher("n").Should().BeNull();
    }

    [Fact]
    public void WithBlindIndex_Named_RegisteringANameTwiceReplacesIt_InTheNewOptionsOnly()
    {
        var first = Local(1);
        var second = Local(2);
        var options = new FluentDynamoDbOptions().WithBlindIndex("local", first);

        var replaced = options.WithBlindIndex("local", second);

        replaced.GetBlindIndexHasher("local").Should().BeSameAs(second);
        options.GetBlindIndexHasher("local").Should().BeSameAs(first);
    }

    [Fact]
    public void WithBlindIndex_Names_AreComparedOrdinally()
    {
        var options = new FluentDynamoDbOptions().WithBlindIndex("Local", Local(1));

        options.GetBlindIndexHasher("Local").Should().NotBeNull();
        options.GetBlindIndexHasher("local").Should().BeNull();
        options.GetBlindIndexHasher("LOCAL").Should().BeNull();
        options.GetBlindIndexHasher("Local ").Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\u3000")]
    public void WithBlindIndex_Named_ABlankName_IsRejected(string name)
    {
        var act = () => new FluentDynamoDbOptions().WithBlindIndex(name, Local(1));
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void WithBlindIndex_Named_ANullName_IsRejected()
    {
        var act = () => new FluentDynamoDbOptions().WithBlindIndex(null!, Local(1));
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void WithBlindIndex_Named_ANameOf64CharactersIsAccepted_AndOf65IsRejected()
    {
        var options = new FluentDynamoDbOptions().WithBlindIndex(new string('n', 64), Local(1));
        options.GetBlindIndexHasher(new string('n', 64)).Should().NotBeNull();

        var act = () => new FluentDynamoDbOptions().WithBlindIndex(new string('n', 65), Local(1));
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void WithBlindIndex_Named_ANullHasher_IsRejected_ItDoesNotClear()
    {
        var options = new FluentDynamoDbOptions().WithBlindIndex("local", Local(1));

        var act = () => options.WithBlindIndex("local", null!);

        act.Should().Throw<ArgumentNullException>();
        options.GetBlindIndexHasher("local").Should().NotBeNull();
    }

    // ---- the key-version snapshot (7.8) ----------------------------------------------------------------------------

    public static IEnumerable<object[]> InvalidKeyVersionSets() => new[]
    {
        new object[] { Array.Empty<int>() },
        new object[] { new[] { 1, 1 } },
        new object[] { new[] { 0 } },
        new object[] { new[] { 1, -2 } },
    };

    [Theory]
    [MemberData(nameof(InvalidKeyVersionSets))]
    public void WithBlindIndex_ARejectedKeyVersionSet_IsAnArgumentException(int[] versions)
    {
        var hasher = new MutableKeyVersionsHasher(versions);

        ((Action)(() => new FluentDynamoDbOptions().WithBlindIndex(hasher))).Should().Throw<ArgumentException>();
        ((Action)(() => new FluentDynamoDbOptions().WithBlindIndex("n", hasher))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void WithBlindIndex_ANullKeyVersionsList_IsAnArgumentException()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(new byte[32]));
        var nullList = new NullKeyVersionsHasher();

        ((Action)(() => new FluentDynamoDbOptions().WithBlindIndex(nullList))).Should().Throw<ArgumentException>();
        new FluentDynamoDbOptions().WithBlindIndex(hasher).BlindIndexHasher.Should().BeSameAs(hasher);
    }

    [Fact]
    public void WithBlindIndex_ReadsKeyVersionsOnce_ASnapshot_SoALaterChangeChangesNothing()
    {
        var hasher = new MutableKeyVersionsHasher(1, 2);
        var options = new FluentDynamoDbOptions().WithBlindIndex(hasher).WithBlindIndex("n", hasher);

        hasher.Versions.Clear();
        hasher.Versions.Add(9);

        options.GetBlindIndexKeyVersions(null).Should().Equal(1, 2);
        options.GetBlindIndexKeyVersions("n").Should().Equal(1, 2);
    }

    [Fact]
    public void EachRegisteredHasher_HasItsOwnKeyVersionSnapshot_AndTheSameVersionNumberResolvesPerProvider()
    {
        var options = new FluentDynamoDbOptions()
            .WithBlindIndex(Local(1, 2))
            .WithBlindIndex("local", Local(2, 5));

        options.GetBlindIndexKeyVersions(null).Should().Equal(1, 2);
        options.GetBlindIndexKeyVersions("local").Should().Equal(2, 5);
        options.GetBlindIndexKeyVersions("missing").Should().BeNull();
    }

    [Fact]
    public void BlindIndexRegistry_IsPreservedByTheOtherWithMethods_AndTheyPreserveIt()
    {
        var hasher = Local(1);
        var named = Local(2);
        var options = new FluentDynamoDbOptions().WithBlindIndex(hasher).WithBlindIndex("n", named);

        var chained = options.WithLogger(null).UseConsistentRead().WithEncryption(null).WithBlobStorage(null);

        chained.BlindIndexHasher.Should().BeSameAs(hasher);
        chained.GetBlindIndexHasher("n").Should().BeSameAs(named);
        chained.GetBlindIndexKeyVersions(null).Should().Equal(1);
        new FluentDynamoDbOptions().WithLogger(null).WithBlindIndex(hasher).UseConsistentRead().BlindIndexHasher.Should().BeSameAs(hasher);
    }

    [Fact]
    public void BlindIndexRegistry_DoesNotChangeTheOtherOptions()
    {
        var options = new FluentDynamoDbOptions().WithBlindIndex(Local(1));

        options.FieldEncryptor.Should().BeNull();
        options.BlobStorageProvider.Should().BeNull();
        options.DefaultConsistentRead.Should().BeNull();
        options.DefaultKeyInputMode.Should().Be(KeyInputMode.Auto);
    }

    private sealed class NullKeyVersionsHasher : IBlindIndexHasher
    {
        public IReadOnlyList<int> KeyVersions => null!;

        public Task<byte[]> ComputeMacAsync(ReadOnlyMemory<byte> message, int keyVersion, string? effectiveContextId,
            CancellationToken cancellationToken = default) => Task.FromResult(new byte[32]);
    }
}
