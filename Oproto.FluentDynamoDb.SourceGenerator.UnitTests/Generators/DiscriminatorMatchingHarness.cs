using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Amazon.Lambda.DynamoDBEvents;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>What one place answered for one key: it matched, it did not match, or it threw.</summary>
internal enum PlaceAnswer
{
    NoMatch = 0,
    Match = 1,
    Threw = -1,
}

/// <summary>The answers of every place, and of the reference matcher, for one pattern and one key.</summary>
internal sealed record MatchingRow(
    string Pattern,
    string Key,
    bool Reference,
    PlaceAnswer Entity,
    PlaceAnswer StreamMapper,
    PlaceAnswer ProjectionMapper,
    PlaceAnswer Router)
{
    public PlaceAnswer Of(string place) => place switch
    {
        nameof(Entity) => Entity,
        nameof(StreamMapper) => StreamMapper,
        nameof(ProjectionMapper) => ProjectionMapper,
        nameof(Router) => Router,
        _ => throw new ArgumentOutOfRangeException(nameof(place)),
    };
}

/// <summary>
/// Compiles one entity per corpus pattern, with the real source generator, and asks every place that evaluates a discriminator
/// pattern for its answer: the generated <c>MatchesEntity</c>, the generated stream mapper (<c>FromDynamoDbStream</c>), the generated
/// projection mapper (<c>FromDynamoDb</c> of a projection of the entity) and the stream router (<c>DiscriminatorStreamProcessorBuilder</c>).
/// All entities are in one compilation.
/// </summary>
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
internal static class DiscriminatorMatchingHarness
{
    public static readonly string[] CultureNames = { "en-US", "de-DE", "tr-TR" };

    public const string Places = nameof(MatchingRow.Entity) + "," + nameof(MatchingRow.StreamMapper) + "," + nameof(MatchingRow.ProjectionMapper) + "," + nameof(MatchingRow.Router);

    private static readonly string Namespace = "Disc" + Guid.NewGuid().ToString("N")[..8];

    private static readonly Lazy<StreamCompilation> Compilation = new(() => StreamCompilation.Compile(BuildSource()));

    private static readonly Lazy<IReadOnlyList<(string Pattern, Func<string, int> Entity, Func<string, int> StreamMapper, Func<string, int> Projection)>> Probes = new(() =>
    {
        var type = TypeOf(Compilation.Value.RequireAssembly(), Namespace, "Probes");
        Func<string, int> Bind(string name) => (Func<string, int>)type.GetMethod(name)!.CreateDelegate(typeof(Func<string, int>));
        return DiscriminatorMatchingCorpus.Patterns
            .Select((pattern, i) => (pattern, Bind("Entity" + i), Bind("Stream" + i), Bind("Projection" + i)))
            .ToList();
    });

    private static readonly ConcurrentDictionary<string, Lazy<IReadOnlyList<MatchingRow>>> RowsByCulture = new();

    /// <summary>The compilation of all entities. Its errors are the errors of the C# compiler.</summary>
    public static StreamCompilation Generated => Compilation.Value;

    /// <summary>Every pattern of the corpus against every key made for it, evaluated under the culture.</summary>
    public static IReadOnlyList<MatchingRow> Rows(string culture) =>
        RowsByCulture.GetOrAdd(culture, c => new Lazy<IReadOnlyList<MatchingRow>>(() => Evaluate(c))).Value;

    private static IReadOnlyList<MatchingRow> Evaluate(string culture)
    {
        var rows = new List<MatchingRow>();
        WithCulture(culture, () =>
        {
            foreach (var (pattern, entity, stream, projection) in Probes.Value)
            {
                foreach (var key in DiscriminatorMatchingCorpus.KeysFor(pattern))
                {
                    rows.Add(new MatchingRow(
                        pattern,
                        key,
                        DiscriminatorReferenceMatcher.Matches(pattern, key),
                        (PlaceAnswer)entity(key),
                        (PlaceAnswer)stream(key),
                        (PlaceAnswer)projection(key),
                        Route(pattern, key)));
                }
            }
        });
        return rows;
    }

    /// <summary>The answers of the places for a pattern of the corpus and any key, evaluated under the culture.</summary>
    public static MatchingRow Evaluate(string culture, string pattern, string key)
    {
        var probe = Probes.Value.Single(p => p.Pattern == pattern);
        MatchingRow? row = null;
        WithCulture(culture, () =>
            row = new MatchingRow(
                pattern,
                key,
                DiscriminatorReferenceMatcher.Matches(pattern, key),
                (PlaceAnswer)probe.Entity(key),
                (PlaceAnswer)probe.StreamMapper(key),
                (PlaceAnswer)probe.Projection(key),
                Route(pattern, key)));
        return row!;
    }

