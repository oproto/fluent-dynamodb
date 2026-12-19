using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Issue #383: a <c>Format</c> or a key specifier that contains a backslash, a double quote, a newline or a brace is
/// written into the generated code as a C# string literal. The generated code must compile for every such text, and
/// the generated reader and writer must use the text that the user wrote (not the escaped form).
/// The entity source is compiled with the real generator, loaded, and run through its <c>ToDynamoDb</c> and
/// <c>FromDynamoDb</c> and its <c>Keys</c> class by reflection.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load a dynamic assembly")]
public class FormatLiteralEscapingTests
{
    private static readonly DateTime Instant = new(2024, 12, 25, 14, 30, 45, DateTimeKind.Utc);

    /// <summary>
    /// The C# source text of the <c>Format</c> argument (a regular or a verbatim string literal), the text that the
    /// property writes for the instant 2024-12-25 14:30:45 UTC, and whether that text reads back to the same instant.
    /// </summary>
    public static IEnumerable<object[]> FormatLiterals() => new[]
    {
        new object[] { "regular backslash", "\"yyyy-MM-ddTHH:mm:ss\\\\Z\"", "2024-12-25T14:30:45Z", true },
        new object[] { "verbatim backslash", "@\"yyyy-MM-ddTHH:mm:ss\\Z\"", "2024-12-25T14:30:45Z", true },
        new object[] { "regular quote", "\"HH\\\"h\\\"mm\"", "14h30", false },
        new object[] { "verbatim quote", "@\"HH\"\"h\"\"mm\"", "14h30", false },
        new object[] { "regular newline", "\"yyyy-MM-dd\\nHH\"", "2024-12-25\n14", false },
        new object[] { "verbatim newline", "@\"yyyy-MM-dd\nHH\"", "2024-12-25\n14", false },
        new object[] { "line separator", "\"yyyy-MM-dd\\u2028HH\"", "2024-12-25\u202814", false },
        // A backslash before t, n, r, 0, a, b, f, v, x, u or U (and a doubled backslash) compiled on 1.1.1 with another meaning: \\t gave a tab, not the literal t.
        new object[] { "backslash t", "\"yyyy-MM-dd\\\\tHH\"", "2024-12-25t14", false },
        new object[] { "doubled backslash", "\"yyyy-MM-dd\\\\\\\\HH\"", "2024-12-25\\14", false },
        new object[] { "braces", "\"yyyy-MM-dd{x}HH\"", "2024-12-25{x}14", false },
        new object[] { "apostrophe literal", "\"yyyy-MM-dd'T'HH:mm:ss'Z'\"", "2024-12-25T14:30:45Z", true },
        new object[] { "plain", "\"yyyy-MM-dd\"", "2024-12-25", false },
    };

