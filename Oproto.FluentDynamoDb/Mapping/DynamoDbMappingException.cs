// Suppress AOT warnings for JSON serialization in exception ToString() - this is for debugging only
// and doesn't affect runtime behavior in AOT scenarios
#pragma warning disable IL2026 // RequiresUnreferencedCode - JSON serialization in exception details
#pragma warning disable IL3050 // RequiresDynamicCode - JSON serialization in exception details

using Amazon.DynamoDBv2.Model;
using System.Text.Json;

namespace Oproto.FluentDynamoDb.Mapping;

/// <summary>
/// Exception thrown when entity mapping operations fail.
/// Provides detailed context information for debugging mapping issues.
/// </summary>
public class DynamoDbMappingException : Exception
{
    /// <summary>
    /// Gets the entity type that was being mapped when the error occurred.
    /// </summary>
    public Type? EntityType { get; }

    /// <summary>
    /// Gets the DynamoDB item that caused the mapping failure.
    /// </summary>
    public Dictionary<string, AttributeValue>? DynamoDbItem { get; }

    /// <summary>
    /// Gets the property name that caused the mapping failure, if applicable.
    /// </summary>
    public string? PropertyName { get; }

    /// <summary>
    /// Gets the operation that was being performed when the error occurred.
    /// </summary>
    public MappingOperation Operation { get; }

    /// <summary>
    /// Gets additional context information about the mapping failure.
    /// </summary>
    public Dictionary<string, object> Context { get; }