    /// <summary>The stream router: does a handler that is registered for the pattern receive an insert whose discriminator is the key?</summary>
    private static PlaceAnswer Route(string pattern, string key)
    {
        var record = new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = "INSERT",
            Dynamodb = new DynamoDBEvent.StreamRecord { NewImage = new() { ["pk"] = new() { S = "p" }, ["sk"] = new() { S = key } } },
        };
        var handled = false;
        try
        {
            Oproto.FluentDynamoDb.Streams.Extensions.DynamoDbStreamRecordExtensions.Process(record)
                .WithDiscriminator("sk")
                .For<RouterProbe>(pattern)
                .OnInsert((_, _) =>
                {
                    handled = true;
                    return Task.CompletedTask;
                })
                .ProcessAsync().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            return PlaceAnswer.Threw;
        }

        return handled ? PlaceAnswer.Match : PlaceAnswer.NoMatch;
    }

    public class RouterProbe
    {
        public static RouterProbe? FromDynamoDbStream(Dictionary<string, DynamoDBEvent.AttributeValue>? item) => item == null ? null : new RouterProbe();
    }

    private static string Literal(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string BuildSource()
    {
        var patterns = DiscriminatorMatchingCorpus.Patterns;
        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine($"namespace {Namespace}");
        sb.AppendLine("{");
        for (var i = 0; i < patterns.Count; i++)
        {
            // One table for each entity, so that no entity takes part in the overlap analysis of another one
            // A text without a wildcard is an exact value, which the attribute states with DiscriminatorValue
            var discriminator = patterns[i].Contains('*', StringComparison.Ordinal) ? "DiscriminatorPattern" : "DiscriminatorValue";
            sb.AppendLine($"    [DynamoDbTable(\"t{i}\", DiscriminatorProperty = \"sk\", {discriminator} = \"{Literal(patterns[i])}\")]");
            sb.AppendLine("    [GenerateStreamConversion]");
            sb.AppendLine($"    public partial class E{i}");
            sb.AppendLine("    {");
            sb.AppendLine("        [PartitionKey][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
            sb.AppendLine("        [SortKey][DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
            sb.AppendLine("    }");
            sb.AppendLine($"    [DynamoDbProjection(typeof(E{i}))]");
            sb.AppendLine($"    public partial class V{i}");
            sb.AppendLine("    {");
            sb.AppendLine("        public string Pk { get; set; } = string.Empty;");
            sb.AppendLine("    }");
        }

        sb.AppendLine("    public static class Probes");
        sb.AppendLine("    {");
        sb.AppendLine("        private static bool IsMismatch(Exception e)");
        sb.AppendLine("        {");
        sb.AppendLine("            for (; e != null; e = e.InnerException)");
        sb.AppendLine("                if (e is global::Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException) return true;");
        sb.AppendLine("            return false;");
        sb.AppendLine("        }");
        sb.AppendLine("        private static Dictionary<string, global::Amazon.DynamoDBv2.Model.AttributeValue> Item(string key) =>");
        sb.AppendLine("            new() { [\"pk\"] = new() { S = \"p\" }, [\"sk\"] = new() { S = key } };");
        sb.AppendLine("        private static Dictionary<string, global::Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue> Image(string key) =>");
        sb.AppendLine("            new() { [\"pk\"] = new() { S = \"p\" }, [\"sk\"] = new() { S = key } };");
        for (var i = 0; i < patterns.Count; i++)
        {
            sb.AppendLine($"        public static int Entity{i}(string key) {{ try {{ return E{i}.MatchesEntity(Item(key)) ? 1 : 0; }} catch (Exception) {{ return -1; }} }}");
            sb.AppendLine($"        public static int Stream{i}(string key) {{ try {{ E{i}.FromDynamoDbStream(Image(key)); return 1; }} catch (Exception e) {{ return IsMismatch(e) ? 0 : -1; }} }}");
            sb.AppendLine($"        public static int Projection{i}(string key) {{ try {{ V{i}.FromDynamoDb<V{i}>(Item(key), null); return 1; }} catch (Exception e) {{ return IsMismatch(e) ? 0 : -1; }} }}");
        }

        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }
}
