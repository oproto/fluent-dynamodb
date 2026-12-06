using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// Issue #344, the sweep of the paths that are not the parse of a decrypted or stored scalar: the reference key of a
/// <c>[Sensitive]</c> blob (eager and lazy load), the write of a <c>[Sensitive]</c> JSON property, the key text of a
/// <c>[Sensitive]</c> key (extraction, constant key, related sort key), and the item that a failed composite assembly
/// carries. Every entity is compiled through the real generator and run. The assertion walks the exception chain and the
/// log calls: no string may hold the marker.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class SensitiveSweepRedactionTests
{
    private const string Secret = "SECRET-12/28/1990-9f3";
    private static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990", "9f3" };
    private static string Source(string ns) => $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace {ns}
{{
    public class Payload {{ public string Text {{ get; set; }} = """"; }}

    [DynamoDbTable(""eager"")]
    public partial class EagerBlob
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [Sensitive][BlobStorage][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
    }}

    [DynamoDbTable(""lazy"")]
    public partial class LazyBlob
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [Sensitive][BlobStorage(LazyLoad = true)][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
    }}

    [DynamoDbTable(""json"")]
    public partial class JsonDoc
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [Sensitive][JsonBlob][DynamoDbAttribute(""doc"")] public Payload Doc {{ get; set; }} = new Payload();
        [Sensitive][JsonBlob][DynamoDbAttribute(""docn"")] public Payload? DocN {{ get; set; }}
    }}

    [DynamoDbTable(""keyed1"")]
    public partial class SensitiveComputedKey
    {{
        [PartitionKey][Sensitive][DynamoDbAttribute(""pk"")][Computed(""Year"", ""Month"", Separator = ""#"")] public string Pk {{ get; set; }} = """";
        [Extracted(""Pk"", 0)] public int Year {{ get; set; }}
        [Extracted(""Pk"", 1)] public int Month {{ get; set; }}
    }}

    [DynamoDbTable(""keyed2"")]
    public partial class SensitiveKeyComponent
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")][Computed(""Year"", ""Month"", Separator = ""#"")] public string Pk {{ get; set; }} = """";
        [Sensitive][Extracted(""Pk"", 0)] public int Year {{ get; set; }}
        [Extracted(""Pk"", 1)] public int Month {{ get; set; }}
    }}

    [DynamoDbTable(""const"")]
    public partial class SensitiveConstantKey
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][Sensitive][DynamoDbAttribute(""sk"")] public string Sk => ""PROFILE"";
    }}

    [DynamoDbTable(""comp"", IsDefault = true)]
    public partial class FailingOrder
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [RelatedEntity(""LINE#*"", EntityType = typeof(OrderLine))]
        public List<OrderLine> Lines {{ get => new List<OrderLine>(); set => throw new InvalidOperationException(""a setter of the caller failed""); }}
    }}

    [DynamoDbTable(""comp"")]
    public partial class OrderLine
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [Sensitive][DynamoDbAttribute(""ssn"")] public string Ssn {{ get; set; }} = """";
        [Sensitive][DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}

    [DynamoDbTable(""comp2"", IsDefault = true)]
    public partial class LoggedOrder
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][Sensitive][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [RelatedEntity(""LINE#*"", EntityType = typeof(LoggedLine))]
        public List<LoggedLine> Lines {{ get; set; }} = new List<LoggedLine>();
    }}

    [DynamoDbTable(""comp2"")]
    public partial class LoggedLine
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [Sensitive][DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}
}}";
    private static readonly Lazy<(System.Reflection.Assembly Assembly, string Ns)> Shared = new(() =>
    {
        var ns = NextNamespace("Sweep");
        var sample = CompileTypes(Source(ns), $"{ns}.EagerBlob", $"{ns}.EagerBlob", withSystemTextJson: true, withS3: true);
        return (sample.Assembly, ns);
    });
    private static Type TypeOf(string name) => Shared.Value.Assembly.GetType($"{Shared.Value.Ns}.{name}", throwOnError: true)!;
    // Proves: the reference key of a [Sensitive] blob (the stored value of the property) is in no exception and no log call
    // when the load fails at read time.
    [Fact]
    public async Task ASensitiveBlobThatFailsToLoad_DoesNotShowTheReferenceKey()
    {
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithBlobStorage(new ThrowingProvider()).WithLogger(logger);
        var item = BlobItem();
        var caught = await CatchAsync(() => FromDynamoDbAsync(TypeOf("EagerBlob"), item, options));
        AssertNoMarker(caught, logger);
        BlobStorageExceptionsOf(caught).Should().OnlyContain(e => e.ReferenceKey == null);
        caught.Message.Should().Contain("'Body'");
    }
    // Proves: the same for the lazy load, where the failure happens in BlobData.LoadAsync, after the mapper has returned.
    [Fact]
    public async Task ASensitiveBlobThatFailsToLoadLazily_DoesNotShowTheReferenceKey()
    {
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithBlobStorage(new ThrowingProvider()).WithLogger(logger);
        var entity = await FromDynamoDbAsync(TypeOf("LazyBlob"), BlobItem(), options);
        var body = TypeOf("LazyBlob").GetProperty("Body")!.GetValue(entity)!;
        var load = (Task)body.GetType().GetMethod("LoadAsync")!.Invoke(body, new object[] { CancellationToken.None })!;
        var caught = await CatchAsync(() => load);
        AssertNoMarker(caught, logger);
        BlobStorageExceptionsOf(caught).Should().OnlyContain(e => e.ReferenceKey == null);
    }
    // Proves: a serializer that quotes the value on the WRITE of a [Sensitive] JSON property puts it neither in the log nor in
    // the exception chain, for the non-nullable and the nullable property.
    [Theory]
    [InlineData("Doc", 1)]
    [InlineData("DocN", 2)]
    public void ASensitiveJsonPropertyThatFailsToSerialize_DoesNotShowTheValue(string property, int failingCall)
    {
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithJsonSerializer(new QuotingWriteSerializer(failingCall)).WithLogger(logger);
        var type = TypeOf("JsonDoc");
        var entity = Activator.CreateInstance(type)!;
        type.GetProperty("Pk")!.SetValue(entity, "p1");
        var payload = Activator.CreateInstance(TypeOf("Payload"))!;
        type.GetProperty("DocN")!.SetValue(entity, payload);
        var caught = Catch(() => ToDynamoDb(type, entity, options));
        AssertNoMarker(caught, logger);
        caught.Message.Should().Contain($"'{property}'");
    }
    // Proves: the extraction of the components of a [Sensitive] computed key (the helper of the Keys class) does not quote the text.
    [Theory]
    [InlineData("SensitiveComputedKey")]
    [InlineData("SensitiveKeyComponent")]
    public void ExtractingAComponentOfASensitiveKey_DoesNotShowTheText(string entity)
    {
        var keys = TypeOf(entity).GetNestedType("Keys", BindingFlags.Public | BindingFlags.Static)!;
        var extract = keys.GetMethod("ExtractPkComponents", BindingFlags.Public | BindingFlags.Static)!;
        var caught = Catch(() => Invoke(extract, $"{Secret}#5"));
        AssertNoMarker(caught, new TestLogger());
    }
    // Proves: the mapper that fills an [Extracted] property of a [Sensitive] key does not quote the text either.
    [Theory]
    [InlineData("SensitiveComputedKey")]
    [InlineData("SensitiveKeyComponent")]
    public void ReadingAnExtractedComponentOfASensitiveKey_DoesNotShowTheText(string entity)
    {
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = $"{Secret}#5" } };
        var caught = Catch(() => FromDynamoDb(TypeOf(entity), item, options));
        AssertNoMarker(caught, logger);
    }
    // Proves: the warning of a constant key whose stored value differs does not write the stored value of a [Sensitive] key.
    [Fact]
    public void AConstantSensitiveKeyThatDiffers_IsNotLoggedWithItsStoredValue()
    {
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["sk"] = new AttributeValue { S = Secret },
        };
        FromDynamoDb(TypeOf("SensitiveConstantKey"), item, options);
        logger.LogEntries.Should().Contain(e => e.EventId == Oproto.FluentDynamoDb.Logging.LogEventIds.ConstantKeyValidationMismatch);
        AssertNoMarker(null, logger);
    }
    // Proves: the warning of a related child that fails to map does not write the sort key when the sort key is [Sensitive].
    [Fact]
    public void ARelatedChildThatFails_IsNotLoggedWithASensitiveSortKey()
    {
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var items = new List<Dictionary<string, AttributeValue>>
        {
            new() { ["pk"] = new AttributeValue { S = "o1" }, ["sk"] = new AttributeValue { S = "ORDER" } },
            new() { ["pk"] = new AttributeValue { S = "o1" }, ["sk"] = new AttributeValue { S = $"LINE#{Secret}" }, ["qty"] = new AttributeValue { N = "not-a-number" } },
        };
        var type = TypeOf("LoggedOrder");
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(IList<Dictionary<string, AttributeValue>>))
            .MakeGenericMethod(type);
        Invoke(method, items, options);
        logger.LogEntries.Should().Contain(e => e.Message.Contains("related entity"), "the failed child is logged");
        AssertNoMarker(null, logger);
    }
    // Proves: when a composite entity fails to assemble after a related child item came first, the item that the exception
    // carries (and ToString() writes as JSON) holds no value of the child, whose sensitive attributes the parent does not know.
    [Fact]
    public void ACompositeThatFailsToAssemble_DoesNotCarryTheSensitiveAttributesOfAChildItem()
    {
        var items = new List<Dictionary<string, AttributeValue>>
        {
            new()
            {
                ["pk"] = new AttributeValue { S = "o1" },
                ["sk"] = new AttributeValue { S = "LINE#1" },
                ["ssn"] = new AttributeValue { S = Secret },
                ["qty"] = new AttributeValue { N = "3" },
            },
            new() { ["pk"] = new AttributeValue { S = "o1" }, ["sk"] = new AttributeValue { S = "ORDER" } },
        };
        var type = TypeOf("FailingOrder");
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(IList<Dictionary<string, AttributeValue>>))
            .MakeGenericMethod(type);
        var caught = Catch(() => Invoke(method, items, null));
        caught.Should().BeOfType<DynamoDbMappingException>();
        ((DynamoDbMappingException)caught).DynamoDbItem.Should().ContainKey("pk", "the key attributes stay for diagnosis");
        AssertNoMarker(caught, new TestLogger());
    }
    // Every string that the exception chain and the log calls can hold must be free of the marker.
    private static void AssertNoMarker(Exception? caught, TestLogger logger)
    {
        var strings = new List<(string Where, string Text)>();
        if (caught != null)
        {
            strings.AddRange(ChainStrings(caught));
        }
        foreach (var entry in logger.LogEntries)
        {
            strings.Add(($"log message {entry.EventId}", entry.Message));
            foreach (var arg in entry.Args ?? Array.Empty<object>())
            {
                strings.Add(($"log arg {entry.EventId}", arg?.ToString() ?? string.Empty));
            }
            if (entry.Exception != null)
            {
                strings.AddRange(ChainStrings(entry.Exception).Select(s => ($"log exception {entry.EventId}: {s.Where}", s.Text)));
            }
        }
        var leaks = strings
            .Where(s => Markers.Any(m => s.Text.Contains(m, StringComparison.OrdinalIgnoreCase)))
            .Select(s => $"{s.Where}: {s.Text}")
            .ToList();
        leaks.Should().BeEmpty("no string of the exception chain or of a log call may hold the value");
    }
    private static IEnumerable<(string Where, string Text)> ChainStrings(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(string Path, Exception Ex)>();
        pending.Push((root.GetType().Name, root));
        while (pending.Count > 0)
        {
            var (path, ex) = pending.Pop();
            if (!seen.Add(ex)) continue;
            yield return ($"{path}.Message", ex.Message);
            yield return ($"{path}.ToString()", ex.ToString());
            foreach (System.Collections.DictionaryEntry entry in ex.Data)
            {
                yield return ($"{path}.Data[{entry.Key}]", $"{entry.Key}={entry.Value}");
            }
            if (ex is BlobStorageException blob && blob.ReferenceKey != null)
            {
                yield return ($"{path}.ReferenceKey", blob.ReferenceKey);
            }
            if (ex is DynamoDbMappingException mapping)
            {
                foreach (var kvp in mapping.Context)
                {
                    yield return ($"{path}.Context[{kvp.Key}]", $"{kvp.Key}={kvp.Value}");
                }
                foreach (var kvp in mapping.DynamoDbItem ?? new Dictionary<string, AttributeValue>())
                {
                    var stored = kvp.Value.B != null
                        ? Encoding.UTF8.GetString(kvp.Value.B.ToArray())
                        : kvp.Value.S ?? kvp.Value.N ?? string.Empty;
                    yield return ($"{path}.DynamoDbItem[{kvp.Key}]", stored);
                }
            }
            if (ex is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    pending.Push(($"{path}.InnerExceptions", inner));
                }
            }
            if (ex.InnerException != null)
            {
                pending.Push(($"{path}.InnerException", ex.InnerException));
            }
        }
    }
    private static IEnumerable<BlobStorageException> BlobStorageExceptionsOf(Exception root)
    {
        for (var ex = root; ex != null; ex = ex.InnerException)
        {
            if (ex is BlobStorageException blob)
            {
                yield return blob;
            }
        }
    }
    private static Dictionary<string, AttributeValue> BlobItem() => new()
    {
        ["pk"] = new AttributeValue { S = "p1" },
        ["body"] = new AttributeValue { S = Secret },
    };
    private static async Task<object> FromDynamoDbAsync(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        var task = (Task)Invoke(method, item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None)!;
        await task.ConfigureAwait(false);
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }
    private static object FromDynamoDb(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return Invoke(method, item, options)!;
    }
    private static object ToDynamoDb(Type type, object entity, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2)
            .MakeGenericMethod(type);
        return Invoke(method, entity, options)!;
    }
    // Invokes a method and rethrows the exception of the generated code, not the reflection wrapper.
    private static object? Invoke(MethodInfo method, params object?[] arguments)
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
    private static Exception Catch(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new Xunit.Sdk.XunitException("The call was expected to throw.");
    }
    private static async Task<Exception> CatchAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new Xunit.Sdk.XunitException("The call was expected to throw.");
    }
    // Succeeds until the call that is meant to fail, which throws an exception that quotes the value, as Newtonsoft.Json does.
    private sealed class QuotingWriteSerializer : IJsonBlobSerializer
    {
        private readonly int _failingCall;
        private int _calls;
        public QuotingWriteSerializer(int failingCall) => _failingCall = failingCall;
        public string Serialize<T>(T value) =>
            ++_calls == _failingCall ? throw new FormatException($"Cannot write the value {Secret}.") : "{}";
        public T? Deserialize<T>(string json) => throw new NotSupportedException();
    }
    // The exception of a provider names the key that it failed to find, as the exception of S3 and of a file system do.
    private sealed class ThrowingProvider : IBlobStorageProvider
    {
        public Task<string> StoreAsync(Stream data, string? suggestedKey = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> StoreAsync(Stream data, BlobStoreOptions options, string? suggestedKey = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Stream> RetrieveAsync(string referenceKey, CancellationToken cancellationToken = default) =>
            throw new IOException($"The blob '{referenceKey}' could not be read.");
        public Task DeleteAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> ExistsAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
