using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Analysis;
/// <summary>
/// GitHub issue #330, PR 3: the compile-time rules of the <c>Declared</c> mode (specification section 4.4). DYNDB148 (C1 to C3),
/// DYNDB150 (C5), DYNDB152 (C6a), DYNDB154 (C6b) and DYNDB155 (C7). <c>Lenient</c> reports nothing. In this version <c>Strict</c>
/// reports only the two rules that are warnings in both modes, DYNDB154 and DYNDB155: the errors DYNDB149, DYNDB151 and DYNDB153
/// and the warning DYNDB158 belong to later pull requests.
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeDeclaredRulesTests
{
    private static readonly string[] FeatureIds =
    {
        "DYNDB148", "DYNDB149", "DYNDB150", "DYNDB151", "DYNDB152", "DYNDB153", "DYNDB154", "DYNDB155", "DYNDB158"
    };
    private const string Pk = @"[PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;";
    private const string ComputedPk = @"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Pk { get; set; } = string.Empty;
        [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;";
    // ---- Lenient: nothing, whatever the entity holds ----------------------------------------------------------------------
    private const string EveryProblem = @"
        [DynamoDbAttribute(""a"")] public DateTime Undeclared { get; set; }
        [DynamoDbAttribute(""b"", DateTimeKind = DateTimeKind.Local, Format = ""u"")] public DateTime FalseClaim { get; set; }
        [DynamoDbAttribute(""c"", DateTimeKind = DateTimeKind.Local, Format = ""yyyy-MM-dd"")] public DateTime ZoneLoss { get; set; }
        [DynamoDbAttribute(""d"", DateTimeKind = DateTimeKind.Utc)] public DateTimeOffset NoKind { get; set; }
        [DynamoDbAttribute(""e"")] public List<DateTime> Dates { get; set; } = new();";
    [Theory]
    [InlineData("")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Lenient")]
    public void Lenient_ReportsNothing(string tableArguments)
    {
        var diagnostics = Run(Entity(tableArguments, EveryProblem));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    [Fact]
    public void ALenientProperty_OverridesADeclaredEntity()
    {
        var diagnostics = Run(Entity(Declared, @"[DynamoDbAttribute(""a"", DateTimeEnforcement = DateTimeEnforcement.Lenient)] public DateTime A { get; set; }"));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    [Fact]
    public void ADeclaredProperty_OverridesALenientEntity()
    {
        var diagnostics = Run(Entity("", @"[DynamoDbAttribute(""a"", DateTimeEnforcement = DateTimeEnforcement.Declared)] public DateTime A { get; set; }
            [DynamoDbAttribute(""b"")] public DateTime B { get; set; }"));
        diagnostics.Should().ContainSingle(Describe(diagnostics)).Which.Id.Should().Be("DYNDB148");
        diagnostics[0].GetMessage().Should().Contain("'A'");
    }
    // ---- C1: a mapped DateTime without a declared kind ---------------------------------------------------------------------
    public static IEnumerable<object[]> MappedDateTimeSites() => new (string Name, string Members)[]
    {
        ("DateTime", @"[DynamoDbAttribute(""v"")] public DateTime V { get; set; }"),
        ("DateTime?", @"[DynamoDbAttribute(""v"")] public DateTime? V { get; set; }"),
        ("Encrypted", @"[Encrypted] [DynamoDbAttribute(""v"")] public DateTime V { get; set; }"),
        ("SortKey", @"[SortKey] [DynamoDbAttribute(""v"")] public DateTime V { get; set; }"),
        ("GsiPartitionKey", @"[GsiPartitionKey(""g1"")] [DynamoDbAttribute(""v"")] public DateTime V { get; set; }"),
        ("GsiSortKey", @"[GsiPartitionKey(""g1"")] [DynamoDbAttribute(""g1pk"")] public string G { get; set; } = string.Empty;
            [GsiSortKey(""g1"")] [DynamoDbAttribute(""v"")] public DateTime V { get; set; }"),
        ("LsiSortKey", @"[SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = string.Empty;
            [LsiSortKey(""l1"")] [DynamoDbAttribute(""v"")] public DateTime V { get; set; }"),
        ("ComputedKeySource", @"[SortKey] [DynamoDbAttribute(""sk"")] [Computed(""V"", ""Marker"", Separator = ""#"")] public string Sk { get; set; } = string.Empty;
            [DynamoDbAttribute(""v"")] public DateTime V { get; set; }
            [DynamoDbAttribute(""m"")] public string Marker { get; set; } = string.Empty;"),
        ("Nullable-with-Format", @"[DynamoDbAttribute(""v"", Format = ""yyyy-MM-dd"")] public DateTime? V { get; set; }"),
    }.Select(site => new object[] { site.Name, site.Members });
    [Theory]
    [MemberData(nameof(MappedDateTimeSites))]
    public void C1_Declared_ReportsDyndb148Once_OnTheProperty(string site, string members)
    {
        var source = Entity(Declared, members);
        var diagnostics = Run(source);
        var diagnostic = diagnostics.Should().ContainSingle($"{site}: {Describe(diagnostics)}").Subject;
        diagnostic.Id.Should().Be("DYNDB148");
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Warning);
        diagnostic.GetMessage().Should().Be(
            "Property 'V' of 'E' is a DateTime without a declared DateTimeKind; add DateTimeKind = DateTimeKind.Utc, Local or Unspecified to its [DynamoDbAttribute]");
        TextAt(source, diagnostic).Should().Be("V", "the diagnostic is on the property, so #pragma and .editorconfig work there");
    }
    [Theory]
    [MemberData(nameof(MappedDateTimeSites))]
    public void C1_Lenient_AndStrictInThisVersion_ReportNothing(string site, string members)
    {
        Run(Entity("", members)).Should().BeEmpty(site);
        // The error DYNDB149 of Strict is a later pull request, and DYNDB148 is a warning of Declared only
        Run(Entity(StrictMode, members)).Should().BeEmpty(site);
    }
    [Theory]
    [InlineData("DateTimeKind.Utc")]
    [InlineData("DateTimeKind.Local")]
    [InlineData("DateTimeKind.Unspecified")]
    [InlineData("Utc")]
    [InlineData("(DateTimeKind)1")]
    [InlineData("System.DateTimeKind.Local")]
    [InlineData("ConstKind")]
    [InlineData("C.ConstKind")]
    [InlineData("(DateTimeKind)ConstKindNumber")]
    public void C1_ADeclaredKind_InAnySpelling_IsNotReported(string spelling)
    {
        var diagnostics = Run(Entity(Declared, $@"[DynamoDbAttribute(""v"", DateTimeKind = {spelling})] public DateTime V {{ get; set; }}"));
        diagnostics.Where(d => d.Id == "DYNDB148").Should().BeEmpty(Describe(diagnostics));
    }
    [Fact]
    public void C1_ADeclaredUnspecified_IsADeclaration()
    {
        var diagnostics = Run(Entity(Declared, @"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Unspecified)] public DateTime V { get; set; }"));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    [Fact]
    public void C1_AKindArgumentThatCannotBeRead_IsStillADeclaration_AndDyndb159IsTheOnlyReport()
    {
        var diagnostics = Run(
            Entity(Declared, @"[DynamoDbAttribute(""v"", DateTimeKind = NotConstKind)] public DateTime V { get; set; }"),
            ids: new[] { "DYNDB148", "DYNDB159" });
        diagnostics.Select(d => d.Id).Should().NotContain("DYNDB148", Describe(diagnostics));
    }
    // ---- What is not a site ---------------------------------------------------------------------------------------------------
    public static IEnumerable<object[]> NotSites() => new (string Name, string Members)[]
    {
        ("TTL", @"[TimeToLive] [DynamoDbAttribute(""v"")] public DateTime V { get; set; }"),
        ("TTL?", @"[TimeToLive] [DynamoDbAttribute(""v"")] public DateTime? V { get; set; }"),
        ("string", @"[DynamoDbAttribute(""v"")] public string V { get; set; } = string.Empty;"),
        ("DateTimeOffset", @"[DynamoDbAttribute(""v"")] public DateTimeOffset V { get; set; }"),
        ("DateOnly", @"[DynamoDbAttribute(""v"")] public DateOnly V { get; set; }"),
        ("TimeOnly", @"[DynamoDbAttribute(""v"")] public TimeOnly V { get; set; }"),
        ("NotMapped", @"public DateTime V { get; set; }"),
        ("NotMapped-Collection", @"public List<DateTime> V { get; set; } = new();"),
    }.Select(site => new object[] { site.Name, site.Members });
    [Theory]
    [MemberData(nameof(NotSites))]
    public void NotASite_ReportsNothing_InDeclaredAndStrict(string site, string members)
    {
        Run(Entity(Declared, members)).Should().BeEmpty(site);
        Run(Entity(StrictMode, members)).Should().BeEmpty(site);
    }
    // ---- C2: a collection of DateTime ------------------------------------------------------------------------------------------
    [Theory]
    [InlineData("List<DateTime>")]
    [InlineData("IList<DateTime>")]
    [InlineData("ICollection<DateTime>")]
    [InlineData("IEnumerable<DateTime>")]
    [InlineData("IReadOnlyList<DateTime>")]
    [InlineData("IReadOnlyCollection<DateTime>")]
    [InlineData("Dictionary<string, DateTime>")]
    public void C2_ACollectionWithoutADeclaredKind_IsDyndb148_AndADeclaredKindIsNot(string type)
    {
        var undeclared = Run(Entity(Declared, $@"[DynamoDbAttribute(""v"")] public {type} V {{ get; set; }} = default!;"));
        var diagnostic = undeclared.Should().ContainSingle(Describe(undeclared)).Subject;
        diagnostic.Id.Should().Be("DYNDB148");
        diagnostic.GetMessage().Should().StartWith("Property 'V' of 'E' is a DateTime without a declared DateTimeKind");
        var declared = Run(Entity(Declared, $@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Utc)] public {type} V {{ get; set; }} = default!;"));
        declared.Should().BeEmpty(Describe(declared));
        Run(Entity("", $@"[DynamoDbAttribute(""v"")] public {type} V {{ get; set; }} = default!;")).Should().BeEmpty();
    }
    // A collection that the mapper rejects has its own error and gets nothing from these rules
    [Theory]
    [InlineData("HashSet<DateTime>")]
    [InlineData("ISet<DateTime>")]
    [InlineData("DateTime[]")]
    [InlineData("List<DateTime?>")]
    [InlineData("Dictionary<string, DateTime?>")]
    [InlineData("Dictionary<int, DateTime>")]
    public void C2_AnUnsupportedCollection_IsNotReported(string type)
    {
        var diagnostics = Run(Entity(Declared, $@"[DynamoDbAttribute(""v"")] public {type} V {{ get; set; }} = default!;"));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
        var withKind = Run(Entity(Declared, $@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Utc)] public {type} V {{ get; set; }} = default!;"));
        withKind.Should().BeEmpty(Describe(withKind));
    }
    // ---- C3: an [Extracted] DateTime ---------------------------------------------------------------------------------------------
    [Fact]
    public void C3_AnExtractedDateTimeWithoutAKind_IsDyndb148_OnTheExtractedAttribute()
    {
        var source = Entity(Declared, @"[Extracted(""Pk"", 0)] public DateTime Day { get; set; }", keyMember: ComputedPk);
        var diagnostics = Run(source);
        var diagnostic = diagnostics.Should().ContainSingle(Describe(diagnostics)).Subject;
        diagnostic.Id.Should().Be("DYNDB148");
        diagnostic.GetMessage().Should().Be(
            "Key component 'Day' of 'E' is a DateTime without a declared DateTimeKind; add DateTimeKind = DateTimeKind.Utc, Local or Unspecified to its [Extracted]");
        TextAt(source, diagnostic).Should().Be(@"Extracted(""Pk"", 0)");
    }
    [Theory]
    [InlineData("DateTimeKind.Utc")]
    [InlineData("DateTimeKind.Local")]
    [InlineData("DateTimeKind.Unspecified")]
    [InlineData("(DateTimeKind)1")]
    public void C3_AnExtractedDateTimeWithAKind_IsNotReported(string kind)
    {
        // Utc declares the kind of a key text that ends in a literal Z. Local and Unspecified are C5, reported once below
        var diagnostics = Run(Entity(Declared, $@"[Extracted(""Pk"", 0, DateTimeKind = {kind})] public DateTime Day {{ get; set; }}", keyMember: ComputedPk));
        diagnostics.Where(d => d.Id == "DYNDB148").Should().BeEmpty(Describe(diagnostics));
    }
    [Fact]
    public void C3_ExtractedDateTimeInLenientAndStrict_IsNotReported()
    {
        const string member = @"[Extracted(""Pk"", 0)] public DateTime Day { get; set; }";
        Run(Entity("", member, keyMember: ComputedPk)).Should().BeEmpty();
        Run(Entity(StrictMode, member, keyMember: ComputedPk)).Should().BeEmpty();
    }
    [Fact]
    public void C3_ThePropertyModeOfExtracted_DecidesNotTheEntity()
    {
        var diagnostics = Run(Entity(Declared,
            @"[Extracted(""Pk"", 0, DateTimeEnforcement = DateTimeEnforcement.Lenient)] public DateTime Day { get; set; }", keyMember: ComputedPk));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
        var onLenientEntity = Run(Entity("",
            @"[Extracted(""Pk"", 0, DateTimeEnforcement = DateTimeEnforcement.Declared)] public DateTime Day { get; set; }", keyMember: ComputedPk));
        onLenientEntity.Should().ContainSingle(Describe(onLenientEntity)).Which.Id.Should().Be("DYNDB148");
    }
    // R8: a nullable [Extracted] is the error DYNDB132 and gets nothing from these rules, in every mode
    [Theory]
    [InlineData("")]
    [InlineData(", DateTimeKind = DateTimeKind.Utc")]
    [InlineData(", DateTimeKind = DateTimeKind.Local")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Strict")]
    [InlineData(", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Declared")]
    public void C3_ANullableExtractedDateTime_IsDyndb132AndNothingElse(string arguments)
    {
        var diagnostics = Run(
            Entity(Declared, $@"[Extracted(""Pk"", 0{arguments})] public DateTime? Day {{ get; set; }}", keyMember: ComputedPk),
            ids: FeatureIds.Concat(new[] { "DYNDB132", "DYNDB156", "DYNDB157" }).ToArray());
        diagnostics.Select(d => d.Id).Should().Contain("DYNDB132", Describe(diagnostics));
        diagnostics.Where(d => FeatureIds.Contains(d.Id) || d.Id is "DYNDB156" or "DYNDB157").Should().BeEmpty(Describe(diagnostics));
    }
    // ---- Cardinality: one diagnostic for each declaration site ------------------------------------------------------------------
    [Fact]
    public void Cardinality_AMappedSourceOfTwoComputedKeys_IsOneDyndb148_WorkedAsProperty()
    {
        var diagnostics = Run(Entity(Declared, @"
            [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""V"", ""Marker"", Separator = ""#"")] public string Sk { get; set; } = string.Empty;
            [GsiPartitionKey(""g1"")] [DynamoDbAttribute(""g1pk"")] [Computed(""V"", ""Marker"", Separator = ""-"")] public string G { get; set; } = string.Empty;
            [DynamoDbAttribute(""v"")] public DateTime V { get; set; }
            [DynamoDbAttribute(""m"")] public string Marker { get; set; } = string.Empty;"));
        var diagnostic = diagnostics.Should().ContainSingle(Describe(diagnostics)).Subject;
        diagnostic.Id.Should().Be("DYNDB148");
        diagnostic.GetMessage().Should().StartWith("Property 'V'");
    }
    [Fact]
    public void Cardinality_AnExtractedDateTimeUsedByTwoKeys_IsOneDyndb148_WorkedAsKeyComponent()
    {
        var diagnostics = Run(Entity(Declared, @"
            [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Sk { get; set; } = string.Empty;
            [Extracted(""Pk"", 0)] public DateTime Day { get; set; }", keyMember: ComputedPk));
        var diagnostic = diagnostics.Should().ContainSingle(Describe(diagnostics)).Subject;
        diagnostic.GetMessage().Should().StartWith("Key component 'Day'");
    }
    // ---- C5: a key component whose kind the key text cannot carry --------------------------------------------------------------
    [Theory]
    [InlineData("Local")]
    [InlineData("Unspecified")]
    public void C5_SeparatorForm_DeclaredLocalOrUnspecified_IsDyndb150_OnTheComputedAttribute(string kind)
    {
        var source = Entity(Declared, $@"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.{kind})] public DateTime Day {{ get; set; }}", keyMember: ComputedPk);
        var diagnostics = Run(source);
        var diagnostic = diagnostics.Should().ContainSingle(Describe(diagnostics)).Subject;
        diagnostic.Id.Should().Be("DYNDB150");
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Warning);
        diagnostic.GetMessage().Should().Be(
            $"Key component 'Day' of 'E' declares DateTimeKind.{kind} but its key text ends in a literal Z; declare DateTimeKind.Utc or add a format specifier to the placeholder");
        TextAt(source, diagnostic).Should().StartWith(@"Computed(""Day"", ""Marker""");
    }
    [Fact]
    public void C5_DeclaredUtc_IsNotReported()
    {
        var diagnostics = Run(Entity(Declared, @"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }", keyMember: ComputedPk));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    [Theory]
    [InlineData(@"Format = ""PFX#{0}#SUF#{1}""", true)]
    [InlineData(@"Format = ""PFX#{0:yyyy-MM-dd}#SUF#{1}""", false)]
    public void C5_FormatForm_ReportsOnlyAPlaceholderWithoutASpecifier(string format, bool expected)
    {
        var diagnostics = Run(Entity(Declared,
            @"[DynamoDbAttribute(""day"", DateTimeKind = DateTimeKind.Unspecified)] public DateTime Day { get; set; }",
            keyMember: $@"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", {format})] public string Pk {{ get; set; }} = string.Empty;
                [DynamoDbAttribute(""m"")] public string Marker {{ get; set; }} = string.Empty;"));
        diagnostics.Select(d => d.Id).Should().Equal(expected ? new[] { "DYNDB150" } : Array.Empty<string>(), Describe(diagnostics));
    }
    [Fact]
    public void C5_NamedPlaceholders_AreNormalizedBeforeTheRule()
    {
        var diagnostics = Run(Entity(Declared,
            @"[DynamoDbAttribute(""day"", DateTimeKind = DateTimeKind.Local)] public DateTime Day { get; set; }
              [DynamoDbAttribute(""m"")] public string Marker { get; set; } = string.Empty;",
            keyMember: @"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""G#{Day}#M#{Marker}"")] public string Pk { get; set; } = string.Empty;"));
        var diagnostic = diagnostics.Should().ContainSingle(Describe(diagnostics)).Subject;
        diagnostic.Id.Should().Be("DYNDB150");
    }
    [Fact]
    public void C5_AComponentUsedByTwoKeys_IsOneDyndb150ForEachKey()
    {
        var source = Entity(Declared,
            @"[SortKey] [DynamoDbAttribute(""sk"")] [Computed(""Day"", ""Marker"", Separator = ""-"")] public string Sk { get; set; } = string.Empty;
              [Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Day { get; set; }", keyMember: ComputedPk);
        var diagnostics = Run(source);
        diagnostics.Select(d => d.Id).Should().Equal(new[] { "DYNDB150", "DYNDB150" }, Describe(diagnostics));
        diagnostics.Select(d => d.Location.SourceSpan.Start).Distinct().Should().HaveCount(2, "each key has its own [Computed] attribute");
    }
    [Fact]
    public void C5_ComponentWithoutADeclaredKind_IsC3AndNotC5()
    {
        var diagnostics = Run(Entity(Declared, @"[Extracted(""Pk"", 0)] public DateTime Day { get; set; }", keyMember: ComputedPk));
        diagnostics.Select(d => d.Id).Should().Equal(new[] { "DYNDB148" }, Describe(diagnostics));
    }
    [Fact]
    public void C5_ANonDateTimeComponent_IsNotChecked()
    {
        var diagnostics = Run(Entity(Declared,
            @"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Day { get; set; }",
            keyMember: @"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Number"", ""Marker"", Format = ""N#{0:D4}#{1}"")] public string Pk { get; set; } = string.Empty;
                [Extracted(""Pk"", 0)] public int Number { get; set; }
                [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;"));
        // Day is not a component of any key, so nothing is checked for it either
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    // C5, C6a and C6b apply to key components only: a [Computed] attribute that is not a table or index key is not a site
    [Theory]
    [InlineData(@"[Computed(""Day"", ""Marker"", Separator = ""#"")]", "Local")]
    [InlineData(@"[Computed(""Day"", ""Marker"", Separator = ""#"")]", "Unspecified")]
    [InlineData(@"[Computed(""Day"", ""Marker"", Format = ""PFX#{0}#SUF#{1}"")]", "Local")]
    [InlineData(@"[Computed(""G#{Day}#M#{Marker}"")]", "Unspecified")]
    [InlineData(@"[Computed(""Day"", ""Marker"", Format = ""{0:u}#{1}"")]", "Local")]
    [InlineData(@"[Computed(""Day"", ""Marker"", Format = ""{0:u}#{1}"")]", "Unspecified")]
    [InlineData(@"[Computed(""Day"", ""Marker"", Format = ""{0:yyyy-MM-dd}#{1}"")]", "Local")]
    [InlineData(@"[Computed(""G#{Day:u}#M#{Marker}"")]", "Local")]
    public void C5_C6_ANonKeyComputedAttribute_IsNotASite_InDeclared(string computed, string kind)
    {
        var diagnostics = Run(Entity(Declared,
            $@"[DynamoDbAttribute(""day"", DateTimeKind = DateTimeKind.{kind})] public DateTime Day {{ get; set; }}
               [DynamoDbAttribute(""m"")] public string Marker {{ get; set; }} = string.Empty;
               {computed} [DynamoDbAttribute(""search"")] public string Search {{ get; set; }} = string.Empty;"));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    [Theory]
    [InlineData(@"[GsiPartitionKey(""g1"")]")]
    [InlineData(@"[GsiSortKey(""g1"")]")]
    [InlineData(@"[LsiSortKey(""l1"")]")]
    public void C5_C6_AnIndexKeyComputedAttribute_IsASite(string indexAttribute)
    {
        var diagnostics = Run(Entity(Declared,
            $@"[DynamoDbAttribute(""day"", DateTimeKind = DateTimeKind.Local)] public DateTime Day {{ get; set; }}
               [DynamoDbAttribute(""m"")] public string Marker {{ get; set; }} = string.Empty;
               {indexAttribute} [DynamoDbAttribute(""idx"")] [Computed(""Day"", ""Marker"", Format = ""{{0:u}}#{{1}}"")] public string Idx {{ get; set; }} = string.Empty;"));
        diagnostics.Select(d => d.Id).Should().Equal(new[] { "DYNDB152" }, Describe(diagnostics));
    }
    [Fact]
    public void C5_Lenient_AndStrictInThisVersion_ReportNothing()
    {
        const string member = @"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Day { get; set; }";
        Run(Entity("", member, keyMember: ComputedPk)).Should().BeEmpty();
        Run(Entity(StrictMode, member, keyMember: ComputedPk)).Should().BeEmpty();
    }
    // ---- C6: a Format of a property, and a specifier of a key placeholder ---------------------------------------------------------
    // pattern, kind, expected id in Declared (null: none), expected id in Strict in this version (null: none)
    public static IEnumerable<object?[]> PatternRows() => new (string Pattern, string Kind, string? Declared, string? Strict)[]
    {
        ("o", "Utc", null, null), ("o", "Local", null, null), ("o", "Unspecified", null, null),
        ("yyyy-MM-ddTHH:mm:ssK", "Local", null, null), ("yyyy-MM-ddTHH:mm:ssK", "Unspecified", null, null),
        ("yyyy-MM-ddTHH:mm:sszzz", "Utc", null, null), ("yyyy-MM-ddTHH:mm:sszzz", "Local", null, null),
        ("yyyy-MM-ddTHH:mm:sszzz", "Unspecified", "DYNDB152", null),
        ("u", "Utc", null, null), ("u", "Local", "DYNDB152", null), ("u", "Unspecified", "DYNDB152", null),
        ("r", "Local", "DYNDB152", null), ("R", "Unspecified", "DYNDB152", null),
        ("U", "Utc", null, null), ("U", "Local", "DYNDB154", "DYNDB154"), ("U", "Unspecified", "DYNDB152", null),
        ("yyyy-MM-dd", "Utc", null, null), ("yyyy-MM-dd", "Local", "DYNDB154", "DYNDB154"), ("yyyy-MM-dd", "Unspecified", null, null),
        ("s", "Local", "DYNDB154", "DYNDB154"), ("s", "Unspecified", null, null),
        ("yyyy-MM-ddTHH:mm:ssZ", "Utc", null, null), ("yyyy-MM-ddTHH:mm:ssZ", "Local", "DYNDB152", null),
        ("yyyy-MM-ddTHH:mm:ssZ", "Unspecified", "DYNDB152", null),
        ("yyyy-MM-dd'T'HH:mm:ss'Z'", "Local", "DYNDB152", null), ("yyyy-MM-dd'T'HH:mm:ss 'GMT'", "Unspecified", "DYNDB152", null),
        ("yyyy-MM-dd HH:mm 'UTC'", "Local", "DYNDB152", null), ("yyyy-MM-dd HH:mm 'utc'", "Unspecified", "DYNDB152", null),
        ("yyyy-MM-dd HH:mm 'fizz'", "Local", "DYNDB154", "DYNDB154"), ("yyyy-MM-dd HH:mm 'fizz'", "Unspecified", null, null),
        ("yyyy-MM-dd HH:mm 'Butcher'", "Unspecified", null, null), ("yyyy-MM-dd HH:mm 'Pizza'", "Local", "DYNDB154", "DYNDB154"),
        ("yyyy-MM-dd HH:mm 'Zulu'", "Unspecified", null, null),
        // Accepted holes (decision D24, option a): another zone name is not detected
        ("yyyy-MM-dd HH:mm 'CET'", "Local", "DYNDB154", "DYNDB154"), ("yyyy-MM-dd HH:mm 'CET'", "Unspecified", null, null),
        ("yyyy-MM-dd HH:mm 'ZZ'", "Unspecified", null, null),
        ("yyyy-MM-ddTHH:mm:ss\\Z", "Local", "DYNDB152", null), ("yyyy-MM-ddTHH:mm:ss\\Z", "Utc", null, null),
        // Bare fizz is the specifiers f and zz: a real offset, a false claim for Unspecified only
        ("yyyy-MM-dd HH:mm fizz", "Unspecified", "DYNDB152", null), ("yyyy-MM-dd HH:mm fizz", "Local", null, null),
        // A text that .NET rejects is not classified
        ("K", "Local", null, null), ("Z", "Unspecified", null, null),
    }.Select(r => new object?[] { r.Pattern, r.Kind, r.Declared, r.Strict });
    [Theory]
    [MemberData(nameof(PatternRows))]
    public void C6_PropertyFormat_ByMode(string pattern, string kind, string? declared, string? strict)
    {
        var members = $@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.{kind}, Format = ""{Escape(pattern)}"")] public DateTime V {{ get; set; }}";
        Run(Entity("", members)).Should().BeEmpty("Lenient");
        var inDeclared = Run(Entity(Declared, members));
        inDeclared.Select(d => d.Id).Should().Equal(declared == null ? Array.Empty<string>() : new[] { declared }, $"Declared: {Describe(inDeclared)}");
        var inStrict = Run(Entity(StrictMode, members));
        inStrict.Select(d => d.Id).Should().Equal(strict == null ? Array.Empty<string>() : new[] { strict }, $"Strict: {Describe(inStrict)}");
    }
    [Theory]
    [MemberData(nameof(PatternRows))]
    public void C6_KeySpecifier_ByMode(string pattern, string kind, string? declared, string? strict)
    {
        var members = $@"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.{kind})] public DateTime Day {{ get; set; }}";
        var key = $@"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Format = ""G#{{0:{Escape(pattern)}}}#M#{{1}}"")] public string Pk {{ get; set; }} = string.Empty;
            [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;";
        Run(Entity("", members, keyMember: key)).Should().BeEmpty("Lenient");
        var inDeclared = Run(Entity(Declared, members, keyMember: key));
        inDeclared.Select(d => d.Id).Should().Equal(declared == null ? Array.Empty<string>() : new[] { declared }, $"Declared: {Describe(inDeclared)}");
        var inStrict = Run(Entity(StrictMode, members, keyMember: key));
        inStrict.Select(d => d.Id).Should().Equal(strict == null ? Array.Empty<string>() : new[] { strict }, $"Strict: {Describe(inStrict)}");
    }
    // The 65 cases of the classifier table under each of the three declared kinds, once as the Format of a property and once as the
    // specifier of a key placeholder. The expected id comes from the verdict table of section 4.6 (written out here, not computed by
    // the classifier): zone class K never reports; O reports a false claim for Unspecified; C reports a false claim for Local and
    // Unspecified; V reports zone loss for Local and a false claim for Unspecified; N reports zone loss for Local. A text that
    // .NET rejects ("-") is not classified. Strict in this version reports only DYNDB154.
    private static readonly Dictionary<string, (string? Utc, string? Local, string? Unspecified)> VerdictTable = new()
    {
        ["K"] = (null, null, null),
        ["O"] = (null, null, "DYNDB152"),
        ["C"] = (null, "DYNDB152", "DYNDB152"),
        ["V"] = (null, "DYNDB154", "DYNDB152"),
        ["N"] = (null, "DYNDB154", null),
        ["-"] = (null, null, null),
    };
    public static IEnumerable<object?[]> FullMatrix()
    {
        foreach (var row in DateTimeFormatClassifierTests.ReferenceCases())
        {
            var id = (string)row[0];
            var pattern = (string)row[1];
            var zoneClass = (string)row[2];
            var verdicts = VerdictTable[zoneClass];
            yield return new object?[] { id, pattern, "Utc", verdicts.Utc };
            yield return new object?[] { id, pattern, "Local", verdicts.Local };
            yield return new object?[] { id, pattern, "Unspecified", verdicts.Unspecified };
        }
    }
    [Theory]
    [MemberData(nameof(FullMatrix))]
    public void Matrix_PropertyFormat_AllThreeModes(string id, string pattern, string kind, string? declared)
    {
        var members = $@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.{kind}, Format = ""{Escape(pattern)}"")] public DateTime V {{ get; set; }}";
        AssertMatrixRow(id, pattern, kind, declared, mode => Run(Entity(mode, members)));
    }
    [Theory]
    [MemberData(nameof(FullMatrix))]
    public void Matrix_KeySpecifier_AllThreeModes(string id, string pattern, string kind, string? declared)
    {
        var members = $@"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.{kind})] public DateTime Day {{ get; set; }}";
        var key = $@"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Format = ""G#{{0:{Escape(pattern)}}}#M#{{1}}"")] public string Pk {{ get; set; }} = string.Empty;
            [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;";
        AssertMatrixRow(id, pattern, kind, declared, mode => Run(Entity(mode, members, keyMember: key)));
    }
    private static void AssertMatrixRow(string id, string pattern, string kind, string? declared, Func<string, List<Diagnostic>> run)
    {
        var where = $"case {id} {pattern} with {kind}";
        run("").Should().BeEmpty($"Lenient, {where}");
        var inDeclared = run(Declared);
        inDeclared.Select(d => d.Id).Should().Equal(declared == null ? Array.Empty<string>() : new[] { declared }, $"Declared, {where}: {Describe(inDeclared)}");
        var strict = declared == "DYNDB154" ? "DYNDB154" : null;
        var inStrict = run(StrictMode);
        inStrict.Select(d => d.Id).Should().Equal(strict == null ? Array.Empty<string>() : new[] { strict }, $"Strict, {where}: {Describe(inStrict)}");
    }
    [Fact]
    public void C6_Messages_NameTheSubjectTheKindThePatternAndTheReason()
    {
        string Message(string pattern, string kind, string mode = "Declared") =>
            Run(Entity($", DateTimeEnforcement = DateTimeEnforcement.{mode}",
                $@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.{kind}, Format = ""{Escape(pattern)}"")] public DateTime V {{ get; set; }}")).Single().GetMessage();
        Message("u", "Local").Should().Be("Property 'V' of 'E' declares DateTimeKind.Local and the pattern 'u' writes a literal Z or GMT without converting the value");
        Message("R", "Unspecified").Should().Be("Property 'V' of 'E' declares DateTimeKind.Unspecified and the pattern 'R' writes a literal Z or GMT without converting the value");
        Message("yyyy-MM-dd HH:mm 'Zone Z'", "Local").Should().Be("Property 'V' of 'E' declares DateTimeKind.Local and the pattern 'yyyy-MM-dd HH:mm 'Zone Z'' writes the zone word 'Z' without converting the value");
        Message("yyyy-MM-dd HH:mm 'utc'", "Unspecified").Should().Contain("writes the zone word 'utc' without converting the value");
        Message("zzz", "Unspecified").Should().Be("Property 'V' of 'E' declares DateTimeKind.Unspecified and the pattern 'zzz' writes the offset of this machine for an Unspecified value");
        Message("U", "Unspecified").Should().Be("Property 'V' of 'E' declares DateTimeKind.Unspecified and the pattern 'U' converts an Unspecified value by the time zone of this machine");
        Message("yyyy-MM-dd", "Local").Should().Be("Property 'V' of 'E' declares DateTimeKind.Local and the pattern 'yyyy-MM-dd' writes no zone");
        Message("U", "Local").Should().Be("Property 'V' of 'E' declares DateTimeKind.Local and the pattern 'U' converts the value to UTC and writes no zone");
        Message("yyyy-MM-dd", "Local", "Strict").Should().Be("Property 'V' of 'E' declares DateTimeKind.Local and the pattern 'yyyy-MM-dd' writes no zone");
    }
    [Fact]
    public void C6_KeySpecifier_IsReportedOnTheComputedAttribute_AsKeyComponent()
    {
        var source = Entity(Declared, @"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Day { get; set; }",
            keyMember: @"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""G#{Day:u}#M#{Marker}"")] public string Pk { get; set; } = string.Empty;
                [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;");
        var diagnostics = Run(source);
        var diagnostic = diagnostics.Should().ContainSingle(Describe(diagnostics)).Subject;
        diagnostic.Id.Should().Be("DYNDB152");
        diagnostic.GetMessage().Should().Be("Key component 'Day' of 'E' declares DateTimeKind.Local and the pattern 'u' writes a literal Z or GMT without converting the value");
        TextAt(source, diagnostic).Should().StartWith("Computed(");
    }
    [Fact]
    public void C6_PropertyFormat_IsReportedOnTheProperty()
    {
        var source = Entity(Declared, @"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Local, Format = ""u"")] public DateTime V { get; set; }");
        var diagnostic = Run(source).Should().ContainSingle().Subject;
        TextAt(source, diagnostic).Should().Be("V");
    }
    [Fact]
    public void C6_ASpecifierOfAKeyAndAFormatOfTheSameProperty_AreSeparateFindings()
    {
        var diagnostics = Run(Entity(Declared,
            @"[DynamoDbAttribute(""day"", DateTimeKind = DateTimeKind.Local, Format = ""u"")] public DateTime Day { get; set; }
              [DynamoDbAttribute(""m"")] public string Marker { get; set; } = string.Empty;",
            keyMember: @"[PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""G#{Day:r}#M#{Marker}"")] public string Pk { get; set; } = string.Empty;"));
        diagnostics.Select(d => d.Id).Should().Equal(new[] { "DYNDB152", "DYNDB152" }, Describe(diagnostics));
        diagnostics.Select(d => d.GetMessage()).Should().Contain(m => m.StartsWith("Property 'Day'"));
        diagnostics.Select(d => d.GetMessage()).Should().Contain(m => m.StartsWith("Key component 'Day'"));
    }
    // Section 4.4, notes: C6 does not apply to an [Encrypted] property, a [TimeToLive] property or a collection
    [Theory]
    [InlineData(@"[Encrypted] [DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Local, Format = ""u"")] public DateTime V { get; set; }")]
    [InlineData(@"[TimeToLive] [DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Local, Format = ""u"")] public DateTime V { get; set; }")]
    [InlineData(@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Local, Format = ""u"")] public List<DateTime> V { get; set; } = new();")]
    [InlineData(@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Local, Format = ""yyyy-MM-dd"")] public Dictionary<string, DateTime> V { get; set; } = new();")]
    [InlineData(@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Local, Format = """")] public DateTime V { get; set; }")]
    public void C6_DoesNotApply_WhereTheFormatIsNotUsed(string members)
    {
        var diagnostics = Run(Entity(Declared, members));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    [Fact]
    public void C6_ANullableDateTime_IsClassifiedLikeADateTime()
    {
        var diagnostics = Run(Entity(Declared, @"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Local, Format = ""u"")] public DateTime? V { get; set; }"));
        diagnostics.Should().ContainSingle(Describe(diagnostics)).Which.Id.Should().Be("DYNDB152");
    }
    [Fact]
    public void C6_AFormatWithoutADeclaredKind_IsOnlyC1_AndItsPatternIsNotClassified()
    {
        var diagnostics = Run(Entity(Declared, @"[DynamoDbAttribute(""v"", Format = ""u"")] public DateTime V { get; set; }"));
        diagnostics.Select(d => d.Id).Should().Equal(new[] { "DYNDB148" }, Describe(diagnostics));
    }
    // Odd spellings of the Format, read through the semantic model
    [Theory]
    [InlineData("\"u\"")]
    [InlineData("ConstFormat")]
    [InlineData("C.ConstFormat")]
    [InlineData("\"yyyy-MM-dd\" + \"'Z'\"")]
    [InlineData("$\"{ConstFormat}\"")]
    [InlineData("@\"u\"")]
    public void C6_FormatSpellings_AreReadThroughTheSemanticModel(string expression)
    {
        var diagnostics = Run(Entity(Declared, $@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Local, Format = {expression})] public DateTime V {{ get; set; }}"));
        diagnostics.Should().ContainSingle(Describe(diagnostics)).Which.Id.Should().Be("DYNDB152");
    }
    [Theory]
    [InlineData("Local")]
    [InlineData("(DateTimeKind)2")]
    [InlineData("DateTimeKind.Local")]
    [InlineData("ConstLocalKind")]
    [InlineData("(DateTimeKind)ConstLocalNumber")]
    public void C6_KindSpellings_AreReadThroughTheSemanticModel(string expression)
    {
        var diagnostics = Run(Entity(Declared, $@"[DynamoDbAttribute(""v"", DateTimeKind = {expression}, Format = ""u"")] public DateTime V {{ get; set; }}"));
        diagnostics.Should().ContainSingle(Describe(diagnostics)).Which.Id.Should().Be("DYNDB152");
    }
    [Theory]
    [InlineData("ConstDeclared")]
    [InlineData("(DateTimeEnforcement)1")]
    [InlineData("Declared")]
    [InlineData("DateTimeEnforcement.Declared")]
    public void ModeSpellings_AreReadThroughTheSemanticModel(string expression)
    {
        var diagnostics = Run(Entity($", DateTimeEnforcement = {expression}", @"[DynamoDbAttribute(""v"")] public DateTime V { get; set; }"));
        diagnostics.Should().ContainSingle(Describe(diagnostics)).Which.Id.Should().Be("DYNDB148");
    }
    // ---- C7: DateTimeKind on a type that has no kind ---------------------------------------------------------------------------
    public static IEnumerable<object[]> NoKindShapes()
    {
        foreach (var type in new[] { "DateTimeOffset", "DateOnly", "TimeOnly" })
        {
            yield return new object[] { type, "System." + type };
            yield return new object[] { type + "?", "System." + type + "?" };
            yield return new object[] { $"List<{type}>", $"System.Collections.Generic.List<System.{type}>" };
            yield return new object[] { $"Dictionary<string, {type}>", $"System.Collections.Generic.Dictionary<string, System.{type}>" };
        }
        yield return new object[] { "string", "string" };
        yield return new object[] { "int", "int" };
        yield return new object[] { "Guid", "System.Guid" };
    }
    [Theory]
    [MemberData(nameof(NoKindShapes))]
    public void C7_DateTimeKindOnAnotherType_IsDyndb155_InDeclaredAndStrict_AndNotInLenient(string type, string displayed)
    {
        var members = $@"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Utc)] public {type} V {{ get; set; }} = default!;";
        Run(Entity("", members)).Should().BeEmpty("Lenient");
        foreach (var table in new[] { Declared, StrictMode })
        {
            var source = Entity(table, members);
            var diagnostics = Run(source);
            var diagnostic = diagnostics.Should().ContainSingle($"{table}: {Describe(diagnostics)}").Subject;
            diagnostic.Id.Should().Be("DYNDB155");
            diagnostic.Severity.Should().Be(DiagnosticSeverity.Warning);
            diagnostic.GetMessage().Should().Be(
                $"DateTimeKind on property 'V' of 'E' has no effect because its type {displayed} is not a DateTime or a collection of DateTime");
            TextAt(source, diagnostic).Should().Be("DateTimeKind = DateTimeKind.Utc");
        }
    }
    [Theory]
    [MemberData(nameof(NoKindShapes))]
    public void C7_DateTimeEnforcementOnTheSameShapes_IsTheExistingErrorDyndb157(string type, string displayed)
    {
        _ = displayed;
        var diagnostics = Run(
            Entity(Declared, $@"[DynamoDbAttribute(""v"", DateTimeEnforcement = DateTimeEnforcement.Strict)] public {type} V {{ get; set; }} = default!;"),
            ids: new[] { "DYNDB155", "DYNDB157" });
        diagnostics.Select(d => d.Id).Should().Equal(new[] { "DYNDB157" }, Describe(diagnostics));
    }
    [Fact]
    public void C7_ADateTimeKindOnADateTime_IsNotReported()
    {
        var diagnostics = Run(Entity(Declared, @"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Utc)] public DateTime V { get; set; }"));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    [Fact]
    public void C7_ExtractedOfAnotherType_IsDyndb155_OnTheArgument_AndANullableExtractedIsNot()
    {
        var source = Entity(Declared, @"[Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Utc)] public int Number { get; set; }", keyMember: ComputedPk.Replace(@"""Day""", @"""Number"""));
        var diagnostics = Run(source);
        var diagnostic = diagnostics.Should().ContainSingle(Describe(diagnostics)).Subject;
        diagnostic.Id.Should().Be("DYNDB155");
        diagnostic.GetMessage().Should().Be("DateTimeKind on property 'Number' of 'E' has no effect because its type int is not a DateTime or a collection of DateTime");
        TextAt(source, diagnostic).Should().Be("DateTimeKind = DateTimeKind.Utc");
    }
    [Fact]
    public void C7_UnsupportedCollectionsOfDateTime_HaveTheirOwnErrors()
    {
        var diagnostics = Run(Entity(Declared, @"[DynamoDbAttribute(""v"", DateTimeKind = DateTimeKind.Utc)] public HashSet<DateTime> V { get; set; } = new();"));
        diagnostics.Should().BeEmpty(Describe(diagnostics));
    }
    // ---- Nested [DynamoDbEntity] types resolve their own setting ---------------------------------------------------------------
    [Theory]
    [InlineData("", "", 0)]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Declared", "", 0)]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Strict", "", 0)]
    [InlineData("", "(DateTimeEnforcement = DateTimeEnforcement.Declared)", 1)]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Declared", "(DateTimeEnforcement = DateTimeEnforcement.Lenient)", 0)]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Strict", "(DateTimeEnforcement = DateTimeEnforcement.Declared)", 1)]
    public void Nested_Type_ResolvesItsOwnSetting(string parentArguments, string nestedArguments, int expectedInNested)
    {
        var source = Entity(parentArguments, @"[DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner { get; set; } = new();",
            extra: $@"[DynamoDbEntity{nestedArguments}] public partial class Inner {{ [DynamoDbAttribute(""moment"")] public DateTime At {{ get; set; }} }}");
        var nested = Run(source, "Inner");
        nested.Count(d => d.Id == "DYNDB148").Should().Be(expectedInNested, Describe(nested));
        var parent = Run(source);
        parent.Should().BeEmpty("the parent has no DateTime of its own, and a nested type is not reached through it: " + Describe(parent));
    }
    [Fact]
    public void Nested_ReportsEveryRuleAtItsOwnSite()
    {
        var source = Entity("", @"[DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner { get; set; } = new();",
            extra: @"[DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Declared)] public partial class Inner
            {
                [DynamoDbAttribute(""a"")] public DateTime A { get; set; }
                [DynamoDbAttribute(""b"", DateTimeKind = DateTimeKind.Local, Format = ""u"")] public DateTime B { get; set; }
                [DynamoDbAttribute(""c"", DateTimeKind = DateTimeKind.Local, Format = ""yyyy-MM-dd"")] public DateTime C { get; set; }
                [DynamoDbAttribute(""d"", DateTimeKind = DateTimeKind.Utc)] public DateTimeOffset D { get; set; }
            }");
        Run(source, "Inner").Select(d => d.Id).Should().Equal(new[] { "DYNDB148", "DYNDB152", "DYNDB154", "DYNDB155" });
    }
    // ---- Messages: RS1032 and a descriptor that carries no value ---------------------------------------------------------------
    public static IEnumerable<object[]> Descriptors() => new[]
    {
        new object[] { "DYNDB148", DiagnosticDescriptors.DateTimeWithoutDeclaredKind },
        new object[] { "DYNDB150", DiagnosticDescriptors.KeyComponentKindNotCarriedByKeyText },
        new object[] { "DYNDB152", DiagnosticDescriptors.FormatWritesFalseZone },
        new object[] { "DYNDB154", DiagnosticDescriptors.FormatDropsZoneOfLocalValue },
        new object[] { "DYNDB155", DiagnosticDescriptors.DateTimeKindHasNoEffect },
    };
    [Theory]
    [MemberData(nameof(Descriptors))]
    public void Descriptors_AreWarnings_AndSatisfyRs1032(string id, DiagnosticDescriptor descriptor)
    {
        var message = descriptor.MessageFormat.ToString();
        descriptor.Id.Should().Be(id);
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Warning);
        descriptor.IsEnabledByDefault.Should().BeTrue();
        descriptor.Category.Should().Be("DynamoDb");
        descriptor.HelpLinkUri.Should().Be($"https://fluentdynamodb.dev/diagnostics/{id}");
        descriptor.Description.ToString().Should().NotBeNullOrWhiteSpace();
        // RS1032: one sentence, no trailing period, no line break, no leading or trailing space
        message.Should().NotContain("\n").And.NotContain("\r");
        message.Should().Be(message.Trim());
        message.Should().NotEndWith(".");
        message.Should().NotContain(". ");
    }
    [Fact]
    public void Descriptors_Titles_MatchTheSpecification()
    {
        DiagnosticDescriptors.DateTimeWithoutDeclaredKind.Title.ToString().Should().Be("DateTime has no declared DateTimeKind");
        DiagnosticDescriptors.KeyComponentKindNotCarriedByKeyText.Title.ToString().Should().Be("Key component kind cannot be carried by the key text");
        DiagnosticDescriptors.FormatWritesFalseZone.Title.ToString().Should().Be("Format writes a zone that the value does not have");
        DiagnosticDescriptors.FormatDropsZoneOfLocalValue.Title.ToString().Should().Be("Format drops the zone of a Local value");
        DiagnosticDescriptors.DateTimeKindHasNoEffect.Title.ToString().Should().Be("DateTimeKind has no effect on this type");
    }
    // The errors of Strict (DYNDB149, 151, 153) and DYNDB158 are later pull requests: no descriptor exists yet
    [Fact]
    public void TheStrictErrors_AreNotDefinedInThisVersion()
    {
        var ids = typeof(DiagnosticDescriptors).GetFields()
            .Where(f => f.FieldType == typeof(DiagnosticDescriptor))
            .Select(f => ((DiagnosticDescriptor)f.GetValue(null)!).Id)
            .ToArray();
        ids.Should().NotContain(new[] { "DYNDB149", "DYNDB151", "DYNDB153", "DYNDB158" });
    }
    // ---- Helpers ----------------------------------------------------------------------------------------------------------------
    private const string Declared = ", DateTimeEnforcement = DateTimeEnforcement.Declared";
    private const string StrictMode = ", DateTimeEnforcement = DateTimeEnforcement.Strict";
    private static string Escape(string pattern) => pattern.Replace("\\", "\\\\").Replace("\"", "\\\"");
    private static string Describe(IEnumerable<Diagnostic> diagnostics) => string.Join("; ", diagnostics.Select(d => $"{d.Id}: {d.GetMessage()}"));
    private static string TextAt(string source, Diagnostic diagnostic) => source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length);
    private static string Entity(string tableArguments, string members, string? extra = null, string keyMember = Pk) => $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using static System.DateTimeKind;
using static Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement;
using static TestNamespace.C;
namespace TestNamespace
{{
    public static class C
    {{
        public const DateTimeKind ConstKind = DateTimeKind.Utc;
        public const int ConstKindNumber = 1;
        public const DateTimeKind ConstLocalKind = DateTimeKind.Local;
        public const int ConstLocalNumber = 2;
        public const DateTimeEnforcement ConstDeclared = DateTimeEnforcement.Declared;
        public const string ConstFormat = ""u"";
        public static readonly DateTimeKind NotConstKind = DateTimeKind.Utc;
    }}
    [DynamoDbTable(""e""{tableArguments})]
    public partial class E
    {{
        {keyMember}
        {members}
    }}
    {extra}
}}";
    private static List<Diagnostic> Run(string source, string className = "E", string[]? ids = null)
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
        analyzer.AnalyzeEntity(typeDecl, semanticModel);
        var wanted = ids ?? FeatureIds;
        return analyzer.Diagnostics.Where(d => wanted.Contains(d.Id)).ToList();
    }
}
