using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using Amazon.Lambda.DynamoDBEvents;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using SdkAttributeValue = Amazon.DynamoDBv2.Model.AttributeValue;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// One entity of a stream conversion test: a table entity with <c>[GenerateStreamConversion]</c>, a string partition
/// key and one probe property <c>V</c> (attribute <c>v</c>).
/// </summary>
/// <param name="Name">A short name for the test output.</param>
/// <param name="Type">The C# type of the probe property.</param>
/// <param name="Value">A C# expression for the value that <c>Create()</c> stores in the probe property.</param>
/// <param name="Attributes">Extra attribute lines in front of the probe property (for example <c>[TimeToLive]</c>).</param>
/// <param name="AttributeArgs">Extra arguments of <c>[DynamoDbAttribute]</c> (for example <c>, Format = "yyyy"</c>).</param>
/// <param name="Initializer">The initializer of the probe property (for example <c> = new();</c>).</param>
/// <param name="ClassAttributes">Extra attribute lines on the class (for example <c>[EnableDynamicFields]</c>).</param>
internal sealed record StreamCase(
    string Name,
    string Type,
    string Value,
    string Attributes = "",
    string AttributeArgs = "",
    string Initializer = "",
    string ClassAttributes = "")
{
    public override string ToString() => Name;
}

/// <summary>
/// Compiles entities with <c>[GenerateStreamConversion]</c> through the real source generator and exposes the compile
/// diagnostics per generated file, so that one entity that does not compile fails only its own test.
/// </summary>
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
internal sealed class StreamCompilation
{
    public const string UlidAndColor =
        "namespace System { public readonly struct Ulid : IEquatable<Ulid> { private readonly string _v; "
        + "private Ulid(string v) { _v = v; } public static Ulid Parse(string s) => new Ulid(s); "
        + "public override string ToString() => _v; public bool Equals(Ulid o) => _v == o._v; "
        + "public override bool Equals(object? o) => o is Ulid u && Equals(u); "
        + "public override int GetHashCode() => _v?.GetHashCode() ?? 0; } }\n";

    private StreamCompilation(
        IReadOnlyList<Diagnostic> generatorDiagnostics,
        IReadOnlyList<Diagnostic> compileErrors,
        IReadOnlyDictionary<string, string> generatedSources,
        Assembly? assembly)
    {
        GeneratorDiagnostics = generatorDiagnostics;
        CompileErrors = compileErrors;
        GeneratedSources = generatedSources;
        Assembly = assembly;
    }

    /// <summary>The diagnostics that the generator reported.</summary>
    public IReadOnlyList<Diagnostic> GeneratorDiagnostics { get; }

    /// <summary>Every error that the C# compiler reported for the source and the generated files.</summary>
    public IReadOnlyList<Diagnostic> CompileErrors { get; }

    /// <summary>The generated files by hint name.</summary>
    public IReadOnlyDictionary<string, string> GeneratedSources { get; }

    /// <summary>The loaded assembly, or null when the compilation had an error.</summary>
    public Assembly? Assembly { get; }

    /// <summary>The loaded assembly. Throws, with the compile errors, when the compilation did not succeed.</summary>
    public Assembly RequireAssembly() => Assembly ?? throw new InvalidOperationException(
        "The generated code does not compile:\n" + string.Join("\n", CompileErrors.Take(40).Select(d => d.ToString())));

    /// <summary>The compile errors that lie in the files generated for a class.</summary>
    public IEnumerable<Diagnostic> CompileErrorsIn(string className) =>
        CompileErrors.Where(d => d.Location.SourceTree?.FilePath is { } path
            && (path.EndsWith(className + "StreamMapper.g.cs", StringComparison.Ordinal)
                || path.EndsWith(className + ".g.cs", StringComparison.Ordinal)));

    /// <summary>The generator diagnostics of a class that have the given id.</summary>
    public IEnumerable<Diagnostic> DiagnosticsFor(string id, string className) =>
        GeneratorDiagnostics.Where(d => d.Id == id && d.GetMessage().Contains($"'{className}'", StringComparison.Ordinal));

