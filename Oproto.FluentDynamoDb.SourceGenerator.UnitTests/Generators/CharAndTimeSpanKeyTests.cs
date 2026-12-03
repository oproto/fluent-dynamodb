using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// <c>char</c> and <c>TimeSpan</c> in keys, key builders, key extraction, indexes, keys-only projections and
/// encrypted properties (GitHub issue #285). A <c>TimeSpan</c> component of a key string is its tick count in
/// invariant digits, the same number that an unencrypted <c>TimeSpan</c> property stores as <c>N</c>.
/// </summary>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2077:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2080:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class CharAndTimeSpanKeyTests
{
    private const string ComputedKeySource = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {0}
{{
    [DynamoDbTable(""slots"")]
    public partial class Slot
    {{
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        [Computed(""Duration"", ""Marker"", Separator = ""#"")]
        public string Pk {{ get; set; }} = string.Empty;

        [Extracted(""Pk"", 0)] public TimeSpan Duration {{ get; set; }}
        [Extracted(""Pk"", 1)] public char Marker {{ get; set; }}

        [SortKey]
        [DynamoDbAttribute(""sk"")]
        [Computed(""DUR#{{Window}}#M#{{Letter}}"")]
        public string Sk {{ get; set; }} = string.Empty;

        [Extracted(""Sk"", 0)] public TimeSpan Window {{ get; set; }}
        [Extracted(""Sk"", 1)] public char Letter {{ get; set; }}
    }}
}}";

    private static readonly string KeyNamespace = NextNamespace("Ckey");
    private static readonly Lazy<(Assembly Assembly, Type Entity, IReadOnlyList<Diagnostic> Diagnostics)> Keyed = new(() =>
        Load(string.Format(ComputedKeySource, KeyNamespace), $"{KeyNamespace}.Slot"));

    private static (Assembly Assembly, Type Entity, IReadOnlyList<Diagnostic> Diagnostics) Load(string source, string entityName)
    {
        var result = DynamicCompilationHelper.CompileAndLoad(
            source, DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator());
        return (result.Assembly, result.Assembly.GetType(entityName, throwOnError: true)!, result.Diagnostics);
    }

    private static object InvokeStatic(Type type, string method, params object?[] args)
    {
        try
        {
            return type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == method && m.GetParameters().Length == args.Length)
                .Invoke(null, args)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static string Ticks(TimeSpan value) => value.Ticks.ToString(CultureInfo.InvariantCulture);

    public static IEnumerable<object[]> Durations() => new[]
    {
        new object[] { TimeSpan.Zero, 'x' },
        new object[] { TimeSpan.FromTicks(1), 'a' },
        new object[] { new TimeSpan(-3, -4, -5, -6, -789), 'b' },
        new object[] { TimeSpan.MinValue, ' ' },
        new object[] { TimeSpan.MaxValue, 'z' },
    };

    [Fact]
    public void ComputedKeyEntity_CompilesWithoutErrorDiagnostics()
    {
        Keyed.Value.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Durations))]
    public void KeysPk_BuildsTheSeparatorKeyFromTicks_AndExtractReadsItBack(TimeSpan duration, char marker)
    {
        var keys = Keyed.Value.Entity.GetNestedType("Keys")!;

        var pk = (string)InvokeStatic(keys, "Pk", duration, marker);
        var parts = InvokeStatic(keys, "ExtractPkComponents", pk);

        pk.Should().Be($"{Ticks(duration)}#{marker}");
        parts.GetType().GetField("Item1")!.GetValue(parts).Should().Be(duration);
        parts.GetType().GetField("Item2")!.GetValue(parts).Should().Be(marker);
    }

    [Theory]
    [MemberData(nameof(Durations))]
    public void KeysSk_BuildsTheFormatKeyFromTicks_AndExtractReadsItBack(TimeSpan duration, char marker)
    {
        var keys = Keyed.Value.Entity.GetNestedType("Keys")!;

        var sk = (string)InvokeStatic(keys, "Sk", duration, marker);
        var parts = InvokeStatic(keys, "ExtractSkComponents", sk);

        sk.Should().Be($"DUR#{Ticks(duration)}#M#{marker}");
        parts.GetType().GetField("Item1")!.GetValue(parts).Should().Be(duration);
        parts.GetType().GetField("Item2")!.GetValue(parts).Should().Be(marker);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void KeysAndExtract_UnderANonInvariantCulture_UseInvariantDigits(string cultureName)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);
            var keys = Keyed.Value.Entity.GetNestedType("Keys")!;
            var duration = new TimeSpan(-3, -4, -5, -6, -789);

            var pk = (string)InvokeStatic(keys, "Pk", duration, 'q');
            var parts = InvokeStatic(keys, "ExtractPkComponents", pk);

            pk.Should().Be($"{Ticks(duration)}#q");
            parts.GetType().GetField("Item1")!.GetValue(parts).Should().Be(duration);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [MemberData(nameof(Durations))]
    public void ToDynamoDb_WritesTheSameKeyAsTheKeysClass_AndFromDynamoDbPopulatesTheExtractedPartitionKeyParts(TimeSpan duration, char marker)
    {
        var entityType = Keyed.Value.Entity;
        var keys = entityType.GetNestedType("Keys")!;
        var entity = Activator.CreateInstance(entityType)!;
        entityType.GetProperty("Duration")!.SetValue(entity, duration);
        entityType.GetProperty("Marker")!.SetValue(entity, marker);
        entityType.GetProperty("Window")!.SetValue(entity, duration);
        entityType.GetProperty("Letter")!.SetValue(entity, marker);

        var toDynamoDb = entityType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2)
            .MakeGenericMethod(entityType);
        var item = (Dictionary<string, AttributeValue>)toDynamoDb.Invoke(null, new[] { entity, null })!;

        item["pk"].S.Should().Be((string)InvokeStatic(keys, "Pk", duration, marker));
        item["sk"].S.Should().Be((string)InvokeStatic(keys, "Sk", duration, marker),
            "the entity mapper and Keys.Sk must format a TimeSpan component identically");

        var fromDynamoDb = entityType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(entityType);
        var read = fromDynamoDb.Invoke(null, new object?[] { item, null })!;
        entityType.GetProperty("Duration")!.GetValue(read).Should().Be(duration);
        entityType.GetProperty("Marker")!.GetValue(read).Should().Be(marker);
    }

    [Fact]
    public void KeysGenerator_ExtractsDateOnlyAndTimeOnlyComponents()
    {
        // DateOnly and TimeOnly fell through to Enum.Parse in the extraction helper and threw at run time.
        var ns = NextNamespace("Cdate");
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""days"")]
    public partial class Day
    {{
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        [Computed(""On"", ""At"", Separator = ""#"")]
        public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public DateOnly On {{ get; set; }}
        [Extracted(""Pk"", 1)] public TimeOnly At {{ get; set; }}
    }}
}}";
        var (_, entityType, diagnostics) = Load(source, $"{ns}.Day");
        var keys = entityType.GetNestedType("Keys")!;
        var on = new DateOnly(2024, 6, 1);
        var at = new TimeOnly(14, 30, 0);

        var pk = (string)InvokeStatic(keys, "Pk", on, at);
        var parts = InvokeStatic(keys, "ExtractPkComponents", pk);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        parts.GetType().GetField("Item1")!.GetValue(parts).Should().Be(on);
        parts.GetType().GetField("Item2")!.GetValue(parts).Should().Be(at);
    }

    [Fact]
    public void BareTimeSpanPartitionKeyAndCharSortKey_CompileAndDescribeTheirStoredTypes()
    {
        var ns = NextNamespace("Cbare");
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""bare"")]
    public partial class Bare
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public TimeSpan Pk {{ get; set; }}
        [SortKey][DynamoDbAttribute(""sk"")] public char Sk {{ get; set; }}
        [DynamoDbAttribute(""v"")] public string V {{ get; set; }} = string.Empty;
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        var (_, entityType, _) = Load(source, $"{ns}.Bare");
        var metadata = entityType.GetMethod("GetEntityMetadata", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
        metadata.GetType().GetProperty("PartitionKeyAttributeType")!.GetValue(metadata).Should().Be("N");
        metadata.GetType().GetProperty("SortKeyAttributeType")!.GetValue(metadata).Should().Be("S");
        generated.Should().Contain(t => t.Contains("Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)")
            && t.Contains("SetKey"), "the generated table accessor builds the N key from the tick count");
    }

    [Fact]
    public void GsiWithATimeSpanSortKey_DescribesTheIndexKeyAsANumber_AndKeysOnlyProjectionReadsIt()
    {
        var ns = NextNamespace("Cgsi");
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""gsi"")]
    public partial class Run
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""by-length"", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
        [DynamoDbAttribute(""gpk"")] public string Group {{ get; set; }} = string.Empty;
        [GsiSortKey(""by-length"")]
        [DynamoDbAttribute(""len"")] public TimeSpan Length {{ get; set; }}
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        var (assembly, entityType, _) = Load(source, $"{ns}.Run");
        var metadata = entityType.GetMethod("GetEntityMetadata", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
        var indexes = (System.Collections.IEnumerable)metadata.GetType().GetProperty("Indexes")!.GetValue(metadata)!;
        var index = indexes.Cast<object>().Single();
        index.GetType().GetProperty("SortKeyAttributeType")!.GetValue(index).Should().Be("N");

        var keysOnly = assembly.GetTypes().Single(t => t.Name == "ByLengthKeysProjection");
        var fromDynamoDb = keysOnly.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "FromDynamoDb" && !m.IsGenericMethod);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["sk"] = new() { S = "s" },
            ["gpk"] = new() { S = "g" },
            ["len"] = new() { N = Ticks(TimeSpan.FromHours(-5)) },
        };
        var record = fromDynamoDb.Invoke(null, new object?[] { item, null })!;
        keysOnly.GetProperty("Length")!.GetValue(record).Should().Be(TimeSpan.FromHours(-5));
        generated.Should().NotBeEmpty();
    }

    [Fact]
    public void EncryptedTimeSpanAndChar_RoundTripThroughTheFieldEncryptor()
    {
        var ns = NextNamespace("Cenc");
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""enc"")]
    public partial class Secret
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [Encrypted][DynamoDbAttribute(""span"")] public TimeSpan Span {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""spann"")] public TimeSpan? SpanN {{ get; set; }}
        [Encrypted][DynamoDbAttribute(""mark"")] public char Mark {{ get; set; }}
    }}
}}";
        var (_, entityType, diagnostics) = Load(source, $"{ns}.Secret");
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        var span = new TimeSpan(-3, -4, -5, -6, -789);
        var entity = Activator.CreateInstance(entityType)!;
        entityType.GetProperty("Pk")!.SetValue(entity, "p");
        entityType.GetProperty("Span")!.SetValue(entity, span);
        entityType.GetProperty("SpanN")!.SetValue(entity, span);
        entityType.GetProperty("Mark")!.SetValue(entity, 'q');
        var encryptor = new RecordingEncryptor();
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);

        var toDynamoDbAsync = entityType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDbAsync" && m.IsGenericMethod).MakeGenericMethod(entityType);
        var item = AwaitResult<Dictionary<string, AttributeValue>>(toDynamoDbAsync.Invoke(
            null, new object?[] { entity, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None }));

        encryptor.Plaintexts["Span"].Should().Be(Ticks(span));
        encryptor.Plaintexts["SpanN"].Should().Be(Ticks(span));
        encryptor.Plaintexts["Mark"].Should().Be("q");

        var fromDynamoDbAsync = entityType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(entityType);
        var read = AwaitResult<object>(fromDynamoDbAsync.Invoke(
            null, new object?[] { item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None }));
        entityType.GetProperty("Span")!.GetValue(read).Should().Be(span);
        entityType.GetProperty("SpanN")!.GetValue(read).Should().Be(span);
        entityType.GetProperty("Mark")!.GetValue(read).Should().Be('q');
    }

    private static T AwaitResult<T>(object? task)
    {
        var typed = (Task)task!;
        typed.GetAwaiter().GetResult();
        return (T)task!.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    private sealed class RecordingEncryptor : IFieldEncryptor
    {
        public Dictionary<string, string> Plaintexts { get; } = new();

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        {
            Plaintexts[fieldName] = System.Text.Encoding.UTF8.GetString(plaintext);
            return Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());
        }

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
    }
}
