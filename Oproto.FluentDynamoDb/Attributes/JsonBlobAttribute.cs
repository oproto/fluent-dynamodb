namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// Marks a property to be serialized as JSON before storing in DynamoDB.
/// Requires referencing either Oproto.FluentDynamoDb.SystemTextJson or 
/// Oproto.FluentDynamoDb.NewtonsoftJson package.
/// Can be combined with BlobStorageAttribute to store large JSON objects externally.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class JsonBlobAttribute : Attribute
{
    /// <summary>
    /// Optional maximum size in bytes before using external blob storage.
    /// This value is not read by the source generator or the runtime today: a property with
    /// BlobStorageAttribute is always stored externally, and one without it is always stored
    /// inline (issue #309).
    /// </summary>
    public int? InlineThreshold { get; set; }
}
