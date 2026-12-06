using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using SourceGenAccessModifier = Oproto.FluentDynamoDb.SourceGenerator.Models.AccessModifier;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Issue #337: the generated table class must parse and compile when a name derived from an
/// entity or a property is a reserved C# keyword. The entity accessor property is the entity
/// class name made plural, so an entity named <c>a</c> gets a property named <c>as</c>.
/// </summary>
[Trait("Category", "Unit")]
public class KeywordAccessorNameTests
{
    private const string TableName = "kwtest";
    private const string TableClassName = "KwtestTable";
    private const string TestNamespace = "KeywordTests";

    private static readonly Lazy<List<MetadataReference>> References = new(() =>
    {
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(global::FluentResults.Result)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.FluentResults.DynamoDbError)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.SystemTextJson.SystemTextJsonBlobSerializer)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(Amazon.Lambda.DynamoDBEvents.DynamoDBEvent)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.Streams.Processing.DiscriminatorInfo)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromRuntime("System.Threading.Tasks.dll"));
        return references;
    });

    public enum Shape
    {
        /// <summary>No [UseFluentResults].</summary>
        Plain,
        /// <summary>[UseFluentResults] with the default HideGeneratedAsyncMethods = true.</summary>
        FluentResultsHidden,
        /// <summary>[UseFluentResults(HideGeneratedAsyncMethods = false)].</summary>
        FluentResultsBoth
    }

    public enum PropertyStyle
    {
        /// <summary>Pk, Sk, Name.</summary>
        Plain,
        /// <summary>Properties spelled like keywords (<c>@class</c>), as key, index key and ordinary properties.</summary>
        LowercaseKeywords,
        /// <summary>PascalCase properties whose camelCase parameter name is a keyword (<c>Namespace</c> gives <c>namespace</c>).</summary>
        PascalCaseKeywords,
        /// <summary>Key properties whose DynamoDB attribute name is a keyword ([DynamoDbAttribute("namespace")]).</summary>
        KeywordAttributeNames,
        /// <summary>A computed key whose source properties are named <c>Namespace</c> and <c>Event</c>.</summary>
        ComputedKeyKeywords
    }

    // ------------------------------------------------------------------------------------
    // Deterministic regression: the exact failing inputs of the CI runs on #334 and #336.
    // No FsCheck: these run on every build.
    // ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("a", "a", true, true)]
    [InlineData("a", "a", true, false)]
    [InlineData("a", "a", false, true)]
    [InlineData("a", "a", false, false)]
    [InlineData("i", "i", true, true)]
    [InlineData("i", "i", false, false)]
    public void GenerateTableClass_ForCiFailureInputs_ParsesWithoutErrors(
        string tableName, string entityName, bool useFluentResults, bool hideGeneratedAsyncMethods)
    {
        var entities = CreateModelEntities(entityName, tableName, useFluentResults, hideGeneratedAsyncMethods);

        var code = TableGenerator.GenerateTableClass(tableName, entities);

        var errors = CSharpSyntaxTree.ParseText(code).GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        errors.Should().BeEmpty("the accessor property of entity '{0}' must be escaped when it is a keyword", entityName);
        var accessor = entityName + "s";
        code.Should().Contain($"@{accessor} {{ get; }}", "the accessor name '{0}' is a C# keyword and is declared with @", accessor);
        code.Should().Contain($"@{accessor} = new {entityName}Accessor(this);");
    }

    // ------------------------------------------------------------------------------------
    // End to end: the real generator, then a real compilation of its output.
    // ------------------------------------------------------------------------------------

    /// <summary>
    /// What the property test GeneratedTableClass_ShouldBeValidCSharpSyntax_ForAllFluentResultsConfigurations
    /// draws at random: a sanitized name used as the entity class name and the table name. Every reserved
    /// word is such a name (an entity named <c>do</c>, <c>if</c>, <c>is</c>), so each one is tried.
    /// </summary>
    [Fact]
    public void GenerateTableClass_ForEveryReservedKeywordAsEntityOrTableName_ParsesWithoutErrors()
    {
        var keywords = Enum.GetValues<SyntaxKind>()
            .Select(kind => SyntaxFacts.GetText(kind))
            .Where(text => text.Length > 0 && text.All(char.IsLower) && IsKeyword(text))
            .Distinct()
            .ToList();
        keywords.Should().Contain(new[] { "as", "is", "do", "in", "if", "class", "string" });

        var failures = new List<string>();
        foreach (var keyword in keywords)
        foreach (var (entityName, tableName) in new[] { (keyword, "t"), ("e", keyword), (keyword, keyword) })
        foreach (var useFluentResults in new[] { false, true })
        foreach (var hide in new[] { true, false })
        {
            var entities = CreateModelEntities(entityName, tableName, useFluentResults, hide);
            var code = TableGenerator.GenerateTableClass(tableName, entities);
            if (CSharpSyntaxTree.ParseText(code).GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            {
                failures.Add($"entity '{entityName}', table '{tableName}', FluentResults {useFluentResults}, hide {hide}");
            }
        }

        failures.Should().BeEmpty("the table class must parse for every reserved word, first: {0}", string.Join("; ", failures.Take(5)));
    }

    public static IEnumerable<object[]> EntityNameCases()
    {
        // 'a' -> 'as', 'i' -> 'is', 'clas' -> 'class' and 'param' -> 'params' make the derived
        // accessor name a keyword; 'Order' -> 'Orders' is the control. The reserved words are entity
        // type names that are keywords themselves (declared as @do), which the model reads back as @do.
        var names = new[] { "Order", "a", "i", "clas", "param", "do", "in", "is", "as", "if", "string", "class" };
        foreach (var name in names)
        foreach (var shape in Enum.GetValues<Shape>())
        foreach (var multiEntity in new[] { false, true })
        {
            yield return new object[] { name, shape, multiEntity };
        }
    }

    [Theory]
    [MemberData(nameof(EntityNameCases))]
    public void GeneratedCode_ForKeywordEntityName_CompilesAndAccessorIsUsable(string entityName, Shape shape, bool multiEntity)
    {
        var source = BuildEntitySource(entityName, shape, multiEntity, accessorName: null, PropertyStyle.Plain);

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        AssertNoErrors(generatorDiagnostics, compilation);
        if (multiEntity)
        {
            AssertAccessorUsable(compilation, entityName + "s");
        }
    }

    public static IEnumerable<object[]> CustomAccessorNameCases()
    {
        var names = new[] { "orders", "as", "is", "do", "in", "if", "class", "string", "namespace", "event" };
        foreach (var name in names)
        foreach (var shape in Enum.GetValues<Shape>())
        {
            yield return new object[] { name, shape };
        }
    }

    [Theory]
    [MemberData(nameof(CustomAccessorNameCases))]
    public void GeneratedCode_ForKeywordCustomAccessorName_CompilesAndAccessorIsUsable(string accessorName, Shape shape)
    {
        var source = BuildEntitySource("Order", shape, multiEntity: true, accessorName, PropertyStyle.Plain);

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        AssertNoErrors(generatorDiagnostics, compilation);
        AssertAccessorUsable(compilation, accessorName);
    }

    public static IEnumerable<object[]> KeywordPropertyCases()
    {
        foreach (var style in Enum.GetValues<PropertyStyle>().Where(s => s != PropertyStyle.Plain))
        foreach (var shape in Enum.GetValues<Shape>())
        foreach (var multiEntity in new[] { false, true })
        {
            yield return new object[] { style, shape, multiEntity };
        }
    }

    [Theory]
    [MemberData(nameof(KeywordPropertyCases))]
    public void GeneratedCode_ForKeywordPropertyNames_Compiles(PropertyStyle style, Shape shape, bool multiEntity)
    {
        var source = BuildEntitySource("Order", shape, multiEntity, accessorName: null, style);

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        AssertNoErrors(generatorDiagnostics, compilation);
    }

    public static IEnumerable<object[]> AllFeatureCases()
    {
        foreach (var shape in Enum.GetValues<Shape>())
        foreach (var keywordTypeNames in new[] { false, true })
        {
            yield return new object[] { shape, keywordTypeNames };
        }
    }

    /// <summary>
    /// Keyword-named properties across the generated artifacts: nested map entity, JSON blob, sets,
    /// dictionaries, a related entity collection, a KeysOnly index, a projection and a stream mapper.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllFeatureCases))]
    public void GeneratedCode_ForKeywordNamesInEveryFeature_Compiles(Shape shape, bool keywordTypeNames)
    {
        // With keywordTypeNames the entity classes are named like keywords (declared with @).
        var (order, summary, address) = keywordTypeNames ? ("@event", "@volatile", "@unchecked") : ("Order", "OrderSummary", "Address");
        var fluentResults = shape switch
        {
            Shape.FluentResultsHidden => "[UseFluentResults]",
            Shape.FluentResultsBoth => "[UseFluentResults(HideGeneratedAsyncMethods = false)]",
            _ => string.Empty
        };
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
namespace {TestNamespace}
{{
    [DynamoDbEntity]
    public partial class {address}
    {{
        [DynamoDbAttribute(""class"")] public string @class {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""Event"")] public string Event {{ get; set; }} = string.Empty;
    }}
    public class Payload {{ public string @string {{ get; set; }} = string.Empty; }}
    [DynamoDbTable(""{TableName}"", IsDefault = true)]
    {fluentResults}
    [Scannable]
    public partial class {order}
    {{
        [PartitionKey(Prefix = ""ORDER"")] [DynamoDbAttribute(""pk"")] public string Namespace {{ get; set; }} = string.Empty;
        [SortKey(Prefix = ""LINE"")] [DynamoDbAttribute(""sk"")] public string Event {{ get; set; }} = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""address"")] public {address} @params {{ get; set; }} = new();
        [JsonBlob] [DynamoDbAttribute(""payload"")] public Payload? @base {{ get; set; }}
        [DynamoDbAttribute(""tags"")] public HashSet<string> @lock {{ get; set; }} = new();
        [DynamoDbAttribute(""attrs"")] public Dictionary<string, string> @checked {{ get; set; }} = new();
        [DynamoDbAttribute(""amount"")] public decimal @decimal {{ get; set; }}
        [GsiPartitionKey(""keys-index"", ProjectionType = ProjectionType.KeysOnly)] [DynamoDbAttribute(""state"")] public string @switch {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""sum-index"")] [UseProjection(typeof({summary}))] [DynamoDbAttribute(""customer"")] public string @object {{ get; set; }} = string.Empty;
    }}
    [DynamoDbProjection(typeof({order}))]
    public partial class {summary}
    {{
        public string Namespace {{ get; set; }} = string.Empty;
        public string @object {{ get; set; }} = string.Empty;
        public decimal @decimal {{ get; set; }}
    }}
}}";

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        AssertNoErrors(generatorDiagnostics, compilation);
    }

    /// <summary>
    /// Keyword-named properties in the remaining features: composite entity with a related entity
    /// collection, a computed sort key with named placeholders, constant keys, an LSI, encrypted and
    /// sensitive properties, dynamic fields.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllFeatureCases))]
    public void GeneratedCode_ForKeywordNamesInCompositeAndSecurityFeatures_Compiles(Shape shape, bool keywordTypeNames)
    {
        var (invoice, line, settings) = keywordTypeNames ? ("@fixed", "@virtual", "@readonly") : ("Invoice", "Line", "Settings");
        var fluentResults = shape switch
        {
            Shape.FluentResultsHidden => "[UseFluentResults]",
            Shape.FluentResultsBoth => "[UseFluentResults(HideGeneratedAsyncMethods = false)]",
            _ => string.Empty
        };
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {TestNamespace}
{{
    [DynamoDbTable(""{TableName}"", IsDefault = true)]
    {fluentResults}
    [EnableDynamicFields]
    public partial class {invoice}
    {{
        [PartitionKey(Prefix = ""CUSTOMER"")] [DynamoDbAttribute(""pk"")] public string Namespace {{ get; set; }} = string.Empty;
        [SortKey(Prefix = ""INVOICE"")] [DynamoDbAttribute(""sk"")] public string Event {{ get; set; }} = string.Empty;
        [LsiSortKey(""lsi-when"")] [DynamoDbAttribute(""when"")] public DateTime @unsafe {{ get; set; }}
        [Encrypted] [DynamoDbAttribute(""secret"")] public string @internal {{ get; set; }} = string.Empty;
        [Sensitive] [DynamoDbAttribute(""token"")] public string @ref {{ get; set; }} = string.Empty;
        [RelatedEntity] public List<{line}> @params {{ get; set; }} = new();
    }}
    [DynamoDbTable(""{TableName}"")]
    public partial class {line}
    {{
        [PartitionKey(Prefix = ""CUSTOMER"")] [DynamoDbAttribute(""pk"")] public string Namespace {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""INVOICE#{{Event}}#LINE#{{Number}}"")] public string Sk {{ get; set; }} = string.Empty;
        [Extracted(""Sk"", 0)] public string Event {{ get; set; }} = string.Empty;
        [Extracted(""Sk"", 1)] public int Number {{ get; set; }}
        [DynamoDbAttribute(""amount"")] public decimal @decimal {{ get; set; }}
    }}
    [DynamoDbTable(""{TableName}"")]
    public partial class {settings}
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; }} = ""SETTINGS"";
        [SortKey] [DynamoDbAttribute(""sk"")] public string @default => ""DEFAULT"";
    }}
}}";

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        AssertNoErrors(generatorDiagnostics, compilation);
    }

    /// <summary>
    /// The stream mapper assigns every property by name, so keyword-named properties must be escaped there too.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratedCode_ForKeywordPropertyNamesInStreamMapper_Compiles(bool keywordNames)
    {
        var names = keywordNames
            ? new[] { "Namespace", "Event", "@class", "@params", "@decimal", "@lock" }
            : new[] { "Namespace0", "Event0", "Klass", "Parameters", "Amount", "Locker" };
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {TestNamespace}
{{
    [DynamoDbTable(""{TableName}"", IsDefault = true)]
    [GenerateStreamConversion]
    public partial class Invoice
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string {names[0]} {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string {names[1]} {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""class"")] public string {names[2]} {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""params"")] public int {names[3]} {{ get; set; }}
        [DynamoDbAttribute(""amount"")] public decimal {names[4]} {{ get; set; }}
        [DynamoDbAttribute(""lock"")] public HashSet<string> {names[5]} {{ get; set; }} = new();
    }}
}}";

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        // The stream processor of the table refers to extension methods that the unit test
        // references do not provide; only errors in the mapper are of interest here.
        var errors = generatorDiagnostics.Concat(compilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Where(d => d.Location.SourceTree?.FilePath.EndsWith("InvoiceStreamMapper.g.cs") == true
                        || d.Location.SourceTree?.FilePath.EndsWith("Invoice.g.cs") == true)
            .Select(d => d.ToString())
            .ToList();
        errors.Should().BeEmpty();
    }

    /// <summary>
    /// A parameter named like a keyword is declared <c>@namespace</c>, and its XML doc tag must name it
    /// <c>namespace</c>. With documentation enabled in the consumer project a tag that spells the @ is
    /// reported as CS1572 and the parameter as CS1573.
    /// </summary>
    [Theory]
    [InlineData(PropertyStyle.PascalCaseKeywords)]
    [InlineData(PropertyStyle.KeywordAttributeNames)]
    [InlineData(PropertyStyle.ComputedKeyKeywords)]
    public void GeneratedCode_ForKeywordParameterNames_HasMatchingXmlDocParamTags(PropertyStyle style)
    {
        var source = BuildEntitySource("Order", Shape.FluentResultsBoth, multiEntity: true, accessorName: null, style);

        var compilation = GenerateAndCompile(source, out _, documentationMode: DocumentationMode.Diagnose);

        var paramTagWarnings = compilation.GetDiagnostics()
            .Where(d => d.Id is "CS1572" or "CS1573" or "CS1734")
            .Select(d => d.ToString())
            .Distinct()
            .Take(10)
            .ToList();
        paramTagWarnings.Should().BeEmpty();
    }

    /// <summary>
    /// Two or more <c>[Extracted]</c> properties named like reserved keywords come back from
    /// <c>Extract*Components</c> as a tuple, whose element names are identifiers too.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratedCode_ForKeywordNamedExtractedProperties_Compiles(bool multiEntity)
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {TestNamespace}
{{
    [DynamoDbTable(""{TableName}"", IsDefault = true)]
    public partial class Order
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""event"", ""class"", Separator = ""#"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public string @event {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 1)] public int @class {{ get; set; }}
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}
{(multiEntity ? $@"
    [DynamoDbTable(""{TableName}"")]
    public partial class Other
    {{
        [PartitionKey(Prefix = ""O"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}" : string.Empty)}
    public static class ExtractUse
    {{
        public static string Use(string pk) => Order.Keys.ExtractPkComponents(pk).@event;
    }}
}}";
        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);
        AssertNoErrors(generatorDiagnostics, compilation);
    }

    /// <summary>
    /// A DynamoDB index named like a reserved keyword ("class") becomes a nested class of the generated
    /// <c>Fields</c> and <c>Keys</c> classes.
    /// </summary>
    [Theory]
    [InlineData("class", false)]
    [InlineData("class", true)]
    [InlineData("event", false)]
    [InlineData("namespace", true)]
    public void GeneratedCode_ForKeywordNamedIndex_Compiles(string indexName, bool multiEntity)
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {TestNamespace}
{{
    [DynamoDbTable(""{TableName}"", IsDefault = true)]
    public partial class Order
    {{
        [PartitionKey(Prefix = ""ORDER"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""{indexName}"")] [DynamoDbAttribute(""status"")] public string Status {{ get; set; }} = string.Empty;
        [GsiSortKey(""{indexName}"")] [DynamoDbAttribute(""created"")] public string Created {{ get; set; }} = string.Empty;
    }}
{(multiEntity ? $@"
    [DynamoDbTable(""{TableName}"")]
    public partial class Other
    {{
        [PartitionKey(Prefix = ""O"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}" : string.Empty)}
    public static class IndexUse
    {{
        public static string Use() => Order.Fields.@{indexName}.PartitionKey + typeof(Order.Keys.@{indexName}).Name;
    }}
}}";
        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);
        AssertNoErrors(generatorDiagnostics, compilation);
    }

    [Theory]
    [InlineData("class", false)]
    [InlineData("class", true)]
    [InlineData("do", false)]
    [InlineData("event", true)]
    public void GeneratedCode_ForKeywordNamedTypeBasedTableClass_Compiles(string tableType, bool multiEntity)
    {
        // [DynamoDbTable(typeof(@class))]: the table class is the user's own partial class and its name is a keyword.
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {TestNamespace}
{{
    public partial class @{tableType} {{ }}

    [DynamoDbTable(typeof(@{tableType}), IsDefault = true)]
    public partial class Order
    {{
        [PartitionKey(Prefix = ""ORDER"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}
{(multiEntity ? $@"
    [DynamoDbTable(typeof(@{tableType}))]
    public partial class Other
    {{
        [PartitionKey(Prefix = ""O"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}" : string.Empty)}
    public static class AccessorUse
    {{
        public static object? Use(@{tableType} table) => table.Orders;
    }}
}}";
        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        var errors = generatorDiagnostics
            .Concat(compilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .Distinct()
            .Take(10)
            .ToList();
        errors.Should().BeEmpty("the generated code must compile, first errors:{0}{1}", Environment.NewLine, string.Join(Environment.NewLine, errors));
        compilation.GetTypeByMetadataName($"{TestNamespace}.{tableType}")!
            .GetMembers("Orders").Should().ContainSingle();
    }

    [Fact]
    public void GeneratedCode_ForNonKeywordNames_IsNotEscaped()
    {
        // The fix only changes names that are keywords: a contextual keyword or a plain name
        // keeps its current spelling.
        var entities = CreateModelEntities("Order", TableName, useFluentResults: false, hideGeneratedAsyncMethods: true);

        var code = TableGenerator.GenerateTableClass(TableName, entities);

        code.Should().Contain("public OrderAccessor Orders { get; }");
        code.Should().Contain("Orders = new OrderAccessor(this);");
        code.Should().NotContain("@Orders");
    }

    [Theory]
    [InlineData("as", "@as")]
    [InlineData("is", "@is")]
    [InlineData("do", "@do")]
    [InlineData("in", "@in")]
    [InlineData("if", "@if")]
    [InlineData("class", "@class")]
    [InlineData("string", "@string")]
    [InlineData("namespace", "@namespace")]
    [InlineData("params", "@params")]
    // Contextual keywords are valid identifiers and keep their spelling.
    [InlineData("value", "value")]
    [InlineData("var", "var")]
    [InlineData("async", "async")]
    [InlineData("record", "record")]
    [InlineData("partial", "partial")]
    // Keywords are case sensitive.
    [InlineData("As", "As")]
    [InlineData("Class", "Class")]
    [InlineData("orders", "orders")]
    public void EscapePropertyName_WithoutDynamoDbReservedWords_EscapesOnlyReservedKeywords(string name, string expected)
    {
        PropertyMappingEmitter.EscapePropertyName(name, includeDynamoDbReservedWords: false).Should().Be(expected);
    }

    // ------------------------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------------------------

    private static void AssertAccessorUsable(Compilation compilation, string accessorName)
    {
        var table = compilation.GetTypeByMetadataName($"{TestNamespace}.{TableClassName}");
        table.Should().NotBeNull($"the generated {TableClassName} must exist");
        table!.GetMembers(accessorName).OfType<IPropertySymbol>().Should().ContainSingle(
            $"the table must expose the accessor property '{accessorName}'");
    }

    private static void AssertNoErrors(IEnumerable<Diagnostic> generatorDiagnostics, Compilation compilation)
    {
        var errors = generatorDiagnostics
            .Concat(compilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d =>
            {
                var span = d.Location.GetLineSpan();
                var file = Path.GetFileName(span.Path);
                var line = d.Location.SourceTree?.GetText().Lines[span.StartLinePosition.Line].ToString().Trim();
                return $"{file}({span.StartLinePosition.Line + 1}): {d.Id} {d.GetMessage()} | {line}";
            })
            .Distinct()
            .Take(15)
            .ToList();
        errors.Should().BeEmpty("the generated code must compile, first errors:{0}{1}", Environment.NewLine, string.Join(Environment.NewLine, errors));

        // A generator that throws (for example on a hint name) emits nothing and the source still compiles.
        compilation.GetTypeByMetadataName($"{TestNamespace}.{TableClassName}").Should().NotBeNull(
            $"the generator must emit {TableClassName}, generator diagnostics: {string.Join("; ", generatorDiagnostics.Select(d => d.ToString()))}");
    }

    private static Compilation GenerateAndCompile(
        string source,
        out IReadOnlyList<Diagnostic> generatorDiagnostics,
        DocumentationMode documentationMode = DocumentationMode.Parse)
    {
        var parseOptions = new CSharpParseOptions(documentationMode: documentationMode);
        var compilation = CSharpCompilation.Create(
            "KeywordTestAssembly",
            new[] { CSharpSyntaxTree.ParseText(source, parseOptions) },
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var driver = CSharpGeneratorDriver.Create(
            new[] { new DynamoDbSourceGenerator().AsSourceGenerator() },
            parseOptions: parseOptions);
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);
        generatorDiagnostics = diagnostics;
        return outputCompilation;
    }

    /// <summary>
    /// Builds a source file with the entity named <paramref name="entityName"/> (declared with @ when
    /// it is a keyword) and, for a multi-entity table, a second entity <c>Other</c>.
    /// </summary>
    private static string BuildEntitySource(
        string entityName, Shape shape, bool multiEntity, string? accessorName, PropertyStyle style)
    {
        var declared = IsKeyword(entityName) ? "@" + entityName : entityName;
        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine($"namespace {TestNamespace}");
        sb.AppendLine("{");

        var fluentResults = shape switch
        {
            Shape.FluentResultsHidden => "[UseFluentResults]",
            Shape.FluentResultsBoth => "[UseFluentResults(HideGeneratedAsyncMethods = false)]",
            _ => string.Empty
        };
        var entityProperty = accessorName == null
            ? string.Empty
            : $"[GenerateEntityProperty(Name = \"{accessorName}\")]";

        sb.AppendLine($"    [DynamoDbTable(\"{TableName}\", IsDefault = true)]");
        if (fluentResults.Length > 0) sb.AppendLine($"    {fluentResults}");
        if (entityProperty.Length > 0) sb.AppendLine($"    {entityProperty}");
        sb.AppendLine($"    public partial class {declared}");
        sb.AppendLine("    {");
        switch (style)
        {
            case PropertyStyle.LowercaseKeywords:
                sb.AppendLine("        [PartitionKey(Prefix = \"E\")] [DynamoDbAttribute(\"pk\")] public string @namespace { get; set; } = string.Empty;");
                sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"sk\")] public string @event { get; set; } = string.Empty;");
                sb.AppendLine("        [DynamoDbAttribute(\"class\")] public string @class { get; set; } = string.Empty;");
                sb.AppendLine("        [DynamoDbAttribute(\"string\")] public string @string { get; set; } = string.Empty;");
                sb.AppendLine("        [DynamoDbAttribute(\"params\")] public int @params { get; set; }");
                sb.AppendLine("        [DynamoDbAttribute(\"base\")] public DateTime @base { get; set; }");
                sb.AppendLine("        [DynamoDbAttribute(\"in\")] public List<string> @in { get; set; } = new();");
                sb.AppendLine("        [GsiPartitionKey(\"lock-index\")] [DynamoDbAttribute(\"lock\")] public string @lock { get; set; } = string.Empty;");
                sb.AppendLine("        [GsiSortKey(\"lock-index\")] [DynamoDbAttribute(\"checked\")] public string @checked { get; set; } = string.Empty;");
                // An index whose custom accessor name is a keyword.
                sb.AppendLine("        [GsiPartitionKey(\"switch-index\", Name = \"is\")] [DynamoDbAttribute(\"switch\")] public string @switch { get; set; } = string.Empty;");
                break;
            case PropertyStyle.PascalCaseKeywords:
                sb.AppendLine("        [PartitionKey(Prefix = \"E\")] [DynamoDbAttribute(\"pk\")] public string Namespace { get; set; } = string.Empty;");
                sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"sk\")] public string Event { get; set; } = string.Empty;");
                sb.AppendLine("        [DynamoDbAttribute(\"class\")] public string Class { get; set; } = string.Empty;");
                sb.AppendLine("        [DynamoDbAttribute(\"object\")] public string Object { get; set; } = string.Empty;");
                sb.AppendLine("        [DynamoDbAttribute(\"default\")] public int Default { get; set; }");
                sb.AppendLine("        [GsiPartitionKey(\"lock-index\")] [DynamoDbAttribute(\"lock\")] public string Lock { get; set; } = string.Empty;");
                sb.AppendLine("        [GsiSortKey(\"lock-index\")] [DynamoDbAttribute(\"checked\")] public string Checked { get; set; } = string.Empty;");
                break;
            case PropertyStyle.KeywordAttributeNames:
                sb.AppendLine("        [PartitionKey(Prefix = \"E\")] [DynamoDbAttribute(\"namespace\")] public string Pk { get; set; } = string.Empty;");
                sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"event\")] public string Sk { get; set; } = string.Empty;");
                break;
            case PropertyStyle.ComputedKeyKeywords:
                sb.AppendLine("        [PartitionKey] [DynamoDbAttribute(\"pk\")] [Computed(\"Namespace\", \"Event\", Separator = \"#\")] public string Pk { get; set; } = string.Empty;");
                sb.AppendLine("        [Extracted(\"Pk\", 0)] public string Namespace { get; set; } = string.Empty;");
                sb.AppendLine("        [Extracted(\"Pk\", 1)] public int Event { get; set; }");
                sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
                break;
            default:
                sb.AppendLine("        [PartitionKey(Prefix = \"E\")] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
                sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
                sb.AppendLine("        [DynamoDbAttribute(\"name\")] public string Name { get; set; } = string.Empty;");
                break;
        }
        sb.AppendLine("    }");

        if (multiEntity)
        {
            sb.AppendLine($"    [DynamoDbTable(\"{TableName}\")]");
            if (fluentResults.Length > 0) sb.AppendLine($"    {fluentResults}");
            sb.AppendLine("    public partial class Other");
            sb.AppendLine("    {");
            sb.AppendLine("        [PartitionKey(Prefix = \"O\")] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
            sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
            sb.AppendLine("    }");
        }

        // A consumer that uses the accessor the way user code would: table.@as
        var accessor = accessorName ?? entityName + "s";
        if (multiEntity)
        {
            sb.AppendLine("    public static class AccessorUse");
            sb.AppendLine("    {");
            sb.AppendLine($"        public static object? Use({TableClassName} table) => table.@{accessor};");
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static bool IsKeyword(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None;

    private static List<EntityModel> CreateModelEntities(
        string entityName, string tableName, bool useFluentResults, bool hideGeneratedAsyncMethods)
    {
        return new List<EntityModel>
        {
            new EntityModel
            {
                ClassName = entityName,
                Namespace = TestNamespace,
                TableName = tableName,
                UseFluentResults = useFluentResults,
                HideGeneratedAsyncMethods = hideGeneratedAsyncMethods,
                Properties = new[]
                {
                    new PropertyModel { PropertyName = "Pk", PropertyType = "string", AttributeName = "pk", IsPartitionKey = true },
                    new PropertyModel { PropertyName = "Sk", PropertyType = "string", AttributeName = "sk", IsSortKey = true }
                },
                Indexes = Array.Empty<IndexModel>(),
                IsScannable = false,
                IsDefault = true,
                EntityPropertyConfig = new EntityPropertyConfig { Generate = true, Modifier = SourceGenAccessModifier.Public },
                AccessorConfigs = new List<AccessorConfig>()
            }
        };
    }
}
