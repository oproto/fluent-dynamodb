using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.RegularExpressions;
using Amazon.DynamoDBv2.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// One property of a generated test entity and of its projection.
/// </summary>
/// <param name="Type">The C# type text, as written in both classes.</param>
/// <param name="Name">The C# property name.</param>
/// <param name="Value">A C# expression for the value the sample entity stores.</param>
/// <param name="Attributes">Extra attribute lines on the entity property (for example <c>[DynamoDbMap]</c>).</param>
/// <param name="AttributeArgs">Extra arguments of <c>[DynamoDbAttribute]</c> (for example <c>, Format = "yyyy"</c>).</param>
/// <param name="Initializer">The property initializer, written after the accessors (for example <c> = new();</c>).</param>
internal sealed record MatrixProperty(
    string Type,
    string Name,
    string Value,
    string Attributes = "",
    string AttributeArgs = "",
    string Initializer = "")
{
    /// <summary>The stored attribute name: <c>m_</c> plus the lower-cased property name.</summary>
    public string AttributeName => "m_" + Name.ToLowerInvariant();

    /// <summary>True when the type admits null without a default (<c>T?</c>).</summary>
    public bool IsNullable => Type.EndsWith("?", StringComparison.Ordinal);
}

/// <summary>
/// A compiled entity and projection pair together with the helpers that read items through both.
/// </summary>
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2072:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
internal sealed class CompiledSample
{
    public required Assembly Assembly { get; init; }
    public required Type EntityType { get; init; }
    public required Type ProjectionType { get; init; }
    public required IReadOnlyList<Diagnostic> EmitDiagnostics { get; init; }
    public required IReadOnlyList<Diagnostic> GeneratorDiagnostics { get; init; }

    /// <summary>Creates the sample entity (<c>Sample.Create()</c> of the compiled source).</summary>
    public object CreateEntity(string factory = "Create") =>
        Assembly.GetType(EntityType.Namespace + ".Sample", throwOnError: true)!
            .GetMethod(factory, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

    /// <summary>Serializes an entity through the generated <c>ToDynamoDb</c>.</summary>
    public Dictionary<string, AttributeValue> ToItem(object entity, FluentDynamoDbOptions? options = null)
    {
        var method = EntityType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2)
            .MakeGenericMethod(EntityType);
        return (Dictionary<string, AttributeValue>)Invoke(method, entity, options)!;
    }

    /// <summary>Reads an item through the generated entity mapper.</summary>
    public object ReadEntity(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null) =>
        ReadWith(EntityType, item, options);

    /// <summary>Reads an item through the generated projection mapper.</summary>
    public object ReadProjection(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null) =>
        ReadWith(ProjectionType, item, options);

    private static object ReadWith(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return Invoke(method, item, options)!;
    }

    private static object? Invoke(MethodInfo method, object? first, FluentDynamoDbOptions? options)
    {
        try
        {
            return method.Invoke(null, new[] { first, options });
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    /// <summary>Names of the public instance properties declared on the projection.</summary>
    public IEnumerable<string> ProjectionPropertyNames() =>
        ProjectionType.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal);

    /// <summary>The generated static <c>ProjectionExpression</c> of the projection.</summary>
    public string ProjectionExpression =>
        (string)ProjectionType.GetProperty("ProjectionExpression", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
}

/// <summary>
/// Compiles entity and projection sources through the real generator and compares values.
/// </summary>
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
internal static class ProjectionSharedEmitterTestSupport
{
    public const string EntityNamespaceSuffix = "Entities";
    public const string ProjectionNamespaceSuffix = "Views";
    public const string SharedNamespaceSuffix = "Shared";

    private static int _counter;

    /// <summary>Unique root namespace for one compiled sample.</summary>
    public static string NextNamespace(string prefix) => $"{prefix}{Interlocked.Increment(ref _counter)}";

