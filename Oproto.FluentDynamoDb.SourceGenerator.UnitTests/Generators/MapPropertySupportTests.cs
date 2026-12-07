using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Amazon.DynamoDBv2.Model;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #248: a <c>Dictionary&lt;string, T&gt;</c> property is a DynamoDB map for a string, a number, a bool, a
/// Guid, a date or time, an enum, a <c>byte[]</c> and an <c>AttributeValue</c> value. Before, only <c>string</c> and
/// <c>object</c> values compiled, and an <c>AttributeValue</c> map did not (the type text was never matched). A list of
/// enums (<c>List&lt;Color&gt;</c>) is a list of strings. The entity and its projection read back what the entity wrote.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class MapPropertySupportTests
{
    private const string Dt = "new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Unspecified)";
    private static readonly string Ns = NextNamespace("MapSup");

    /// <summary>The property, the value stored under key "a", and the DynamoDB attribute member of each entry.</summary>
    private sealed record MapCase(string ValueType, string Value, string StoredMember, string? Stored)
    {
        public string Name => "M" + new string(ValueType.Where(char.IsLetterOrDigit).ToArray()) + (ValueType.EndsWith("[]", StringComparison.Ordinal) ? "Array" : "");
        public MatrixProperty Property => new($"Dictionary<string, {ValueType}>", Name,
            $"new Dictionary<string, {ValueType}> {{ [\"a\"] = {Value}, [\"b\"] = {Value} }}", Initializer: " = new();");
    }

    private static readonly MapCase[] Cases =
    {
        new("int", "-1234567", "N", "-1234567"),
        new("long", "long.MinValue", "N", "-9223372036854775808"),
        new("short", "(short)-12345", "N", "-12345"),
        new("byte", "(byte)200", "N", "200"),
        new("sbyte", "(sbyte)-100", "N", "-100"),
        new("ushort", "(ushort)65000", "N", "65000"),
        new("uint", "4000000000u", "N", "4000000000"),
        new("ulong", "ulong.MaxValue", "N", "18446744073709551615"),
        new("decimal", "1234567.891m", "N", "1234567.891"),
        new("double", "1234567.891d", "N", "1234567.891"),
        new("float", "1.25f", "N", "1.25"),
        new("bool", "true", "BOOL", "True"),
        new("Guid", "Guid.Parse(\"11111111-2222-3333-4444-555555555555\")", "S", "11111111-2222-3333-4444-555555555555"),
        new("DateTime", Dt, "S", null),
        new("DateTimeOffset", "new DateTimeOffset(2025, 3, 4, 9, 30, 15, TimeSpan.FromHours(2))", "S", "2025-03-04T09:30:15.0000000+02:00"),
        new("DateOnly", "new DateOnly(2025, 3, 4)", "S", "2025-03-04"),
        new("TimeOnly", "new TimeOnly(9, 30, 15)", "S", "09:30:15.0000000"),
        new("TimeSpan", "TimeSpan.FromMinutes(-90)", "N", "-54000000000"),
        new("char", "'q'", "S", "q"),
        new("Color", "Color.Green", "S", "Green"),
        new("byte[]", "new byte[] { 0, 1, 255 }", "B", null),
    };

    private static readonly MatrixProperty[] Properties = Cases.Select(c => c.Property).Concat(new[]
    {
        new MatrixProperty("Dictionary<string, string>", "MString", "new Dictionary<string, string> { [\"a\"] = \"x\" }", Initializer: " = new();"),
        new MatrixProperty("Dictionary<string, object>", "MObject", "new Dictionary<string, object> { [\"a\"] = \"x\" }", Initializer: " = new();"),
        new MatrixProperty("Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>", "MAttribute",
            "new Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> { [\"a\"] = new Amazon.DynamoDBv2.Model.AttributeValue { S = \"x\" }, [\"n\"] = new Amazon.DynamoDBv2.Model.AttributeValue { N = \"7\" } }",
            Initializer: " = new();"),
        new MatrixProperty("Dictionary<string, int>?", "MNullable", "new Dictionary<string, int> { [\"a\"] = 5 }"),
        new MatrixProperty("List<Color>", "EnumList", "new List<Color> { Color.Blue, Color.Red }", Initializer: " = new();"),
        new MatrixProperty("List<Color>?", "EnumListNullable", "new List<Color> { Color.Green }"),
    }).ToArray();

    private static readonly Lazy<CompiledSample> Sample = new(() => Compile(BuildMatrixSource(Ns, Properties), Ns));

    public static IEnumerable<object[]> CaseNames() => Cases.Select(c => new object[] { c.ValueType });

    [Fact]
    public void EveryMapShape_Compiles_WithoutGeneratorErrors()
    {
        var sample = Sample.Value;
        sample.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        sample.EmitDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void ScalarMap_IsStoredAsAMapOfTheDynamoDbType_AndReadsBackEqual(string valueType)
    {
        var c = Cases.Single(x => x.ValueType == valueType);
        var sample = Sample.Value;
        var entity = sample.CreateEntity();
        var item = sample.ToItem(entity);

        var attribute = item["m_" + c.Name.ToLowerInvariant()];
        attribute.M.Should().NotBeNull().And.HaveCount(2);
        var stored = attribute.M["a"];
        switch (c.StoredMember)
        {
            case "N": stored.N.Should().Be(c.Stored); break;
            case "S": stored.S.Should().NotBeNull(); if (c.Stored != null) stored.S.Should().Be(c.Stored); break;
            case "BOOL": stored.BOOL.Should().BeTrue(); break;
            case "B": stored.B.ToArray().Should().Equal(0, 1, 255); break;
        }
        Describe(Get(sample.ReadEntity(item), c.Name)).Should().Be(Describe(Get(entity, c.Name)));
        Describe(Get(sample.ReadProjection(item), c.Name)).Should().Be(Describe(Get(entity, c.Name)));
    }

    [Fact]
    public void ScalarMap_IsCultureIndependent()
    {
        var sample = Sample.Value;
        var entity = sample.CreateEntity();
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var item = sample.ToItem(entity);
            item["m_mdecimal"].M["a"].N.Should().Be("1234567.891");
            item["m_mdouble"].M["a"].N.Should().Be("1234567.891");
            Describe(Get(sample.ReadEntity(item), "Mdecimal")).Should().Be(Describe(Get(entity, "Mdecimal")));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void AttributeValueMap_IsTheMapItself()
    {
        var sample = Sample.Value;
        var entity = sample.CreateEntity();
        var item = sample.ToItem(entity);

        item["m_mattribute"].M["a"].S.Should().Be("x");
        item["m_mattribute"].M["n"].N.Should().Be("7");
        var read = (Dictionary<string, AttributeValue>)Get(sample.ReadEntity(item), "MAttribute")!;
        read["a"].S.Should().Be("x");
        read["n"].N.Should().Be("7");
    }

    [Fact]
    public void EmptyAndNullMaps_AreNotWritten_AndANullableMapReadsAsNull()
    {
        var sample = Sample.Value;
        var sparse = sample.ToItem(sample.CreateEntity("CreateSparse"));

        sparse.Should().NotContainKey("m_mnullable");
        Get(sample.ReadEntity(sparse), "MNullable").Should().BeNull();
    }

    [Fact]
    public void EnumList_IsAListOfNames_AndReadsBackEqual()
    {
        var sample = Sample.Value;
        var entity = sample.CreateEntity();
        var item = sample.ToItem(entity);

        item["m_enumlist"].L.Select(v => v.S).Should().Equal("Blue", "Red");
        Describe(Get(sample.ReadEntity(item), "EnumList")).Should().Be(Describe(Get(entity, "EnumList")));
        Describe(Get(sample.ReadProjection(item), "EnumList")).Should().Be(Describe(Get(entity, "EnumList")));
        Describe(Get(sample.ReadEntity(item), "EnumListNullable")).Should().Be(Describe(Get(entity, "EnumListNullable")));
    }

    [Fact]
    public void GeneratedText_UsesTheEmitterForTheValues_AndKeepsTheStringAndObjectBranches()
    {
        var source = BuildMatrixSource(NextNamespace("MapTxt"), new[]
        {
            new MatrixProperty("Dictionary<string, decimal>", "D", "new Dictionary<string, decimal>()", Initializer: " = new();"),
            new MatrixProperty("Dictionary<string, string>", "S", "new Dictionary<string, string>()", Initializer: " = new();"),
        });
        var (generated, diagnostics) = Generate(source);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        var text = string.Join("\n", generated);
        text.Should().Contain("N = kvp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)");
        text.Should().Contain("new AttributeValue { S = kvp.Value }", "the string map is unchanged");
    }
}
