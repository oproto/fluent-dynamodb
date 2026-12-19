using System.Diagnostics.CodeAnalysis;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;
using SdkAttributeValue = Amazon.DynamoDBv2.Model.AttributeValue;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #343: the literal parts of a discriminator pattern between the wildcards appear in the pattern's order and do not
/// overlap, and the first part is a prefix and the last part a suffix unless the pattern starts or ends with a wildcard. A wildcard
/// may be empty, except that a part which is also written inside the first part (the second <c>#</c> of <c>EMPLOYEE#*#</c>) has text on
/// both sides (<c>docs/reference/DiscriminatorPatternMatching.md</c>). The condition that the source generator writes for the stream
/// mapper and the projection mapper (<c>DiscriminatorCodeGenerator</c>) and the stream processor builder
/// (<c>DiscriminatorStreamProcessorBuilder</c>) use the same rules as the generated <c>MatchesEntity</c>, and every case runs through both.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DiscriminatorPatternSemanticsTests
{
    private static readonly string Namespace = "Sem" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>Literal characters A and B, and the wildcard, make every shape of pattern up to five characters.</summary>
    private static IEnumerable<string> ExhaustivePatterns()
    {
        var alphabet = new[] { "A", "B", "*" };
        var current = new List<string> { string.Empty };
        for (var length = 1; length <= 5; length++)
        {
            current = current.SelectMany(prefix => alphabet.Select(a => prefix + a)).ToList();
            foreach (var pattern in current)
            {
                yield return pattern;
            }
        }
    }

    private static IEnumerable<string> ExhaustiveValues()
    {
        // The empty value is a stored discriminator too: a pattern of wildcards only matches it
        yield return string.Empty;
        var current = new List<string> { string.Empty };
        for (var length = 1; length <= 6; length++)
        {
            current = current.SelectMany(prefix => new[] { prefix + "A", prefix + "B" }).ToList();
            foreach (var value in current)
            {
                yield return value;
            }
        }
    }

    // pattern, stored text, whether it matches
    public static IEnumerable<object[]> KnownCases() => new[]
    {
        // Two parts and a trailing wildcard (the composite sort key of an invoice line)
        new object[] { "INVOICE#*#LINE#*", "INVOICE#INV-1#LINE#2", true },
        new object[] { "INVOICE#*#LINE#*", "INVOICE#INV-1#LINE#", true },
        new object[] { "INVOICE#*#LINE#*", "INVOICE##LINE#1", true },       // the first wildcard is empty
        new object[] { "INVOICE#*#LINE#*", "INVOICE#A#LINE#B#LINE#C", true },
        new object[] { "INVOICE#*#LINE#*", "INVOICE#LINE#1", false },       // "#LINE#" would overlap the "#" of "INVOICE#"
        new object[] { "INVOICE#*#LINE#*", "INVOICE#", false },
        new object[] { "INVOICE#*#LINE#*", "INVOICE#INV-1", false },
        new object[] { "INVOICE#*#LINE#*", "INVOICE#INV-1#LINE", false },
        new object[] { "INVOICE#*#LINE#*", "ORDER#INV-1#LINE#2", false },
        new object[] { "INVOICE#*#LINE#*", "LINE#INV-1#INVOICE#", false },
        // Both ends are wildcards: the parts are found in order
        new object[] { "*#A#*#B#*", "X#A#Y#B#Z", true },
        new object[] { "*#A#*#B#*", "#A##B#", true },
        new object[] { "*#A#*#B#*", "#A#B#", false },                       // "#B#" would overlap the last "#" of "#A#"
        new object[] { "*#A#*#B#*", "X#B#Y#A#Z", false },                   // the parts are in the other order
        new object[] { "*#A#*#B#*", "#A#", false },
        // The last part is a suffix when the pattern does not end with a wildcard
        new object[] { "A#*#B", "A#X#B", true },
        new object[] { "A#*#B", "A##B", true },
        new object[] { "A#*#B", "A#B", false },                             // the "#" cannot be the end of "A#" and the start of "#B"
        new object[] { "A#*#B", "A#X#B#", false },
        new object[] { "A*A", "AA", false },                                // the repeated part "A" needs text on both sides (rule 3)
        new object[] { "A*A", "A", false },
        new object[] { "A*A", "AXA", true },
        new object[] { "A*B", "AB", true },
        new object[] { "A*B", "BA", false },
        new object[] { "A*B*C*", "ABC", true },
        new object[] { "A*B*C*", "ACB", false },
        new object[] { "*A*B*C", "xAxBxC", true },
        new object[] { "*A*B*C", "xCxBxA", false },
        new object[] { "A**B", "AB", true },
        // Patterns with one wildcard or none
        new object[] { "USER#*", "USER#1", true },
        new object[] { "USER#*", "USER#", true },
        new object[] { "USER#*", "USER", false },
        new object[] { "*#USER", "A#USER", true },
        new object[] { "*#USER", "USER", false },
        new object[] { "*#USER#*", "A#USER#1", true },
        new object[] { "*#USER#*", "USER#1", false },
        new object[] { "USER", "USER", true },
        new object[] { "USER", "USER#", false },
        // An empty stored text: a wildcard is any text, also none
        new object[] { "*", "", true },
        new object[] { "**", "", true },
        new object[] { "*", "USER", true },
        new object[] { "USER#*", "", false },
        new object[] { "*#USER", "", false },
        new object[] { "A*B", "", false },
    };

    private static readonly Lazy<(StreamCompilation Compilation, IReadOnlyDictionary<string, Func<string, bool>> Conditions, IReadOnlyList<string> Patterns)> Generated = new(() =>
    {
        var patterns = ExhaustivePatterns()
            .Concat(KnownCases().Select(c => (string)c[0]))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine($"namespace {Namespace}");
        sb.AppendLine("{");
        sb.AppendLine("    public static class Conditions");
        sb.AppendLine("    {");
        for (var i = 0; i < patterns.Count; i++)
        {
            // The condition of the stream mapper and the projection mapper, as a method of its own
            sb.AppendLine($"        public static bool M{i}(string actualDiscriminator) => {GenerateCondition(patterns[i])};");
        }

        sb.AppendLine("    }");
        sb.AppendLine("}");
        var compilation = StreamCompilation.Compile(sb.ToString());
        var type = TypeOf(compilation.RequireAssembly(), Namespace, "Conditions");
        var conditions = patterns
            .Select((p, i) => (Pattern: p, Method: type.GetMethod("M" + i)!))
            .ToDictionary(x => x.Pattern, x => (Func<string, bool>)x.Method.CreateDelegate(typeof(Func<string, bool>)), StringComparer.Ordinal);
        return (compilation, conditions, patterns);
    });

    private static string GenerateCondition(string pattern) =>
        DiscriminatorCodeGenerator.GenerateMatchCondition(new DiscriminatorConfig
        {
            PropertyName = "sk",
            Pattern = pattern,
            ExactValue = null,
            Strategy = DiscriminatorAnalyzer.DeterminePatternStrategy(pattern),
        });

    /// <summary>The meaning of a pattern: the matcher that is written from the specification page, not from the library code.</summary>
    private static bool Oracle(string pattern, string value) => DiscriminatorReferenceMatcher.Matches(pattern, value);

    private static bool Builder(string pattern, string value)
    {
        var record = new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = "INSERT",
            Dynamodb = new DynamoDBEvent.StreamRecord { NewImage = new() { ["sk"] = new() { S = value } } },
        };
        var handled = false;
        Oproto.FluentDynamoDb.Streams.Extensions.DynamoDbStreamRecordExtensions.Process(record)
            .WithDiscriminator("sk")
            .For<ProbeEntity>(pattern)
            .OnInsert((_, _) =>
            {
                handled = true;
                return Task.CompletedTask;
            })
            .ProcessAsync().GetAwaiter().GetResult();
        return handled;
    }

    public class ProbeEntity
    {
        public static ProbeEntity? FromDynamoDbStream(Dictionary<string, DynamoDBEvent.AttributeValue>? item) => item == null ? null : new ProbeEntity();
    }

    [Fact]
    public void Conditions_GenerateNoErrorDiagnosticAndCompile()
    {
        Generated.Value.Compilation.CompileErrors.Select(d => d.ToString()).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(KnownCases))]
    public void GeneratedCondition_MatchesThePatternAsAGlob(string pattern, string value, bool expected)
    {
        Generated.Value.Conditions[pattern](value).Should().Be(expected, $"the pattern '{pattern}' {(expected ? "matches" : "does not match")} '{value}'");
    }

    [Theory]
    [MemberData(nameof(KnownCases))]
    public void StreamProcessorBuilder_MatchesThePatternAsAGlob(string pattern, string value, bool expected)
    {
        Builder(pattern, value).Should().Be(expected, $"the pattern '{pattern}' {(expected ? "matches" : "does not match")} '{value}'");
    }

    [Fact]
    public void KnownCases_AgreeWithTheOracle()
    {
        foreach (var c in KnownCases())
        {
            Oracle((string)c[0], (string)c[1]).Should().Be((bool)c[2], $"the case '{c[0]}' / '{c[1]}' is itself right");
        }
    }

    [Fact]
    public void EveryShapeOfPatternUpToFiveCharacters_GeneratedConditionAndBuilderAgreeWithTheOracle()
    {
        var conditions = Generated.Value.Conditions;
        var values = ExhaustiveValues().ToList();
        var disagreements = new List<string>();
        foreach (var pattern in ExhaustivePatterns())
        {
            foreach (var value in values)
            {
                var expected = Oracle(pattern, value);
                var generated = conditions[pattern](value);
                var builder = Builder(pattern, value);
                if (generated != expected || builder != expected)
                {
                    disagreements.Add($"'{pattern}' / '{value}': oracle {expected}, generated {generated}, builder {builder}");
                }
            }
        }

        disagreements.Take(25).Should().BeEmpty($"{disagreements.Count} of the cases disagree");
    }

    [Fact]
    public void EveryShapeOfPattern_GeneratedConditionRejectsAMissingDiscriminator()
    {
        var conditions = Generated.Value.Conditions;
        var accepted = ExhaustivePatterns().Where(pattern => conditions[pattern](null!)).ToList();
        accepted.Should().BeEmpty("a record without a discriminator attribute matches no pattern, also not one of wildcards only");
    }
}
