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
}
