using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #330, PR 4: what <c>DateTimeEnforcement.Strict</c> changes in the generated code of attribute values, and what it does
/// not change. A <c>Strict</c> entity generates the code of the same entity in <c>Lenient</c> with the call of
/// <c>DateTimeKindGuard</c> around each <c>DateTime</c> value that is written. The proof is a strip: remove the guard calls, the
/// index of the element lambda and the rethrow that the collection catch gets from the <c>Strict</c> text, and the text of
/// <c>Lenient</c> is left, byte for byte. <c>Lenient</c> and <c>Declared</c> generate exactly the same files.
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeStrictGeneratedOutputTests
{
    private const string GuardPrefix = "Oproto.FluentDynamoDb.Utility.DateTimeKindGuard.";
    private static readonly Regex Timestamp = new(@"^(\s*///)?\s*(<para>)?(// )?Generated( on)?: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC(</para>)?\s*$", RegexOptions.Multiline);

    // Every site that the guard reaches: a scalar, a nullable, a sensitive scalar, an encrypted value, a list, a snapshot list, a map,
    // a sensitive map, a time-to-live value, a nested type, a bare key (SetKey) and a GSI key. Every DateTime declares its kind, so the
    // Strict entity has no DYNDB149
    private static string Source(string mode) => $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{{
    [DynamoDbTable(""events""{mode})]
    public partial class Event
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"", DateTimeKind = DateTimeKind.Utc)] public DateTime Sk {{ get; set; }}
        [DynamoDbAttribute(""moment"", DateTimeKind = DateTimeKind.Utc)] public DateTime At {{ get; set; }}
        [DynamoDbAttribute(""created"", DateTimeKind = DateTimeKind.Utc, Format = ""yyyy-MM-dd"")] public DateTime Created {{ get; set; }}
        [DynamoDbAttribute(""local"", DateTimeKind = DateTimeKind.Local)] public DateTime Wall {{ get; set; }}
        [DynamoDbAttribute(""plain"", DateTimeKind = DateTimeKind.Unspecified)] public DateTime Plain {{ get; set; }}
        [DynamoDbAttribute(""updated"", DateTimeKind = DateTimeKind.Local)] public DateTime? Updated {{ get; set; }}
        [Sensitive] [DynamoDbAttribute(""birth"", DateTimeKind = DateTimeKind.Utc)] public DateTime Birth {{ get; set; }}
        [Encrypted] [DynamoDbAttribute(""secret"", DateTimeKind = DateTimeKind.Utc)] public DateTime Secret {{ get; set; }}
        [Encrypted] [DynamoDbAttribute(""secret2"", DateTimeKind = DateTimeKind.Local)] public DateTime? Secret2 {{ get; set; }}
        [DynamoDbAttribute(""dates"", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Dates {{ get; set; }} = new();
        [DynamoDbAttribute(""stream"", DateTimeKind = DateTimeKind.Utc)] public IEnumerable<DateTime> Stream {{ get; set; }} = new List<DateTime>();
        [Sensitive] [DynamoDbAttribute(""private_dates"", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> PrivateDates {{ get; set; }} = new();
        [DynamoDbAttribute(""meta"", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> Meta {{ get; set; }} = new();
        [Sensitive] [DynamoDbAttribute(""private_meta"", DateTimeKind = DateTimeKind.Local)] public Dictionary<string, DateTime> PrivateMeta {{ get; set; }} = new();
        [TimeToLive] [DynamoDbAttribute(""ttl"")] public DateTime Ttl {{ get; set; }}
        [DynamoDbAttribute(""offset"")] public DateTimeOffset Offset {{ get; set; }}
        [DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner {{ get; set; }} = new();
        [DynamoDbMap] [DynamoDbAttribute(""inners"")] public List<Inner> Inners {{ get; set; }} = new();
        [DynamoDbMap] [DynamoDbAttribute(""plain_inner"")] public PlainInner PlainInner {{ get; set; }} = new();
        [GsiPartitionKey(""by-start"")] [DynamoDbAttribute(""start"", DateTimeKind = DateTimeKind.Utc)] public DateTime Start {{ get; set; }}
    }}
    [DynamoDbEntity{(mode == StrictMode ? "(DateTimeEnforcement = DateTimeEnforcement.Strict)" : "")}]
    public partial class Inner
    {{
        [DynamoDbAttribute(""moment"", DateTimeKind = DateTimeKind.Utc)] public DateTime At {{ get; set; }}
    }}
    [DynamoDbEntity]
    public partial class PlainInner
    {{
        [DynamoDbAttribute(""moment"")] public DateTime At {{ get; set; }}
    }}
    [DynamoDbTable(""expiring""{mode})]
    public partial class Expiring
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [TimeToLive] [DynamoDbAttribute(""ttl"")] public DateTime? Ttl {{ get; set; }}
    }}
    [DynamoDbTable(""slots""{mode})]
    public partial class Slot
    {{
        [PartitionKey] [DynamoDbAttribute(""day"", DateTimeKind = DateTimeKind.Utc)] public DateTime Day {{ get; set; }}
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = string.Empty;
    }}
}}";

    private const string StrictMode = ", DateTimeEnforcement = DateTimeEnforcement.Strict";

    [Fact]
    public void TheStrictEntity_Compiles_WithoutErrors()
    {
        var strict = Generate(Source(StrictMode));
        strict.Errors.Should().BeEmpty(string.Join("\n", strict.Errors));
    }

    [Theory]
    [InlineData("")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Lenient")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Declared")]
    public void LenientAndDeclared_EmitNoGuard(string mode)
    {
        var baseline = Generate(Source(""));
        var variant = Generate(Source(mode));
        variant.Files.Keys.Should().BeEquivalentTo(baseline.Files.Keys);
        foreach (var (name, text) in baseline.Files)
        {
            variant.Files[name].Should().Be(text, $"{name} must not depend on a mode other than Strict");
        }
        variant.Files.Values.Should().OnlyContain(text => !text.Contains("DateTimeKindGuard"));
    }

    // The files that a Strict entity changes: the mapper of each entity that has a DateTime to write (the mapper of an entity without one,
    // PlainInner, is not among them) and the table class of an entity with a typed bare DateTime key.
    // Listed so that a change of this set is a change of this test
    [Fact]
    public void Strict_ChangesExactlyTheseFiles()
    {
        var lenient = Generate(Source(""));
        var strict = Generate(Source(StrictMode));
        strict.Files.Keys.Should().BeEquivalentTo(lenient.Files.Keys);
        var changed = strict.Files.Where(f => f.Value != lenient.Files[f.Key]).Select(f => Path.GetFileName(f.Key)).OrderBy(x => x).ToList();
        changed.Should().Equal("Event.g.cs", "EventsTable.g.cs", "Expiring.g.cs", "Inner.g.cs", "Slot.g.cs", "SlotsTable.g.cs");
    }

    [Fact]
    public void Strict_IsTheTextOfLenient_PlusTheGuard()
    {
        var lenient = Generate(Source(""));
        var strict = Generate(Source(StrictMode));
        foreach (var (name, text) in strict.Files)
        {
            var stripped = StripGuards(text);
            stripped.Should().Be(lenient.Files[name].Replace("(DateTimeEnforcement = DateTimeEnforcement.Strict)", string.Empty),
                $"{name}: removing the guard calls, the element index and the rethrows from the Strict text must leave the Lenient text");
        }
    }

    [Fact]
    public void Strict_GuardsEveryKindOfWrite()
    {
        var strict = Generate(Source(StrictMode));
        var mapper = strict.Files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value;
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.@At, DateTimeKind.Utc, typeof(Event), \"At\")");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.Wall, DateTimeKind.Local, typeof(Event), \"Wall\")");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.Plain, DateTimeKind.Unspecified, typeof(Event), \"Plain\")");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.Updated.Value, DateTimeKind.Local, typeof(Event), \"Updated\")");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.Birth, DateTimeKind.Utc, typeof(Event), \"Birth\")");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.Secret, DateTimeKind.Utc, typeof(Event), \"Secret\")");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.Secret2!.Value, DateTimeKind.Local, typeof(Event), \"Secret2\")");
        mapper.Should().Contain($"{GuardPrefix}RequireElement(x, DateTimeKind.Utc, typeof(Event), \"Dates\", i)");
        mapper.Should().Contain($"{GuardPrefix}RequireElement(x, DateTimeKind.Utc, typeof(Event), \"Stream\", i)");
        mapper.Should().Contain($"{GuardPrefix}RequireElement(x, DateTimeKind.Utc, typeof(Event), \"PrivateDates\", i)");
        mapper.Should().Contain($"{GuardPrefix}RequireMapValue(kvp.Value, DateTimeKind.Utc, typeof(Event), \"Meta\", kvp.Key, true)");
        mapper.Should().Contain($"{GuardPrefix}RequireMapValue(kvp.Value, DateTimeKind.Local, typeof(Event), \"PrivateMeta\", kvp.Key, false)",
            "a [Sensitive] map keeps its keys out of the message");
        mapper.Should().Contain($"{GuardPrefix}RequireInstant(typedEntity.@Ttl, typeof(Event), \"Ttl\")");
        var expiring = strict.Files.Single(f => f.Key.EndsWith("Expiring.g.cs", StringComparison.Ordinal)).Value;
        expiring.Should().Contain($"{GuardPrefix}RequireInstant(typedEntity.@Ttl.Value, typeof(Expiring), \"Ttl\")");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.@Start, DateTimeKind.Utc, typeof(Event), \"Start\")", "a GSI key property is a mapped property");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.Sk, DateTimeKind.Utc, typeof(Event), \"Sk\")", "a sort key property is a mapped property");
        mapper.Should().Contain($"{GuardPrefix}Require(typedEntity.Created, DateTimeKind.Utc, typeof(Event), \"Created\").ToUniversalTime().ToString(\"yyyy-MM-dd\"");

        var table = strict.Files.Single(f => f.Key.EndsWith("SlotsTable.g.cs", StringComparison.Ordinal)).Value;
        table.Should().Contain($"{GuardPrefix}RequireArgument(pK, DateTimeKind.Utc, \"pK\")");
        var eventsTable = strict.Files.Single(f => f.Key.EndsWith("EventsTable.g.cs", StringComparison.Ordinal)).Value;
        eventsTable.Should().Contain($"{GuardPrefix}RequireArgument(sK, DateTimeKind.Utc, \"sK\")", "a typed sort key parameter is checked too");
    }

    [Fact]
    public void Strict_TheGuardIsTheFirstStep_ItWrapsTheRawValueBeforeTheConversion()
    {
        var strict = Generate(Source(StrictMode));
        var mapper = strict.Files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value;
        // validate the raw Kind, then the declared-kind conversion, then Format, then the AttributeValue: the guard is the innermost call
        mapper.Should().Contain("new AttributeValue { S = Oproto.FluentDynamoDb.Utility.DateTimeKindGuard.Require(typedEntity.@At, DateTimeKind.Utc, typeof(Event), \"At\").ToUniversalTime().ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture) }");
    }

    [Fact]
    public void Strict_TheCollectionAndMapCatchesRethrowTheGuardException()
    {
        var strict = Generate(Source(StrictMode));
        var lenient = Generate(Source(""));
        var strictMapper = strict.Files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value;
        var lenientMapper = lenient.Files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value;
        // Dates, Stream, PrivateDates (lists), Meta, PrivateMeta (maps), Inner and Inners (a nested type with a Strict DateTime)
        var added = CountRethrows(strictMapper) - CountRethrows(lenientMapper);
        added.Should().Be(7, "the sync ToDynamoDb of an entity with an [Encrypted] property is a stub that throws, so only ToDynamoDbAsync writes the properties");
        Regex.Matches(strictMapper, @"\}\s*catch \(DynamoDbMappingException \w+\) when \([^\n]*\)\s*\{\s*throw;\s*\}\s*catch \(Exception ex\)").Count
            .Should().Be(added, "every rethrow that Strict adds comes right before the generic catch");
    }

    [Fact]
    public void Strict_ANestedTypeIsGuardedByItsOwnMode_AndAWeakerNestedTypeIsNot()
    {
        var strict = Generate(Source(StrictMode));
        var inner = strict.Files.Single(f => f.Key.EndsWith("/Inner.g.cs", StringComparison.Ordinal)).Value;
        inner.Should().Contain($"{GuardPrefix}Require(typedEntity.@At, DateTimeKind.Utc, typeof(Inner), \"At\")");
        var plain = strict.Files.Single(f => f.Key.EndsWith("PlainInner.g.cs", StringComparison.Ordinal)).Value;
        plain.Should().NotContain("DateTimeKindGuard", "a nested type resolves its own mode, not the one of its parent (D20)");
        // The parent of the weaker nested type is told at build time (DYNDB158)
        strict.Diagnostics.Where(d => d.Id == "DYNDB158").Should().ContainSingle()
            .Which.GetMessage().Should().Contain("nested type 'PlainInner' has DateTimeEnforcement.Lenient");
    }

    [Fact]
    public void Strict_ALenientParentOfAStrictNestedType_LetsTheGuardExceptionThrough()
    {
        // The parent says nothing about Strict, the nested type does: the map write of the parent rethrows the exception of the guard
        var source = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""events"")]
    public partial class Event
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner { get; set; } = new();
    }
    [DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Inner
    {
        [DynamoDbAttribute(""moment"", DateTimeKind = DateTimeKind.Utc)] public DateTime At { get; set; }
    }
}";
        var result = Generate(source);
        result.Errors.Should().BeEmpty(string.Join("\n", result.Errors));
        var mapper = result.Files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value;
        CountRethrows(mapper).Should().BeGreaterThan(0);
    }

    [Fact]
    public void Strict_TheRethrow_IsFilteredToTheGuardException_AndAHiddenParentOfANestedTypeHasNone()
    {
        const string source = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""events"")]
    public partial class Event
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""open_inner"")] public Inner OpenInner { get; set; } = new();
        [DynamoDbMap] [DynamoDbAttribute(""open_inners"")] public List<Inner> OpenInners { get; set; } = new();
        [Sensitive] [DynamoDbMap] [DynamoDbAttribute(""private_inner"")] public Inner PrivateInner { get; set; } = new();
        [Sensitive] [DynamoDbMap] [DynamoDbAttribute(""private_inners"")] public List<Inner> PrivateInners { get; set; } = new();
    }
    [DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Inner
    {
        [DynamoDbAttribute(""moment"", DateTimeKind = DateTimeKind.Utc)] public DateTime At { get; set; }
        [DynamoDbAttribute(""visits"", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> Visits { get; set; } = new();
    }
}";
        var result = Generate(source);
        result.Errors.Should().BeEmpty(string.Join("\n", result.Errors));
        var mapper = result.Files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value;
        // The filter names the guard exception only: any other failure of the nested mapper keeps its wrapping and its sanitizing
        Regex.Matches(mapper, @"catch \(DynamoDbMappingException \w+\) when \(\w+\.Context\.TryGetValue\(""Operation"", out var \w+\) && Equals\(\w+, ""DateTimeKindCheck""\)\)").Count
            .Should().Be(CountRethrows(mapper), "every rethrow is filtered");
        CountRethrows(mapper).Should().Be(2, "the two ordinary parents (an object and a list) rethrow; a [Sensitive] parent does not, so that its sanitized catch hides a key of the nested map");
    }
    [Fact]
    public void Strict_AnUndeclaredKind_EmitsNoGuard_AndIsTheErrorDyndb149()
    {
        const string source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""events"", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Event
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbAttribute(""moment"")] public DateTime At { get; set; }
    }
}";
        var result = Generate(source);
        result.Diagnostics.Should().Contain(d => d.Id == "DYNDB149" && d.Severity == DiagnosticSeverity.Error);
        result.Files.Values.Should().OnlyContain(text => !text.Contains("DateTimeKindGuard"));
    }

    // ---- The strip ------------------------------------------------------------------------------------------------------------

    private static int CountRethrows(string text) => Regex.Matches(text, @"catch \(DynamoDbMappingException \w+\) when \(").Count;

    /// <summary>
    /// Undoes what <c>Strict</c> adds: a call of <c>DateTimeKindGuard.Require*</c> becomes its first argument, a statement that only
    /// calls <c>RequireInstant</c> is dropped, an element lambda <c>(x, i) =&gt;</c> becomes <c>x =&gt;</c>, and the
    /// <c>catch (DynamoDbMappingException) { throw; }</c> block is dropped.
    /// </summary>
    private static string StripGuards(string text)
    {
        var sb = new StringBuilder();
        var position = 0;
        while (true)
        {
            var start = text.IndexOf(GuardPrefix, position, StringComparison.Ordinal);
            if (start < 0)
            {
                sb.Append(text, position, text.Length - position);
                break;
            }
            sb.Append(text, position, start - position);
            var open = text.IndexOf('(', start);
            var method = text.Substring(start + GuardPrefix.Length, open - start - GuardPrefix.Length);
            var depth = 0;
            var first = open + 1;
            var firstEnd = -1;
            var end = open;
            var inString = false;
            for (var i = open; i < text.Length; i++)
            {
                var c = text[i];
                if (inString)
                {
                    if (c == '\\') { i++; }
                    else if (c == '"') { inString = false; }
                    continue;
                }
                if (c == '"') { inString = true; }
                else if (c == '(') { depth++; }
                else if (c == ')') { depth--; if (depth == 0) { end = i; break; } }
                else if (c == ',' && depth == 1 && firstEnd < 0) { firstEnd = i; }
            }
            var argument = text.Substring(first, (firstEnd < 0 ? end : firstEnd) - first);
            if (method == "RequireInstant")
            {
                // A statement of its own: drop the statement, its semicolon and the line
                var lineStart = sb.ToString().LastIndexOf('\n') + 1;
                sb.Length = lineStart;
                position = text.IndexOf('\n', end) + 1;
                continue;
            }
            sb.Append(argument);
            position = end + 1;
        }
        var result = sb.ToString();
        result = result.Replace("Select((x, i) =>", "Select(x =>");
        result = Regex.Replace(result, @"^[ \t]*catch \(DynamoDbMappingException \w+\) when \([^\r\n]*\)\r?\n[ \t]*\{\r?\n[ \t]*throw;\r?\n[ \t]*\}\r?\n", string.Empty, RegexOptions.Multiline);
        // The metadata for the expression translators: a line that Lenient does not have
        result = Regex.Replace(result, @"^[ \t]*DateTimeEnforcement = global::Oproto\.FluentDynamoDb\.Attributes\.DateTimeEnforcement\.Strict,\r?\n", string.Empty, RegexOptions.Multiline);
        return result;
    }

    private sealed record Result(Dictionary<string, string> Files, string[] Errors, Diagnostic[] Diagnostics);

    private static Result Generate(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[]
            {
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)),
                CSharpSyntaxTree.ParseText("[assembly: Oproto.FluentDynamoDb.Attributes.FluentDynamoDbSchemaVersion(1, 0)]")
            },
            TestHelpers.DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        var driverResult = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        var files = driverResult.GetRunResult().GeneratedTrees.ToDictionary(
            // Roslyn builds the path of a generated tree with the separator of the operating system (a backslash on Windows): key by '/' so that
            // the tests select a file by "/Event.g.cs" on every system
            t => t.FilePath.Replace('\\', '/'),
            t => Timestamp.Replace(t.GetText().ToString(), "<TIMESTAMP>"));
        var all = diagnostics.Concat(output.GetDiagnostics()).ToArray();
        var errors = all
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => $"{d.Id}: {d.GetMessage()} at {d.Location.GetLineSpan().Path}:{d.Location.GetLineSpan().StartLinePosition.Line}")
            .ToArray();
        return new Result(files, errors, all);
    }
}
