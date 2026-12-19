using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Analysis;

/// <summary>
/// GitHub issue #330, PR 2: the <c>DateTimeEnforcement</c> argument of <c>[DynamoDbAttribute]</c>, <c>[DynamoDbTable]</c>,
/// <c>[DynamoDbEntity]</c> and <c>[Extracted]</c> is read through the semantic model, validated (DYNDB156, DYNDB157) and
/// resolved (property, then entity, then Lenient). Nothing consumes the mode.
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeEnforcementArgumentTests
{
    private const string Pk = @"[PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;";

    // ---- Resolution: property, then entity, then Lenient ------------------------------------------------------------

    [Fact]
    public void NothingSet_ResolvesToLenient_AndNothingIsDeclared()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "[DynamoDbAttribute(\"ts\")] public DateTime Ts { get; set; }");
        model.Should().NotBeNull(Describe(analyzer));
        model!.DateTimeEnforcement.Should().BeNull();
        var ts = model.Properties.Single(p => p.PropertyName == "Ts");
        ts.DateTimeEnforcement.Should().BeNull();
        ts.EffectiveDateTimeEnforcement.Should().Be(DateTimeEnforcement.Lenient);
        analyzer.Diagnostics.Should().BeEmpty(Describe(analyzer));
    }

    [Theory]
    [InlineData("Lenient", "Lenient")]
    [InlineData("Declared", "Declared")]
    [InlineData("Strict", "Strict")]
    public void EntityDefault_AppliesToAPropertyThatWritesNone(string entityMode, string expectedName)
    {
        var expected = Enum.Parse<DateTimeEnforcement>(expectedName);
        var (model, analyzer) = Analyze(
            $"[DynamoDbTable(\"e\", DateTimeEnforcement = DateTimeEnforcement.{entityMode})]",
            "[DynamoDbAttribute(\"ts\", DateTimeKind = DateTimeKind.Utc)] public DateTime Ts { get; set; }");
        model.Should().NotBeNull(Describe(analyzer));
        model!.DateTimeEnforcement.Should().Be(expected);
        var ts = model.Properties.Single(p => p.PropertyName == "Ts");
        ts.DateTimeEnforcement.Should().BeNull("the property wrote no argument");
        ts.EffectiveDateTimeEnforcement.Should().Be(expected);
        analyzer.Diagnostics.Should().BeEmpty(Describe(analyzer));
    }

    [Theory]
    [InlineData("Strict", "Lenient")]
    [InlineData("Declared", "Lenient")]
    [InlineData("Lenient", "Strict")]
    [InlineData("Lenient", "Declared")]
    [InlineData("Strict", "Declared")]
    [InlineData("Declared", "Strict")]
    public void PropertyArgument_OverridesTheEntityDefault(string entityMode, string propertyMode)
    {
        var (model, analyzer) = Analyze(
            $"[DynamoDbTable(\"e\", DateTimeEnforcement = DateTimeEnforcement.{entityMode})]",
            $"[DynamoDbAttribute(\"ts\", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.{propertyMode})] public DateTime Ts {{ get; set; }}");
        model.Should().NotBeNull(Describe(analyzer));
        var ts = model!.Properties.Single(p => p.PropertyName == "Ts");
        // The presence of the argument decides: a written Lenient overrides a Strict entity (decision D3)
        ts.DateTimeEnforcement.Should().Be(Enum.Parse<DateTimeEnforcement>(propertyMode));
        ts.EffectiveDateTimeEnforcement.Should().Be(Enum.Parse<DateTimeEnforcement>(propertyMode));
        analyzer.Diagnostics.Should().BeEmpty(Describe(analyzer));
    }

    [Fact]
    public void AnEntityDefault_AppliesToEveryProperty_AndAPropertyOverridesOnlyItself()
    {
        var (model, analyzer) = Analyze(
            "[DynamoDbTable(\"e\", DateTimeEnforcement = DateTimeEnforcement.Strict)]",
            @"[DynamoDbAttribute(""a"", DateTimeKind = DateTimeKind.Utc)] public DateTime A { get; set; }
              [DynamoDbAttribute(""b"", DateTimeEnforcement = DateTimeEnforcement.Lenient)] public DateTime B { get; set; }
              [DynamoDbAttribute(""c"", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> C { get; set; } = new();
              [DynamoDbAttribute(""n"")] public string N { get; set; } = string.Empty;");
        model.Should().NotBeNull(Describe(analyzer));
        Effective(model!, "A").Should().Be(DateTimeEnforcement.Strict);
        Effective(model, "B").Should().Be(DateTimeEnforcement.Lenient);
        Effective(model, "C").Should().Be(DateTimeEnforcement.Strict);
        // A property of another type gets the entity default too: the default is not a placement, so it is not reported
        Effective(model, "N").Should().Be(DateTimeEnforcement.Strict);
        analyzer.Diagnostics.Should().BeEmpty(Describe(analyzer));
    }

    [Fact]
    public void TypeBasedTableReference_ReadsTheDefaultToo()
    {
        var (model, analyzer) = Analyze(
            "[DynamoDbTable(typeof(MyTable), DateTimeEnforcement = DateTimeEnforcement.Declared)]",
            "[DynamoDbAttribute(\"ts\")] public DateTime Ts { get; set; }",
            extra: "public partial class MyTable { }");
        model.Should().NotBeNull(Describe(analyzer));
        model!.DateTimeEnforcement.Should().Be(DateTimeEnforcement.Declared);
        Effective(model, "Ts").Should().Be(DateTimeEnforcement.Declared);
    }

    // A nested [DynamoDbEntity] type resolves its own setting (D20): the mode of the parent does not reach into it
    [Theory]
    [InlineData("Strict", null, "Lenient")]
    [InlineData("Declared", "Lenient", "Lenient")]
    [InlineData("Lenient", "Strict", "Strict")]
    [InlineData("Strict", "Declared", "Declared")]
    public void NestedEntity_ResolvesItsOwnSetting(string parentMode, string? nestedMode, string expectedNestedName)
    {
        var expectedNested = Enum.Parse<DateTimeEnforcement>(expectedNestedName);
        var nestedAttribute = nestedMode == null ? "[DynamoDbEntity]" : $"[DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.{nestedMode})]";
        var source = Source(
            $"[DynamoDbTable(\"e\", DateTimeEnforcement = DateTimeEnforcement.{parentMode})]",
            "[DynamoDbMap] [DynamoDbAttribute(\"inner\")] public Inner Inner { get; set; } = new();\n[DynamoDbAttribute(\"ts\")] public DateTime Ts { get; set; }",
            extra: $"{nestedAttribute} public partial class Inner {{ [DynamoDbAttribute(\"moment\")] public DateTime At {{ get; set; }} }}");
        var parent = AnalyzeSource(source, "E");
        var nested = AnalyzeSource(source, "Inner");
        parent.Model.Should().NotBeNull(Describe(parent.Analyzer));
        nested.Model.Should().NotBeNull(Describe(nested.Analyzer));
        Effective(parent.Model!, "Ts").Should().Be(Enum.Parse<DateTimeEnforcement>(parentMode));
        nested.Model!.DateTimeEnforcement.Should().Be(nestedMode == null ? null : Enum.Parse<DateTimeEnforcement>(nestedMode));
        Effective(nested.Model, "At").Should().Be(expectedNested);
    }

    // ---- Spellings --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("DateTimeEnforcement.Strict", "Strict")]
    [InlineData("Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement.Declared", "Declared")]
    [InlineData("Strict", "Strict")]
    [InlineData("Declared", "Declared")]
    [InlineData("ConstMode", "Strict")]
    [InlineData("C.ConstMode", "Strict")]
    [InlineData("(DateTimeEnforcement)2", "Strict")]
    [InlineData("(Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement)1", "Declared")]
    [InlineData("(DateTimeEnforcement)StrictNumber", "Strict")]
    [InlineData("(DateTimeEnforcement.Strict)", "Strict")]
    [InlineData("(DateTimeEnforcement)0", "Lenient")]
    [InlineData("default", "Lenient")]
    [InlineData("default(DateTimeEnforcement)", "Lenient")]
    [InlineData("DateTimeEnforcement.Declared | DateTimeEnforcement.Lenient", "Declared")]
    public void EverySpelling_IsReadOnProperty_Table_AndEntity(string expression, string expectedName)
    {
        var expected = Enum.Parse<DateTimeEnforcement>(expectedName);
        var onProperty = Analyze("[DynamoDbTable(\"e\")]", $"[DynamoDbAttribute(\"ts\", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = {expression})] public DateTime Ts {{ get; set; }}");
        onProperty.Model.Should().NotBeNull(Describe(onProperty.Analyzer));
        var ts = onProperty.Model!.Properties.Single(p => p.PropertyName == "Ts");
        ts.DateTimeEnforcement.Should().Be(expected, "a written argument is a declaration, even when it is Lenient");
        ts.EffectiveDateTimeEnforcement.Should().Be(expected);
        onProperty.Analyzer.Diagnostics.Should().BeEmpty(Describe(onProperty.Analyzer));

        var onTable = Analyze($"[DynamoDbTable(\"e\", DateTimeEnforcement = {expression})]", "[DynamoDbAttribute(\"ts\", DateTimeKind = DateTimeKind.Utc)] public DateTime Ts { get; set; }");
        onTable.Model!.DateTimeEnforcement.Should().Be(expected);
        onTable.Analyzer.Diagnostics.Should().BeEmpty(Describe(onTable.Analyzer));

        var source = Source("[DynamoDbTable(\"e\")]", "[DynamoDbMap] [DynamoDbAttribute(\"inner\")] public Inner Inner { get; set; } = new();",
            extra: $"[DynamoDbEntity(DateTimeEnforcement = {expression})] public partial class Inner {{ [DynamoDbAttribute(\"moment\", DateTimeKind = DateTimeKind.Utc)] public DateTime At {{ get; set; }} }}");
        var onEntity = AnalyzeSource(source, "Inner");
        onEntity.Model!.DateTimeEnforcement.Should().Be(expected);
        onEntity.Analyzer.Diagnostics.Should().BeEmpty(Describe(onEntity.Analyzer));
    }

    [Fact]
    public void ArgumentThatIsNotAConstant_ReportsDyndb159_AndIsNotSet()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "[DynamoDbAttribute(\"ts\", DateTimeEnforcement = NotConstMode)] public DateTime Ts { get; set; }");
        model.Should().NotBeNull(Describe(analyzer));
        analyzer.Diagnostics.Select(d => d.Id).Should().Equal("DYNDB159");
        var ts = model!.Properties.Single(p => p.PropertyName == "Ts");
        ts.DateTimeEnforcement.Should().BeNull();
        ts.EffectiveDateTimeEnforcement.Should().Be(DateTimeEnforcement.Lenient);
    }

    // ---- DYNDB156: a value that is not a member of the enum --------------------------------------------------------

    [Theory]
    [InlineData("(DateTimeEnforcement)99")]
    [InlineData("(DateTimeEnforcement)3")]
    [InlineData("(DateTimeEnforcement)(-1)")]
    [InlineData("(DateTimeEnforcement)BadNumber")]
    [InlineData("(DateTimeEnforcement)(DateTimeEnforcement.Strict + 1)")]
    public void InvalidValue_OnAProperty_IsDyndb156_AndTheArgumentIsTreatedAsAbsent(string expression)
    {
        var (model, analyzer) = Analyze(
            "[DynamoDbTable(\"e\", DateTimeEnforcement = DateTimeEnforcement.Declared)]",
            $"[DynamoDbAttribute(\"ts\", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = {expression})] public DateTime Ts {{ get; set; }}");
        model.Should().NotBeNull("the error fails the build, and the analysis continues as if the argument were absent");
        var diagnostic = analyzer.Diagnostics.Should().ContainSingle(Describe(analyzer)).Subject;
        diagnostic.Id.Should().Be("DYNDB156");
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostic.GetMessage().Should().Be("DateTimeEnforcement on property 'Ts' of 'E' is not Lenient, Declared or Strict");
        diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan).Should().StartWith("DateTimeEnforcement =");
        var ts = model!.Properties.Single(p => p.PropertyName == "Ts");
        ts.DateTimeEnforcement.Should().BeNull();
        ts.EffectiveDateTimeEnforcement.Should().Be(DateTimeEnforcement.Declared, "the entity default applies, as if the argument were absent");
    }

    [Fact]
    public void InvalidValue_OnATable_IsDyndb156()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\", DateTimeEnforcement = (DateTimeEnforcement)99)]", "[DynamoDbAttribute(\"ts\")] public DateTime Ts { get; set; }");
        model.Should().NotBeNull(Describe(analyzer));
        var diagnostic = analyzer.Diagnostics.Should().ContainSingle(Describe(analyzer)).Subject;
        diagnostic.Id.Should().Be("DYNDB156");
        diagnostic.GetMessage().Should().Be("DateTimeEnforcement on entity 'E' is not Lenient, Declared or Strict");
        model!.DateTimeEnforcement.Should().BeNull();
        Effective(model, "Ts").Should().Be(DateTimeEnforcement.Lenient);
    }

    [Fact]
    public void InvalidValue_OnANestedEntity_IsDyndb156()
    {
        var source = Source("[DynamoDbTable(\"e\")]", "[DynamoDbMap] [DynamoDbAttribute(\"inner\")] public Inner Inner { get; set; } = new();",
            extra: "[DynamoDbEntity(DateTimeEnforcement = (DateTimeEnforcement)99)] public partial class Inner { [DynamoDbAttribute(\"moment\")] public DateTime At { get; set; } }");
        var nested = AnalyzeSource(source, "Inner");
        nested.Model.Should().NotBeNull(Describe(nested.Analyzer));
        var diagnostic = nested.Analyzer.Diagnostics.Should().ContainSingle(Describe(nested.Analyzer)).Subject;
        diagnostic.Id.Should().Be("DYNDB156");
        diagnostic.GetMessage().Should().Be("DateTimeEnforcement on entity 'Inner' is not Lenient, Declared or Strict");
        nested.Model!.DateTimeEnforcement.Should().BeNull();
    }

    [Fact]
    public void InvalidValue_OnAnInvalidArgumentOfAnUnsupportedType_IsOnlyDyndb156()
    {
        // The value is rejected first and the argument is then treated as absent, so the placement is not judged
        var (_, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "[DynamoDbAttribute(\"s\", DateTimeEnforcement = (DateTimeEnforcement)99)] public string S { get; set; } = string.Empty;");
        analyzer.Diagnostics.Select(d => d.Id).Should().Equal("DYNDB156");
    }

    // ---- DYNDB157: an argument on a property where it has no effect -------------------------------------------------

    [Theory]
    [InlineData("string", "string")]
    [InlineData("int", "int")]
    [InlineData("int?", "int?")]
    [InlineData("decimal", "decimal")]
    [InlineData("bool", "bool")]
    [InlineData("System.Guid", "System.Guid")]
    [InlineData("System.DayOfWeek", "System.DayOfWeek")]
    [InlineData("byte[]", "byte[]")]
    [InlineData("System.DateTimeOffset", "System.DateTimeOffset")]
    [InlineData("System.DateOnly", "System.DateOnly")]
    [InlineData("System.TimeOnly", "System.TimeOnly")]
    [InlineData("System.TimeSpan", "System.TimeSpan")]
    [InlineData("System.DateTimeOffset?", "System.DateTimeOffset?")]
    [InlineData("System.DateOnly?", "System.DateOnly?")]
    [InlineData("System.TimeOnly?", "System.TimeOnly?")]
    [InlineData("List<System.DateTimeOffset>", "System.Collections.Generic.List<System.DateTimeOffset>")]
    [InlineData("List<System.DateOnly>", "System.Collections.Generic.List<System.DateOnly>")]
    [InlineData("List<System.TimeOnly>", "System.Collections.Generic.List<System.TimeOnly>")]
    [InlineData("List<string>", "System.Collections.Generic.List<string>")]
    [InlineData("List<int>", "System.Collections.Generic.List<int>")]
    [InlineData("Dictionary<string, System.DateTimeOffset>", "System.Collections.Generic.Dictionary<string, System.DateTimeOffset>")]
    [InlineData("Dictionary<string, System.DateOnly>", "System.Collections.Generic.Dictionary<string, System.DateOnly>")]
    [InlineData("Dictionary<string, System.TimeOnly>", "System.Collections.Generic.Dictionary<string, System.TimeOnly>")]
    [InlineData("Dictionary<string, string>", "System.Collections.Generic.Dictionary<string, string>")]
    [InlineData("HashSet<int>", "System.Collections.Generic.HashSet<int>")]
    public void ArgumentOnAnotherType_IsDyndb157_ForEveryValue(string type, string displayed)
    {
        foreach (var mode in new[] { "Lenient", "Declared", "Strict" })
        {
            var (_, analyzer) = Analyze("[DynamoDbTable(\"e\")]", $"[DynamoDbAttribute(\"v\", DateTimeEnforcement = DateTimeEnforcement.{mode})] public {type} V {{ get; set; }} = default!;");
            var diagnostic = analyzer.Diagnostics.Where(d => d.Id == "DYNDB157").Should().ContainSingle($"{mode}: {Describe(analyzer)}").Subject;
            diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
            diagnostic.GetMessage().Should().Be(
                $"DateTimeEnforcement on property 'V' of 'E' has no effect because its type is {displayed} and not a DateTime or a collection of DateTime");
            diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan).Should().Be($"DateTimeEnforcement = DateTimeEnforcement.{mode}");
            analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB156");
        }
    }

    [Theory]
    [InlineData("System.DateTime")]
    [InlineData("System.DateTime?")]
    [InlineData("List<System.DateTime>")]
    [InlineData("IList<System.DateTime>")]
    [InlineData("ICollection<System.DateTime>")]
    [InlineData("IEnumerable<System.DateTime>")]
    [InlineData("IReadOnlyList<System.DateTime>")]
    [InlineData("IReadOnlyCollection<System.DateTime>")]
    [InlineData("Dictionary<string, System.DateTime>")]
    public void ArgumentOnADateTimeShape_IsAccepted(string type)
    {
        foreach (var mode in new[] { "Lenient", "Declared", "Strict" })
        {
            var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", $"[DynamoDbAttribute(\"v\", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.{mode})] public {type} V {{ get; set; }} = default!;");
            analyzer.Diagnostics.Where(d => d.Id is "DYNDB156" or "DYNDB157").Should().BeEmpty($"{mode}: {Describe(analyzer)}");
            Effective(model!, "V").Should().Be(Enum.Parse<DateTimeEnforcement>(mode));
        }
    }

    [Fact]
    public void ArgumentOnAnEncryptedOrTtlDateTime_IsAccepted()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]",
            @"[Encrypted] [DynamoDbAttribute(""enc"", DateTimeEnforcement = DateTimeEnforcement.Strict)] public DateTime Enc { get; set; }
              [TimeToLive] [DynamoDbAttribute(""ttl"", DateTimeEnforcement = DateTimeEnforcement.Declared)] public DateTime Ttl { get; set; }");
        analyzer.Diagnostics.Where(d => d.Id is "DYNDB156" or "DYNDB157").Should().BeEmpty(Describe(analyzer));
        Effective(model!, "Enc").Should().Be(DateTimeEnforcement.Strict);
        Effective(model!, "Ttl").Should().Be(DateTimeEnforcement.Declared);
    }

    // A collection of DateTime that the mapper rejects with its own error is not reported a second time, with a message
    // that would say it is not a collection of DateTime
    [Theory]
    [InlineData("HashSet<System.DateTime>")]
    [InlineData("ISet<System.DateTime>")]
    [InlineData("System.DateTime[]")]
    [InlineData("List<System.DateTime?>")]
    [InlineData("Dictionary<string, System.DateTime?>")]
    [InlineData("Dictionary<int, System.DateTime>")]
    public void ArgumentOnAnUnsupportedDateTimeCollection_IsNotDyndb157(string type)
    {
        var (_, analyzer) = Analyze("[DynamoDbTable(\"e\")]", $"[DynamoDbAttribute(\"v\", DateTimeEnforcement = DateTimeEnforcement.Strict)] public {type} V {{ get; set; }} = default!;");
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB156" || d.Id == "DYNDB157", Describe(analyzer));
        analyzer.Diagnostics.Should().Contain(d => d.Severity == DiagnosticSeverity.Error, "the shape has its own error: " + Describe(analyzer));
    }

    [Fact]
    public void PropertyWithoutDynamoDbAttribute_HasNoArgumentToJudge()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\", DateTimeEnforcement = DateTimeEnforcement.Strict)]", "public string NotMapped { get; set; } = string.Empty;");
        analyzer.Diagnostics.Should().BeEmpty(Describe(analyzer));
        Effective(model!, "NotMapped").Should().Be(DateTimeEnforcement.Strict);
    }

    // ---- [Extracted] key components ---------------------------------------------------------------------------------

    private const string ComputedKey = @"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Pk { get; set; } = string.Empty;";

    [Fact]
    public void Extracted_ReadsKindAndEnforcement_AsAssertionsOnTheKeyModel()
    {
        var (model, analyzer) = AnalyzeWithKey(
            "[DynamoDbTable(\"e\", DateTimeEnforcement = DateTimeEnforcement.Declared)]",
            @"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict)] public DateTime Day { get; set; }
              [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;");
        model.Should().NotBeNull(Describe(analyzer));
        analyzer.Diagnostics.Where(d => d.Id is "DYNDB156" or "DYNDB157" or "DYNDB159").Should().BeEmpty(Describe(analyzer));
        var day = model!.Properties.Single(p => p.PropertyName == "Day");
        day.ExtractedKey!.DateTimeKind.Should().Be(DateTimeKind.Utc);
        day.ExtractedKey.DateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict);
        day.EffectiveDateTimeEnforcement.Should().Be(DateTimeEnforcement.Strict, "the component's own argument wins over the entity default");
        // The mapped-property fields are untouched: nothing reads the assertion yet, so the mapper emits the same code
        day.DateTimeKind.Should().BeNull();
        day.DateTimeEnforcement.Should().BeNull();
        var marker = model.Properties.Single(p => p.PropertyName == "Marker");
        marker.ExtractedKey!.DateTimeKind.Should().BeNull();
        marker.ExtractedKey.DateTimeEnforcement.Should().BeNull();
        marker.EffectiveDateTimeEnforcement.Should().Be(DateTimeEnforcement.Declared, "the entity default");
    }

    [Theory]
    [InlineData("DateTimeKind.Utc", DateTimeKind.Utc)]
    [InlineData("Local", DateTimeKind.Local)]
    [InlineData("(DateTimeKind)1", DateTimeKind.Utc)]
    [InlineData("DateTimeKind.Unspecified", DateTimeKind.Unspecified)]
    public void Extracted_DateTimeKind_EverySpellingIsRead(string expression, DateTimeKind expected)
    {
        var (model, analyzer) = AnalyzeWithKey("[DynamoDbTable(\"e\")]",
            $@"[Extracted(""Pk"", 0, DateTimeKind = {expression})] public DateTime Day {{ get; set; }}
               [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;");
        model!.Properties.Single(p => p.PropertyName == "Day").ExtractedKey!.DateTimeKind.Should().Be(expected, Describe(analyzer));
    }

    [Theory]
    [InlineData("Strict", "Strict")]
    [InlineData("(DateTimeEnforcement)1", "Declared")]
    [InlineData("ConstMode", "Strict")]
    [InlineData("default", "Lenient")]
    public void Extracted_Enforcement_EverySpellingIsRead(string expression, string expectedName)
    {
        var expected = Enum.Parse<DateTimeEnforcement>(expectedName);
        var (model, analyzer) = AnalyzeWithKey("[DynamoDbTable(\"e\")]",
            $@"[Extracted(""Pk"", 0, DateTimeEnforcement = {expression})] public DateTime Day {{ get; set; }}
               [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;");
        analyzer.Diagnostics.Where(d => d.Id is "DYNDB156" or "DYNDB157" or "DYNDB159").Should().BeEmpty(Describe(analyzer));
        model!.Properties.Single(p => p.PropertyName == "Day").ExtractedKey!.DateTimeEnforcement.Should().Be(expected);
    }

    [Fact]
    public void Extracted_InvalidValue_IsDyndb156()
    {
        var (model, analyzer) = AnalyzeWithKey("[DynamoDbTable(\"e\")]",
            @"[Extracted(""Pk"", 0, DateTimeEnforcement = (DateTimeEnforcement)99)] public DateTime Day { get; set; }
              [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;");
        model.Should().NotBeNull(Describe(analyzer));
        var diagnostic = analyzer.Diagnostics.Should().ContainSingle(Describe(analyzer)).Subject;
        diagnostic.Id.Should().Be("DYNDB156");
        diagnostic.GetMessage().Should().Be("DateTimeEnforcement on key component 'Day' of 'E' is not Lenient, Declared or Strict");
        model!.Properties.Single(p => p.PropertyName == "Day").ExtractedKey!.DateTimeEnforcement.Should().BeNull();
    }

    [Theory]
    [InlineData("int", "int")]
    [InlineData("string", "string")]
    [InlineData("System.Guid", "System.Guid")]
    [InlineData("System.DateTimeOffset", "System.DateTimeOffset")]
    [InlineData("System.DateOnly", "System.DateOnly")]
    [InlineData("List<System.DateTime>", "System.Collections.Generic.List<System.DateTime>")]
    public void Extracted_ArgumentOnAnotherType_IsDyndb157(string type, string displayed)
    {
        foreach (var mode in new[] { "Lenient", "Strict" })
        {
            var (_, analyzer) = AnalyzeWithKey("[DynamoDbTable(\"e\")]",
                $@"[Extracted(""Pk"", 0, DateTimeEnforcement = DateTimeEnforcement.{mode})] public {type} Day {{ get; set; }} = default!;
                   [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;");
            var diagnostic = analyzer.Diagnostics.Where(d => d.Id == "DYNDB157").Should().ContainSingle($"{mode}: {Describe(analyzer)}").Subject;
            diagnostic.GetMessage().Should().Be($"DateTimeEnforcement on key component 'Day' of 'E' has no effect because its type is {displayed} and not a DateTime");
        }
    }

    // R8: a nullable [Extracted] DateTime is DYNDB132 and nothing else of this feature, with or without an argument
    [Theory]
    [InlineData("")]
    [InlineData(", DateTimeKind = DateTimeKind.Utc")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Strict")]
    [InlineData(", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict")]
    [InlineData(", DateTimeEnforcement = (DateTimeEnforcement)99")]
    public void Extracted_NullableDateTime_IsDyndb132AndNothingElseOfThisFeature(string arguments)
    {
        var (_, analyzer) = AnalyzeWithKey("[DynamoDbTable(\"e\")]",
            $@"[Extracted(""Pk"", 0{arguments})] public DateTime? Day {{ get; set; }}
               [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;");
        analyzer.Diagnostics.Select(d => d.Id).Should().Contain("DYNDB132", Describe(analyzer));
        analyzer.Diagnostics.Select(d => d.Id).Should().NotContain(new[] { "DYNDB148", "DYNDB149", "DYNDB155", "DYNDB156", "DYNDB157" }, Describe(analyzer));
    }

    // ---- RS1032 and descriptors -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("DYNDB156")]
    [InlineData("DYNDB157")]
    public void Descriptors_SatisfyRs1032_AndAreErrorsEverywhere(string id)
    {
        var descriptor = id == "DYNDB156"
            ? DiagnosticDescriptors.DateTimeEnforcementValueNotAMode
            : DiagnosticDescriptors.DateTimeEnforcementHasNoEffect;
        var message = descriptor.MessageFormat.ToString();
        descriptor.Id.Should().Be(id);
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
        descriptor.IsEnabledByDefault.Should().BeTrue();
        descriptor.HelpLinkUri.Should().Be($"https://fluentdynamodb.dev/diagnostics/{id}");
        message.Should().NotContain("\n").And.NotContain("\r");
        message.Should().Be(message.Trim());
        message.Should().NotEndWith(".");
        message.Should().NotContain(". ");
        // The message names the declaration and the type, and has no placeholder for the value of the argument
        message.Should().NotContain("99");
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------

    private static DateTimeEnforcement Effective(EntityModel model, string property) =>
        model.Properties.Single(p => p.PropertyName == property).EffectiveDateTimeEnforcement;

    private static string Describe(EntityAnalyzer analyzer) =>
        string.Join("; ", analyzer.Diagnostics.Select(d => $"{d.Id}: {d.GetMessage()}"));

    private static string Source(string tableAttribute, string members, string? extra = null, string keyMember = Pk) => $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using static Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement;
using static System.DateTimeKind;
using static TestNamespace.C;
namespace TestNamespace
{{
    public static class C
    {{
        public const DateTimeEnforcement ConstMode = DateTimeEnforcement.Strict;
        public const int StrictNumber = 2;
        public const int BadNumber = 42;
        public static readonly DateTimeEnforcement NotConstMode = DateTimeEnforcement.Strict;
    }}
    {tableAttribute}
    public partial class E
    {{
        {keyMember}
        {members}
    }}
    {extra}
}}";

    private static (EntityModel? Model, EntityAnalyzer Analyzer) Analyze(string tableAttribute, string members, string? extra = null) =>
        AnalyzeSource(Source(tableAttribute, members, extra), "E");

    private static (EntityModel? Model, EntityAnalyzer Analyzer) AnalyzeWithKey(string tableAttribute, string members) =>
        AnalyzeSource(Source(tableAttribute, members, keyMember: ComputedKey), "E");

    private static (EntityModel? Model, EntityAnalyzer Analyzer) AnalyzeSource(string source, string className)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[] { syntaxTree },
            TestHelpers.DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var semanticModel = compilation.GetSemanticModel(syntaxTree);
        var typeDecl = syntaxTree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>().Single(c => c.Identifier.ValueText == className);
        var analyzer = new EntityAnalyzer();
        var model = analyzer.AnalyzeEntity(typeDecl, semanticModel);
        return (model, analyzer);
    }
}
