using System.Diagnostics.CodeAnalysis;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #248: an enum with <c>[DynamoDbAttribute(Format = ...)]</c> is stored as the formatted text. The write
/// existed; the read assigned a string to the enum property (CS0029). The formats <c>D</c> (the number), <c>G</c> (the
/// name) and <c>F</c> are read with <c>Enum.Parse</c>. Any other format cannot be reversed and is DYNDB138.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class EnumFormatTests
{
    private static readonly string Ns = NextNamespace("EnumFmt");
    private static readonly MatrixProperty[] Properties =
    {
        new("Color", "NumberFormat", "Color.Blue", AttributeArgs: ", Format = \"D\""),
        new("Color", "NameFormat", "Color.Green", AttributeArgs: ", Format = \"G\""),
        new("Color", "FlagsFormat", "Color.Red", AttributeArgs: ", Format = \"F\""),
        new("Color", "LowerFormat", "Color.Blue", AttributeArgs: ", Format = \"d\""),
        new("Color?", "NullableNumber", "Color.Blue", AttributeArgs: ", Format = \"D\""),
        new("Color?", "NullableName", "Color.Green", AttributeArgs: ", Format = \"G\""),
    };
    private static readonly Lazy<CompiledSample> Sample = new(() => Compile(BuildMatrixSource(Ns, Properties), Ns));

    [Fact]
    public void FormattedEnums_CompileAndAreStoredAsTheFormattedText()
    {
        var sample = Sample.Value;
        sample.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        var item = sample.ToItem(sample.CreateEntity());

        item["m_numberformat"].S.Should().Be("3");
        item["m_nameformat"].S.Should().Be("Green");
        item["m_flagsformat"].S.Should().Be("Red");
        item["m_lowerformat"].S.Should().Be("3");
        item["m_nullablenumber"].S.Should().Be("3");
        item["m_nullablename"].S.Should().Be("Green");
    }

    [Fact]
    public void FormattedEnums_ReadBack_ByEntityAndProjection()
    {
        var sample = Sample.Value;
        var entity = sample.CreateEntity();
        var item = sample.ToItem(entity);

        foreach (var property in Properties)
        {
            Describe(Get(sample.ReadEntity(item), property.Name)).Should().Be(Describe(Get(entity, property.Name)), property.Name);
            Describe(Get(sample.ReadProjection(item), property.Name)).Should().Be(Describe(Get(entity, property.Name)), property.Name);
        }
    }

    [Fact]
    public void FormattedEnum_ReadsANameAndANumber_WhateverTheFormatWas()
    {
        var sample = Sample.Value;
        var item = sample.ToItem(sample.CreateEntity());
        item["m_numberformat"] = new Amazon.DynamoDBv2.Model.AttributeValue { S = "Green" };
        item["m_nameformat"] = new Amazon.DynamoDBv2.Model.AttributeValue { S = "2" };

        Describe(Get(sample.ReadEntity(item), "NumberFormat")).Should().Be("Color.Green");
        Describe(Get(sample.ReadEntity(item), "NameFormat")).Should().Be("Color.Green");
    }

    [Fact]
    public void FormattedEnumSortKey_Compiles_AndRoundTrips()
    {
        // A key with Format D, as in EntityDefinition.md
        var ns = NextNamespace("EnumFmtKey");
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}.Entities
{{
    public enum Level {{ Low = 1, High = 2 }}
    [DynamoDbTable(""levels"")]
    public partial class Item
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"", Format = ""D"")] public Level Rank {{ get; set; }}
    }}
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView
    {{
        [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""sk"", Format = ""D"")] public Level Rank {{ get; set; }}
    }}
    public static class Sample
    {{
        public static Item Create() => new Item {{ Pk = ""p"", Rank = Level.High }};
    }}
}}";
        var (_, diagnostics) = Generate(source);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        var sample = CompileTypes(source, $"{ns}.Entities.Item", $"{ns}.Entities.ItemView");
        var entity = sample.CreateEntity();
        var item = sample.ToItem(entity);
        item["sk"].S.Should().Be("2");
        Describe(Get(sample.ReadEntity(item), "Rank")).Should().Be("Level.High");
    }

    [Theory]
    [InlineData("X")]
    [InlineData("G")]
    public void EncryptedEnumWithAFormat_IsNotDyndb138_AndIsStillEncryptedAsItsName(string format)
    {
        // The mapper picks the encrypted conversion before the format, so a Format on an [Encrypted] enum is not applied
        // (encryption-guide.md). It compiled and round-tripped before #248, so it must not become an error.
        var ns = NextNamespace("EnumFmtEnc");
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}.Entities
{{
    public enum Color {{ Red = 1, Green = 2, Blue = 3 }}
    [DynamoDbTable(""secrets"")]
    public partial class Secret
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [Encrypted] [DynamoDbAttribute(""color"", Format = ""{format}"")] public Color Shade {{ get; set; }}
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        diagnostics.Should().NotContain(d => d.Id == "DYNDB138");
        var mapper = string.Join("\n", generated);
        mapper.Should().Contain("Enum.TryParse").And.Contain("Shade.ToString()");
    }

    [Fact]
    public void ListOfEnumsAndFormattedEnumKey_GenerateCodeWithoutCompilerWarnings()
    {
        // CS0472: an enum element is never null, so the writer has no null check.
        // CS0618: Enum.ToString(string, IFormatProvider) is obsolete, so the key text is ToString("D").
        var ns = NextNamespace("EnumFmtWarn");
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}.Entities
{{
    public enum Level {{ Low = 1, High = 2 }}
    [DynamoDbTable(""levels"")]
    public partial class Item
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"", Format = ""D"")] public Level Rank {{ get; set; }}
        [DynamoDbAttribute(""levels"")] public List<Level> Levels {{ get; set; }} = new();
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        diagnostics.Where(d => d.Id is "CS0472" or "CS0618").Select(d => d.ToString()).Should().BeEmpty();
        generated.Should().Contain(g => g.Contains("S = x.ToString()"));
    }

    [Theory]
    [InlineData(" D ")]
    [InlineData("D ")]
    [InlineData(" G")]
    public void PaddedFormat_IsDyndb138_BecauseEnumToStringThrowsOnIt(string format)
    {
        // Enum.ToString(" D ") throws FormatException at the first Put, so the text must be the exact one-character format.
        var source = BuildMatrixSource(NextNamespace("EnumFmtPad"), new[]
        {
            new MatrixProperty("Color", "Padded", "Color.Blue", AttributeArgs: $", Format = \"{format}\""),
        });
        var (_, diagnostics) = Generate(source);

        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error && d.Id != "DYNDB160").ToList();
        errors.Should().ContainSingle().Which.Id.Should().Be("DYNDB138");
        errors[0].GetMessage().Should().Contain("'Padded'").And.Contain($"'{format}'");
    }

    [Theory]
    [InlineData("X")]
    [InlineData("N")]
    [InlineData("0000")]
    public void OtherFormats_AreDyndb138(string format)
    {
        var source = BuildMatrixSource(NextNamespace("EnumFmtBad"), new[]
        {
            new MatrixProperty("Color", "Bad", "Color.Blue", AttributeArgs: $", Format = \"{format}\""),
        });
        var (_, diagnostics) = Generate(source);

        // The projection that BuildMatrixSource adds refers to the rejected entity (DYNDB160): a known cascade
        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        errors.Where(e => e.Id != "DYNDB160").Should().ContainSingle();
        var error = errors.Single(e => e.Id == "DYNDB138");
        error.GetMessage().Should().Contain("'Bad'").And.Contain($"'{format}'").And.NotEndWith(".");
    }
}