    /// <summary>
    /// Builds a source with the entity <c>Item</c> (namespace <c>{ns}.Entities</c>), the projection
    /// <c>ItemView</c> (namespace <c>{ns}.Views</c>), shared types (namespace <c>{ns}.Shared</c>) and a
    /// <c>Sample</c> class that creates a full and a sparse entity.
    /// </summary>
    public static string BuildMatrixSource(
        string ns,
        IReadOnlyList<MatrixProperty> properties,
        string sharedTypes = "",
        string entityTypes = "",
        string globalTypes = "",
        string entityExtraAttributes = "")
    {
        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine(globalTypes);
        sb.AppendLine($"namespace {ns}.{SharedNamespaceSuffix}");
        sb.AppendLine("{");
        sb.AppendLine("    public enum Color { Red = 1, Green = 2, Blue = 3 }");
        sb.AppendLine(sharedTypes);
        sb.AppendLine("}");
        sb.AppendLine($"namespace {ns}.{EntityNamespaceSuffix}");
        sb.AppendLine("{");
        sb.AppendLine($"    using {ns}.{SharedNamespaceSuffix};");
        sb.AppendLine(entityTypes);
        sb.AppendLine($"    [DynamoDbTable(\"matrix\")]{entityExtraAttributes}");
        sb.AppendLine("    public partial class Item");
        sb.AppendLine("    {");
        sb.AppendLine("        [PartitionKey]");
        sb.AppendLine("        [DynamoDbAttribute(\"pk\")]");
        sb.AppendLine("        public string Pk { get; set; } = string.Empty;");
        foreach (var p in properties)
        {
            if (p.Attributes.Length > 0)
                sb.AppendLine($"        {p.Attributes}");
            sb.AppendLine($"        [DynamoDbAttribute(\"{p.AttributeName}\"{p.AttributeArgs})]");
            sb.AppendLine($"        public {p.Type} {p.Name} {{ get; set; }}{p.Initializer}");
        }
        sb.AppendLine("    }");
        sb.AppendLine("    public static class Sample");
        sb.AppendLine("    {");
        sb.AppendLine("        public static Item Create() => new Item");
        sb.AppendLine("        {");
        sb.AppendLine("            Pk = \"p1\",");
        foreach (var p in properties)
            sb.AppendLine($"            {p.Name} = {p.Value},");
        sb.AppendLine("        };");
        sb.AppendLine("        public static Item CreateSparse() => new Item");
        sb.AppendLine("        {");
        sb.AppendLine("            Pk = \"p1\",");
        foreach (var p in properties.Where(p => !p.IsNullable))
            sb.AppendLine($"            {p.Name} = {p.Value},");
        sb.AppendLine("        };");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine($"namespace {ns}.{ProjectionNamespaceSuffix}");
        sb.AppendLine("{");
        sb.AppendLine($"    using {ns}.{SharedNamespaceSuffix};");
        sb.AppendLine($"    using {ns}.{EntityNamespaceSuffix};");
        sb.AppendLine($"    [DynamoDbProjection(typeof({ns}.{EntityNamespaceSuffix}.Item))]");
        sb.AppendLine("    public partial class ItemView");
        sb.AppendLine("    {");
        sb.AppendLine("        [DynamoDbAttribute(\"pk\")]");
        sb.AppendLine("        public string Pk { get; set; } = string.Empty;");
        foreach (var p in properties)
        {
            sb.AppendLine($"        [DynamoDbAttribute(\"{p.AttributeName}\")]");
            sb.AppendLine($"        public {p.Type} {p.Name} {{ get; set; }}{p.Initializer}");
        }
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>
    /// Compiles a source with the real generator and loads the result. Throws when the generated code does
    /// not compile (the message lists the compiler errors).
    /// </summary>
    public static CompiledSample Compile(
        string source,
        string ns,
        bool withSystemTextJson = false,
        bool withS3 = false) =>
        CompileTypes(source, $"{ns}.{EntityNamespaceSuffix}.Item", $"{ns}.{ProjectionNamespaceSuffix}.ItemView", withSystemTextJson, withS3);

    /// <summary>Compiles a source and loads the entity and projection types with the given full names.</summary>
    public static CompiledSample CompileTypes(
        string source,
        string entityTypeName,
        string projectionTypeName,
        bool withSystemTextJson = false,
        bool withS3 = false)
    {
        var references = References(withSystemTextJson, withS3);
        var result = DynamicCompilationHelper.CompileAndLoad(source, references, new DynamoDbSourceGenerator());
        return new CompiledSample
        {
            Assembly = result.Assembly,
            EntityType = result.Assembly.GetType(entityTypeName, throwOnError: true)!,
            ProjectionType = result.Assembly.GetType(projectionTypeName, throwOnError: true)!,
            EmitDiagnostics = result.EmitDiagnostics,
            GeneratorDiagnostics = result.Diagnostics
        };
    }

    /// <summary>
    /// Runs the generator and returns the generated source texts and every diagnostic, without failing on
    /// compile errors (so a test can inspect generated text of code that needs a real optional package).
    /// </summary>
    public static (IReadOnlyList<string> Generated, IReadOnlyList<Diagnostic> Diagnostics) Generate(
        string source,
        bool withSystemTextJson = false,
        bool withS3 = false)
    {
        var compilation = CSharpCompilation.Create(
            $"Gen_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source) },
            References(withSystemTextJson, withS3),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
        var generated = output.SyntaxTrees.Where(t => !compilation.SyntaxTrees.Contains(t)).Select(t => t.ToString()).ToList();
        var diagnostics = generatorDiagnostics.Concat(output.GetDiagnostics()).ToList();
        return (generated, diagnostics);
    }

    private static List<MetadataReference> References(bool withSystemTextJson, bool withS3)
    {
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        if (withSystemTextJson)
            references.Add(CreateMockAssembly("Oproto.FluentDynamoDb.SystemTextJson"));
        if (withS3)
            references.Add(CreateMockAssembly("Oproto.FluentDynamoDb.BlobStorage.S3"));
        return references;
    }

    /// <summary>Creates an empty assembly with the given name, so the generator sees an optional package.</summary>
    public static MetadataReference CreateMockAssembly(string assemblyName)
    {
        var compilation = CSharpCompilation.Create(
            assemblyName,
            new[] { CSharpSyntaxTree.ParseText("// Mock assembly") },
            DynamicCompilationHelper.GetStandardReferences().Take(1),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var ms = new MemoryStream();
        var emitResult = compilation.Emit(ms);
        if (!emitResult.Success)
            throw new InvalidOperationException($"Failed to create mock assembly {assemblyName}");
        ms.Seek(0, SeekOrigin.Begin);
        return MetadataReference.CreateFromStream(ms);
    }

    /// <summary>
    /// A canonical text for a value, so two values compare by content: <see cref="DateTime"/> includes ticks and
    /// kind, sets are sorted, nested generated types are described by their public properties.
    /// </summary>
    public static string Describe(object? value)
    {
        switch (value)
        {
            case null:
                return "null";
            case string s:
                return "\"" + s + "\"";
            case DateTime dt:
                return $"DateTime({dt.Ticks},{dt.Kind})";
            case DateTimeOffset dto:
                return $"DateTimeOffset({dto.UtcTicks},{dto.Offset.Ticks})";
            case DateOnly date:
                return $"DateOnly({date.DayNumber})";
            case TimeOnly time:
                return $"TimeOnly({time.Ticks})";
            case byte[] bytes:
                return "bytes(" + Convert.ToHexString(bytes) + ")";
            case IDictionary dictionary:
            {
                var entries = new List<string>();
                foreach (DictionaryEntry entry in dictionary)
                    entries.Add($"{Describe(entry.Key)}:{Describe(entry.Value)}");
                entries.Sort(StringComparer.Ordinal);
                return "{" + string.Join(",", entries) + "}";
            }
            case IEnumerable enumerable:
            {
                var items = new List<string>();
                foreach (var item in enumerable)
                    items.Add(Describe(item));
                var isSet = value.GetType().IsGenericType && value.GetType().GetGenericTypeDefinition() == typeof(HashSet<>);
                if (isSet)
                    items.Sort(StringComparer.Ordinal);
                return "[" + string.Join(",", items) + "]";
            }
            case Enum e:
                return $"{e.GetType().Name}.{e}";
            case AttributeValue av:
                return $"AttributeValue(S={av.S},N={av.N},BOOL={(av.IsBOOLSet ? av.BOOL.ToString() : null)},NULL={av.NULL})";
            case IFormattable f:
                return f.ToString(null, CultureInfo.InvariantCulture);
        }

        var type = value.GetType();
        if (type.IsValueType && type.Namespace == "System")
            return value.ToString() ?? string.Empty;
        if (type.Assembly.IsDynamic || type.Assembly.GetName().Name!.StartsWith("TestAssembly_", StringComparison.Ordinal))
        {
            var props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => $"{p.Name}={Describe(p.GetValue(value))}");
            return type.Name + "{" + string.Join(",", props) + "}";
        }
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>Reads a public instance property by reflection.</summary>
    public static object? Get(object instance, string propertyName) =>
        instance.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)!.GetValue(instance);

    /// <summary>
    /// The attribute names that the generated mapper text reads from the item: every
    /// <c>TryGetValue("x"</c>, <c>ContainsKey("x")</c> and <c>item["x"]</c> key.
    /// </summary>
    public static IReadOnlySet<string> AttributeNamesReadBy(string generatedMapperText)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(generatedMapperText, "TryGetValue\\(\"(?<n>[^\"]+)\""))
            names.Add(m.Groups["n"].Value);
        foreach (Match m in Regex.Matches(generatedMapperText, "ContainsKey\\(\"(?<n>[^\"]+)\"\\)"))
            names.Add(m.Groups["n"].Value);
        foreach (Match m in Regex.Matches(generatedMapperText, "item\\[\"(?<n>[^\"]+)\"\\]"))
            names.Add(m.Groups["n"].Value);
        return names;
    }

    /// <summary>The comma-separated attribute names of a projection expression, as a set.</summary>
    public static IReadOnlySet<string> ExpressionNames(string projectionExpression) =>
        projectionExpression.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToHashSet(StringComparer.Ordinal);
}