    [Theory]
    [MemberData(nameof(FormatLiterals))]
    public void FormatOnDateTimeAndDateTimeOffset_CompilesAndWritesTheDeclaredText(string name, string literal, string expectedText, bool roundTrips)
    {
        _ = name;
        var entity = Load($@"
[DynamoDbTable(""fmt"")]
[GenerateStreamConversion]
public partial class FormatEntity
{{
    [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
    [DynamoDbAttribute(""when"", DateTimeKind = DateTimeKind.Utc, Format = {literal})] public DateTime When {{ get; set; }}
    [DynamoDbAttribute(""whenNullable"", Format = {literal})] public DateTime? WhenNullable {{ get; set; }}
    [DynamoDbAttribute(""offset"", Format = {literal})] public DateTimeOffset Offset {{ get; set; }}
}}", "FormatEntity");

        var instance = Activator.CreateInstance(entity)!;
        entity.GetProperty("Pk")!.SetValue(instance, "p");
        entity.GetProperty("When")!.SetValue(instance, Instant);
        entity.GetProperty("WhenNullable")!.SetValue(instance, Instant);
        entity.GetProperty("Offset")!.SetValue(instance, new DateTimeOffset(Instant));

        var item = (Dictionary<string, AttributeValue>)Call(entity, "ToDynamoDb", instance, null);

        item["when"].S.Should().Be(expectedText);
        item["whenNullable"].S.Should().Be(expectedText);
        item["offset"].S.Should().Be(expectedText);

        var read = Call(entity, "FromDynamoDb", item, null);
        if (roundTrips)
        {
            ((DateTime)entity.GetProperty("When")!.GetValue(read)!).Should().Be(Instant);
        }
    }

    [Theory]
    [InlineData("\"yyyy\\\\-MM\\\\-dd\"", "\"HH\\\\hmm\"", "\"0.00\\\\%\"")]
    [InlineData("@\"yyyy\\-MM\\-dd\"", "@\"HH\\hmm\"", "@\"0.00\\%\"")]
    [InlineData("\"yyyy\\\"-\\\"MM\"", "\"HH\\\"h\\\"mm\"", "\"0.00\\\"x\\\"\"")]
    public void FormatOnDateOnlyTimeOnlyAndNumber_CompilesAndRoundTrips(string dateLiteral, string timeLiteral, string numberLiteral)
    {
        var entity = Load($@"
[DynamoDbTable(""fmt2"")]
[GenerateStreamConversion]
public partial class FormatEntityTwo
{{
    [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
    [DynamoDbAttribute(""day"", Format = {dateLiteral})] public DateOnly Day {{ get; set; }}
    [DynamoDbAttribute(""time"", Format = {timeLiteral})] public TimeOnly Time {{ get; set; }}
    [DynamoDbAttribute(""amount"", Format = {numberLiteral})] public decimal Amount {{ get; set; }}
    [DynamoDbAttribute(""count"", Format = {numberLiteral})] public int Count {{ get; set; }}
}}", "FormatEntityTwo");

        var instance = Activator.CreateInstance(entity)!;
        entity.GetProperty("Pk")!.SetValue(instance, "p");
        entity.GetProperty("Day")!.SetValue(instance, new DateOnly(2024, 12, 25));
        entity.GetProperty("Time")!.SetValue(instance, new TimeOnly(14, 30));
        entity.GetProperty("Amount")!.SetValue(instance, 3.5m);
        entity.GetProperty("Count")!.SetValue(instance, 7);

        var item = (Dictionary<string, AttributeValue>)Call(entity, "ToDynamoDb", instance, null);

        // The written text is what the same format gives when it is passed to ToString directly.
        var expectedDay = new DateOnly(2024, 12, 25).ToString(UserFormat(dateLiteral), System.Globalization.CultureInfo.InvariantCulture);
        var expectedTime = new TimeOnly(14, 30).ToString(UserFormat(timeLiteral), System.Globalization.CultureInfo.InvariantCulture);
        item["day"].S.Should().Be(expectedDay);
        item["time"].S.Should().Be(expectedTime);
        item["amount"].S.Should().Be(3.5m.ToString(UserFormat(numberLiteral), System.Globalization.CultureInfo.InvariantCulture));
        item["count"].S.Should().Be(7.ToString(UserFormat(numberLiteral), System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("yyyy-MM-ddTHH:mm:ss\\\\Z", "G#2024-12-25T14:30:45Z#M#m")]
    [InlineData("HH\\\"h\\\"mm", "G#14h30#M#m")]
    [InlineData("yyyy-MM-dd'T'HH:mm", "G#2024-12-25T14:30#M#m")]
    [InlineData("yyyy-MM-dd\\\\tHH", "G#2024-12-25t14#M#m")]
    [InlineData("yyyy-MM-dd\\\\\\\\HH", "G#2024-12-25\\14#M#m")]
    public void SpecifierOfAComputedKey_CompilesAndBuildsAndReadsTheKey(string specifierSource, string expectedKey)
    {
        var entity = Load($@"
[DynamoDbTable(""fmtkey"")]
public partial class FormatKeyEntity
{{
    [PartitionKey][DynamoDbAttribute(""pk"")][Computed(""G#{{Day:{specifierSource}}}#M#{{Marker}}"")] public string Pk {{ get; set; }} = string.Empty;
    [Extracted(""Pk"", 0)] public DateTime Day {{ get; set; }}
    [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;
    [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
}}", "FormatKeyEntity");

        var keys = entity.GetNestedType("Keys")!;
        var built = (string)keys.GetMethod("Pk", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new object[] { Instant, "m" })!;
        built.Should().Be(expectedKey);

        // The mapper writes the same text as Keys.Pk.
        var instance = Activator.CreateInstance(entity)!;
        entity.GetProperty("Day")!.SetValue(instance, Instant);
        entity.GetProperty("Marker")!.SetValue(instance, "m");
        entity.GetProperty("Sk")!.SetValue(instance, "s");
        var item = (Dictionary<string, AttributeValue>)Call(entity, "ToDynamoDb", instance, null);
        item["pk"].S.Should().Be(expectedKey);

        // The extraction reads the same text back to the same instant (the clock time of a Z-suffixed key is the instant).
        var read = Call(entity, "FromDynamoDb", item, null);
        ((string)entity.GetProperty("Marker")!.GetValue(read)!).Should().Be("m");
    }

    [Fact]
    public void FormatLiteral_EscapesBackslashQuoteAndControlCharacters()
    {
        ScalarConversionEmitter.StringLiteral("a\\b").Should().Be("\"a\\\\b\"");
        ScalarConversionEmitter.StringLiteral("a\"b").Should().Be("\"a\\\"b\"");
        ScalarConversionEmitter.StringLiteral("a\nb\r\tc").Should().Be("\"a\\nb\\r\\tc\"");
        ScalarConversionEmitter.StringLiteral("a\0b\u0085c\u2028d\u2029e").Should().Be("\"a\\u0000b\\u0085c\\u2028d\\u2029e\"");
        ScalarConversionEmitter.StringLiteral("yyyy-MM-dd'T'").Should().Be("\"yyyy-MM-dd'T'\"");
        ScalarConversionEmitter.StringLiteral("{0:D4}").Should().Be("\"{0:D4}\"");
    }

    [Fact]
    public void InterpolatedLiteralText_DoublesBraces()
    {
        ScalarConversionEmitter.InterpolatedLiteralText("a{x}\\b").Should().Be("a{{x}}\\\\b");
    }

    /// <summary>Calls a public static generic mapper method of the entity (<c>ToDynamoDb</c>, <c>FromDynamoDb</c>) with the entity type as its type argument.</summary>
    private static object Call(Type entity, string name, params object?[] arguments)
    {
        var method = entity.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == name && m.IsGenericMethodDefinition && m.GetParameters().Length == arguments.Length
                && (m.GetParameters()[0].ParameterType.IsGenericParameter || m.GetParameters()[0].ParameterType.IsInstanceOfType(arguments[0])));
        return method.MakeGenericMethod(entity).Invoke(null, arguments)!;
    }

    /// <summary>The value of a C# string literal written as source text: regular or verbatim.</summary>
    private static string UserFormat(string literal)
    {
        if (literal.StartsWith("@\"", StringComparison.Ordinal))
        {
            return literal.Substring(2, literal.Length - 3).Replace("\"\"", "\"");
        }
        var inner = literal.Substring(1, literal.Length - 2);
        return inner.Replace("\\\\", "\u0001").Replace("\\\"", "\"").Replace("\u0001", "\\");
    }

    private static Type Load(string entitySource, string typeName)
    {
        var source = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace FormatLiteralTests
{" + entitySource + "}";
        var result = DynamicCompilationHelper.CompileAndLoad(source, DynamicCompilationHelper.GetLambdaReferences()
            .Append(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.Streams.Processing.StreamRecordProcessorBuilder))),
            new DynamoDbSourceGenerator());
        return result.Assembly.GetType("FormatLiteralTests." + typeName)!;
    }
}
