using System.Text.RegularExpressions;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// GitHub issue #319: the generated keys-only record reads an index key of any type with the same
/// attribute-value read form as the entity mapper. Before the fix every type without an arm of its own
/// (Guid, DateTime, DateTimeOffset, DateOnly, TimeOnly, enums, Ulid, float and the short, byte and unsigned
/// types) fell to <c>attr.S ?? string.Empty</c>, which is assigned to a property of the key's own type and does
/// not compile.
///
/// Each test compiles a table with one index key of the type, and compares the record's property mapping
/// with the line the entity mapper emits for the same property (the variable name apart).
/// </summary>
[Trait("Category", "Unit")]
public class KeysOnlyIndexKeyTypeTests
{
    private const string Attributes = "global::Oproto.FluentDynamoDb.Attributes";

    // A stand-in for the Ulid type of the consuming project (System.Ulid of the Ulid package): the generated code
    // calls Ulid.Parse(text), and the analyzer accepts the type by its name System.Ulid.
    private const string UlidStub = @"
namespace System
{
    public readonly struct Ulid
    {
        private readonly string _text;
        private Ulid(string text) { _text = text; }
        public static Ulid Parse(string text) => new Ulid(text);
        public override string ToString() => _text;
    }
}";

    private const string ColorEnum = @"
    public enum Color { Red = 1, Green = 2 }";

    /// <summary>The types that an index key can have and the record must read.</summary>
    public static TheoryData<string> KeyTypes() => new()
    {
        "Guid", "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly", "TimeSpan", "char", "Color", "Ulid",
        "int", "long", "decimal", "double", "float", "short", "byte", "sbyte", "ushort", "uint", "ulong",
        "bool",
        "Guid?", "DateTime?", "DateTimeOffset?", "DateOnly?", "TimeOnly?", "TimeSpan?", "char?", "Color?",
        "int?", "long?", "decimal?", "double?", "float?", "short?", "ulong?", "bool?"
    };

    /// <summary>The types the old generator already read with an arm of its own (they must not change).</summary>
    private static readonly HashSet<string> HadAnArm = new()
    {
        "int", "long", "decimal", "double", "TimeSpan", "char",
        "int?", "long?", "decimal?", "double?", "TimeSpan?", "char?"
    };

    [Theory]
    [MemberData(nameof(KeyTypes))]
    public void GsiPartitionKey_IsReadLikeTheEntityMapperReadsIt(string type)
    {
        AssertRecordReadsLikeTheEntity(type, KeyRole.GsiPartitionKey);
    }

    [Theory]
    [MemberData(nameof(KeyTypes))]
    public void GsiSortKey_IsReadLikeTheEntityMapperReadsIt(string type)
    {
        AssertRecordReadsLikeTheEntity(type, KeyRole.GsiSortKey);
    }

    [Theory]
    [MemberData(nameof(KeyTypes))]
    public void LsiSortKey_IsReadLikeTheEntityMapperReadsIt(string type)
    {
        AssertRecordReadsLikeTheEntity(type, KeyRole.LsiSortKey);
    }

