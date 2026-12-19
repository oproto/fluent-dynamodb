using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.Metadata;

/// <summary>
/// Metadata about a property in a DynamoDB entity.
/// </summary>
public class PropertyMetadata
{
    /// <summary>
    /// Gets or sets the C# property name.
    /// </summary>
    public string PropertyName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the DynamoDB attribute name.
    /// </summary>
    public string AttributeName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the C# property type.
    /// </summary>
    public Type PropertyType { get; set; } = typeof(object);

    /// <summary>
    /// Gets or sets whether this property is the partition key.
    /// </summary>
    public bool IsPartitionKey { get; set; }

    /// <summary>
    /// Gets or sets whether this property is the sort key.
    /// </summary>
    public bool IsSortKey { get; set; }

    /// <summary>
    /// Gets or sets whether this property is a collection type.
    /// </summary>
    public bool IsCollection { get; set; }

    /// <summary>
    /// Gets or sets whether this property is nullable.
    /// </summary>
    public bool IsNullable { get; set; }

    /// <summary>
    /// Gets or sets the DynamoDB operations supported by this property.
    /// </summary>
    public DynamoDbOperation[] SupportedOperations { get; set; } = Array.Empty<DynamoDbOperation>();

    /// <summary>
    /// Gets or sets the indexes where this property is available for querying.
    /// </summary>
    public string[]? AvailableInIndexes { get; set; }

    /// <summary>
    /// Gets or sets key formatting information for partition and sort keys.
    /// </summary>
    public KeyFormatMetadata? KeyFormat { get; set; }

    /// <summary>
    /// Gets or sets the format string to apply when serializing this property's value in LINQ expressions.
    /// </summary>
    /// <remarks>
    /// This format string is applied during LINQ expression translation to ensure consistent formatting
    /// of values sent to DynamoDB. Common examples include "yyyy-MM-dd" for DateTime, "F2" for decimals.
    /// If null or empty, default serialization is used.
    /// </remarks>
    public string? Format { get; set; }

    /// <summary>
    /// Gets or sets whether this property is encrypted at rest using field-level encryption.
    /// </summary>
    /// <remarks>
    /// When true, the property value is encrypted before being stored in DynamoDB and decrypted when retrieved.
    /// This requires an IFieldEncryptor to be configured in the DynamoDbOperationContext.
    /// Encrypted properties are marked with the [Encrypted] attribute in the entity class.
    /// </remarks>
    public bool IsEncrypted { get; set; }

    /// <summary>
    /// Gets or sets whether this property contains sensitive data that should be redacted in logs.
    /// </summary>
    /// <remarks>
    /// When true, the property value is replaced with "[REDACTED]" in all log messages.
    /// This applies to query parameters, filter expressions, and any other logging output.
    /// Sensitive properties are marked with the [Sensitive] attribute in the entity class.
    /// </remarks>
    public bool IsSensitive { get; set; }

    /// <summary>
    /// Gets or sets whether the property is stored as one attribute that is not the native DynamoDB shape of its CLR type:
    /// <c>[JsonBlob]</c> stores one JSON string and <c>[BlobStorage]</c> stores a reference.
    /// </summary>
    /// <remarks>
    /// The generator sets it on the metadata of an entity and of every projection of it, because a projection property does not
    /// carry the <c>[JsonBlob]</c> or <c>[BlobStorage]</c> attribute of its source property (the source decides). A lambda condition
    /// that compares such a property with a whole <c>List&lt;DateTime&gt;</c> or <c>Dictionary&lt;string, DateTime&gt;</c> is not
    /// converted to a native list or map.
    /// </remarks>
    public bool IsBlobStored { get; set; }

    /// <summary>
    /// Gets or sets the DateTimeKind for DateTime properties to control timezone handling during serialization and deserialization.
    /// </summary>
    /// <remarks>
    /// When specified, DateTime values are converted to the specified kind before serialization
    /// and the Kind property is set after deserialization. This ensures consistent timezone handling across operations.
    /// Common values: DateTimeKind.Utc for UTC timestamps, DateTimeKind.Local for local time, DateTimeKind.Unspecified for no timezone conversion.
    /// If null, no timezone conversion is performed.
    /// </remarks>
    public DateTimeKind? DateTimeKind { get; set; }

