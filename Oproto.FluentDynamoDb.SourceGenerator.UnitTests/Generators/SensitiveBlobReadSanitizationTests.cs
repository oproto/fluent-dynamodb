using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Issue #344 for the JSON blob: a serializer such as Newtonsoft.Json quotes the value in its conversion errors, and the
/// JSON of a <c>[Sensitive]</c> or <c>[Encrypted]</c> blob is the value of the property. The generated entity is compiled
/// through the real generator and read with a serializer that throws such an exception.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class SensitiveBlobReadSanitizationTests
{
    private const string Secret = "SECRET-12/28/1990-9f3";
    private static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990", "9f3" };

    private static string Source(string ns) => $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace {ns}
{{
    public class Payload {{ public string Text {{ get; set; }} = """"; }}
    [DynamoDbTable(""io"")]
    public partial class Item
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [Sensitive][BlobStorage][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
        
    }}
}}";

    private static readonly Lazy<(System.Reflection.Assembly Assembly, string Ns)> Shared = new(() =>
    {
        var ns = NextNamespace("BlobSan");
        var sample = CompileTypes(Source(ns), $"{ns}.Item", $"{ns}.Item", withSystemTextJson: true, withS3: true);
        return (sample.Assembly, ns);
    });

    // [Encrypted] together with [BlobStorage] on one property does not compile (the encrypted read comes first and emits
    // BlobData<T>.Parse), so only the sensitive blob is reachable.
    [Fact]
    public async Task ASerializerThatQuotesTheValue_DoesNotPutItInTheExceptionChain()
    {
        var type = Shared.Value.Assembly.GetType($"{Shared.Value.Ns}.Item", throwOnError: true)!;
        var blobs = new BlobProvider(Encoding.UTF8.GetBytes(Secret));
        var options = new FluentDynamoDbOptions()
            .WithBlobStorage(blobs)
            .WithJsonSerializer(new QuotingSerializer());
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["body"] = new AttributeValue { S = "k-body" },
        };

        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        Exception? caught = null;
        try
        {
            await (Task)method.Invoke(null, new object?[] { item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None })!;
        }
        catch (Exception ex)
        {
            caught = ex;
        }

        caught.Should().NotBeNull("the serializer throws");
        var strings = new List<string>();
        for (var ex = caught; ex != null; ex = ex.InnerException)
        {
            strings.Add(ex.Message);
            strings.Add(ex.ToString());
            strings.AddRange(ex.Data.Values.Cast<object>().Select(v => v.ToString() ?? string.Empty));
        }

        strings.Should().NotContain(s => Markers.Any(m => s.Contains(m, StringComparison.OrdinalIgnoreCase)));
        strings.Should().Contain(s => s.Contains("'Body'"), "the message still names the property");
    }

    private sealed class QuotingSerializer : IJsonBlobSerializer
    {
        public string Serialize<T>(T value) => throw new NotSupportedException();
        public T? Deserialize<T>(string json) => throw new FormatException($"Error converting value \"{json}\" to type 'Payload'.");
    }

    private sealed class BlobProvider : IBlobStorageProvider
    {
        private readonly byte[] _data;
        public BlobProvider(byte[] data) => _data = data;
        public Task<string> StoreAsync(Stream data, string? suggestedKey = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> StoreAsync(Stream data, BlobStoreOptions options, string? suggestedKey = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Stream> RetrieveAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.FromResult<Stream>(new MemoryStream(_data));
        public Task DeleteAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> ExistsAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
