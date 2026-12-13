using System.Text;
using System.Text.RegularExpressions;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Runs the real source generator over one small entity per golden case and extracts the lines that convert the
/// probe property. Everything goes through the generator's public pipeline (analyzer, mapper, keys, stream mapper,
/// table), so the probe calls no member that a refactor of the conversion code could move or delete.
/// </summary>
/// <remarks>
/// The extraction filter is part of what the golden table pins. Change it only together with a full re-capture.
/// A line is kept when it names the probe property, its DynamoDB attribute or a key part (<c>parts[</c>) and
/// contains a conversion token (a parse or format call, a tick or kind call, or an attribute-value member). It is
/// kept without a name when it is a format hint of a formatted-value error message. The tokens
/// <c>UnixTimeSeconds</c>, <c>AddSeconds</c> and <c>TotalSeconds</c> serve the time-to-live rows.
/// The geospatial rows are generated in their own compilation that references a stub assembly named
/// <c>Oproto.FluentDynamoDb.Geospatial</c>, because the analyzer enables GeoLocation code only when that assembly is referenced.
/// </remarks>
internal static class ScalarConversionProbe
{
    /// <summary>The expected text of a case for which the generator emits the entity but no conversion line.</summary>
    public const string NoConversion = "<no conversion line>";

    private const string ProbeProperty = "GoldenProp";
    private const string ProbeAttribute = "golden_attr";

    private static readonly string[] NameSentinels = { "goldenprop", "golden_attr", "parts[" };

    private static readonly string[] TextTokens =
    {
        ".ToString(", "Parse", "SpecifyKind", "FromTicks", "Ticks", "ToUniversalTime", "ToLocalTime",
        "Convert.ChangeType", "string.Format(", "Serializ", "MemoryStream", "GetBytes(", "GetString(", "ToArray(", ".Clone(", "= " + ProbeProperty + "Plaintext;",
        "UnixTimeSeconds", "AddSeconds", "TotalSeconds", "DateTimeKindGuard",
    };

    private static readonly Regex AttributeValueMember = new(@"\b(S|N|B|BOOL|NS|SS|BS|L)\b", RegexOptions.Compiled);

    private static readonly Regex MethodName = new(
        @"^(?:public|internal|private|protected)\s(?:[^=(]|\([^)]*\))*?\b(\w+)\s*(?:<[^>(]*>)?\s*\(",
        RegexOptions.Compiled);

    private const string Prelude = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace System { public struct Ulid { } }
namespace Gold { public enum Color { Red, Blue } }
";

    /// <summary>
    /// Generates one entity per case in a single compilation and returns, per case, the extracted conversion
    /// lines. Throws when the generator emits nothing for a case, so a case can never pass with an empty result.
    /// </summary>
    public static IReadOnlyList<string> Extract(IReadOnlyList<ScalarConversionGoldenCase> cases)
    {
        var result = new string[cases.Count];
        foreach (var group in Enumerable.Range(0, cases.Count).GroupBy(i => NeedsGeospatial(cases[i])))
        {
            var source = new StringBuilder(group.Key ? "using Oproto.FluentDynamoDb.Geospatial;\n" + Prelude : Prelude);
            source.AppendLine("namespace Gold {");
            foreach (var i in group)
            {
                source.AppendLine(BuildEntity(cases[i], ClassName(i)));
            }
            source.AppendLine("}");
            var files = Generate(source.ToString(), group.Key);
            foreach (var i in group)
            {
                result[i] = ExtractCase(cases[i], ClassName(i), files);
            }
        }
        return result;
    }

    private static bool NeedsGeospatial(ScalarConversionGoldenCase c) => c.Form == ScalarConversionForm.GeoLocationCoordinates;