    /// <summary>
    /// Initializes a new instance of the DynamoDbMappingException class.
    /// </summary>
    public DynamoDbMappingException() : this("Entity mapping operation failed.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the DynamoDbMappingException class with a specified error message.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public DynamoDbMappingException(string message) : base(message)
    {
        Context = new Dictionary<string, object>();
        Operation = MappingOperation.Unknown;
    }

    /// <summary>
    /// Initializes a new instance of the DynamoDbMappingException class with a specified error message and inner exception.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that is the cause of the current exception.</param>
    public DynamoDbMappingException(string message, Exception innerException) : base(message, innerException)
    {
        Context = new Dictionary<string, object>();
        Operation = MappingOperation.Unknown;
    }

    /// <summary>
    /// Initializes a new instance of the DynamoDbMappingException class with detailed context information.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="entityType">The entity type being mapped.</param>
    /// <param name="operation">The mapping operation being performed.</param>
    /// <param name="dynamoDbItem">The DynamoDB item that caused the failure.</param>
    /// <param name="propertyName">The property name that caused the failure, if applicable.</param>
    /// <param name="innerException">The exception that is the cause of the current exception.</param>
    public DynamoDbMappingException(
        string message,
        Type? entityType = null,
        MappingOperation operation = MappingOperation.Unknown,
        Dictionary<string, AttributeValue>? dynamoDbItem = null,
        string? propertyName = null,
        Exception? innerException = null) : base(message, innerException)
    {
        EntityType = entityType;
        Operation = operation;
        DynamoDbItem = dynamoDbItem;
        PropertyName = propertyName;
        Context = new Dictionary<string, object>();
    }

    /// <summary>
    /// Creates a detailed error message with context information for debugging.
    /// </summary>
    /// <returns>A formatted error message with context details.</returns>
    /// <remarks>
    /// This method provides additional context information beyond the base exception.
    /// JSON serialization is wrapped in try-catch to handle any serialization failures gracefully.
    /// </remarks>
    public override string ToString()
    {
        var details = new List<string> { base.ToString() };

        if (EntityType != null)
        {
            details.Add($"Entity Type: {EntityType.FullName}");
        }

        if (Operation != MappingOperation.Unknown)
        {
            details.Add($"Operation: {Operation}");
        }

        if (!string.IsNullOrEmpty(PropertyName))
        {
            details.Add($"Property: {PropertyName}");
        }

        if (DynamoDbItem != null)
        {
            try
            {
                var itemJson = JsonSerializer.Serialize(
                    DynamoDbItem.ToDictionary(
                        kvp => kvp.Key,
                        kvp => ConvertAttributeValueToObject(kvp.Value)
                    ),
                    new JsonSerializerOptions { WriteIndented = true }
                );
                details.Add($"DynamoDB Item:\n{itemJson}");
            }
            catch (Exception ex)
            {
                details.Add($"DynamoDB Item: [Failed to serialize: {ex.Message}]");
            }
        }

        if (Context.Count > 0)
        {
            try
            {
                var contextJson = JsonSerializer.Serialize(Context, new JsonSerializerOptions { WriteIndented = true });
                details.Add($"Additional Context:\n{contextJson}");
            }
            catch (Exception ex)
            {
                details.Add($"Additional Context: [Failed to serialize: {ex.Message}]");
            }
        }

        return string.Join("\n\n", details);
    }

    /// <summary>
    /// Adds context information to the exception.
    /// </summary>
    /// <param name="key">The context key.</param>
    /// <param name="value">The context value.</param>
    /// <returns>This exception instance for method chaining.</returns>
    public DynamoDbMappingException WithContext(string key, object value)
    {
        Context[key] = value;
        return this;
    }

    /// <summary>
    /// Creates a mapping exception for property conversion failures.
    /// </summary>
    /// <param name="entityType">The entity type being mapped.</param>
    /// <param name="propertyName">The property that failed to convert.</param>
    /// <param name="attributeValue">The DynamoDB attribute value that couldn't be converted.</param>
    /// <param name="targetType">The target .NET type for conversion.</param>
    /// <param name="innerException">The underlying conversion exception.</param>
    /// <returns>A configured DynamoDbMappingException.</returns>
    public static DynamoDbMappingException PropertyConversionFailed(
        Type entityType,
        string propertyName,
        AttributeValue attributeValue,
        Type targetType,
        Exception innerException)
    {
        var message = $"Failed to convert DynamoDB attribute '{propertyName}' to {targetType.Name}. " +
                     $"Attribute type: {GetAttributeValueType(attributeValue)}, " +
                     $"Attribute value: {GetAttributeValueString(attributeValue)}";

        return new DynamoDbMappingException(
            message,
            entityType,
            MappingOperation.FromDynamoDb,
            propertyName: propertyName,
            innerException: innerException)
            .WithContext("TargetType", targetType.FullName ?? targetType.Name)
            .WithContext("AttributeType", GetAttributeValueType(attributeValue))
            .WithContext("AttributeValue", GetAttributeValueString(attributeValue));
    }

    /// <summary>
    /// Replaces the exception that a failed conversion of a <c>[Sensitive]</c> or <c>[Encrypted]</c> property raised
    /// with an exception that cannot contain the value (issue #344). The BCL parse exceptions quote the text that failed
    /// to parse (<c>String '12/28/1990' was not recognized as a valid DateOnly.</c>), so the original exception is not
    /// kept: the result is a <see cref="FormatException"/> with no inner exception and no <see cref="Exception.Data"/>
    /// that names the property and the target type only.
    /// </summary>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="targetType">The .NET type that the value was converted to.</param>
    /// <param name="innerException">The exception that the conversion raised. Its message is not used.</param>
    /// <returns>A <see cref="FormatException"/> whose message holds the property name and the type name.</returns>
    public static Exception SanitizeSensitiveFailure(string propertyName, Type targetType, Exception innerException)
    {
        // An exception that already is the sanitized form is returned as it is, so that sanitizing twice is harmless.
        if (innerException is SensitiveValueFormatException or SensitiveOperationCanceledException)
        {
            return innerException;
        }

        return new SensitiveValueFormatException(
            $"The stored value of '{propertyName}' could not be converted to {targetType.Name}. " +
            "The value is not shown because the property is marked [Sensitive] or [Encrypted].");
    }

    /// <summary>
    /// Replaces the exception that <c>IFieldEncryptor.DecryptAsync</c> raised for an <c>[Encrypted]</c> property (issues #344 and #349).
    /// The exception of an encryptor can hold the decrypted text in its message, <see cref="Exception.Data"/> or inner
    /// exceptions, so none of it is kept: the result is a <see cref="FormatException"/> that names the property and the type
    /// of the original exception, with no inner exception and no <see cref="Exception.Data"/>. It is the same exception type
    /// that <see cref="SanitizeSensitiveFailure"/> returns, so the read paths throw one kind of sanitized exception.
    /// A cancellation keeps its type: for an <see cref="OperationCanceledException"/> the result is an
    /// <see cref="OperationCanceledException"/> with the same <see cref="OperationCanceledException.CancellationToken"/>, so a
    /// caller that tests for a cancellation still matches, but it has no cause message, no inner exception and no
    /// <see cref="Exception.Data"/> either.
    /// </summary>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="innerException">The exception that the encryptor raised. Only its type name (and, for a cancellation, its token) is used.</param>
    /// <returns>An exception that does not contain the cause.</returns>
    public static Exception DecryptionFailed(string propertyName, Exception innerException)
    {
        if (innerException is OperationCanceledException cancellation)
        {
            return new SensitiveOperationCanceledException(
                $"Decryption of '{propertyName}' was cancelled. The cause message is not shown because the property is [Encrypted].",
                cancellation.CancellationToken);
        }
        return new SensitiveValueFormatException(
            $"Decryption of '{propertyName}' failed ({innerException.GetType().Name}). " +
            "The cause message is not shown because the property is [Encrypted].");
    }

    /// <summary>
    /// Replaces the exception that <c>IFieldEncryptor.EncryptAsync</c> raised for an <c>[Encrypted]</c> property (issue #349).
    /// The exception of an encryptor can hold the plaintext in its message, <see cref="Exception.Data"/> or inner exceptions,
    /// so none of it is kept: the result is a <see cref="FieldEncryptionException"/> that names the property and the type of
    /// the original exception, with no inner exception and no <see cref="Exception.Data"/>. A cancellation keeps its type: for
    /// an <see cref="OperationCanceledException"/> the result is an <see cref="OperationCanceledException"/> with the same
    /// <see cref="OperationCanceledException.CancellationToken"/> and no cause message, inner exception or
    /// <see cref="Exception.Data"/>.
    /// </summary>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="innerException">The exception that the encryptor raised. Only its type name (and, for a cancellation, its token) is used.</param>
    /// <returns>An exception that does not contain the cause.</returns>
    public static Exception EncryptionFailed(string propertyName, Exception innerException)
    {
        if (innerException is OperationCanceledException cancellation)
        {
            return new SensitiveOperationCanceledException(
                $"Encryption of '{propertyName}' was cancelled. The cause message is not shown because the property is [Encrypted].",
                cancellation.CancellationToken);
        }
        return new FieldEncryptionException(
            $"Encryption of '{propertyName}' failed ({innerException.GetType().Name}). " +
            "The cause message is not shown because the property is [Encrypted].");
    }

    /// <summary>
    /// Creates a mapping exception for the conversion failure of a <c>[Sensitive]</c> property that is not encrypted.
    /// It has the shape of <see cref="PropertyConversionFailed"/> but neither the message, nor
    /// <see cref="Context"/>, nor the inner exception holds the stored value (issue #344).
    /// </summary>
    /// <param name="entityType">The entity type being mapped.</param>
    /// <param name="propertyName">The property that failed to convert.</param>
    /// <param name="attributeValue">The DynamoDB attribute value that couldn't be converted. Only its type is reported.</param>
    /// <param name="targetType">The target .NET type for conversion.</param>
    /// <param name="innerException">The underlying conversion exception. Its message is dropped, see <see cref="SanitizeSensitiveFailure"/>.</param>
    /// <returns>A configured DynamoDbMappingException that does not contain the value.</returns>
    public static DynamoDbMappingException SensitivePropertyConversionFailed(
        Type entityType,
        string propertyName,
        AttributeValue attributeValue,
        Type targetType,
        Exception innerException)
    {
        var message = $"Failed to convert DynamoDB attribute '{propertyName}' to {targetType.Name}. " +
                     $"Attribute type: {GetAttributeValueType(attributeValue)}, " +
                     $"Attribute value: {RedactedValue}";

        return new DynamoDbMappingException(
            message,
            entityType,
            MappingOperation.FromDynamoDb,
            propertyName: propertyName,
            innerException: SanitizeSensitiveFailure(propertyName, targetType, innerException))
            .WithContext("TargetType", targetType.FullName ?? targetType.Name)
            .WithContext("AttributeType", GetAttributeValueType(attributeValue))
            .WithContext("AttributeValue", RedactedValue);
    }

    /// <summary>
    /// The <see cref="FormatException"/> that stands for a conversion failure of a sensitive value. It is a type of its
    /// own so that <see cref="SanitizeSensitiveFailure"/> can tell the sanitized form from a failure it has to replace.
    /// </summary>
    private sealed class SensitiveValueFormatException : FormatException
    {
        public SensitiveValueFormatException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// The <see cref="OperationCanceledException"/> that stands for a cancelled decrypt or encrypt of an <c>[Encrypted]</c>
    /// property: it has the type and the token of the cancellation, and a message that names the property only.
    /// </summary>
    private sealed class SensitiveOperationCanceledException : OperationCanceledException
    {
        public SensitiveOperationCanceledException(string message, CancellationToken cancellationToken)
            : base(message, cancellationToken)
        {
        }
    }

    private const string RedactedValue = "[redacted]";

    /// <summary>
    /// Creates a mapping exception for entity construction failures.
    /// </summary>
    /// <param name="entityType">The entity type that failed to construct.</param>
    /// <param name="dynamoDbItem">The DynamoDB item being mapped.</param>
    /// <param name="innerException">The underlying construction exception.</param>
    /// <returns>A configured DynamoDbMappingException.</returns>
    public static DynamoDbMappingException EntityConstructionFailed(
        Type entityType,
        Dictionary<string, AttributeValue> dynamoDbItem,
        Exception innerException)
    {
        var message = $"Failed to construct entity of type {entityType.Name} from DynamoDB item. " +
                     $"Item contains {dynamoDbItem.Count} attributes.";

        return new DynamoDbMappingException(
            message,
            entityType,
            MappingOperation.FromDynamoDb,
            dynamoDbItem,
            innerException: innerException)
            .WithContext("AttributeCount", dynamoDbItem.Count)
            .WithContext("AttributeNames", dynamoDbItem.Keys.ToArray());
    }

    /// <summary>
    /// Creates a mapping exception for entity serialization failures.
    /// </summary>
    /// <param name="entityType">The entity type that failed to serialize.</param>
    /// <param name="entity">The entity instance being serialized.</param>
    /// <param name="propertyName">The property that caused the failure, if applicable.</param>
    /// <param name="innerException">The underlying serialization exception.</param>
    /// <returns>A configured DynamoDbMappingException.</returns>
    public static DynamoDbMappingException EntitySerializationFailed(
        Type entityType,
        object entity,
        string? propertyName = null,
        Exception? innerException = null)
    {
        var message = $"Failed to serialize entity of type {entityType.Name} to DynamoDB format.";
        if (!string.IsNullOrEmpty(propertyName))
        {
            message += $" Property '{propertyName}' caused the failure.";
        }

        return new DynamoDbMappingException(
            message,
            entityType,
            MappingOperation.ToDynamoDb,
            propertyName: propertyName,
            innerException: innerException)
            .WithContext("EntityInstance", entity.ToString() ?? "[null]");
    }

    /// <summary>
    /// Creates a mapping exception for key generation failures.
    /// </summary>
    /// <param name="entityType">The entity type for which key generation failed.</param>
    /// <param name="keyType">The type of key (partition or sort).</param>
    /// <param name="keyValue">The key value that caused the failure.</param>
    /// <param name="innerException">The underlying key generation exception.</param>
    /// <returns>A configured DynamoDbMappingException.</returns>
    public static DynamoDbMappingException KeyGenerationFailed(
        Type entityType,
        string keyType,
        object? keyValue,
        Exception innerException)
    {
        var message = $"Failed to generate {keyType} key for entity type {entityType.Name}. " +
                     $"Key value: {keyValue ?? "[null]"}";

        return new DynamoDbMappingException(
            message,
            entityType,
            MappingOperation.KeyGeneration,
            innerException: innerException)
            .WithContext("KeyType", keyType)
            .WithContext("KeyValue", keyValue?.ToString() ?? "[null]");
    }

    /// <summary>
    /// Creates a mapping exception for projection mapping failures.
    /// </summary>
    /// <param name="projectionType">The projection type that failed to map.</param>
    /// <param name="sourceEntityType">The source entity type name.</param>
    /// <param name="innerException">The underlying mapping exception.</param>
    /// <returns>A configured DynamoDbMappingException.</returns>
    public static DynamoDbMappingException ProjectionMappingFailed(
        Type projectionType,
        string sourceEntityType,
        Exception innerException)
    {
        var message = $"Failed to map DynamoDB item to projection type {projectionType.Name}. " +
                     $"Source entity: {sourceEntityType}";

        return new DynamoDbMappingException(
            message,
            projectionType,
            MappingOperation.FromDynamoDb,
            innerException: innerException)
            .WithContext("ProjectionType", projectionType.FullName ?? projectionType.Name)
            .WithContext("SourceEntityType", sourceEntityType);
    }

    /// <summary>
    /// Creates the exception of <c>DateTimeEnforcement.Strict</c> for a <see cref="DateTime"/> whose <see cref="DateTime.Kind"/>
    /// is not the kind that its property declares (GitHub issue #330). The message names the entity, the property, the declared
    /// kind and the actual kind, and says how to convert. It never contains the value: the property can be <c>[Sensitive]</c> or
    /// <c>[Encrypted]</c>, and neither the message, <see cref="Context"/> nor the inner exception holds it.
    /// </summary>
    /// <param name="entityType">The entity type that holds the property.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="declared">The kind that the property declares.</param>
    /// <param name="actual">The kind of the value that was written.</param>
    /// <param name="where">
    /// What was wrong inside a collection: <c>element 2</c> or <c>the value for key 'k'</c>, or <c>null</c> for a scalar value
    /// (the message then says <c>the value</c>).
    /// </param>
    /// <returns>A configured DynamoDbMappingException.</returns>
    public static DynamoDbMappingException DateTimeKindMismatch(
        Type entityType,
        string propertyName,
        DateTimeKind declared,
        DateTimeKind actual,
        string? where = null)
    {
        var message = $"Property '{propertyName}' of {entityType.Name} is declared DateTimeKind.{declared} " +
                      $"but {where ?? "the value"} has Kind {actual}. {Utility.DateTimeKindGuard.ConvertHint(declared)}";
        return new DynamoDbMappingException(
            message,
            entityType,
            MappingOperation.ToDynamoDb,
            propertyName: propertyName)
            .WithContext("DeclaredKind", declared.ToString())
            .WithContext("ActualKind", actual.ToString())
            .WithContext("Operation", "DateTimeKindCheck");
    }

    /// <summary>
    /// The exception for a <c>[TimeToLive]</c> <see cref="DateTime"/> with <see cref="DateTimeKind.Unspecified"/> under
    /// <c>DateTimeEnforcement.Strict</c>: the write would guess that the value is local time. The message has no value.
    /// </summary>
    internal static DynamoDbMappingException TimeToLiveKindUnspecified(Type entityType, string propertyName)
    {
        var message = $"Property '{propertyName}' of {entityType.Name} is a time-to-live value and has Kind Unspecified, " +
                      "which the write would take as local time. Pass a value with Kind Utc or Local: convert it first, " +
                      "with value.ToUniversalTime(), or with DateTime.SpecifyKind(value, DateTimeKind.Utc) only if it already holds a UTC clock time.";
        return new DynamoDbMappingException(
            message,
            entityType,
            MappingOperation.ToDynamoDb,
            propertyName: propertyName)
            .WithContext("ActualKind", nameof(DateTimeKind.Unspecified))
            .WithContext("Operation", "DateTimeKindCheck");
    }

    /// <summary>
    /// Creates a mapping exception for required attribute missing.
    /// </summary>
    /// <param name="entityType">The entity type being mapped.</param>
    /// <param name="attributeName">The missing attribute name.</param>
    /// <param name="propertyName">The property name that requires the attribute.</param>
    /// <returns>A configured DynamoDbMappingException.</returns>
    public static DynamoDbMappingException RequiredAttributeMissing(
        Type entityType,
        string attributeName,
        string propertyName)
    {
        var message = $"Required attribute '{attributeName}' is missing from DynamoDB item. " +
                     $"Property '{propertyName}' on type {entityType.Name} is not nullable and requires this attribute.";

        return new DynamoDbMappingException(
            message,
            entityType,
            MappingOperation.FromDynamoDb,
            propertyName: propertyName)
            .WithContext("AttributeName", attributeName)
            .WithContext("PropertyName", propertyName);
    }

    private static string GetAttributeValueType(AttributeValue attributeValue)
    {
        if (attributeValue.S != null) return "String";
        if (attributeValue.N != null) return "Number";
        if (attributeValue.B != null) return "Binary";
        if (attributeValue.SS?.Count > 0) return "StringSet";
        if (attributeValue.NS?.Count > 0) return "NumberSet";
        if (attributeValue.BS?.Count > 0) return "BinarySet";
        if (attributeValue.M?.Count > 0) return "Map";
        if (attributeValue.L?.Count > 0) return "List";
        if (attributeValue.NULL == true) return "Null";
        if (attributeValue.BOOL != null) return "Boolean";
        return "Unknown";
    }

    private static string GetAttributeValueString(AttributeValue attributeValue)
    {
        try
        {
            if (attributeValue.S != null) return $"\"{attributeValue.S}\"";
            if (attributeValue.N != null) return attributeValue.N;
            if (attributeValue.BOOL != null) return attributeValue.BOOL.ToString()!;
            if (attributeValue.NULL == true) return "null";
            if (attributeValue.B != null) return $"[Binary data: {attributeValue.B.Length} bytes]";
            if (attributeValue.SS?.Count > 0) return $"[StringSet: {attributeValue.SS.Count} items]";
            if (attributeValue.NS?.Count > 0) return $"[NumberSet: {attributeValue.NS.Count} items]";
            if (attributeValue.BS?.Count > 0) return $"[BinarySet: {attributeValue.BS.Count} items]";
            if (attributeValue.M?.Count > 0) return $"[Map: {attributeValue.M.Count} attributes]";
            if (attributeValue.L?.Count > 0) return $"[List: {attributeValue.L.Count} items]";
            return "[Unknown]";
        }
        catch
        {
            return "[Error getting value]";
        }
    }

    private static object ConvertAttributeValueToObject(AttributeValue attributeValue)
    {
        if (attributeValue.S != null) return attributeValue.S;
        if (attributeValue.N != null) return attributeValue.N;
        if (attributeValue.BOOL != null) return attributeValue.BOOL;
        if (attributeValue.NULL == true) return "null";
        if (attributeValue.SS?.Count > 0) return attributeValue.SS;
        if (attributeValue.NS?.Count > 0) return attributeValue.NS;
        if (attributeValue.BS?.Count > 0) return "[Binary data]";
        if (attributeValue.M?.Count > 0) return attributeValue.M.ToDictionary(kvp => kvp.Key, kvp => ConvertAttributeValueToObject(kvp.Value));
        if (attributeValue.L?.Count > 0) return attributeValue.L.Select(ConvertAttributeValueToObject).ToArray();
        return "[Unknown]";
    }
}

/// <summary>
/// Represents the type of mapping operation that was being performed when an error occurred.
/// </summary>
public enum MappingOperation
{
    /// <summary>
    /// Unknown or unspecified operation.
    /// </summary>
    Unknown,

    /// <summary>
    /// Converting from DynamoDB AttributeValue dictionary to entity.
    /// </summary>
    FromDynamoDb,

    /// <summary>
    /// Converting from entity to DynamoDB AttributeValue dictionary.
    /// </summary>
    ToDynamoDb,

    /// <summary>
    /// Generating partition or sort keys.
    /// </summary>
    KeyGeneration,

    /// <summary>
    /// Validating entity structure or configuration.
    /// </summary>
    Validation,

    /// <summary>
    /// Multi-item entity grouping and reconstruction.
    /// </summary>
    MultiItemMapping,

    /// <summary>
    /// Related entity mapping and population.
    /// </summary>
    RelatedEntityMapping
}