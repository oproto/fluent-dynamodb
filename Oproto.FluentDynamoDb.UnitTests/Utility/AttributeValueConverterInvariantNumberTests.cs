using System.Globalization;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Utility;

namespace Oproto.FluentDynamoDb.UnitTests.Utility;

/// <summary>
/// Issue #277: a number set is written and read with the invariant culture, so <c>NS</c> text never depends on the
/// current culture, and a text with a comma or an exponent is not read as another decimal.
/// </summary>
public class AttributeValueConverterInvariantNumberTests
{
    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "en-GB", "fr-FR", "ar-SA", "sv-SE" }.Select(c => new object[] { c });

    private static void WithCulture(string name, Action action)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NumberSets_RoundTripUnderEveryCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var ints = AttributeValueConverter.ToNumberSet(new HashSet<int> { -5, 1234567 })!;
            ints.NS.Should().BeEquivalentTo(new[] { "-5", "1234567" });
            AttributeValueConverter.FromNumberSetInt(ints).Should().BeEquivalentTo(new[] { -5, 1234567 });

            var longs = AttributeValueConverter.ToNumberSet(new HashSet<long> { -5L, long.MinValue })!;
            longs.NS.Should().BeEquivalentTo(new[] { "-5", "-9223372036854775808" });
            AttributeValueConverter.FromNumberSetLong(longs).Should().BeEquivalentTo(new[] { -5L, long.MinValue });

            var decimals = AttributeValueConverter.ToNumberSet(new HashSet<decimal> { 3.5m, -1234567.891m })!;
            decimals.NS.Should().BeEquivalentTo(new[] { "3.5", "-1234567.891" });
            AttributeValueConverter.FromNumberSetDecimal(decimals).Should().BeEquivalentTo(new[] { 3.5m, -1234567.891m });
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void DecimalNumberSet_RejectsCommaAndExponentTextInsteadOfReadingAnotherValue(string culture)
    {
        WithCulture(culture, () =>
        {
            foreach (var text in new[] { "3,5", "1,234.5", "1E-300", "1E5" })
            {
                var av = new AttributeValue { NS = new List<string> { text } };
                Action read = () => AttributeValueConverter.FromNumberSetDecimal(av);
                read.Should().Throw<FormatException>($"'{text}' under {culture}");
            }
        });
    }
}
