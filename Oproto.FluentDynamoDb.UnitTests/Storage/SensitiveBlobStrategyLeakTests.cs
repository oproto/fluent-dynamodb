using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.UnitTests.TestHelpers.LeakChain;
namespace Oproto.FluentDynamoDb.UnitTests.Storage;
/// <summary>
/// GitHub issue #349, path 2: the blob upload, cleanup and delete paths of the runtime. The reference key of a
/// <c>[Sensitive]</c> blob is its stored value, and the exception of a provider or a serializer can quote the key and the
/// content (S3: <c>Key: {key}</c>, Newtonsoft.Json: <c>Error converting value "..."</c>). None of it may reach an exception
/// message, <c>Data</c>, an inner exception, <c>BlobStorageException.ReferenceKey</c> or a log call. A blob that is not
/// sensitive keeps its key and its messages.
/// </summary>
[Trait("Category", "Unit")]
public class SensitiveBlobStrategyLeakTests
{
    private const string Redacted = "[redacted]";
    private static readonly string SecretKey = $"blobs/{Secret}";
    private static BlobWriteContext WriteContext(bool sensitive, string? existingKey = null, string name = "Body") => new()
    {
        EntityType = "Holder",
        BlobProperties = new List<BlobPropertyContext>
        {
            new()
            {
                PropertyName = name,
                AttributeName = "body",
                Data = new MemoryStream(new byte[] { 1, 2, 3 }),
                ExistingReferenceKey = existingKey,
                IsSensitive = sensitive,
            },
        },
    };
    // ---- BestEffortCleanupStrategy ------------------------------------------------------------------------------------
    // Proves: a failed upload of a sensitive blob puts neither the key nor the provider's message in the exception or the log.
    [Fact]
    public async Task BestEffortCleanupStrategy_UploadFailureOfASensitiveBlob_ShowsNeitherKeyNorProviderMessage()
    {
        var logger = new RecordingLogger();
        var strategy = new BestEffortCleanupStrategy(new KeyEchoingProvider(), logger);
        var act = () => strategy.OnBeforeDynamoDbWriteAsync(WriteContext(sensitive: true, existingKey: SecretKey));
        var caught = (await act.Should().ThrowAsync<BlobStorageException>()).Which;
        AssertNoMarker(caught, logger);
        caught.ReferenceKey.Should().BeNull();
        caught.Message.Should().Contain("'Body'");
        logger.Entries.Should().Contain(e => e.EventId == LogEventIds.BlobUploadFailed, "the failure is still logged");
    }
    // Proves: a blob that is not sensitive keeps its key in the exception and the exception of the provider as inner exception.
    [Fact]
    public async Task BestEffortCleanupStrategy_UploadFailureOfAPlainBlob_IsUnchanged()
    {
        var logger = new RecordingLogger();
        var strategy = new BestEffortCleanupStrategy(new KeyEchoingProvider(), logger);
        var act = () => strategy.OnBeforeDynamoDbWriteAsync(WriteContext(sensitive: false, existingKey: "blobs/visible"));
        var caught = (await act.Should().ThrowAsync<BlobStorageException>()).Which;
        caught.ReferenceKey.Should().Be("blobs/visible");
        caught.InnerException.Should().BeOfType<InvalidOperationException>();
        caught.InnerException!.Message.Should().Contain("blobs/visible");
    }
    // Proves: the debug log of a successful upload of a sensitive blob does not write the key the provider assigned.
    [Fact]
    public async Task BestEffortCleanupStrategy_UploadSuccessLogOfASensitiveBlob_ShowsNoKey()
    {
        var logger = new RecordingLogger();
        var strategy = new BestEffortCleanupStrategy(new KeyEchoingProvider(failStore: false), logger);
        var context = WriteContext(sensitive: true);
        var result = await strategy.OnBeforeDynamoDbWriteAsync(context);
        result.ReferenceKeys["Body"].Should().Be(SecretKey, "the key is data that the item must store");
        AssertNoMarker(null, logger);
        logger.Entries.Single(e => e.EventId == LogEventIds.BlobUploadSuccess).Args.Should().Contain(Redacted);
    }
    // Proves: when a later upload fails, the cleanup of an earlier sensitive upload that fails as well does not write its key
    // or the message of the provider.
    [Fact]
    public async Task BestEffortCleanupStrategy_CleanupOfAnEarlierSensitiveUploadThatFails_ShowsNeitherKeyNorProviderMessage()
    {
        var logger = new RecordingLogger();
        var provider = new KeyEchoingProvider(failStore: false, failDelete: true) { FailStoreOfProperty = "Second" };
        var strategy = new BestEffortCleanupStrategy(provider, logger);
        var context = new BlobWriteContext
        {
            EntityType = "Holder",
            BlobProperties = new List<BlobPropertyContext>
            {
                new() { PropertyName = "First", AttributeName = "first", Data = new MemoryStream(new byte[] { 1 }), IsSensitive = true },
                new() { PropertyName = "Second", AttributeName = "second", Data = new MemoryStream(new byte[] { 2 }), IsSensitive = true, ExistingReferenceKey = "Second" },
            },
        };
        var act = () => strategy.OnBeforeDynamoDbWriteAsync(context);
        var caught = (await act.Should().ThrowAsync<BlobStorageException>()).Which;
        AssertNoMarker(caught, logger);
        caught.ReferenceKey.Should().BeNull();
        logger.Entries.Should().Contain(e => e.EventId == LogEventIds.BlobCleanupFailed, "the failed cleanup is still logged");
    }
    // Proves: the cleanup after a failed DynamoDB write logs no key of a sensitive blob, whether the delete succeeds or fails.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BestEffortCleanupStrategy_WriteFailureCleanupOfASensitiveBlob_ShowsNoKey(bool deleteFails)
    {
        var logger = new RecordingLogger();
        var strategy = new BestEffortCleanupStrategy(new KeyEchoingProvider(failStore: false, failDelete: deleteFails), logger);
        var context = WriteContext(sensitive: true);
        context.UploadedReferenceKeys = new Dictionary<string, string> { ["Body"] = SecretKey };
        await strategy.OnAfterDynamoDbWriteFailureAsync(context, new InvalidOperationException("dynamodb failed"));
        AssertNoMarker(null, logger);
        logger.Entries.Should().Contain(e => e.EventId == (deleteFails ? LogEventIds.BlobCleanupFailed : LogEventIds.BlobCleanupSuccess));
    }
    // Proves: the cleanup after a successful delete of the item logs no sensitive key, whether the delete of the blob
    // succeeds or fails, and still logs the key of a blob that is not sensitive.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BestEffortCleanupStrategy_DeleteCleanupOfASensitiveBlob_ShowsNoKey(bool deleteFails)
    {
        var logger = new RecordingLogger();
        var strategy = new BestEffortCleanupStrategy(new KeyEchoingProvider(failStore: false, failDelete: deleteFails), logger);
        var context = new BlobDeleteContext
        {
            EntityType = "Holder",
            ReferenceKeys = new List<string> { SecretKey, "blobs/visible" },
            SensitiveReferenceKeys = new HashSet<string> { SecretKey },
        };
        await strategy.OnAfterDynamoDbDeleteSuccessAsync(context);
        AssertNoMarker(null, logger);
        var logged = logger.Strings().Select(s => s.Text).ToList();
        logged.Should().Contain(t => t.Contains("blobs/visible"), "the key of a blob that is not sensitive is still logged");
        logger.Entries.Should().Contain(e => e.EventId == (deleteFails ? LogEventIds.BlobDeleteFailed : LogEventIds.BlobDeleteSuccess));
    }
    // ---- NoCleanupStrategy --------------------------------------------------------------------------------------------
    // Proves: the provider's exception on the upload of a sensitive blob reaches the caller as a sanitized BlobStorageException.
    [Fact]
    public async Task NoCleanupStrategy_UploadFailureOfASensitiveBlob_ShowsNeitherKeyNorProviderMessage()
    {
        var strategy = new NoCleanupStrategy(new KeyEchoingProvider());
        var act = () => strategy.OnBeforeDynamoDbWriteAsync(WriteContext(sensitive: true, existingKey: SecretKey));
        var caught = (await act.Should().ThrowAsync<BlobStorageException>()).Which;
        AssertNoMarker(caught, null);
        caught.ReferenceKey.Should().BeNull();
        caught.Message.Should().Contain("'Body'");
    }
    // Proves: a blob that is not sensitive keeps the exception of the provider as it was thrown.
    [Fact]
    public async Task NoCleanupStrategy_UploadFailureOfAPlainBlob_PassesTheProviderExceptionThrough()
    {
        var strategy = new NoCleanupStrategy(new KeyEchoingProvider());
        var act = () => strategy.OnBeforeDynamoDbWriteAsync(WriteContext(sensitive: false, existingKey: "blobs/visible"));
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("blobs/visible");
    }
    // ---- BlobStorageHelper --------------------------------------------------------------------------------------------
    // Proves: a serializer that quotes the value of a sensitive blob (the reflection call wraps it in a
    // TargetInvocationException) reaches the caller as a sanitized BlobStorageException, and the strategy never runs.
    [Fact]
    public async Task BlobStorageHelper_SerializerFailureOfASensitiveBlob_ShowsNoValue()
    {
        var logger = new RecordingLogger();
        var provider = new KeyEchoingProvider(failStore: false);
        var options = new FluentDynamoDbOptions()
            .WithLogger(logger)
            .WithBlobStorage(provider)
            .WithJsonSerializer(new QuotingSerializer());
        var entity = new SensitiveHolder { Body = BlobData<HolderPayload>.Create(new HolderPayload { Text = Secret }) };
        var act = () => BlobStorageHelper.ExecuteWithBlobStrategyAsync<SensitiveHolder, int>(
            entity, new Dictionary<string, AttributeValue>(), options, () => Task.FromResult(1));
        var caught = (await act.Should().ThrowAsync<BlobStorageException>()).Which;
        AssertNoMarker(caught, logger);
        caught.ReferenceKey.Should().BeNull();
        caught.Message.Should().Contain("'Body'");
    }
    // Proves: a serializer failure of a blob that is not sensitive is not changed.
    [Fact]
    public async Task BlobStorageHelper_SerializerFailureOfAPlainBlob_IsUnchanged()
    {
        var options = new FluentDynamoDbOptions()
            .WithBlobStorage(new KeyEchoingProvider(failStore: false))
            .WithJsonSerializer(new QuotingSerializer());
        var entity = new PlainHolder { Body = BlobData<HolderPayload>.Create(new HolderPayload { Text = Secret }) };
        var act = () => BlobStorageHelper.ExecuteWithBlobStrategyAsync<PlainHolder, int>(
            entity, new Dictionary<string, AttributeValue>(), options, () => Task.FromResult(1));
        (await act.Should().ThrowAsync<System.Reflection.TargetInvocationException>()).Which
            .InnerException!.Message.Should().Contain(Secret);
    }
    // Proves: ExtractBlobProperties marks the property that is [Sensitive] or [Encrypted] and no other.
    [Fact]
    public void BlobStorageHelper_ExtractBlobProperties_MarksSensitiveProperties()
    {
        var options = new FluentDynamoDbOptions().WithJsonSerializer(new PassingSerializer());
        var entity = new MixedHolder
        {
            Sensitive = BlobData<byte[]>.Create(new byte[] { 1 }),
            Encrypted = BlobData<byte[]>.Create(new byte[] { 2 }),
            Plain = BlobData<byte[]>.Create(new byte[] { 3 }),
        };
        var contexts = BlobStorageHelper.ExtractBlobProperties(entity, options);
        contexts.Single(c => c.PropertyName == nameof(MixedHolder.Sensitive)).IsSensitive.Should().BeTrue();
        contexts.Single(c => c.PropertyName == nameof(MixedHolder.Encrypted)).IsSensitive.Should().BeTrue();
        contexts.Single(c => c.PropertyName == nameof(MixedHolder.Plain)).IsSensitive.Should().BeFalse();
    }
    // Proves: the reference keys of the sensitive properties are reported, from the entity and from the stored item.
    [Fact]
    public void BlobStorageHelper_ExtractBlobReferenceKeys_ReportsTheSensitiveKeys()
    {
        var entity = new MixedHolder
        {
            Sensitive = BlobData<byte[]>.FromReferenceKey("key/sensitive", null, null),
            Plain = BlobData<byte[]>.FromReferenceKey("key/plain", null, null),
        };
        var fromEntity = new HashSet<string>();
        BlobStorageHelper.ExtractBlobReferenceKeys(entity, fromEntity).Should().BeEquivalentTo("key/sensitive", "key/plain");
        fromEntity.Should().BeEquivalentTo("key/sensitive");
        var item = new Dictionary<string, AttributeValue>
        {
            ["sensitive"] = new() { S = "item/sensitive" },
            ["encrypted"] = new() { S = "item/encrypted" },
            ["plain"] = new() { S = "item/plain" },
        };
        var fromItem = new HashSet<string>();
        BlobStorageHelper.ExtractBlobReferenceKeysFromItem<MixedHolder>(item, fromItem)
            .Should().BeEquivalentTo("item/sensitive", "item/encrypted", "item/plain");
        fromItem.Should().BeEquivalentTo("item/sensitive", "item/encrypted");
    }
    // Proves: the delete helper hands the sensitive keys to the strategy.
    [Fact]
    public async Task BlobStorageHelper_ExecuteDeleteWithBlobStrategy_PassesTheSensitiveKeysToTheStrategy()
    {
        BlobDeleteContext? seen = null;
        var strategy = new CapturingStrategy(context => seen = context);
        var options = new FluentDynamoDbOptions().WithBlobStorage(new KeyEchoingProvider(failStore: false)).WithBlobStorageStrategy(strategy);
        await BlobStorageHelper.ExecuteDeleteWithBlobStrategyAsync<MixedHolder, int>(
            new List<string> { "a", "b" }, options, () => Task.FromResult(1), default, new HashSet<string> { "a" });
        seen.Should().NotBeNull();
        seen!.SensitiveReferenceKeys.Should().BeEquivalentTo("a");
    }
    // ---- fixtures -----------------------------------------------------------------------------------------------------
    public class HolderPayload
    {
        public string Text { get; set; } = string.Empty;
    }
    public class SensitiveHolder
    {
        [Sensitive] [BlobStorage] [JsonBlob] [DynamoDbAttribute("body")] public BlobData<HolderPayload>? Body { get; set; }
    }
    public class PlainHolder
    {
        [BlobStorage] [JsonBlob] [DynamoDbAttribute("body")] public BlobData<HolderPayload>? Body { get; set; }
    }
    public class MixedHolder
    {
        [Sensitive] [BlobStorage] [DynamoDbAttribute("sensitive")] public BlobData<byte[]>? Sensitive { get; set; }
        [Encrypted] [BlobStorage] [DynamoDbAttribute("encrypted")] public BlobData<byte[]>? Encrypted { get; set; }
        [BlobStorage] [DynamoDbAttribute("plain")] public BlobData<byte[]>? Plain { get; set; }
    }
    /// <summary>
    /// A provider whose exceptions name the key and the content, as the exception of S3 and of a file system do, and whose
    /// store returns a key that holds the marker (a key that the blob path derives from the partition key).
    /// </summary>
    private sealed class KeyEchoingProvider : IBlobStorageProvider
    {
        private readonly bool _failStore;
        private readonly bool _failDelete;
        public string? FailStoreOfProperty { get; init; }
        private int _stores;
        public KeyEchoingProvider(bool failStore = true, bool failDelete = false)
        {
            _failStore = failStore;
            _failDelete = failDelete;
        }
        public Task<string> StoreAsync(Stream data, string? suggestedKey = null, CancellationToken cancellationToken = default) =>
            StoreAsync(data, new BlobStoreOptions(), suggestedKey, cancellationToken);
        public Task<string> StoreAsync(Stream data, BlobStoreOptions options, string? suggestedKey = null, CancellationToken cancellationToken = default)
        {
            _stores++;
            if (_failStore || (FailStoreOfProperty != null && suggestedKey == FailStoreOfProperty))
            {
                var failure = new InvalidOperationException($"Upload failed. Key: {suggestedKey ?? SecretKey}. Content: {Secret}");
                failure.Data["key"] = suggestedKey ?? SecretKey;
                throw failure;
            }
            return Task.FromResult(SecretKey);
        }
        public Task<Stream> RetrieveAsync(string referenceKey, CancellationToken cancellationToken = default) =>
            throw new IOException($"The blob '{referenceKey}' could not be read.");
        public Task DeleteAsync(string referenceKey, CancellationToken cancellationToken = default)
        {
            if (_failDelete)
            {
                // The content is quoted for the sensitive key only: the message of a blob that is not sensitive is logged as it is
                var content = referenceKey.Contains(Secret) ? $" Content: {Secret}" : string.Empty;
                var failure = new IOException($"Delete failed. Key: {referenceKey}.{content}", new InvalidOperationException(referenceKey));
                failure.Data["key"] = referenceKey;
                throw failure;
            }
            return Task.CompletedTask;
        }
        public Task<bool> ExistsAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
    // Quotes the value, as Newtonsoft.Json does.
    private sealed class QuotingSerializer : IJsonBlobSerializer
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
    private sealed class CapturingStrategy : IBlobStorageStrategy
    {
        private readonly Action<BlobDeleteContext> _capture;
        public CapturingStrategy(Action<BlobDeleteContext> capture) => _capture = capture;
        public Task<BlobWriteResult> OnBeforeDynamoDbWriteAsync(BlobWriteContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BlobWriteResult { ReferenceKeys = new Dictionary<string, string>() });
        public Task OnAfterDynamoDbWriteSuccessAsync(BlobWriteContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task OnAfterDynamoDbWriteFailureAsync(BlobWriteContext context, Exception exception, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<BlobDeleteContext> OnBeforeDynamoDbDeleteAsync(BlobDeleteContext context, CancellationToken cancellationToken = default)
        {
            _capture(context);
            return Task.FromResult(context);
        }
        public Task OnAfterDynamoDbDeleteSuccessAsync(BlobDeleteContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