    /// <summary>
    /// Gets or sets the <see cref="Attributes.DateTimeEnforcement"/> that applies to this property.
    /// </summary>
    /// <remarks>
    /// The generator sets it to <see cref="DateTimeEnforcement.Strict"/> for a <c>DateTime</c>, <c>DateTime?</c>, <c>List&lt;DateTime&gt;</c> or
    /// <c>Dictionary&lt;string, DateTime&gt;</c> property whose mode is <c>Strict</c>, and leaves it <c>null</c> for every other property, so the
    /// metadata of an entity that does not use <c>Strict</c> is unchanged. The expression translators find a property by its metadata at
    /// run time and, when it says <c>Strict</c>, check the <see cref="DateTime.Kind"/> of a condition, filter, key condition or update value
    /// against <see cref="DateTimeKind"/> before any conversion (<c>Utility.DateTimeKindChecks</c>).
    /// </remarks>
    public DateTimeEnforcement? DateTimeEnforcement { get; set; }

    /// <summary>
    /// Gets or sets a provider of the metadata of the nested entity type of a <c>[DynamoDbMap]</c> property, so that a path
    /// through the map (<c>x.Inner.AtUtc</c>) can be resolved to the attribute name, <see cref="Format"/> and
    /// <see cref="DateTimeKind"/> of the nested property that the mapper of the nested type uses.
    /// </summary>
    /// <remarks>
    /// The generator sets it for a property whose type is a nested entity (<c>[DynamoDbEntity]</c>); it is null for every other
    /// property. It is a delegate, not the metadata itself, because the metadata of a nested type is built when it is needed and
    /// a nested type can refer to a type that refers back to it. The delegate returns the metadata of the nested type
    /// (<c>NestedType.GetEntityMetadata()</c>), whose <see cref="EntityMetadata.Properties"/> describe the mapped properties of the nested type.
    /// </remarks>
    public Func<EntityMetadata>? NestedMetadata { get; set; }

    /// <summary>
    /// Gets or sets the GeoHash precision for GeoLocation properties.
    /// </summary>
    /// <remarks>
    /// When specified, GeoLocation values are encoded to GeoHash strings with the specified precision (1-12).
    /// This property is only applicable to GeoLocation properties when the Oproto.FluentDynamoDb.Geospatial package is referenced.
    /// If null, the default precision of 6 is used.
    /// </remarks>
    public int? GeoHashPrecision { get; set; }

    /// <summary>
    /// If this property is a computed field, contains the computed field metadata.
    /// Null if the property is not computed.
    /// </summary>
    public ComputedFieldMetadata? ComputedField { get; set; }

    /// <summary>
    /// If this property is a source property of one or more non-key computed fields,
    /// contains the names of all target computed properties.
    /// Null if the property is not a source of any computed field.
    /// </summary>
    public string[]? ComputedFieldTargets { get; set; }

    /// <summary>
    /// If this property is an extracted property targeting a computed field,
    /// contains the computed field name and the positional index.
    /// Null if the property is not extracted.
    /// </summary>
    public ExtractedFieldMetadata? ExtractedField { get; set; }
    /// <summary>
    /// If this property is a blind index (<c>[BlindIndex]</c>), contains its declaration. Null for every other property.
    /// </summary>
    /// <remarks>Set by the generator for the index property of a valid declaration.</remarks>
    public BlindIndexMetadata? BlindIndex { get; set; }
    /// <summary>
    /// If this property is the source of one or more blind indexes, contains the declaration of each of them (one per key version,
    /// at least one). Null for every other property. Code that writes, removes or searches must handle every entry.
    /// </summary>
    /// <remarks>Set by the generator for the source property of one or more valid declarations, ordered by key version.</remarks>
    public IReadOnlyList<BlindIndexMetadata>? BoundBlindIndexes { get; set; }
}

/// <summary>
/// Metadata about key formatting for partition and sort keys.
/// </summary>
public class KeyFormatMetadata
{
    /// <summary>
    /// Gets or sets the prefix for the key value.
    /// </summary>
    public string? Prefix { get; set; }

    /// <summary>
    /// Gets or sets the separator used when combining key components.
    /// </summary>
    public string? Separator { get; set; }
}