    [Fact]
    public void TheRecordOfATypedIndex_CanBeQueriedByALambdaOnTheKey()
    {
        // The record is also the type argument of Query<T>(): the property type must be the key's own type.
        var source = @"
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""orders"")]
    public partial class Order
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.GsiPartitionKey(""key-index"", Name = ""KeyIndex"", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""golden_attr"")]
        public global::System.Guid GoldenProp { get; set; }
    }
    public static class Calls
    {
        public static async global::System.Threading.Tasks.Task Run(OrdersTable table, global::System.Guid id)
        {
            global::System.Collections.Generic.List<OrdersTable.KeyIndexKeysProjection> rows =
                await table.KeyIndex.Query<OrdersTable.KeyIndexKeysProjection>(x => x.GoldenProp == id).ToListAsync();
            global::System.Guid first = rows[0].GoldenProp;
        }
    }
}";
        Generate(source, out var errors);
        errors.Should().BeEmpty();
    }

    // ---- Helpers -------------------------------------------------------------------------------------------

    private enum KeyRole { GsiPartitionKey, GsiSortKey, LsiSortKey }

    private static void AssertRecordReadsLikeTheEntity(string type, KeyRole role)
    {
        var generated = Generate(BuildSource(type, role), out var errors);
        errors.Should().BeEmpty($"a keys-only record of an index key of type {type} must compile");

        var table = generated["OrdersTable.g.cs"];
        var entity = generated["Order.g.cs"];

        var recordLine = Regex.Match(table,
            @"^\s*GoldenProp = attributes\.TryGetValue\(""golden_attr"", out var goldenpropAttr\) \? (?<read>.+) : (?<default>[^,]+),\s*$",
            RegexOptions.Multiline);
        recordLine.Success.Should().BeTrue("the record maps the key property in FromDynamoDb");
        var recordRead = recordLine.Groups["read"].Value;

        var entityRead = Regex.Matches(entity, @"^\s*entity\.GoldenProp = (?<read>.+);\s*$", RegexOptions.Multiline)
            .Select(m => m.Groups["read"].Value)
            .Where(r => r != "null")
            .Select(r => r.Replace("goldenpropValue", "goldenpropAttr"))
            .Distinct()
            .ToList();
        entityRead.Should().HaveCount(1, "the entity mapper reads the property with one form");

        recordRead.Should().Be(entityRead[0],
            $"the record must read an index key of type {type} with the form of the entity mapper");
        if (!HadAnArm.Contains(type))
        {
            // The default arm that did not compile.
            recordRead.Should().NotEndWith(".S ?? string.Empty");
        }
    }

    private static string BuildSource(string type, KeyRole role)
    {
        string keyAttribute = role switch
        {
            KeyRole.GsiPartitionKey => $"[{Attributes}.GsiPartitionKey(\"key-index\", Name = \"KeyIndex\", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]",
            KeyRole.GsiSortKey => $"[{Attributes}.GsiSortKey(\"key-index\", Name = \"KeyIndex\", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]",
            _ => $"[{Attributes}.LsiSortKey(\"key-index\", Name = \"KeyIndex\", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]"
        };
        // A GSI sort key needs a partition key of the same index, an LSI sort key needs the table sort key.
        var extra = role switch
        {
            KeyRole.GsiSortKey => $@"
        [{Attributes}.GsiPartitionKey(""key-index"")]
        [{Attributes}.DynamoDbAttribute(""index_pk"")]
        public string IndexPk {{ get; set; }} = """";",
            KeyRole.LsiSortKey => $@"
        [{Attributes}.SortKey]
        [{Attributes}.DynamoDbAttribute(""sk"")]
        public string Sk {{ get; set; }} = """";",
            _ => string.Empty
        };
        return $@"using System;
{UlidStub}
namespace MyApp
{{
{ColorEnum}
    [{Attributes}.DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [{Attributes}.PartitionKey]
        [{Attributes}.DynamoDbAttribute(""pk"")]
        public string Pk {{ get; set; }} = """";{extra}
        {keyAttribute}
        [{Attributes}.DynamoDbAttribute(""golden_attr"")]
        public {type} GoldenProp {{ get; set; }}
    }}
}}";
    }

    private static Dictionary<string, string> Generate(string source, out List<string> errors)
    {
        var compilation = CSharpCompilation.Create(
            $"KeysOnlyKeyType_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source) },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);
        var generatedTrees = outputCompilation.SyntaxTrees.Where(t => !compilation.SyntaxTrees.Contains(t)).ToList();
        errors = generatorDiagnostics.Concat(outputCompilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .ToList();
        return generatedTrees.ToDictionary(t => System.IO.Path.GetFileName(t.FilePath), t => t.ToString());
    }
}