    /// <summary>Compiles a source with the generator and references that include the Lambda events and the Streams package.</summary>
    public static StreamCompilation Compile(string source, params MetadataReference[] extraReferences)
    {
        var references = DynamicCompilationHelper.GetLambdaReferences()
            .Append(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.Streams.Processing.StreamRecordProcessorBuilder)))
            .Concat(extraReferences)
            .ToList();
        var compilation = CSharpCompilation.Create(
            $"StreamCompilation_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
        var generated = driver.GetRunResult().Results[0].GeneratedSources
            .ToDictionary(s => s.HintName, s => s.SourceText.ToString(), StringComparer.Ordinal);
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assembly? assembly = null;
        if (errors.Count == 0)
        {
            using var ms = new MemoryStream();
            var emit = output.Emit(ms);
            if (emit.Success)
            {
                assembly = Assembly.Load(ms.ToArray());
            }
            else
            {
                errors.AddRange(emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
            }
        }

        return new StreamCompilation(generatorDiagnostics, errors, generated, assembly);
    }

    /// <summary>The class name of the entity for a case index.</summary>
    public static string ClassName(int index) => "S" + index.ToString("D4", CultureInfo.InvariantCulture);

    /// <summary>Builds one source with one entity per case.</summary>
    public static string BuildSource(string ns, IReadOnlyList<StreamCase> cases, string extraTypes = "")
    {
        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Providers.BlobStorage;");
        sb.AppendLine(UlidAndColor);
        sb.AppendLine($"namespace {ns}");
        sb.AppendLine("{");
        sb.AppendLine("    public enum Color { Red, Blue }");
        sb.AppendLine("    [DynamoDbEntity] public partial class Address { [DynamoDbAttribute(\"street\")] public string Street { get; set; } = \"\"; }");
        sb.AppendLine(extraTypes);
        for (var i = 0; i < cases.Count; i++)
        {
            var c = cases[i];
            var cls = ClassName(i);
            sb.AppendLine($"    [DynamoDbTable(\"{cls.ToLowerInvariant()}\")]");
            sb.AppendLine("    [GenerateStreamConversion]");
            if (c.ClassAttributes.Length > 0)
            {
                sb.AppendLine("    " + c.ClassAttributes);
            }

            sb.AppendLine($"    public partial class {cls}");
            sb.AppendLine("    {");
            sb.AppendLine("        [PartitionKey][DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = \"p\";");
            sb.AppendLine($"        {c.Attributes}[DynamoDbAttribute(\"v\"{c.AttributeArgs})] public {c.Type} V {{ get; set; }}{(c.Initializer.Length > 0 ? c.Initializer : "")}");
            sb.AppendLine($"        public static {cls} Create() => new {cls} {{ Pk = \"p\", V = {c.Value} }};");
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        return sb.ToString();
    }
}

/// <summary>Reflection helpers that run the generated entity mapper and stream mapper.</summary>
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
internal static class StreamTestRunner
{
    public static readonly string[] Cultures = { "en-US", "de-DE", "sv-SE" };

    public static Type TypeOf(Assembly assembly, string ns, string cls) => assembly.GetType($"{ns}.{cls}", throwOnError: true)!;

    public static object Create(Type type) =>
        type.GetMethod("Create", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;

    public static object? Get(object instance, string name) => instance.GetType().GetProperty(name)!.GetValue(instance);

    /// <summary>The item that the generated entity mapper writes for an entity.</summary>
    public static Dictionary<string, SdkAttributeValue> ToItem(Type type, object entity)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2)
            .MakeGenericMethod(type);
        return (Dictionary<string, SdkAttributeValue>)Invoke(method, entity, null)!;
    }

    /// <summary>Reads an item through the generated entity mapper.</summary>
    public static object ReadEntity(Type type, Dictionary<string, SdkAttributeValue> item)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, SdkAttributeValue>))
            .MakeGenericMethod(type);
        return Invoke(method, item, null)!;
    }

    /// <summary>Reads an image through the generated <c>FromDynamoDbStream</c>.</summary>
    public static object? ReadStream(Type type, Dictionary<string, DynamoDBEvent.AttributeValue>? image)
    {
        var method = type.GetMethod("FromDynamoDbStream", BindingFlags.Public | BindingFlags.Static,
            new[] { typeof(Dictionary<string, DynamoDBEvent.AttributeValue>) })
            ?? throw new InvalidOperationException($"{type.Name} has no FromDynamoDbStream(Dictionary<string, DynamoDBEvent.AttributeValue>)");
        return Invoke(method, new object?[] { image });
    }

    public static object? Invoke(MethodInfo method, params object?[] arguments)
    {
        try
        {
            return method.Invoke(null, arguments);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    public static T AwaitResult<T>(object? task)
    {
        ((Task)task!).GetAwaiter().GetResult();
        return (T)task!.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    public static void WithCulture(string name, Action action)
    {
        var original = CultureInfo.CurrentCulture;
        var originalUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            CultureInfo.CurrentUICulture = new CultureInfo(name);
            CultureInfo.CurrentCulture.Name.Should().Be(name, "the culture must exist on this machine for the test to prove anything");
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }

    /// <summary>Converts an item of the SDK to the image type of a Lambda stream record.</summary>
    public static Dictionary<string, DynamoDBEvent.AttributeValue> ToLambdaImage(Dictionary<string, SdkAttributeValue> item) =>
        item.ToDictionary(kvp => kvp.Key, kvp => ToLambda(kvp.Value));

    public static DynamoDBEvent.AttributeValue ToLambda(SdkAttributeValue a)
    {
        var result = new DynamoDBEvent.AttributeValue();
        if (a.S != null) result.S = a.S;
        if (a.N != null) result.N = a.N;
        if (a.B != null) result.B = new MemoryStream(a.B.ToArray());
        if (a.IsBOOLSet) result.BOOL = a.BOOL;
        if (a.NULL == true) result.NULL = true;
        if (a.IsSSSet) result.SS = a.SS.ToList();
        if (a.IsNSSet) result.NS = a.NS.ToList();
        if (a.IsBSSet) result.BS = a.BS.Select(b => new MemoryStream(b.ToArray())).ToList();
        if (a.IsLSet) result.L = a.L.Select(ToLambda).ToList();
        if (a.IsMSet) result.M = a.M.ToDictionary(kvp => kvp.Key, kvp => ToLambda(kvp.Value));
        return result;
    }

    /// <summary>A text for a value that compares scalars, byte arrays, lists and sets by content.</summary>
    public static string Describe(object? value)
    {
        switch (value)
        {
            case null:
                return "null";
            case string s:
                return "\"" + s + "\"";
            case byte[] bytes:
                return "bytes:" + Convert.ToHexString(bytes);
            case DateTime dt:
                return $"DateTime:{dt.Ticks}:{dt.Kind}";
            case DateTimeOffset dto:
                return $"DateTimeOffset:{dto.Ticks}:{dto.Offset}";
            case System.Collections.IEnumerable items:
            {
                var parts = items.Cast<object?>().Select(Describe).ToList();
                var isSet = value.GetType().IsGenericType && value.GetType().GetGenericTypeDefinition() == typeof(HashSet<>);
                if (isSet)
                {
                    parts.Sort(StringComparer.Ordinal);
                }

                return (isSet ? "set[" : "list[") + string.Join(",", parts) + "]";
            }
            case decimal d:
                // 1234.5m and 1234.50m are the same value
                return "Decimal:" + (d / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);
            case IFormattable formattable:
                return value.GetType().Name + ":" + formattable.ToString(null, CultureInfo.InvariantCulture);
            default:
                return value.GetType().Name + ":" + value;
        }
    }
}
