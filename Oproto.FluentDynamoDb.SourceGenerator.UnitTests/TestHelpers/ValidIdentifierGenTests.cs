using FsCheck;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

/// <summary>
/// Plain, deterministic tests of <see cref="ValidIdentifierGen"/>: the identifiers that the FsCheck
/// property tests put into generated source are never reserved keywords.
/// </summary>
public class ValidIdentifierGenTests
{
    private const int SampleCount = 10_000;

    // A fixed seed per test and a seed pair per value from a seeded System.Random: the same values on every run.
    private static T Sample<T>(Gen<T> generator, int index, int seed)
    {
        var random = new System.Random(unchecked(seed * 1_000_003 + index));
        return Gen.Eval(1 + (index % 100), FsCheck.Random.StdGen.NewStdGen(random.Next(), random.Next()), generator);
    }

    [Theory]
    [InlineData("as")]
    [InlineData("do")]
    [InlineData("if")]
    [InlineData("in")]
    [InlineData("is")]
    [InlineData("class")]
    [InlineData("var")]
    [InlineData("record")]
    public void SanitizeKeywordGetsPrefixNotAtSign(string keyword)
    {
        var result = ValidIdentifierGen.Sanitize(keyword);

        Assert.Equal("Test" + keyword, result);
        Assert.False(ValidIdentifierGen.IsReservedWord(result));
    }

    [Fact]
    public void SanitizeEveryKeywordReturnsValidNonKeyword()
    {
        var keywords = SyntaxFacts.GetKeywordKinds()
            .Concat(SyntaxFacts.GetContextualKeywordKinds())
            .Select(SyntaxFacts.GetText)
            .Where(text => text.Length > 0 && char.IsLetter(text[0]))
            .Distinct()
            .ToList();

        Assert.Contains("as", keywords);
        Assert.Contains("do", keywords);

        foreach (var keyword in keywords)
        {
            foreach (var prefix in new[] { "Test", "gsi", "Index", "Prop", "Idx" })
            {
                var result = ValidIdentifierGen.Sanitize(keyword, prefix);

                Assert.True(ValidIdentifierGen.IsValid(result), $"'{keyword}' with prefix '{prefix}' gave '{result}'");
                Assert.False(result.StartsWith("@"), $"'{keyword}' gave '{result}'");
            }
        }
    }

    [Fact]
    public void SanitizeOfRawFsCheckStringsNeverReturnsReservedWord()
    {
        var raw = Arb.From<NonEmptyString>().Generator;

        for (var i = 0; i < SampleCount; i++)
        {
            var value = Sample(raw, i, 7).Get;

            foreach (var (prefix, allowUnderscore) in new[] { ("Test", true), ("gsi", false) })
            {
                var result = ValidIdentifierGen.Sanitize(value, prefix, allowUnderscore: allowUnderscore);

                Assert.True(ValidIdentifierGen.IsValid(result), $"'{value}' gave '{result}'");
                Assert.True(result.Length <= ValidIdentifierGen.DefaultMaxLength, $"'{value}' gave '{result}'");
            }
        }
    }

    [Fact]
    public void IdentifierNeverReturnsReservedWordFor10000Values()
    {
        var identifier = ValidIdentifierGen.Identifier();

        for (var i = 0; i < SampleCount; i++)
        {
            var value = Sample(identifier, i, 11);

            Assert.True(ValidIdentifierGen.IsValid(value), $"Generated '{value}'");
            Assert.False(ValidIdentifierGen.IsReservedWord(value), $"Generated '{value}'");
            Assert.True(value.Length is >= 1 and <= ValidIdentifierGen.DefaultMaxLength, $"Generated '{value}'");
        }
    }

    [Fact]
    public void IdentifierWithoutUnderscoreNeverContainsUnderscore()
    {
        var identifier = ValidIdentifierGen.Identifier("gsi", allowUnderscore: false);

        for (var i = 0; i < SampleCount; i++)
        {
            var value = Sample(identifier, i, 13);

            Assert.True(ValidIdentifierGen.IsValid(value), $"Generated '{value}'");
            Assert.DoesNotContain('_', value);
        }
    }

    [Fact]
    public void IdentifierKeepsAWideDistribution()
    {
        var identifier = ValidIdentifierGen.Identifier();
        var values = Enumerable.Range(0, SampleCount)
            .Select(i => Sample(identifier, i, 17))
            .ToList();

        Assert.True(values.Distinct().Count() > SampleCount / 2, "Most values are different");
        Assert.Contains(values, v => v.Length == 1);
        Assert.Contains(values, v => v.Length >= 30);
        Assert.Contains(values, v => char.IsUpper(v[0]));
        Assert.Contains(values, v => char.IsLower(v[0]));
        Assert.Contains(values, v => v.Contains('_'));
        Assert.Contains(values, v => v.Any(char.IsDigit));
    }

    [Fact]
    public void ArbitraryShrinksToValidIdentifiers()
    {
        var arbitrary = ValidIdentifierGen.Arbitrary();
        var shrunk = arbitrary.Shrinker("abcdefg").ToList();

        Assert.NotEmpty(shrunk);
        Assert.All(shrunk, s => Assert.True(ValidIdentifierGen.IsValid(s), $"Shrunk to '{s}'"));
    }

    [Fact]
    public void SanitizeRejectsAKeywordPrefix()
    {
        Assert.Throws<ArgumentException>(() => ValidIdentifierGen.Sanitize("name", "do"));
    }
}
