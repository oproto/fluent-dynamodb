using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using SourceGenAccessModifier = Oproto.FluentDynamoDb.SourceGenerator.Models.AccessModifier;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #433: an entity with a computed (or typed-component) partition key and a bare non-string sort
/// key, or a bare non-string partition key and a computed sort key, generated typed <c>Get</c>/<c>Delete</c>/
/// <c>Update</c>/<c>ConditionCheck</c> overloads that forwarded a <c>string</c> for the bare key to the standard
/// overload that takes the property type (CS1503). The typed overload takes the bare key in its own type.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
public class TypedOverloadNonStringKeyTests
{
    // (id, C# type, Format or null, C# value expression)
    private static readonly (string Id, string Type, string? Format, string Value)[] KeyTypes =
    {
        ("DateTime", "DateTime", "yyyy-MM-dd", "new DateTime(2025, 3, 4, 12, 30, 45, 123, DateTimeKind.Utc)"),
        ("DateTimeOffset", "DateTimeOffset", "yyyy-MM-dd", "new DateTimeOffset(2025, 3, 4, 12, 30, 45, 123, TimeSpan.Zero)"),
        ("DateOnly", "DateOnly", "yyyy/MM/dd", "new DateOnly(2025, 3, 4)"),
        ("TimeOnly", "TimeOnly", "HH-mm", "new TimeOnly(14, 30, 45, 123)"),
        ("int", "int", "D5", "42"),
        ("long", "long", "D8", "42L"),
        ("Guid", "Guid", null, "new Guid(\"11111111-2222-3333-4444-555555555555\")"),
        ("decimal", "decimal", "F2", "3.5m"),
        ("Color", "Color", "D", "Color.Green"),
        ("TimeSpan", "TimeSpan", null, "TimeSpan.FromMinutes(90)"),
        ("char", "char", null, "'x'"),
    };
    private sealed record Shape(string Id, string KeyType, string? Format, string KeyValue, bool Reverse, bool OneSource = false)
    {
        public string Entity => "E_" + Id;
        public string Table => "Tbl" + string.Concat(Id.Split('_').Select(s => char.ToUpperInvariant(s[0]) + s.Substring(1))) + "Table";
        public string Accessor => Entity + "s";
    }
    private static readonly List<Shape> Shapes = BuildShapes();
    private static List<Shape> BuildShapes()
    {
        var shapes = new List<Shape>();
        foreach (var (id, type, format, value) in KeyTypes)
        {
            shapes.Add(new Shape("cpk_" + id, type, null, value, false));
            if (format != null) shapes.Add(new Shape("cpk_" + id + "F", type, format, value, false));
            shapes.Add(new Shape("rev_" + id, type, null, value, true));
            if (format != null) shapes.Add(new Shape("rev_" + id + "F", type, format, value, true));
        }
        // One-source computed keys (one int source: the typed signature differs from the standard one, so the overload exists).
        shapes.Add(new Shape("cpk1_DateTime", KeyTypes[0].Type, null, KeyTypes[0].Value, false, OneSource: true));
        shapes.Add(new Shape("cpk1_int", "int", null, "42", false, OneSource: true));
        shapes.Add(new Shape("rev1_DateTime", KeyTypes[0].Type, null, KeyTypes[0].Value, true, OneSource: true));
        return shapes;
    }
    private static string EntitySource(Shape s)
    {
        var format = s.Format != null ? $", Format = \"{s.Format}\"" : string.Empty;
        var body = s.OneSource
            ? (s.Reverse
                ? $@"    [PartitionKey, DynamoDbAttribute(""pk""{format})] public {s.KeyType} Pk {{ get; set; }}
    [SortKey, DynamoDbAttribute(""sk""), Computed(""Seq"", Format = ""SEQ#{{0}}"")]
    public string Sk {{ get; set; }} = string.Empty;
    [Extracted(""Sk"", 0)] public int Seq {{ get; set; }}"
                : $@"    [PartitionKey, DynamoDbAttribute(""pk""), Computed(""TenantNo"", Format = ""TENANT#{{0}}"")]
    public string Pk {{ get; set; }} = string.Empty;
    [Extracted(""Pk"", 0)] public int TenantNo {{ get; set; }}
    [SortKey, DynamoDbAttribute(""sk""{format})] public {s.KeyType} Sk {{ get; set; }}")
            : s.Reverse
            ? $@"    [PartitionKey, DynamoDbAttribute(""pk""{format})] public {s.KeyType} Pk {{ get; set; }}
    [SortKey, DynamoDbAttribute(""sk""), Computed(""Region"", ""Seq"", Format = ""R#{{0}}#{{1}}"")]
    public string Sk {{ get; set; }} = string.Empty;
    [Extracted(""Sk"", 0)] public string Region {{ get; set; }} = string.Empty;
    [Extracted(""Sk"", 1)] public int Seq {{ get; set; }}"
            : $@"    [PartitionKey, DynamoDbAttribute(""pk""), Computed(""TenantId"", ""Day"", Format = ""TENANT#{{0}}#{{1}}"")]
    public string Pk {{ get; set; }} = string.Empty;
    [Extracted(""Pk"", 0)] public int TenantId {{ get; set; }}
    [Extracted(""Pk"", 1)] public DateOnly Day {{ get; set; }}
    [SortKey, DynamoDbAttribute(""sk""{format})] public {s.KeyType} Sk {{ get; set; }}";
        return $@"[DynamoDbTable(""tbl_{s.Id}"")]
[UseFluentResults(HideGeneratedAsyncMethods = false)]
public partial class {s.Entity}
{{
{body}
}}
";
    }
    // One probe per shape: the put item, then the key of the typed Get and of the typed Delete (accessor and table).
    private static string ProbeSource(Shape s)
    {
        var typedArgs = s.OneSource
            ? (s.Reverse ? $"{s.KeyValue}, 3" : $"7, {s.KeyValue}")
            : s.Reverse ? $"{s.KeyValue}, \"r1\", 3" : $"7, new DateOnly(2025, 3, 4), {s.KeyValue}";
        var init = s.OneSource
            ? (s.Reverse
                ? $"new {s.Entity} {{ Pk = {s.KeyValue}, Seq = 3 }}"
                : $"new {s.Entity} {{ TenantNo = 7, Sk = {s.KeyValue} }}")
            : s.Reverse
            ? $"new {s.Entity} {{ Pk = {s.KeyValue}, Region = \"r1\", Seq = 3 }}"
            : $"new {s.Entity} {{ TenantId = 7, Day = new DateOnly(2025, 3, 4), Sk = {s.KeyValue} }}";
        return $@"    public static Dictionary<string, AttributeValue>[] Probe_{s.Id}(IAmazonDynamoDB client)
    {{
        var tb = new {s.Table}(client, ""t"");
        return new[]
        {{
            {s.Entity}.ToDynamoDb({init}),
            tb.{s.Accessor}.Get({typedArgs}).ToGetItemRequest().Key,
            tb.{s.Accessor}.Delete({typedArgs}).ToDeleteItemRequest().Key,
            tb.Get({typedArgs}).ToGetItemRequest().Key,
            tb.Delete({typedArgs}).ToDeleteItemRequest().Key,
        }};
    }}
";
    }
    private static string AllSource()
    {
        var sb = new StringBuilder();
        sb.AppendLine("using System;\nusing System.Collections.Generic;\nusing Amazon.DynamoDBv2;\nusing Amazon.DynamoDBv2.Model;\nusing Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine("[assembly: FluentDynamoDbSchemaVersion(1, 0)]\nnamespace NonStringKeyShapes\n{\npublic enum Color { Red, Green }");
        foreach (var shape in Shapes) sb.Append(EntitySource(shape));
        sb.AppendLine("public static class Probes\n{");
        foreach (var shape in Shapes) sb.Append(ProbeSource(shape));
        sb.AppendLine("}\n}");
        return sb.ToString();
    }
    private static readonly Lazy<DynamicCompilationResult> Compiled = new(() =>
    {
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(global::FluentResults.Result)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.FluentResults.DynamoDbError)));
        // CompileAndLoad throws CompilationFailedException on any compile error (CS1503 on base).
        return DynamicCompilationHelper.CompileAndLoad(AllSource(), references, new DynamoDbSourceGenerator());
    });
    public static IEnumerable<object[]> ShapeIds() => Shapes.Select(s => new object[] { s.Id });
    private static Dictionary<string, AttributeValue>[] Probe(string id, string culture)
    {
        var probes = Compiled.Value.Assembly.GetType("NonStringKeyShapes.Probes", throwOnError: true)!;
        var method = probes.GetMethod("Probe_" + id, BindingFlags.Public | BindingFlags.Static)!;
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var client = Substitute.For<IAmazonDynamoDB>();
            return (Dictionary<string, AttributeValue>[])method.Invoke(null, new object[] { client })!;
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
    private static string Show(AttributeValue a) => a.S != null ? "S:" + a.S : a.N != null ? "N:" + a.N : a.BOOL.ToString();
    [Fact]
    public void AllShapes_CompileWithoutErrorDiagnostics()
    {
        Compiled.Value.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
    }
    [Theory]
    [MemberData(nameof(ShapeIds))]
    public void TypedGetAndDelete_BuildTheKeyThatPutWrites(string id)
    {
        foreach (var culture in new[] { "en-US", "de-DE" })
        {
            var result = Probe(id, culture);
            var put = result[0];
            for (var i = 1; i < result.Length; i++)
            {
                result[i].Keys.Should().BeEquivalentTo(new[] { "pk", "sk" }, culture);
                Show(result[i]["pk"]).Should().Be(Show(put["pk"]), $"{id} call {i} in {culture}");
                Show(result[i]["sk"]).Should().Be(Show(put["sk"]), $"{id} call {i} in {culture}");
            }
        }
    }
    [Theory]
    [InlineData("cpk_DateTimeOffset", "S:TENANT#7#2025-03-04", "S:2025-03-04T12:30:45.1230000+00:00")]
    [InlineData("cpk_DateTime", "S:TENANT#7#2025-03-04", "S:2025-03-04T12:30:45.1230000Z")]
    [InlineData("cpk_DateOnly", "S:TENANT#7#2025-03-04", "S:2025-03-04")]
    [InlineData("cpk_TimeOnly", "S:TENANT#7#2025-03-04", "S:14:30:45.1230000")]
    [InlineData("cpk_int", "S:TENANT#7#2025-03-04", "N:42")]
    [InlineData("cpk_intF", "S:TENANT#7#2025-03-04", "S:00042")]
    [InlineData("cpk_decimal", "S:TENANT#7#2025-03-04", "N:3.5")]
    [InlineData("cpk_Guid", "S:TENANT#7#2025-03-04", "S:11111111-2222-3333-4444-555555555555")]
    [InlineData("cpk_Color", "S:TENANT#7#2025-03-04", "S:Green")]
    [InlineData("cpk_TimeSpan", "S:TENANT#7#2025-03-04", "N:54000000000")]
    [InlineData("cpk_char", "S:TENANT#7#2025-03-04", "S:x")]
    [InlineData("rev_DateTimeOffset", "S:2025-03-04T12:30:45.1230000+00:00", "S:R#r1#3")]
    [InlineData("rev_int", "N:42", "S:R#r1#3")]
    [InlineData("cpk1_DateTime", "S:TENANT#7", "S:2025-03-04T12:30:45.1230000Z")]
    [InlineData("cpk1_int", "S:TENANT#7", "N:42")]
    [InlineData("rev1_DateTime", "S:2025-03-04T12:30:45.1230000Z", "S:SEQ#3")]
    public void TypedGetAndDelete_WriteTheKeyTextOfTheKeyTypeInEveryCulture(string id, string expectedPk, string expectedSk)
    {
        foreach (var culture in new[] { "en-US", "de-DE" })
        {
            var result = Probe(id, culture);
            foreach (var key in result)
            {
                Show(key["pk"]).Should().Be(expectedPk, $"{id} in {culture}");
                Show(key["sk"]).Should().Be(expectedSk, $"{id} in {culture}");
            }
        }
    }
    [Fact]
    public async Task TypedGetAsyncAndDeleteAsync_SendTheTypedSortKey()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        GetItemRequest? get = null;
        DeleteItemRequest? delete = null;
        client.GetItemAsync(Arg.Do<GetItemRequest>(r => get = r), Arg.Any<CancellationToken>()).Returns(new GetItemResponse());
        client.DeleteItemAsync(Arg.Do<DeleteItemRequest>(r => delete = r), Arg.Any<CancellationToken>()).Returns(new DeleteItemResponse());
        var table = Activator.CreateInstance(
            Compiled.Value.Assembly.GetType("NonStringKeyShapes.TblCpkDateTimeOffsetTable", throwOnError: true)!, client, "t")!;
        var accessor = table.GetType().GetProperty("E_cpk_DateTimeOffsets")!.GetValue(table)!;
        var sk = new DateTimeOffset(2025, 3, 4, 12, 30, 45, 123, TimeSpan.Zero);
        var args = new object[] { 7, new DateOnly(2025, 3, 4), sk };
        var types = new[] { typeof(int), typeof(DateOnly), typeof(DateTimeOffset) };
        await InvokeAsync(accessor, "GetAsync", types, args);
        await InvokeAsync(accessor, "DeleteAsync", types, args);
        get.Should().NotBeNull();
        delete.Should().NotBeNull();
        Show(get!.Key["pk"]).Should().Be("S:TENANT#7#2025-03-04");
        Show(get.Key["sk"]).Should().Be("S:2025-03-04T12:30:45.1230000+00:00");
        Show(delete!.Key["sk"]).Should().Be("S:2025-03-04T12:30:45.1230000+00:00");
        // The FluentResults variants carry the same signature.
        FindTyped(accessor.GetType(), "GetAsyncResult", types).Should().NotBeNull();
        FindTyped(accessor.GetType(), "DeleteAsyncResult", types).Should().NotBeNull();
    }
    private static MethodInfo FindTyped(Type type, string name, Type[] types) =>
        type.GetMethods().SingleOrDefault(m => m.Name == name
            && m.GetParameters().Take(types.Length).Select(p => p.ParameterType).SequenceEqual(types)
            && m.GetParameters().Skip(types.Length).All(p => p.IsOptional))
        ?? throw new MissingMethodException($"{type.Name}.{name}({string.Join(", ", types.Select(t => t.Name))})");
    private static async Task InvokeAsync(object target, string name, Type[] types, object[] args)
    {
        var method = FindTyped(target.GetType(), name, types);
        // The optional parameters (the cancellation token) take their default values.
        var all = method.GetParameters().Select((p, i) => i < args.Length ? args[i] : p.DefaultValue).ToArray();
        await ((Task)method.Invoke(target, all)!).ConfigureAwait(false);
    }
    [Theory]
    [InlineData("DateTime")]
    [InlineData("DateTimeOffset")]
    [InlineData("int")]
    [InlineData("Guid")]
    public void GetTypedOverloadParameters_BareNonStringSortKey_HasThePropertyType(string type)
    {
        var entity = CreateEntity(type, reverse: false);
        var parameters = OverloadParameterResolver.GetTypedOverloadParameters(entity);
        parameters.Should().NotBeNull();
        parameters!.Select(p => $"{p.Type} {p.Name}").Should().Equal("int tenantId", "DateOnly day", $"{type} sK");
    }
    [Theory]
    [InlineData("DateTime")]
    [InlineData("Guid")]
    public void GetTypedOverloadParameters_BareNonStringPartitionKey_HasThePropertyType(string type)
    {
        var entity = CreateEntity(type, reverse: true);
        var parameters = OverloadParameterResolver.GetTypedOverloadParameters(entity);
        parameters.Should().NotBeNull();
        parameters!.Select(p => $"{p.Type} {p.Name}").Should().Equal($"{type} pK", "string region", "int seq");
    }
    [Fact]
    public void GetTypedOverloadParameters_PrefixedStringKey_StaysString()
    {
        var entity = CreateEntity("string", reverse: false);
        entity.Properties.Single(p => p.IsSortKey).KeyFormat = new KeyFormatModel { Prefix = "S", Separator = "#" };
        OverloadParameterResolver.GetTypedOverloadParameters(entity)!.Last().Type.Should().Be("string");
    }
    [Fact]
    public void WouldBeAmbiguous_OneStringSourceAndBareNonStringSortKey_IsAmbiguousWithTheStandardOverload()
    {
        var entity = CreateEntity("DateTime", reverse: false, pkSources: new[] { "Tenant" }, tenantType: "string");
        ComputedOverloadEligibility.WouldBeAmbiguous(entity).Should().BeTrue();
    }
    [Fact]
    public void WouldBeAmbiguous_OneIntSourceAndBareNonStringSortKey_IsNotAmbiguous()
    {
        var entity = CreateEntity("DateTime", reverse: false, pkSources: new[] { "Tenant" }, tenantType: "int");
        ComputedOverloadEligibility.WouldBeAmbiguous(entity).Should().BeFalse();
    }
    [Fact]
    public void GenerateTableClass_DayKeyShape_ForwardsTheSortKeyInItsOwnType()
    {
        var entity = CreateEntity("DateTimeOffset", reverse: false);
        var code = TableGenerator.GenerateTableClass(entity.TableName, new List<EntityModel> { entity });
        code.Should().Contain("Get(int tenantId, DateOnly day, DateTimeOffset sK)");
        code.Should().Contain("Delete(int tenantId, DateOnly day, DateTimeOffset sK)");
        code.Should().NotContain("DateOnly day, string sK");
    }
    private static EntityModel CreateEntity(string keyType, bool reverse, string[]? pkSources = null, string tenantType = "int")
    {
        var properties = new List<PropertyModel>();
        if (reverse)
        {
            properties.Add(new PropertyModel { PropertyName = "Pk", PropertyType = keyType, AttributeName = "pk", IsPartitionKey = true });
            properties.Add(new PropertyModel { PropertyName = "Region", PropertyType = "string", AttributeName = "region" });
            properties.Add(new PropertyModel { PropertyName = "Seq", PropertyType = "int", AttributeName = "seq" });
            properties.Add(new PropertyModel
            {
                PropertyName = "Sk", PropertyType = "string", AttributeName = "sk", IsSortKey = true,
                ComputedKey = new ComputedKeyModel { SourceProperties = new[] { "Region", "Seq" }, Separator = "#" }
            });
        }
        else
        {
            pkSources ??= new[] { "TenantId", "Day" };
            foreach (var source in pkSources)
            {
                var type = source == "Day" ? "DateOnly" : source == "Tenant" ? tenantType : "int";
                properties.Add(new PropertyModel { PropertyName = source, PropertyType = type, AttributeName = source.ToLowerInvariant() });
            }
            properties.Add(new PropertyModel
            {
                PropertyName = "Pk", PropertyType = "string", AttributeName = "pk", IsPartitionKey = true,
                ComputedKey = new ComputedKeyModel { SourceProperties = pkSources, Separator = "#" }
            });
            properties.Add(new PropertyModel { PropertyName = "Sk", PropertyType = keyType, AttributeName = "sk", IsSortKey = true });
        }
        return new EntityModel
        {
            ClassName = "DayKey",
            Namespace = "TestNamespace",
            TableName = "daykeys",
            Properties = properties.ToArray(),
            Indexes = Array.Empty<IndexModel>(),
            IsScannable = false,
            IsDefault = true,
            EntityPropertyConfig = new EntityPropertyConfig
            {
                Generate = true,
                Modifier = SourceGenAccessModifier.Public
            },
            AccessorConfigs = new List<AccessorConfig>()
        };
    }
}
