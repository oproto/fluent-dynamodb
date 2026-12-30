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
/// GitHub issue #349, paths 2 and 3, and the audit of the collection read: the write of a <c>[Sensitive]</c> blob (the reference
/// key is the stored value of the property, and a serializer or a provider can quote the key and the content), the sort key
/// of a related child item whose own sort key is <c>[Sensitive]</c> while the parent's is not, and the warning of a
/// collection element of a <c>[Sensitive]</c> collection. Every entity is compiled through the real generator and run. The
/// assertion walks the exception chain and the log calls: no string may hold the marker. The text pins at the end check the
/// generated code of the post-decrypt paths without running it.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class EncryptionFailurePathSweepTests
{
    private const string Secret = "SECRET-12/28/1990-9f3";
    private static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990", "9f3" };
    private static readonly string[] Cultures = { "en-US", "de-DE" };
    public static IEnumerable<object[]> CultureCases() => Cultures.Select(c => new object[] { c });
    private static string Source(string ns) => $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace {ns}
{{
    public class Payload {{ public string Text {{ get; set; }} = """"; }}
    [DynamoDbTable(""bw1"")]
    public partial class SensitiveBlobWrite
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [Sensitive][BlobStorage][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
    }}
    [DynamoDbTable(""bw2"")]
    public partial class BlobUnderSensitiveKey
    {{
        [PartitionKey][Sensitive][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [BlobStorage][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
    }}
    [DynamoDbTable(""bw3"")]
    public partial class PlainBlobWrite
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [BlobStorage][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
    }}
    [DynamoDbTable(""bw4"")]
    public partial class BlobUnderComputedKey
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")][Computed(""USER#{{UserCode}}"")] public string Pk {{ get; set; }} = """";
        [Extracted(""Pk"", 0)][Sensitive] public string UserCode {{ get; set; }} = """";
        [BlobStorage][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body {{ get; set; }}
    }}
    [DynamoDbTable(""rel4"", IsDefault = true)]
    public partial class CompOrder
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [RelatedEntity(""LINE#*"", EntityType = typeof(CompLine))]
        public List<CompLine> Lines {{ get; set; }} = new List<CompLine>();
    }}
    [DynamoDbTable(""rel4"")]
    public partial class CompLine
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")][Computed(""LINE#{{Code}}"")] public string Sk {{ get; set; }} = """";
        [Extracted(""Sk"", 0)][Sensitive] public string Code {{ get; set; }} = """";
        [DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}
    [DynamoDbTable(""rel5"", IsDefault = true)]
    public partial class FailingCompOrder
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [RelatedEntity(""LINE#*"", EntityType = typeof(FailingCompLine))]
        public List<FailingCompLine> Lines {{ get => new List<FailingCompLine>(); set => throw new InvalidOperationException(""a setter of the caller failed""); }}
    }}
    [DynamoDbTable(""rel5"")]
    public partial class FailingCompLine
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")][Computed(""LINE#{{Code}}"")] public string Sk {{ get; set; }} = """";
        [Extracted(""Sk"", 0)][Sensitive] public string Code {{ get; set; }} = """";
        [DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}
    [DynamoDbTable(""rel1"", IsDefault = true)]
    public partial class KeyedOrder
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [RelatedEntity(""LINE#*"", EntityType = typeof(KeyedLine))]
        public List<KeyedLine> Lines {{ get; set; }} = new List<KeyedLine>();
    }}
    [DynamoDbTable(""rel1"")]
    public partial class KeyedLine
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][Sensitive][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}
    [DynamoDbTable(""rel2"", IsDefault = true)]
    public partial class FailingKeyedOrder
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [RelatedEntity(""LINE#*"", EntityType = typeof(FailingKeyedLine))]
        public List<FailingKeyedLine> Lines {{ get => new List<FailingKeyedLine>(); set => throw new InvalidOperationException(""a setter of the caller failed""); }}
    }}
    [DynamoDbTable(""rel2"")]
    public partial class FailingKeyedLine
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][Sensitive][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}
    [DynamoDbTable(""rel3"", IsDefault = true)]
    public partial class DeepOrder
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [RelatedEntity(""INVOICE#*"", EntityType = typeof(DeepInvoice))]
        public List<DeepInvoice> Invoices {{ get => new List<DeepInvoice>(); set => throw new InvalidOperationException(""a setter of the caller failed""); }}
    }}
    [DynamoDbTable(""rel3"")]
    public partial class DeepInvoice
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [RelatedEntity(""INVOICE#*#LINE#*"", EntityType = typeof(DeepLine))]
        public List<DeepLine> Lines {{ get; set; }} = new List<DeepLine>();
    }}
    [DynamoDbTable(""rel3"")]
    public partial class DeepLine
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][Sensitive][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}
    [DynamoDbEntity]
    public partial class Tag
    {{
        [DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}
    [DynamoDbTable(""coll1"", IsDefault = true)]
    public partial class SensitiveTags
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [Sensitive][DynamoDbMap][DynamoDbAttribute(""tags"")] public List<Tag> Tags {{ get; set; }} = new List<Tag>();
        [RelatedEntity(""LINE#*"", EntityType = typeof(TagLine))]
        public List<TagLine> Lines {{ get; set; }} = new List<TagLine>();
    }}
    [DynamoDbTable(""coll1"")]
    public partial class TagLine
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
    }}
}}";
    private static readonly Lazy<(Assembly Assembly, string Ns)> Shared = new(() =>
    {
        var ns = NextNamespace("FailurePath");
        var sample = CompileTypes(Source(ns), $"{ns}.SensitiveBlobWrite", $"{ns}.SensitiveBlobWrite", withSystemTextJson: true, withS3: true);
        return (sample.Assembly, ns);
    });
    private static Type TypeOf(string name) => Shared.Value.Assembly.GetType($"{Shared.Value.Ns}.{name}", throwOnError: true)!;
    // ---- path 2: the write of a blob -------------------------------------------------------------------------------------
    // Proves: a serializer that quotes the value on the write of a [Sensitive] blob puts neither the value nor the suggested
    // key (derived from the partition key) in the exception chain or the log, and BlobStorageException.ReferenceKey is null.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ASensitiveBlobWhoseSerializerQuotesTheValue_ShowsNeitherValueNorKey(string culture)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions()
            .WithLogger(logger)
            .WithBlobStorage(new EchoingProvider(failStore: false))
            .WithJsonSerializer(new QuotingWriteSerializer());
        var caught = await CatchAsync(() => ToDynamoDbAsync(TypeOf("SensitiveBlobWrite"), NewBlobEntity("SensitiveBlobWrite", Secret + "-pk"), options));
        AssertNoMarker(caught, logger);
        BlobStorageExceptionsOf(caught).Should().NotBeEmpty().And.OnlyContain(e => e.ReferenceKey == null);
        caught.Message.Should().Contain("'Body'");
        logger.LogEntries.Should().Contain(e => e.EventId == Oproto.FluentDynamoDb.Logging.LogEventIds.BlobStorageError, "the failure is still logged");
    }
    // Proves: a provider whose exception names the key and the content, for a [Sensitive] blob, shows neither.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ASensitiveBlobWhoseProviderFailsWithTheKey_ShowsNeitherValueNorKey(string culture)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions()
            .WithLogger(logger)
            .WithBlobStorage(new EchoingProvider(failStore: true))
            .WithJsonSerializer(new PassingSerializer());
        var caught = await CatchAsync(() => ToDynamoDbAsync(TypeOf("SensitiveBlobWrite"), NewBlobEntity("SensitiveBlobWrite", "p1"), options));
        AssertNoMarker(caught, logger);
        BlobStorageExceptionsOf(caught).Should().NotBeEmpty().And.OnlyContain(e => e.ReferenceKey == null);
    }
    // Proves: a blob that is not sensitive under a [Sensitive] partition key does not show the suggested key, which is built
    // from the partition key, nor the provider's exception, which names it.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ABlobUnderASensitivePartitionKey_DoesNotShowTheKey(string culture)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions()
            .WithLogger(logger)
            .WithBlobStorage(new EchoingProvider(failStore: true, echoSuggestedKey: true))
            .WithJsonSerializer(new PassingSerializer());
        var caught = await CatchAsync(() => ToDynamoDbAsync(TypeOf("BlobUnderSensitiveKey"), NewBlobEntity("BlobUnderSensitiveKey", Secret), options));
        AssertNoMarker(caught, logger);
        BlobStorageExceptionsOf(caught).Should().NotBeEmpty().And.OnlyContain(e => e.ReferenceKey == null);
    }
    // Proves (regression): a blob that is not sensitive keeps the suggested key in the message, the log and ReferenceKey.
    [Fact]
    public async Task APlainBlob_KeepsTheSuggestedKey()
    {
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions()
            .WithLogger(logger)
            .WithBlobStorage(new EchoingProvider(failStore: true, echoSuggestedKey: true))
            .WithJsonSerializer(new PassingSerializer());
        var caught = await CatchAsync(() => ToDynamoDbAsync(TypeOf("PlainBlobWrite"), NewBlobEntity("PlainBlobWrite", "p1"), options));
        var blob = BlobStorageExceptionsOf(caught).First();
        blob.ReferenceKey.Should().Be("p1/Body");
        blob.Message.Should().Contain("SuggestedKey: p1/Body");
        blob.InnerException!.Message.Should().Contain("p1/Body");
        logger.LogEntries.Single(e => e.EventId == Oproto.FluentDynamoDb.Logging.LogEventIds.BlobStorageError)
            .Args.Should().Contain("p1/Body");
    }
    // ---- path 3: related child sort keys ---------------------------------------------------------------------------------
    // Proves: the warning of a related child that fails to map does not write the child's own [Sensitive] sort key when the
    // parent's sort key is not sensitive (sync and async composite assembly).
    [Theory]
    [InlineData("en-US", false)]
    [InlineData("en-US", true)]
    [InlineData("de-DE", false)]
    [InlineData("de-DE", true)]
    public async Task ARelatedChildWithASensitiveSortKey_IsNotLoggedUnderANonSensitiveParentSortKey(string culture, bool async)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var items = new List<Dictionary<string, AttributeValue>>
        {
            Item("o1", "ORDER"),
            Item("o1", $"LINE#{Secret}", ("qty", new AttributeValue { N = "not-a-number" })),
        };
        await FromItemsAsync(TypeOf("KeyedOrder"), items, options, async);
        logger.LogEntries.Should().Contain(e => e.Message.Contains("related entity"), "the failed child is logged");
        AssertNoMarker(null, logger);
    }
    // Proves: when a composite fails to assemble after a child item with a [Sensitive] sort key came first, the item that the
    // exception carries (and ToString() writes as JSON) does not hold the child's sort key. The key attributes that are not
    // sensitive stay for diagnosis.
    [Theory]
    [InlineData("en-US", false)]
    [InlineData("en-US", true)]
    [InlineData("de-DE", false)]
    [InlineData("de-DE", true)]
    public async Task ACompositeThatFailsToAssembleAfterAChildItemWithASensitiveSortKey_DoesNotCarryTheChildKey(string culture, bool async)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var items = new List<Dictionary<string, AttributeValue>>
        {
            Item("o1", $"LINE#{Secret}", ("qty", new AttributeValue { N = "3" })),
            Item("o1", "ORDER"),
        };
        var caught = await CatchAsync(() => FromItemsAsync(TypeOf("FailingKeyedOrder"), items, options, async));
        var mapping = ChainOf(caught).OfType<DynamoDbMappingException>().First(e => e.DynamoDbItem != null);
        mapping.DynamoDbItem.Should().ContainKey("pk", "the key attributes that are not sensitive stay for diagnosis");
        AssertNoMarker(caught, logger);
    }
    // Proves: when a composite fails to assemble after the item of a grandchild with a [Sensitive] sort key came first, the item
    // that the exception carries does not hold that sort key: the descendants of every level count, not the direct children only.
    [Theory]
    [InlineData("en-US", false)]
    [InlineData("en-US", true)]
    [InlineData("de-DE", false)]
    [InlineData("de-DE", true)]
    public async Task AGrandchildSortKey_IsRedactedTransitively(string culture, bool async)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var items = new List<Dictionary<string, AttributeValue>>
        {
            Item("o1", $"INVOICE#1#LINE#{Secret}", ("qty", new AttributeValue { N = "3" })),
            Item("o1", "ORDER"),
            Item("o1", "INVOICE#1"),
        };
        var caught = await CatchAsync(() => FromItemsAsync(TypeOf("DeepOrder"), items, options, async));
        var mapping = ChainOf(caught).OfType<DynamoDbMappingException>().First(e => e.DynamoDbItem != null);
        mapping.DynamoDbItem.Should().ContainKey("pk", "the key attributes that are not sensitive stay for diagnosis");
        AssertNoMarker(caught, logger);
    }
    // ---- the key text of a computed key with a [Sensitive] component ------------------------------------------------------
    // Proves: a blob under a [Computed] partition key whose [Extracted] component is [Sensitive] shows neither the suggested key,
    // which holds the component, nor the exception of a provider that quotes it; ReferenceKey is null.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task ABlobUnderAComputedKeyWithASensitiveComponent_DoesNotShowTheKey(string culture)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions()
            .WithLogger(logger)
            .WithBlobStorage(new EchoingProvider(failStore: true, echoSuggestedKey: true))
            .WithJsonSerializer(new PassingSerializer());
        var entity = NewBlobEntity("BlobUnderComputedKey", $"USER#{Secret}");
        TypeOf("BlobUnderComputedKey").GetProperty("UserCode")!.SetValue(entity, Secret);
        var caught = await CatchAsync(() => ToDynamoDbAsync(TypeOf("BlobUnderComputedKey"), entity, options));
        AssertNoMarker(caught, logger);
        BlobStorageExceptionsOf(caught).Should().NotBeEmpty().And.OnlyContain(e => e.ReferenceKey == null);
        logger.LogEntries.Should().Contain(e => e.EventId == Oproto.FluentDynamoDb.Logging.LogEventIds.BlobStorageError, "the failure is still logged");
    }
    // Proves: the warning of a related child that fails to map does not write its computed sort key when a component of that
    // key is [Sensitive], although the parent's sort key is plain (sync and async composite assembly).
    [Theory]
    [InlineData("en-US", false)]
    [InlineData("en-US", true)]
    [InlineData("de-DE", false)]
    [InlineData("de-DE", true)]
    public async Task ARelatedChildWithAComputedSortKeyWithASensitiveComponent_IsNotLogged(string culture, bool async)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var items = new List<Dictionary<string, AttributeValue>>
        {
            Item("o1", "ORDER"),
            Item("o1", $"LINE#{Secret}", ("qty", new AttributeValue { N = "not-a-number" })),
        };
        await FromItemsAsync(TypeOf("CompOrder"), items, options, async);
        logger.LogEntries.Should().Contain(e => e.Message.Contains("related entity"), "the failed child is logged");
        AssertNoMarker(null, logger);
    }
    // Proves: when a composite fails to assemble after a child item with a computed sort key with a [Sensitive] component came
    // first, the item that the exception carries does not hold that sort key.
    [Theory]
    [InlineData("en-US", false)]
    [InlineData("en-US", true)]
    [InlineData("de-DE", false)]
    [InlineData("de-DE", true)]
    public async Task ACompositeThatFailsToAssembleAfterAChildItemWithAComputedSensitiveKey_DoesNotCarryTheChildKey(string culture, bool async)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var items = new List<Dictionary<string, AttributeValue>>
        {
            Item("o1", $"LINE#{Secret}", ("qty", new AttributeValue { N = "3" })),
            Item("o1", "ORDER"),
        };
        var caught = await CatchAsync(() => FromItemsAsync(TypeOf("FailingCompOrder"), items, options, async));
        var mapping = ChainOf(caught).OfType<DynamoDbMappingException>().First(e => e.DynamoDbItem != null);
        mapping.DynamoDbItem.Should().ContainKey("pk", "the key attributes that are not sensitive stay for diagnosis");
        AssertNoMarker(caught, logger);
    }
    // ---- path 1 audit: the collection element of a sensitive collection ---------------------------------------------------
    // Proves: a collection element that fails to map fails the composite read, and neither the exception nor a log call writes the
    // value or the message of the element exception when the collection property is [Sensitive], whose contents are its value.
    [Theory]
    [InlineData("en-US", false)]
    [InlineData("en-US", true)]
    [InlineData("de-DE", false)]
    [InlineData("de-DE", true)]
    public async Task ASensitiveCollectionElementThatFailsToMap_FailsTheReadAndIsNotLoggedWithItsMessage(string culture, bool async)
    {
        using var _ = new CultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var element = new AttributeValue
        {
            M = new Dictionary<string, AttributeValue> { ["qty"] = new AttributeValue { N = Secret } },
        };
        var items = new List<Dictionary<string, AttributeValue>>
        {
            Item("o1", "ORDER", ("tags", new AttributeValue { L = new List<AttributeValue> { element } })),
        };
        Exception? caught = null;
        try
        {
            await FromItemsAsync(TypeOf("SensitiveTags"), items, options, async);
        }
        catch (Exception ex)
        {
            caught = ex;
        }
        // The composite read maps the collection property from the primary item exactly as the single-item read does (issue #477):
        // an element that fails to map throws a DynamoDbMappingException that shows the value as [redacted], and the element is not
        // dropped with a warning. Neither the exception chain nor any log call holds the value of the [Sensitive] collection.
        caught.Should().NotBeNull("an element that fails to map fails the read, as in the single-item read");
        ChainOf(caught!).OfType<DynamoDbMappingException>().Should().NotBeEmpty();
        logger.LogEntries
            .Where(e => e.EventId == Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed)
            .Should().BeEmpty("the per-element warning that dropped a failed element no longer exists");
        // The element type is an entity of its own: its mapper logs its own failure (event 9000) according to its own properties,
        // which are not sensitive here. Everything else, the parent's exception and log calls included, must be free of the value.
        AssertNoMarker(caught, logger, e => e.Exception is DynamoDbMappingException { EntityType.Name: "Tag" });
    }

    // ---- generated text pins ---------------------------------------------------------------------------------------------
    private const string PinSource = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace PinNs
{
    public class Payload { public string Text { get; set; } = """"; }
    [DynamoDbTable(""pin"")]
    [GenerateStreamConversion]
    public partial class PinItem
    {
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [Encrypted][DynamoDbAttribute(""enc"")] public string Enc { get; set; } = """";
        [Sensitive][DynamoDbAttribute(""sen"")] public DateOnly Sen { get; set; }
        [Sensitive][BlobStorage][JsonBlob][DynamoDbAttribute(""body"")] public BlobData<Payload>? Body { get; set; }
    }
}";
    // Proves: the decrypt call has no cancellation bypass (the filter that let the message of a cancellation through).
    [Fact]
    public void DecryptCallHasNoCancellationBypass()
    {
        var (generated, _) = Generate(PinSource, withSystemTextJson: true, withS3: true);
        var withDecrypt = generated.Where(g => g.Contains("DecryptAsync")).ToList();
        withDecrypt.Should().NotBeEmpty();
        withDecrypt.Should().OnlyContain(g => g.Contains("DecryptionFailed(\"Enc\""));
        withDecrypt.Should().NotContain(g => g.Contains("is not OperationCanceledException"));
    }
    // Proves: the stream mapper's sanitized conversion catches every exception, including a DynamoDbMappingException.
    [Fact]
    public void StreamSanitizedConversionHasNoDynamoDbMappingExceptionBypass()
    {
        var (generated, _) = Generate(PinSource, withSystemTextJson: true, withS3: true);
        var stream = generated.Single(g => g.Contains("FromDynamoDbStreamAsync"));
        stream.Should().Contain("SanitizeSensitiveFailure(\"Sen\"");
        stream.Should().NotContain("is not DynamoDbMappingException");
    }
    // Proves: the write catch of a sensitive blob has no suggested key in its message and its log call.
    [Fact]
    public void BlobWriteCatchOfASensitiveBlobHasNoKey()
    {
        var (generated, _) = Generate(PinSource, withSystemTextJson: true, withS3: true);
        var entity = generated.Single(g => g.Contains("class PinItem") && g.Contains("blobProvider_Body"));
        var catchStart = entity.IndexOf("LogEventIds.BlobStorageError", StringComparison.Ordinal);
        catchStart.Should().BeGreaterThan(0);
        var block = entity.Substring(catchStart, 900);
        block.Should().Contain("\"[redacted]\"");
        block.Should().NotContain("SuggestedKey");
    }
    // ---- helpers ---------------------------------------------------------------------------------------------------------
    private static Dictionary<string, AttributeValue> Item(string pk, string sk, params (string Name, AttributeValue Value)[] more)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = pk },
            ["sk"] = new AttributeValue { S = sk },
        };
        foreach (var (name, value) in more)
        {
            item[name] = value;
        }
        return item;
    }
    private static object NewBlobEntity(string typeName, string pk)
    {
        var type = TypeOf(typeName);
        var entity = Activator.CreateInstance(type)!;
        type.GetProperty("Pk")!.SetValue(entity, pk);
        var payloadType = TypeOf("Payload");
        var blobType = typeof(BlobData<>).MakeGenericType(payloadType);
        var blob = blobType.GetMethod("Create", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new[] { Activator.CreateInstance(payloadType) })!;
        type.GetProperty("Body")!.SetValue(entity, blob);
        return entity;
    }
    private static async Task<object> ToDynamoDbAsync(Type type, object entity, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDbAsync" && m.IsGenericMethod && m.GetParameters().Length == 5)
            .MakeGenericMethod(type);
        var task = (Task)Invoke(method, entity, options.BlobStorageProvider, null, options, CancellationToken.None)!;
        await task.ConfigureAwait(false);
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }
    private static async Task FromItemsAsync(Type type, List<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions options, bool async)
    {
        if (!async)
        {
            var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                    && m.GetParameters()[0].ParameterType == typeof(IList<Dictionary<string, AttributeValue>>))
                .MakeGenericMethod(type);
            Invoke(method, items, options);
            return;
        }
        var asyncMethod = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(IList<Dictionary<string, AttributeValue>>))
            .MakeGenericMethod(type);
        var task = (Task)Invoke(asyncMethod, items, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None)!;
        await task.ConfigureAwait(false);
    }
    // Every string that the exception chain and the log calls can hold must be free of the marker.
    private static void AssertNoMarker(Exception? caught, TestLogger logger, Func<LogEntry, bool>? skipEntry = null)
    {
        var strings = new List<(string Where, string Text)>();
        if (caught != null)
        {
            strings.AddRange(ChainStrings(caught));
        }
        foreach (var entry in logger.LogEntries.Where(e => skipEntry == null || !skipEntry(e)))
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
    private static IEnumerable<Exception> ChainOf(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Exception>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var ex = pending.Pop();
            if (!seen.Add(ex)) continue;
            yield return ex;
            if (ex is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions) pending.Push(inner);
            }
            if (ex.InnerException != null) pending.Push(ex.InnerException);
        }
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
            // Source defaults to the name of the assembly that threw, and the generated test assemblies are named with a random
            // GUID, which can hold the fragment "9f3" by chance. A Source that is not an assembly name is still checked.
            if (ex.Source != null && !IsAssemblyName(ex.Source)) yield return ($"{path}.Source", ex.Source);
            if (ex.HelpLink != null) yield return ($"{path}.HelpLink", ex.HelpLink);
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
    private static bool IsAssemblyName(string text) =>
        AppDomain.CurrentDomain.GetAssemblies().Any(a => string.Equals(a.GetName().Name, text, StringComparison.Ordinal));
    private static IEnumerable<BlobStorageException> BlobStorageExceptionsOf(Exception root) =>
        ChainOf(root).OfType<BlobStorageException>();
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
    private sealed class CultureScope : IDisposable
    {
        private readonly System.Globalization.CultureInfo _culture = System.Globalization.CultureInfo.CurrentCulture;
        private readonly System.Globalization.CultureInfo _uiCulture = System.Globalization.CultureInfo.CurrentUICulture;
        public CultureScope(string name)
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(name);
            System.Globalization.CultureInfo.CurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = culture;
        }
        public void Dispose()
        {
            System.Globalization.CultureInfo.CurrentCulture = _culture;
            System.Globalization.CultureInfo.CurrentUICulture = _uiCulture;
        }
    }
    // Quotes the value on the write, as Newtonsoft.Json does.
    private sealed class QuotingWriteSerializer : IJsonBlobSerializer
    {
        public string Serialize<T>(T value)
        {
            var failure = new FormatException($"Cannot write the value {Secret}.");
            failure.Data["value"] = Secret;
            throw failure;
        }
        public T? Deserialize<T>(string json) => throw new NotSupportedException();
    }
    private sealed class PassingSerializer : IJsonBlobSerializer
    {
        public string Serialize<T>(T value) => "{}";
        public T? Deserialize<T>(string json) => throw new NotSupportedException();
    }
    // The exception of a provider names the key and the content, as the exception of S3 and of a file system do.
    private sealed class EchoingProvider : IBlobStorageProvider
    {
        private readonly bool _failStore;
        private readonly bool _echoSuggestedKey;
        public EchoingProvider(bool failStore, bool echoSuggestedKey = false)
        {
            _failStore = failStore;
            _echoSuggestedKey = echoSuggestedKey;
        }
        public Task<string> StoreAsync(Stream data, string? suggestedKey = null, CancellationToken cancellationToken = default)
        {
            if (!_failStore)
            {
                return Task.FromResult($"blobs/{Secret}");
            }
            var key = _echoSuggestedKey ? suggestedKey : $"blobs/{Secret}";
            var failure = new InvalidOperationException($"Upload failed. Key: {key}. Content: {(_echoSuggestedKey ? "none" : Secret)}");
            failure.Data["key"] = key;
            throw failure;
        }
        public Task<string> StoreAsync(Stream data, BlobStoreOptions options, string? suggestedKey = null, CancellationToken cancellationToken = default) =>
            StoreAsync(data, suggestedKey, cancellationToken);
        public Task<Stream> RetrieveAsync(string referenceKey, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> ExistsAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
