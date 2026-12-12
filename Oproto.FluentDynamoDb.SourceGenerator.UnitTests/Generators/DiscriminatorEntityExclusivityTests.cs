using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Xunit;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The exclusion guards and the compound constraints of the generated <c>MatchesEntity</c> are exact: a guard fires when the key
/// matches the more specific pattern under the rules of docs/reference/DiscriminatorPatternMatching.md, and not when the key
/// only contains a literal of that pattern. For every key of the corpus of the three tables below (a chain of patterns, a repeated
/// separator, a leading wildcard), an item is claimed by the most specific entity of its table whose pattern matches it, and by no
/// other. The compound table checks the keys that match at most one of the two cross-key patterns. A key that matches both
/// cross-key patterns of two entities with the same sort key pattern is claimed by both: nothing orders such entities
/// (<c>CompoundKey_BothCrossKeyPatternsMatch_BothEntitiesClaimTheItem</c> pins this).
/// </summary>
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DiscriminatorEntityExclusivityTests
{
    private static readonly string Namespace = "Exclusive" + Guid.NewGuid().ToString("N")[..8];

    private static string Entity(string table, string cls, string pattern, bool isDefault, string pkAttributes = "[PartitionKey]") =>
        $$"""
            [DynamoDbTable("{{table}}"{{(isDefault ? ", IsDefault = true" : "")}}, DiscriminatorProperty = "sk", DiscriminatorPattern = "{{pattern}}")]
            public partial class {{cls}}
            {
                {{pkAttributes}}[DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
                [SortKey][DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            }

        """;

    private static string Cross(string cls, string format, string first, string second, bool isDefault, string table = "cross", string skPattern = "CAP#*") =>
        $$"""
            [DynamoDbTable("{{table}}"{{(isDefault ? ", IsDefault = true" : "")}}, DiscriminatorProperty = "sk", DiscriminatorPattern = "{{skPattern}}")]
            public partial class {{cls}}
            {
                [PartitionKey][DynamoDbAttribute("pk")][Computed("{{format}}")] public string Pk { get; set; } = string.Empty;
                [Extracted("Pk", 0)] public string {{first}} { get; set; } = string.Empty;
                [Extracted("Pk", 1)] public string {{second}} { get; set; } = string.Empty;
                [SortKey][DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            }

        """;

    private static readonly Lazy<StreamCompilation> Compilation = new(() => StreamCompilation.Compile(
        "using System;\nusing System.Collections.Generic;\nusing Oproto.FluentDynamoDb.Attributes;\n"
        + $"namespace {Namespace}\n{{\n"
        // A chain of three patterns that each contain the literal of the next one
        + Entity("chain", "ChainItem", "ITEM#*", true)
        + Entity("chain", "ChainSub", "ITEM#*#SUB#*", false)
        + Entity("chain", "ChainAdj", "ITEM#*#SUB#*#ADJ#*", false)
        // A pattern with a repeated separator and a pattern that begins like it
        + Entity("bare", "BareOrder", "ORDER#*", true)
        + Entity("bare", "BareOrderPair", "ORDER#*#*", false)
        // A pattern with a leading wildcard
        + Entity("lead", "LeadAny", "*#A#*", true)
        + Entity("lead", "LeadOrdered", "*#A#*#B#*", false)
        // The same sort key pattern and cross-key patterns with the same prefix and an inner wildcard each (the
        // compound constraint compares the parts after the prefix), and an entity without a cross-key pattern
        + Cross("CrossRole", "TENANT#{TenantId}#ROLE#{RoleId}", "TenantId", "RoleId", true)
        + Cross("CrossUser", "TENANT#{TenantId}#USER#{UserId}", "TenantId", "UserId", false)
        + Entity("cross", "CrossOther", "CAP#*", false)
        // The same sort key pattern and cross-key patterns with different prefixes and an inner wildcard each, and an entity
        // without a cross-key pattern: a positive constraint tests the whole cross-key pattern, not only its prefix
        + Cross("DistinctOrgRole", "ORG::{OrgId}::ROLE::{RoleId}", "OrgId", "RoleId", true, "distinct", "NODE2::*")
        + Cross("DistinctTenantUser", "TENANT::{TenantId}::USER::{UserId}", "TenantId", "UserId", false, "distinct", "NODE2::*")
        + Entity("distinct", "DistinctOther", "NODE2::*", false)
        + "}\n"));

    private static readonly (string Table, string[] Entities, string[] Patterns)[] Tables =
    {
        ("chain", new[] { "ChainAdj", "ChainSub", "ChainItem" }, new[] { "ITEM#*#SUB#*#ADJ#*", "ITEM#*#SUB#*", "ITEM#*" }),
        ("bare", new[] { "BareOrderPair", "BareOrder" }, new[] { "ORDER#*#*", "ORDER#*" }),
        ("lead", new[] { "LeadOrdered", "LeadAny" }, new[] { "*#A#*#B#*", "*#A#*" }),
    };

    private static bool Claims(string entity, string pk, string sk)
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, entity);
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk }, ["sk"] = new() { S = sk } };
        return (bool)type.GetMethod("MatchesEntity", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new object[] { item })!;
    }

    private static IEnumerable<string> KeysOf(string[] patterns) =>
        patterns.SelectMany(DiscriminatorMatchingCorpus.KeysFor)
            .Concat(new[] { "ITEM#1#SUB#2#ADJ#3", "ITEM#SUB#ADJ#", "ITEM#1#ADJ#2#SUB#3", "ITEM#1#SUB#2#ADJ", "ORDER#1#2", "ORDER#1#", "ORDER##2", "#A#B#", "x#A#y#B#z", "x#B#y#A#z", "#A#", "A#B#" })
            .Distinct(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void TheEntitiesCompile()
    {
        Compilation.Value.CompileErrors.Should().BeEmpty();
    }

    [Fact]
    public void EveryItemIsClaimedByTheMostSpecificMatchingEntityAndByNoOther()
    {
        var wrong = new List<string>();
        var keys = 0;
        foreach (var (table, entities, patterns) in Tables)
        {
            foreach (var key in KeysOf(patterns))
            {
                keys++;
                var expected = Enumerable.Range(0, entities.Length)
                    .Where(i => DiscriminatorReferenceMatcher.Matches(patterns[i], key))
                    .Select(i => entities[i])
                    .Take(1)
                    .ToList();
                var actual = entities.Where(e => Claims(e, "p", key)).ToList();
                if (!expected.SequenceEqual(actual))
                {
                    wrong.Add($"{table} '{key}': expected [{string.Join(",", expected)}], claimed by [{string.Join(",", actual)}]");
                }
            }
        }

        keys.Should().BeGreaterThan(200);
        wrong.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ITEM#1#SUB#2", "ChainSub")]
    [InlineData("ITEM#SUB#2", "ChainItem")]
    [InlineData("ITEM#1#SUB#2#ADJ#3", "ChainAdj")]
    [InlineData("ITEM#1#ADJ#2#SUB#3", "ChainSub")]
    [InlineData("ITEM#1#SUB#2#ADJ", "ChainSub")]
    [InlineData("ITEM#1", "ChainItem")]
    public void Chain_ClaimsAKeyThatContainsALiteralOfAMoreSpecificPatternWithoutMatchingIt(string key, string claimant)
    {
        foreach (var entity in new[] { "ChainItem", "ChainSub", "ChainAdj" })
        {
            Claims(entity, "p", key).Should().Be(entity == claimant, entity);
        }
    }

    [Fact]
    public void Cross_ClaimsAnItemByTheWholeCrossKeyPattern()
    {
        const string rolePattern = "TENANT#*#ROLE#*";
        const string userPattern = "TENANT#*#USER#*";
        var wrong = new List<string>();
        var pks = DiscriminatorMatchingCorpus.KeysFor(rolePattern)
            .Concat(DiscriminatorMatchingCorpus.KeysFor(userPattern))
            .Concat(new[] { "TENANT#ROLE#r", "TENANT#USER#u", "TENANT##ROLE#", "OTHER#1", string.Empty })
            .Distinct(StringComparer.Ordinal)
            .ToList();
        foreach (var pk in pks)
        {
            var role = DiscriminatorReferenceMatcher.Matches(rolePattern, pk);
            var user = DiscriminatorReferenceMatcher.Matches(userPattern, pk);
            if (role && user)
            {
                continue; // two patterns match: no entity is more specific, see CompoundKey_BothCrossKeyPatternsMatch_BothEntitiesClaimTheItem
            }

            var expected = role ? new[] { "CrossRole" } : user ? new[] { "CrossUser" } : new[] { "CrossOther" };
            var actual = new[] { "CrossRole", "CrossUser", "CrossOther" }.Where(e => Claims(e, pk, "CAP#x")).ToList();
            if (!expected.SequenceEqual(actual))
            {
                wrong.Add($"pk '{pk}': expected [{string.Join(",", expected)}], claimed by [{string.Join(",", actual)}]");
            }
        }

        pks.Should().HaveCountGreaterThan(30);
        wrong.Should().BeEmpty();
    }

    [Theory]
    [InlineData("TENANT#t#ROLE#r", "CrossRole")]
    [InlineData("TENANT#ROLE#r", "CrossOther")]
    [InlineData("TENANT##ROLE#", "CrossRole")]
    [InlineData("TENANT#t#USER#u", "CrossUser")]
    [InlineData("TENANT#USER#u", "CrossOther")]
    public void Cross_RowsOfTheDocumentation(string pk, string claimant)
    {
        foreach (var entity in new[] { "CrossRole", "CrossUser", "CrossOther" })
        {
            Claims(entity, pk, "CAP#x").Should().Be(entity == claimant, entity);
        }
    }
    [Theory]
    [InlineData("TENANT#t#USER#u#ROLE#r")]
    [InlineData("TENANT#t#ROLE#r#USER#u")]
    public void CompoundKey_BothCrossKeyPatternsMatch_BothEntitiesClaimTheItem(string pk)
    {
        // Both patterns match, in order and without overlap, and the two entities have the same sort key pattern and the same
        // specificity: the generator gives neither an exclusion guard against the other, so both claim the item. The entity
        // without a cross-key pattern excludes it.
        DiscriminatorReferenceMatcher.Matches("TENANT#*#ROLE#*", pk).Should().BeTrue();
        DiscriminatorReferenceMatcher.Matches("TENANT#*#USER#*", pk).Should().BeTrue();
        Claims("CrossRole", pk, "CAP#x").Should().BeTrue();
        Claims("CrossUser", pk, "CAP#x").Should().BeTrue();
        Claims("CrossOther", pk, "CAP#x").Should().BeFalse();
    }

    [Theory]
    [InlineData("ORG::o::ROLE::r", "DistinctOrgRole")]
    [InlineData("ORG::::ROLE::", "DistinctOrgRole")]
    [InlineData("TENANT::t::USER::u", "DistinctTenantUser")]
    [InlineData("ORG::o::OTHER::x", "DistinctOther")]
    [InlineData("ORG::o::USER::u", "DistinctOther")]
    [InlineData("ORG::ROLE::r", "DistinctOther")]
    [InlineData("TENANT::t::OTHER::x", "DistinctOther")]
    [InlineData("TENANT::t::ROLE::r", "DistinctOther")]
    [InlineData("ORG::o", "DistinctOther")]
    [InlineData("TENANT::t", "DistinctOther")]
    [InlineData("OTHER::1", "DistinctOther")]
    [InlineData("", "DistinctOther")]
    public void DistinctPrefixes_ClaimAnItemByTheWholeCrossKeyPattern(string pk, string claimant)
    {
        // A key that only shares the prefix of a cross-key pattern (ORG:: or TENANT::) is not claimed by the entity of that
        // pattern, and the entity without a cross-key pattern claims it: exactly one claimant
        var claimants = new[] { "DistinctOrgRole", "DistinctTenantUser", "DistinctOther" }.Where(e => Claims(e, pk, "NODE2::n")).ToList();
        claimants.Should().Equal(claimant);
    }
}