    /// <summary>Runs the generator over a source and returns each generated file by hint name.</summary>
    public static IReadOnlyDictionary<string, string> Generate(string source, bool withGeospatialStub = false)
    {
        var references = DynamicCompilationHelper.GetLambdaReferences()
            .Append(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.Streams.Processing.StreamRecordProcessorBuilder)));
        if (withGeospatialStub)
        {
            references = references.Append(GeospatialStub());
        }
        var compilation = CSharpCompilation.Create(
            "ScalarConversionGolden",
            new[] { CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var run = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator()).RunGenerators(compilation).GetRunResult();
        return run.Results[0].GeneratedSources.ToDictionary(s => s.HintName, s => s.SourceText.ToString(), StringComparer.Ordinal);
    }

    /// <summary>An empty assembly named like the geospatial package with a <c>GeoLocation</c> struct, so that the analyzer finds the package.</summary>
    private static MetadataReference GeospatialStub()
    {
        var stub = CSharpCompilation.Create(
            "Oproto.FluentDynamoDb.Geospatial",
            new[] { CSharpSyntaxTree.ParseText("namespace Oproto.FluentDynamoDb.Geospatial { public readonly struct GeoLocation { } }") },
            DynamicCompilationHelper.GetStandardReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        return stub.ToMetadataReference();
    }

    /// <summary>The class name of the entity for a case: <c>G</c> plus the zero-padded index.</summary>
    public static string ClassName(int index) => "G" + index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The C# source of the entity for one case.</summary>
    public static string BuildEntity(ScalarConversionGoldenCase c, string className)
    {
        var attributeArgs = (c.Format != null && !IsKeyFormatForm(c.Form) ? $", Format = \"{SourceLiteralText(c.Format)}\"" : string.Empty)
            + (c.Kind != null ? $", DateTimeKind = DateTimeKind.{c.Kind}" : string.Empty)
            + (c.Strict ? ", DateTimeEnforcement = DateTimeEnforcement.Strict" : string.Empty);
        var tableName = className.ToLowerInvariant();
        var stream = c.Form == ScalarConversionForm.Stream ? "\n[GenerateStreamConversion]" : string.Empty;
        var header = $"[DynamoDbTable(\"{tableName}\")]{stream}\npublic partial class {className}\n{{\n";
        const string stringPk = "[PartitionKey][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;\n";
        var type = c.TypeName;
        var body = c.Form switch
        {
            ScalarConversionForm.AttributeValue or ScalarConversionForm.Stream =>
                stringPk + $"[DynamoDbAttribute(\"{ProbeAttribute}\"{attributeArgs})] public {type} {ProbeProperty} {{ get; set; }}\n",
            ScalarConversionForm.EncryptedText =>
                stringPk + $"[Encrypted][DynamoDbAttribute(\"{ProbeAttribute}\"{attributeArgs})] public {type} {ProbeProperty} {{ get; set; }}\n",
            ScalarConversionForm.KeyTextPartitionPrefixed =>
                $"[PartitionKey(Prefix = \"G\")][DynamoDbAttribute(\"{ProbeAttribute}\"{attributeArgs})] public {type} {ProbeProperty} {{ get; set; }}\n",
            ScalarConversionForm.KeyTextSortPrefixed =>
                stringPk + $"[SortKey(Prefix = \"G\")][DynamoDbAttribute(\"{ProbeAttribute}\"{attributeArgs})] public {type} {ProbeProperty} {{ get; set; }}\n",
            ScalarConversionForm.KeyTextPartitionSeparator =>
                ComputedKey("PartitionKey", "pk", "Pk", $"\"{ProbeProperty}\", \"Marker\", Separator = \"#\"", type)
                + "[SortKey][DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;\n",
            ScalarConversionForm.KeyTextSortSeparator =>
                stringPk + ComputedKey("SortKey", "sk", "Sk", $"\"{ProbeProperty}\", \"Marker\", Separator = \"#\"", type),
            ScalarConversionForm.KeyTextPartitionFormat =>
                ComputedKey("PartitionKey", "pk", "Pk", $"\"G#{{{ProbeProperty}{Specifier(c)}}}#M#{{Marker}}\"", type)
                + "[SortKey][DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;\n",
            ScalarConversionForm.KeyTextSortFormat =>
                stringPk + ComputedKey("SortKey", "sk", "Sk", $"\"G#{{{ProbeProperty}{Specifier(c)}}}#M#{{Marker}}\"", type),
            ScalarConversionForm.KeyTextSortSingle =>
                stringPk + $"[SortKey][DynamoDbAttribute(\"sk\")][Computed(\"G#{{{ProbeProperty}}}\")] public string Sk {{ get; set; }} = string.Empty;\n"
                + $"[Extracted(\"Sk\", 0)] public {type} {ProbeProperty} {{ get; set; }}\n",
            ScalarConversionForm.KeyTextGsi =>
                stringPk + $"[GsiPartitionKey(\"gsi1\")][DynamoDbAttribute(\"{ProbeAttribute}\")] public {type} {ProbeProperty} {{ get; set; }}\n",
            ScalarConversionForm.KeysOnlyRecord =>
                stringPk
                + $"[GsiPartitionKey(\"gsi1\", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)][DynamoDbAttribute(\"{ProbeAttribute}\")] public {type} {ProbeProperty} {{ get; set; }}\n",
            ScalarConversionForm.TableSetKey =>
                $"[PartitionKey][DynamoDbAttribute(\"{ProbeAttribute}\"{attributeArgs})] public {type} {ProbeProperty} {{ get; set; }}\n",
            // The attribute name is the property name so that the generated variable names (the attribute name in lower case) carry the probe sentinel.
            ScalarConversionForm.TimeToLive =>
                stringPk + $"[TimeToLive][DynamoDbAttribute(\"{ProbeProperty}\"{attributeArgs})] public {type} {ProbeProperty} {{ get; set; }}\n",
            ScalarConversionForm.GeoLocationCoordinates =>
                stringPk + $"[DynamoDbAttribute(\"{ProbeProperty}\")][StoreCoordinates(LatitudeAttributeName = \"{ProbeProperty}_lat\", LongitudeAttributeName = \"{ProbeProperty}_lon\")] public {type} {ProbeProperty} {{ get; set; }}\n",
            _ => throw new ArgumentOutOfRangeException(nameof(c)),
        };
        return header + body + "}\n";
    }

    private static bool IsKeyFormatForm(ScalarConversionForm form)
        => form is ScalarConversionForm.KeyTextPartitionFormat or ScalarConversionForm.KeyTextSortFormat;

    private static string Specifier(ScalarConversionGoldenCase c) => c.Format != null ? ":" + SourceLiteralText(c.Format) : string.Empty;

    /// <summary>
    /// A format as the inside of a regular string literal of the entity source, so that the entity holds exactly the text of
    /// the row. It is written here, apart from the generator's own escaping, so that the rows do not test the code that they pin.
    /// </summary>
    private static string SourceLiteralText(string text)
        => text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");

    /// <summary>A computed key property and its two extracted properties: the probe property (index 0) and a string marker (index 1).</summary>
    private static string ComputedKey(string keyAttribute, string attributeName, string propertyName, string computedArguments, string type)
        => $"[{keyAttribute}][DynamoDbAttribute(\"{attributeName}\")][Computed({computedArguments})] public string {propertyName} {{ get; set; }} = string.Empty;\n"
        + $"[Extracted(\"{propertyName}\", 0)] public {type} {ProbeProperty} {{ get; set; }}\n"
        + $"[Extracted(\"{propertyName}\", 1)] public string Marker {{ get; set; }} = string.Empty;\n";

    private static string ExtractCase(ScalarConversionGoldenCase c, string className, IReadOnlyDictionary<string, string> files)
    {
        var lines = new List<string>();
        var sawFile = false;
        foreach (var (hint, text) in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            var label = FileLabel(c.Form, className, hint);
            if (label == null)
            {
                continue;
            }
            sawFile = true;
            var method = string.Empty;
            var inProbeRegion = false;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (c.Form == ScalarConversionForm.Stream)
                {
                    // The stream mapper names the property only in the comment that opens its block, so the block is the unit.
                    if (line.StartsWith("// Map " + ProbeProperty + " from stream attribute", StringComparison.Ordinal))
                    {
                        inProbeRegion = true;
                    }
                    else if (line.StartsWith("return entity;", StringComparison.Ordinal))
                    {
                        inProbeRegion = false;
                    }
                    if (inProbeRegion && line.Length > 0 && !line.StartsWith("//", StringComparison.Ordinal) && line != "{" && line != "}")
                    {
                        lines.Add($"{label}.{method} | {line}".Replace(className, "<Entity>"));
                    }
                    if (MethodName.Match(line) is { Success: true } sm)
                    {
                        method = sm.Groups[1].Value;
                    }
                    continue;
                }
                var m = MethodName.Match(line);
                if (m.Success)
                {
                    method = m.Groups[1].Value;
                }
                if (IsConversionLine(line))
                {
                    lines.Add($"{label}.{method} | " + line
                        .Replace(className, "<Entity>")
                        .Replace(className.ToLowerInvariant(), "<table>"));
                }
            }
        }
        if (!sawFile)
        {
            throw new InvalidOperationException($"The generator emitted no file for the golden case '{c.Id}' (entity {className}); the analyzer probably rejected the combination.");
        }
        return lines.Count == 0 ? NoConversion : string.Join("\n", lines);
    }

    /// <summary>Maps a generated file to the label of the form, or null when the form does not read that file.</summary>
    private static string? FileLabel(ScalarConversionForm form, string className, string hint)
    {
        if (!hint.StartsWith(className, StringComparison.Ordinal))
        {
            return null;
        }
        var rest = hint.Substring(className.Length);
        return form switch
        {
            ScalarConversionForm.Stream => rest == "StreamMapper.g.cs" ? "StreamMapper" : null,
            ScalarConversionForm.KeysOnlyRecord or ScalarConversionForm.TableSetKey => rest == "Table.g.cs" ? "Table" : null,
            _ => rest == ".g.cs" ? "Entity" : null,
        };
    }

    private static bool IsConversionLine(string line)
    {
        if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)
            || line.StartsWith("options?.Logger", StringComparison.Ordinal)
            || line.StartsWith("options.Logger", StringComparison.Ordinal)
            || line.Contains("discriminatorValue"))
        {
            return false;
        }
        if (line.Contains("Common ") && line.Contains("formats") || line.Contains("Ensure the stored value")
            || line.Contains("is not supported"))
        {
            return true;
        }
        var named = NameSentinels.Any(s => line.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0);
        if (!named)
        {
            return false;
        }
        return TextTokens.Any(t => line.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)
            || AttributeValueMember.IsMatch(line);
    }
}
