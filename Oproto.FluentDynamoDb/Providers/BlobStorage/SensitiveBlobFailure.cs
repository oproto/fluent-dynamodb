namespace Oproto.FluentDynamoDb.Providers.BlobStorage;

/// <summary>
/// The exceptions and log values that the blob strategies and the blob helper use for a property marked <c>[Sensitive]</c>
/// or <c>[Encrypted]</c> (issue #349). The reference key of such a blob is its stored value, and the exception of a provider
/// or a serializer can quote the key and the content (S3: <c>Key: {key}</c>, Newtonsoft.Json:
/// <c>Error converting value "..."</c>), so neither the key nor the message of the cause reaches an exception or a log call:
/// the exception names the property and the type of the cause only, has no <see cref="BlobStorageException.ReferenceKey"/>
/// and no inner exception.
/// </summary>
internal static class SensitiveBlobFailure
{
    /// <summary>The value that stands for a reference key in a log call.</summary>
    public const string Redacted = "[redacted]";

    private const string Reason = "The reference key and the cause message are not shown because the property is marked [Sensitive] or [Encrypted].";

    /// <summary>The exception for a failed upload of a sensitive blob.</summary>
    public static BlobStorageException Upload(string propertyName, Exception cause) =>
        new($"Failed to upload blob for property '{propertyName}' ({TypeNameOf(cause)}). {Reason}");

    /// <summary>The exception for a failed serialization of the value of a sensitive blob.</summary>
    public static BlobStorageException Serialize(string propertyName, Exception cause) =>
        new($"Failed to serialize blob data for property '{propertyName}' ({TypeNameOf(cause)}). " +
            "The value is not shown because the property is marked [Sensitive] or [Encrypted].");

    /// <summary>The exception that stands for a cancelled upload of a sensitive blob: it keeps its type and token, not its message.</summary>
    public static OperationCanceledException UploadCancelled(string propertyName, OperationCanceledException cause) =>
        new($"Upload of the blob for property '{propertyName}' was cancelled. {Reason}", cause.CancellationToken);

    /// <summary>The name of the type of the exception that failed, without the wrapper of a reflection call.</summary>
    public static string TypeNameOf(Exception cause)
    {
        while (cause is System.Reflection.TargetInvocationException { InnerException: { } inner })
        {
            cause = inner;
        }
        return cause.GetType().Name;
    }
}
