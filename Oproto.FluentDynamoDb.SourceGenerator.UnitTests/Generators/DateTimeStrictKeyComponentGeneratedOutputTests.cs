using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #330, PR 6: what <c>DateTimeEnforcement.Strict</c> changes in the generated code of the <c>DateTime</c> components of a
/// computed key, and what it does not change. A <c>Strict</c> entity generates the code of the same entity in <c>Lenient</c> plus a
/// check of the <c>Kind</c> of each component: a statement after the <c>default</c> check of the <c>Keys.Pk</c> and <c>Keys.Sk</c>
/// builders, and a call of <c>DateTimeKindGuard.Require</c> around the component in the mapper. The proof is a strip: remove those
/// two additions from the <c>Strict</c> text and the text of <c>Lenient</c> is left, byte for byte, so the key text of a value that
/// passes the check does not change (the declared kind of a key component is an assertion and never a conversion).
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeStrictKeyComponentGeneratedOutputTests
{
    private const string Guard = "Oproto.FluentDynamoDb.Utility.DateTimeKindGuard.";
    private const string StrictMode = ", DateTimeEnforcement = DateTimeEnforcement.Strict";
    private static readonly Regex Timestamp = new(@"^(\s*///)?\s*(<para>)?(// )?Generated( on)?: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC(</para>)?\s*$", RegexOptions.Multiline);

    // A key component of every kind of key: an [Extracted] component of the partition key without a specifier (Utc), an [Extracted]
    // component of the sort key with a specifier (Local), a mapped property that is the component of a GSI key, a mapped component of
    // a Format key with a specifier, and a Separator key of two components. Every component declares its kind, so Strict has no DYNDB149
    private static string Source(string mode) => $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{{
    [DynamoDbTable(""slots""{mode})]
    public partial class Slot
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day {{ get; set; }}
        [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""S#{{Stamp:yyyy-MM-ddTHH:mm:ssK}}#{{Zone}}"")] public string Sk {{ get; set; }} = string.Empty;
        [Extracted(""Sk"", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Stamp {{ get; set; }}
        [Extracted(""Sk"", 1)] public string Zone {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""start"", DateTimeKind = DateTimeKind.Utc)] public DateTime Start {{ get; set; }}
        [DynamoDbAttribute(""tag"")] public string Tag {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""by-start"")] [DynamoDbAttribute(""gsi_pk"")] [Computed(""Start"", ""Tag"", Separator = ""-"")] public string GsiPk {{ get; set; }} = string.Empty;
        [GsiSortKey(""by-start"")] [DynamoDbAttribute(""gsi_sk"")] [Computed(""Plain"", ""Tag"", Format = ""P#{{0:yyyy-MM-dd}}#{{1}}"")] public string GsiSk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""plain"", DateTimeKind = DateTimeKind.Unspecified)] public DateTime Plain {{ get; set; }}
    }}
}}";

    [Fact]
    public void TheStrictEntity_Compiles_WithoutErrors_AndWithoutAKeyComponentDiagnostic()
    {
        var strict = Generate(Source(StrictMode));
        strict.Errors.Should().BeEmpty(string.Join("\n", strict.Errors));
        strict.Diagnostics.Where(d => d.Id is "DYNDB149" or "DYNDB151" or "DYNDB153").Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Lenient")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Declared")]
    public void LenientAndDeclared_EmitNoKeyGuard(string mode)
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

    [Fact]
    public void Strict_IsTheTextOfLenient_PlusTheKeyChecks()
    {
        var lenient = Generate(Source(""));
        var strict = Generate(Source(StrictMode));
        strict.Files.Keys.Should().BeEquivalentTo(lenient.Files.Keys);
        foreach (var (name, text) in strict.Files)
        {
            var expected = lenient.Files[name];
            Strip(text).Should().Be(expected, $"{name}: removing the checks from the Strict text must leave the Lenient text");
        }
    }

    [Fact]
    public void Strict_ChecksEachDateTimeComponent_InTheKeyBuilders()
    {
        var strict = Generate(Source(StrictMode));
        var keys = strict.Files.Single(f => f.Key.EndsWith("/Slot.g.cs", StringComparison.Ordinal)).Value;
        keys.Should().Contain($"{Guard}RequireArgument(day, DateTimeKind.Utc, nameof(day));");
        keys.Should().Contain($"{Guard}RequireArgument(stamp, DateTimeKind.Local, nameof(stamp));", "with a specifier the declared kind may be any kind");
        keys.Should().Contain($"{Guard}RequireArgument(start, DateTimeKind.Utc, nameof(start));", "a mapped component of a GSI key is checked with its own declaration");
        keys.Should().Contain($"{Guard}RequireArgument(plain, DateTimeKind.Unspecified, nameof(plain));");
        // The check follows the existing check of default and stays outside the try block of the key construction
        var day = keys.IndexOf("DateTime key parameter cannot be default value.", StringComparison.Ordinal);
        var check = keys.IndexOf($"{Guard}RequireArgument(day,", StringComparison.Ordinal);
        var tryBlock = keys.IndexOf("try", check, StringComparison.Ordinal);
        day.Should().BeLessThan(check);
        check.Should().BeLessThan(tryBlock);
    }

    [Fact]
    public void Strict_ChecksEachDateTimeComponent_InTheMapper_BeforeTheKeyTextIsBuilt()
    {
        var strict = Generate(Source(StrictMode));
        var mapper = strict.Files.Single(f => f.Key.EndsWith("/Slot.g.cs", StringComparison.Ordinal)).Value;
        // Separator form: the check is the innermost call, the text is the one of Lenient
        mapper.Should().Contain($"{Guard}Require(typedEntity.@Day, DateTimeKind.Utc, typeof(Slot), \"Day\").ToString(\"yyyy-MM-ddTHH:mm:ss.fffZ\", System.Globalization.CultureInfo.InvariantCulture)");
        // A placeholder with a specifier receives the checked value and the specifier formats it
        mapper.Should().Contain($"{Guard}Require(typedEntity.Stamp, DateTimeKind.Local, typeof(Slot), \"Stamp\")");
        mapper.Should().Contain($"{Guard}Require(typedEntity.@Start, DateTimeKind.Utc, typeof(Slot), \"Start\")");
        mapper.Should().Contain($"{Guard}Require(typedEntity.Plain, DateTimeKind.Unspecified, typeof(Slot), \"Plain\")");
    }

    [Fact]
    public void Strict_AnExtractedComponentWithoutAKind_IsTheErrorDyndb149_AndEmitsNoCheck()
    {
        const string source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""slots"", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Slot
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Pk { get; set; } = string.Empty;
        [Extracted(""Pk"", 0)] public DateTime Day { get; set; }
        [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;
    }
}";
        var result = Generate(source);
        result.Diagnostics.Should().ContainSingle(d => d.Id == "DYNDB149" && d.Severity == DiagnosticSeverity.Error)
            .Which.GetMessage().Should().StartWith("Key component 'Day' of 'Slot'");
        result.Files.Values.Should().OnlyContain(text => !text.Contains("DateTimeKindGuard"), "a component with no declared kind has nothing to check against");
    }

    [Theory]
    [InlineData("Local")]
    [InlineData("Unspecified")]
    public void Strict_ALocalOrUnspecifiedComponentWithoutASpecifier_IsTheErrorDyndb151(string kind)
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{{
    [DynamoDbTable(""slots"", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Slot
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.{kind})] public DateTime Day {{ get; set; }}
        [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;
    }}
}}";
        var result = Generate(source);
        result.Diagnostics.Should().ContainSingle(d => d.Id == "DYNDB151" && d.Severity == DiagnosticSeverity.Error)
            .Which.GetMessage().Should().Be(
                $"Key component 'Day' of 'Slot' declares DateTimeKind.{kind} but its key text ends in a literal Z; declare DateTimeKind.Utc or add a format specifier to the placeholder");
    }

    [Fact]
    public void Strict_AKeySpecifierThatWritesAFalseZone_IsTheErrorDyndb153_AndABackslashSpecifierBuilds()
    {
        // 'u' claims Z for a Local component (false claim, error). The backslash form builds without CS1009 (#383) and is class C as well
        const string source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""slots"", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Slot
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""G#{Day:u}#{Marker}"")] public string Pk { get; set; } = string.Empty;
        [Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Day { get; set; }
        [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""S#{Stamp:yyyy-MM-ddTHH:mm:ss\\Z}#{Zone}"")] public string Sk { get; set; } = string.Empty;
        [Extracted(""Sk"", 0, DateTimeKind = DateTimeKind.Unspecified)] public DateTime Stamp { get; set; }
        [Extracted(""Sk"", 1)] public string Zone { get; set; } = string.Empty;
    }
}";
        var result = Generate(source);
        result.Diagnostics.Where(d => d.Id == "DYNDB153").Should().HaveCount(2);
        result.Errors.Where(e => !e.StartsWith("DYNDB153", StringComparison.Ordinal)).Should().BeEmpty(string.Join("\n", result.Errors));
    }

    [Fact]
    public void Strict_ANonDateTimeComponent_GetsNoCheck()
    {
        const string source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""slots"", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Slot
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Pk { get; set; } = string.Empty;
        [Extracted(""Pk"", 0)] public DateOnly Day { get; set; }
        [Extracted(""Pk"", 1)] public DateTimeOffset Marker { get; set; }
    }
}";
        var result = Generate(source);
        result.Errors.Should().BeEmpty(string.Join("\n", result.Errors));
        result.Files.Values.Should().OnlyContain(text => !text.Contains("DateTimeKindGuard"));
    }

    [Fact]
    public void Strict_TheKeyBuilderOfAComponentThatIsLenient_GetsNoCheck()
    {
        // The mode of a component is its own: the property overrides the entity
        const string source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""slots"", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Slot
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Pk { get; set; } = string.Empty;
        [Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Local, DateTimeEnforcement = DateTimeEnforcement.Lenient)] public DateTime Day { get; set; }
        [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;
    }
}";
        var result = Generate(source);
        result.Errors.Should().BeEmpty(string.Join("\n", result.Errors));
        result.Diagnostics.Where(d => d.Id is "DYNDB149" or "DYNDB151").Should().BeEmpty();
        result.Files.Values.Should().OnlyContain(text => !text.Contains("DateTimeKindGuard"));
    }

    // ---- The strip ------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Undoes what <c>Strict</c> adds to a key: the statement <c>DateTimeKindGuard.RequireArgument(p, kind, nameof(p));</c> with the
    /// blank line that follows it, a call of <c>DateTimeKindGuard.Require(x, kind, typeof(T), "N")</c>, which becomes <c>x</c>, and the
    /// metadata line that a mapped <c>Strict</c> property carries for the expression translators (PR 5).
    /// </summary>
    private static string Strip(string text)
    {
        var result = Regex.Replace(text, @"^[ \t]*" + Regex.Escape(Guard) + @"RequireArgument\(\w+, DateTimeKind\.\w+, nameof\(\w+\)\);\r?\n\r?\n", string.Empty, RegexOptions.Multiline);
        result = Regex.Replace(result, Regex.Escape(Guard) + @"Require\(([\w.@]+), DateTimeKind\.\w+, typeof\([\w.]+\), ""\w+""\)", "$1");
        // The metadata of a mapped property for the expression translators (PR 5): a line that Lenient does not have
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
            // the tests select a file by "/Slot.g.cs" on every system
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
