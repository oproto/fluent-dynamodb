using FluentResults;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;
/// <summary>
/// GitHub issue #349: the errors that <see cref="DynamoDbErrors.FromException"/> builds from the sanitized exceptions of a
/// failed encrypt, a cancelled decrypt and a failed upload of a sensitive blob hold no value: not in the message, the
/// reasons, the metadata, the inner exception chain or <c>ToString()</c>, and the blob error has no blob key.
/// </summary>
public class SanitizedExceptionErrorTests
{
    private const string Secret = "SECRET-12/28/1990-9f3";
    private static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990", "9f3" };
    [Fact]
    public void AFailedEncrypt_BecomesAnEncryptionErrorWithoutTheValue()
    {
        var cause = new AggregateException($"encrypting {Secret}", new InvalidOperationException(Secret));
        cause.Data["plaintext"] = Secret;
        var error = DynamoDbErrors.FromException(DynamoDbMappingException.EncryptionFailed("Ssn", cause));
        error.Should().BeOfType<EncryptionError>();
        AssertNoMarker(error);
    }
    [Fact]
    public void ACancelledDecrypt_BecomesAnErrorWithoutTheValue()
    {
        var cause = new OperationCanceledException($"cancelled {Secret}", new InvalidOperationException(Secret));
        cause.Data["plaintext"] = Secret;
        var error = DynamoDbErrors.FromException(DynamoDbMappingException.DecryptionFailed("Ssn", cause));
        AssertNoMarker(error);
    }
    [Fact]
    public async Task AFailedUploadOfASensitiveBlob_BecomesABlobErrorWithoutTheKeyOrTheValue()
    {
        var strategy = new NoCleanupStrategy(new FailingProvider());
        var context = new BlobWriteContext
        {
            EntityType = "Holder",
            BlobProperties = new List<BlobPropertyContext>
            {
                new()
                {
                    PropertyName = "Body",
                    AttributeName = "body",
                    Data = new MemoryStream(new byte[] { 1 }),
                    ExistingReferenceKey = $"blobs/{Secret}",
                    IsSensitive = true,
                },
            },
        };
        BlobStorageException? thrown = null;
        try
        {
            await strategy.OnBeforeDynamoDbWriteAsync(context);
        }
        catch (BlobStorageException ex)
        {
            thrown = ex;
        }
        thrown.Should().NotBeNull();
        var error = DynamoDbErrors.FromException(thrown!);
        error.Should().BeOfType<BlobStorageError>();
        ((BlobStorageError)error).BlobKey.Should().BeNull();
        AssertNoMarker(error);
    }
    private static void AssertNoMarker(DynamoDbError error)
    {
        var strings = new List<string>();
        Collect(error, strings);
        for (var inner = error.InnerException; inner != null; inner = inner.InnerException)
        {
            strings.Add(inner.Message);
            strings.Add(inner.ToString());
            foreach (System.Collections.DictionaryEntry entry in inner.Data)
            {
                strings.Add($"{entry.Key}={entry.Value}");
            }
        }
        strings.Where(s => Markers.Any(m => s.Contains(m, StringComparison.OrdinalIgnoreCase))).Should().BeEmpty();
    }
    private static void Collect(IReason reason, List<string> strings)
    {
        strings.Add(reason.Message);
        foreach (var metadata in reason.Metadata)
        {
            strings.Add($"{metadata.Key}={metadata.Value}");
        }
        if (reason is IError error)
        {
            strings.Add(error.ToString() ?? string.Empty);
            foreach (var child in error.Reasons)
            {
                Collect(child, strings);
            }
        }
    }
    private sealed class FailingProvider : IBlobStorageProvider
    {
        public Task<string> StoreAsync(Stream data, string? suggestedKey = null, CancellationToken cancellationToken = default) =>
            StoreAsync(data, new BlobStoreOptions(), suggestedKey, cancellationToken);
        public Task<string> StoreAsync(Stream data, BlobStoreOptions options, string? suggestedKey = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException($"Upload failed. Key: {suggestedKey}. Content: {Secret}");
        public Task<Stream> RetrieveAsync(string referenceKey, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> ExistsAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
