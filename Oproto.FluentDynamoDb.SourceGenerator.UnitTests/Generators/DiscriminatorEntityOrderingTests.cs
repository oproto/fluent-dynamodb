using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Xunit;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The generated <c>MatchesEntity</c> places the literal parts of a complex discriminator pattern from left to right
/// (docs/reference/DiscriminatorPatternMatching.md, rule 2), in a single entity table and in a multi-entity table with
/// an exclusion guard and a compound constraint. The condition that the pinned tests assert on stays in the output.
/// </summary>
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DiscriminatorEntityOrderingTests
{
    private static readonly string Namespace = "EntityOrdering" + Guid.NewGuid().ToString("N")[..8];

    private static readonly Lazy<StreamCompilation> Compilation = new(() => StreamCompilation.Compile(
        """
        using System;
        using System.Collections.Generic;
        using Oproto.FluentDynamoDb.Attributes;
        """ + $"\nnamespace {Namespace}\n" + """
        {
            // Less specific and more specific entity of one table: an exclusion guard
            [DynamoDbTable("shared", IsDefault = true, DiscriminatorProperty = "sk", DiscriminatorPattern = "INVOICE#*")]
            public partial class Invoice
            {
                [PartitionKey][DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
                [SortKey][DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            }

            [DynamoDbTable("shared", DiscriminatorProperty = "sk", DiscriminatorPattern = "INVOICE#*#LINE#*")]
            public partial class InvoiceLine
            {
                [PartitionKey][DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
                [SortKey][DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            }

            // The same sort key pattern and different partition key prefixes: a compound constraint
            [DynamoDbTable("capabilities", IsDefault = true, DiscriminatorProperty = "sk", DiscriminatorPattern = "CAP#*#TAG#*")]
            public partial class PlatformCapability
            {
                [PartitionKey(Prefix = "PLATFORM")][DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
                [SortKey][DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            }

            [DynamoDbTable("capabilities", DiscriminatorProperty = "sk", DiscriminatorPattern = "CAP#*#TAG#*")]
            public partial class TenantCapability
            {
                [PartitionKey(Prefix = "TENANT")][DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
                [SortKey][DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            }

            // Several entities in one table, one of them with a leading wildcard
            [DynamoDbTable("anywhere", IsDefault = true, DiscriminatorProperty = "sk", DiscriminatorPattern = "*#A#*#B#*")]
            public partial class AnyOrder
            {
                [PartitionKey][DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
                [SortKey][DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            }
        }
        """));

    private static bool Matches(string entity, string pk, string sk)
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, entity);
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk }, ["sk"] = new() { S = sk } };
        return (bool)type.GetMethod("MatchesEntity", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new object[] { item })!;
    }

    private static string Generate(string pattern, string mode)
    {
        var sb = new StringBuilder();
        typeof(MapperGenerator)
            .GetMethod("GenerateComplexPatternCheck", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object[] { sb, pattern, mode });
        return sb.ToString();
    }

    private static string GenerateExclusion(string pattern)
    {
        var sb = new StringBuilder();
        typeof(MapperGenerator)
            .GetMethod("GenerateComplexExclusionCheck", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object[] { sb, pattern });
        return sb.ToString();
    }

    [Fact]
    public void TheEntitiesCompile()
    {
        Compilation.Value.CompileErrors.Should().BeEmpty();
    }

    [Fact]
    public void ReturnMode_KeepsThePinnedConditionAndAddsTheOrderingAfterTheStartsWith()
    {
        var output = Generate("INVOICE#*#LINE#*", "return");

        output.Should().Contain("StartsWith(\"INVOICE#\", global::System.StringComparison.Ordinal)");
        output.Should().Contain("Contains(\"#LINE#\")");
        output.Should().NotContain("IndexOf");
        output.Should().Contain("DiscriminatorPartEnd(discriminatorValue.S, DiscriminatorPartEnd(discriminatorValue.S, 0, \"INVOICE#\"), \"#LINE#\") >= 0");
        output.IndexOf("StartsWith", StringComparison.Ordinal).Should().BeLessThan(output.IndexOf("DiscriminatorPartEnd", StringComparison.Ordinal));
    }

    [Fact]
    public void NegatedMode_RejectsWhenThePartsAreNotInOrder()
    {
        var output = Generate("INVOICE#*#LINE#*", "negated");

        output.Should().Contain("!discriminatorValue.S.StartsWith(\"INVOICE#\", global::System.StringComparison.Ordinal)");
        output.Should().Contain("DiscriminatorPartEnd(discriminatorValue.S, DiscriminatorPartEnd(discriminatorValue.S, 0, \"INVOICE#\"), \"#LINE#\") < 0");
        output.Should().Contain("!discriminatorValue.S.Contains(\"#LINE#\")");
        output.Should().NotContain("IndexOf");
    }

    [Fact]
    public void ExclusionMode_FiresOnlyWhenThePartsAreInOrder()
    {
        var output = GenerateExclusion("INVOICE#*#LINE#*");

        output.Should().Contain("DiscriminatorPartEnd(discriminatorValue.S, DiscriminatorPartEnd(discriminatorValue.S, 0, \"INVOICE#\"), \"#LINE#\") >= 0");
        output.Should().Contain("Contains(\"#LINE#\")");
        output.Should().NotContain("IndexOf");
    }

    [Theory]
    [InlineData("INVOICE#*")]
    [InlineData("*#SUFFIX")]
    [InlineData("*#SEG#*")]
    public void APatternWithOneLiteralPart_HasNoOrderingCondition(string pattern)
    {
        Generate(pattern, "return").Should().NotContain("DiscriminatorPartEnd");
        Generate(pattern, "negated").Should().NotContain("DiscriminatorPartEnd");
        GenerateExclusion(pattern).Should().NotContain("DiscriminatorPartEnd");
    }

    [Fact]
    public void TheGeneratedEntityDeclaresTheHelperOnce_AlsoWhenOnlyTheExclusionGuardUsesIt()
    {
        var generated = Compilation.Value.GeneratedSources;
        var line = generated.Single(s => s.Key.EndsWith("InvoiceLine.g.cs", StringComparison.Ordinal)).Value;
        var invoice = generated.Single(s => s.Key.EndsWith("Invoice.g.cs", StringComparison.Ordinal)).Value;

        line.Split("private static int DiscriminatorPartEnd(", StringSplitOptions.None).Should().HaveCount(2);
        line.Should().Contain("global::System.StringComparison.Ordinal");
        // Invoice (INVOICE#*) has no complex pattern, but its exclusion guard for InvoiceLine tests the whole pattern
        invoice.Split("private static int DiscriminatorPartEnd(", StringSplitOptions.None).Should().HaveCount(2);
    }

    [Theory]
    [InlineData("INVOICE#INV-1#LINE#2", true)]
    [InlineData("INVOICE##LINE#1", true)]
    [InlineData("INVOICE#A#LINE#B#LINE#C", true)]
    [InlineData("INVOICE#LINE#1", false)]
    [InlineData("INVOICE#", false)]
    [InlineData("INVOICE#1", false)]
    [InlineData("LINE#1#INVOICE#", false)]
    public void InvoiceLine_PlacesThePartsInOrder(string key, bool expected)
    {
        Matches("InvoiceLine", "p", key).Should().Be(expected);
    }

    [Theory]
    [InlineData("INVOICE#1", true)]
    [InlineData("INVOICE#1#NOTE#2", true)]
    [InlineData("INVOICE#1#LINE#2", false)]
    [InlineData("INVOICE##LINE#1", false)]
    public void Invoice_IsExcludedForAnItemOfTheMoreSpecificEntity(string key, bool expected)
    {
        Matches("Invoice", "p", key).Should().Be(expected);
    }

    [Theory]
    [InlineData("PLATFORM#1", "CAP#a#TAG#x", true)]
    [InlineData("PLATFORM#1", "CAP#TAG#x", false)]
    [InlineData("TENANT#1", "CAP#a#TAG#x", false)]
    public void PlatformCapability_AppliesTheOrderingAndTheCompoundConstraint(string pk, string sk, bool expected)
    {
        Matches("PlatformCapability", pk, sk).Should().Be(expected);
    }

    [Theory]
    [InlineData("TENANT#1", "CAP#a#TAG#x", true)]
    [InlineData("TENANT#1", "CAP#TAG#x", false)]
    [InlineData("PLATFORM#1", "CAP#a#TAG#x", false)]
    public void TenantCapability_AppliesTheOrderingAndTheCompoundConstraint(string pk, string sk, bool expected)
    {
        Matches("TenantCapability", pk, sk).Should().Be(expected);
    }

    [Theory]
    [InlineData("X#A#Y#B#Z", true)]
    [InlineData("#A##B#", true)]
    [InlineData("#A#B#", false)]
    [InlineData("X#B#Y#A#Z", false)]
    public void AnyOrder_PlacesThePartsOfAPatternWithALeadingWildcard(string key, bool expected)
    {
        Matches("AnyOrder", "p", key).Should().Be(expected);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void TheAnswerIsTheSameInEveryCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            Matches("InvoiceLine", "p", "INVOICE#INV-1#LINE#2").Should().BeTrue();
            Matches("InvoiceLine", "p", "INVOICE#LINE#1").Should().BeFalse();
            Matches("AnyOrder", "p", "x#A#y#B#z").Should().BeTrue();
        });
    }
}
