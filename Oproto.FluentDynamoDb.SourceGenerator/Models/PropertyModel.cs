using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Oproto.FluentDynamoDb.SourceGenerator.Models;

/// <summary>
/// Represents a property model extracted from source analysis.
/// </summary>
internal class PropertyModel
{
    /// <summary>
    /// Gets or sets the property name in C#.
    /// </summary>
    public string PropertyName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the DynamoDB attribute name.
    /// </summary>
    public string AttributeName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the property type as a string.
    /// </summary>
    public string PropertyType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this property is the partition key.
    /// </summary>
    public bool IsPartitionKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is the sort key.
    /// </summary>
    public bool IsSortKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is a collection type.
    /// </summary>
    public bool IsCollection { get; set; }

    /// <summary>
    /// Gets a value indicating whether this property is a <c>byte[]</c>, which is stored as Binary (B) and is not a
    /// collection (issue #247).
    /// </summary>
    public bool IsByteArray => PropertyType.TrimEnd('?') is "byte[]" or "System.Byte[]";

    /// <summary>
    /// Gets a value indicating whether the writer must test the property for null before it reads the value: a
    /// nullable property, and a <c>byte[]</c> in any nullable context (<c>new MemoryStream(null)</c> throws, and a
    /// project without nullable reference types never annotates the array).
    /// </summary>
    public bool CanBeNullOnWrite => IsNullable || IsByteArray;

    /// <summary>
    /// Gets or sets a value indicating whether this property is nullable.
    /// </summary>
    public bool IsNullable { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property's type is a nullable value type
    /// (<c>Nullable&lt;T&gt;</c>, such as <c>int?</c>, <c>DateTime?</c> or an enum that can be null).
    /// Set from Roslyn semantic analysis, so a nullable reference type (<c>string?</c>) is not included.
    /// </summary>
    public bool IsNullableValueType { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property's type is an enum.
    /// Set from Roslyn semantic analysis (<c>ITypeSymbol.TypeKind == TypeKind.Enum</c>) during entity analysis,
    /// providing reliable enum detection without name-based heuristics.
    /// </summary>
    public bool IsEnum { get; set; }

    /// <summary>
    /// Gets or sets the key format information for partition/sort keys.
    /// </summary>
    public KeyFormatModel? KeyFormat { get; set; }

    /// <summary>
    /// Gets or sets the GSI partition key attributes for this property (new attribute model).
    /// </summary>
    public GsiPartitionKeyModel[] GsiPartitionKeys { get; set; } = Array.Empty<GsiPartitionKeyModel>();

    /// <summary>
    /// Gets or sets the GSI sort key attributes for this property (new attribute model).
    /// </summary>
    public GsiSortKeyModel[] GsiSortKeys { get; set; } = Array.Empty<GsiSortKeyModel>();

    /// <summary>
    /// Gets or sets the LSI sort key attributes for this property (new attribute model).
    /// </summary>
    public LsiSortKeyModel[] LsiSortKeys { get; set; } = Array.Empty<LsiSortKeyModel>();

    /// <summary>
    /// Gets or sets the computed key information for this property.
    /// </summary>
    public ComputedKeyModel? ComputedKey { get; set; }

    /// <summary>
    /// Gets or sets the extracted key information for this property.
    /// </summary>
    public ExtractedKeyModel? ExtractedKey { get; set; }

    /// <summary>
    /// Gets or sets the original property declaration syntax node.
    /// </summary>
    public PropertyDeclarationSyntax? PropertyDeclaration { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the <c>[UseProjection]</c> of this property is not applied because its
    /// projection has errors and is not generated (DYNDB161). The index is then generated with its default result type.
    /// </summary>
    public bool UseProjectionIsRejected { get; set; }

    /// <summary>
    /// Gets a value indicating whether this property has DynamoDB attribute mapping.
    /// </summary>
    public bool HasAttributeMapping => !string.IsNullOrEmpty(AttributeName);

    /// <summary>
    /// Gets a value indicating whether this property is part of any GSI.
    /// </summary>
    public bool IsPartOfGsi => GsiPartitionKeys.Length > 0 || GsiSortKeys.Length > 0;

    /// <summary>
    /// Gets a value indicating whether this property is part of any LSI.
    /// </summary>
    public bool IsPartOfLsi => LsiSortKeys.Length > 0;

    /// <summary>
    /// Gets a value indicating whether this property is computed from other properties.
    /// </summary>
    public bool IsComputed => ComputedKey != null;

    /// <summary>
    /// Gets a value indicating whether this property is extracted from another property.
    /// </summary>
    public bool IsExtracted => ExtractedKey != null;

    /// <summary>
    /// Gets a value indicating whether this property is read-only (computed or extracted).
    /// </summary>
    public bool IsReadOnly => IsComputed || IsExtracted;

    /// <summary>
    /// Gets or sets the complex type information for this property.
    /// </summary>
    public ComplexTypeInfo? ComplexType { get; set; }

    /// <summary>
    /// Gets or sets the security information for this property.
    /// </summary>
    public SecurityInfo? Security { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property has [RelatedEntity] attribute.
    /// Used to suppress DYNDB023 performance warnings for intentional composite entity patterns.
    /// </summary>
    public bool IsRelatedEntity { get; set; }

    /// <summary>
    /// Gets or sets the format string from DynamoDbAttribute for value serialization.
    /// </summary>
    public string? Format { get; set; }

    /// <summary>
    /// Gets or sets the DateTimeKind for DateTime properties to control timezone handling during serialization and deserialization.
    /// </summary>
    /// <remarks>
    /// When specified, the generated code will convert DateTime values to the specified kind before serialization
    /// and set the Kind property after deserialization. This ensures consistent timezone handling across operations.
    /// </remarks>
    public DateTimeKind? DateTimeKind { get; set; }

    /// <summary>
    /// Gets or sets the <c>DateTimeKind</c> argument of the property's <c>[DynamoDbAttribute]</c> as written, or <c>null</c> when
    /// it is not written. A written argument is a declaration even when its value could not be read (DYNDB159 reports that), so
    /// the rules of the <c>Declared</c> mode do not also report the property as undeclared.
    /// </summary>
    public Microsoft.CodeAnalysis.CSharp.Syntax.AttributeArgumentSyntax? DateTimeKindArgument { get; set; }

    /// <summary>
    /// Gets or sets the <c>DateTimeEnforcement</c> argument that is written on the property's <c>[DynamoDbAttribute]</c> or
    /// <c>[Extracted]</c> attribute, or <c>null</c> when the argument is not written (or is not a member of the enum, which is
    /// DYNDB156). The presence of the argument decides, so a written <c>Lenient</c> is not the same as no argument.
    /// </summary>
    public DateTimeEnforcement? DateTimeEnforcement { get; set; }

    /// <summary>
    /// Gets or sets the resolved mode of the property: its own argument, else the default of its entity, else
    /// <see cref="Models.DateTimeEnforcement.Lenient"/>. Nothing reads it yet.
    /// </summary>
    public DateTimeEnforcement EffectiveDateTimeEnforcement { get; set; } = Models.DateTimeEnforcement.Lenient;

    /// <summary>
    /// Gets or sets a value indicating whether this <c>[DynamoDbMap]</c> property holds a nested type (or a list or dictionary of
    /// it) with a <c>Strict</c> <c>DateTime</c> property, so that the write of the nested type can throw the exception of the
    /// kind check (GitHub issue #330). The write of the property then lets that exception through unchanged.
    /// </summary>
    public bool NestedHasStrictDateTime { get; set; }

    /// <summary>
    /// Gets or sets the GeoHash precision for GeoLocation properties.
    /// Valid range is 1-12. If not specified, defaults to 6.
    /// </summary>
    public int? GeoHashPrecision { get; set; }

    /// <summary>
    /// Gets or sets the spatial index type for GeoLocation properties.
    /// Determines which spatial indexing algorithm to use (GeoHash, S2, or H3).
    /// </summary>
    public string? SpatialIndexType { get; set; }

    /// <summary>
    /// Gets or sets the S2 level for S2-indexed GeoLocation properties.
    /// Valid range is 0-30 (where 0 means use default 16).
    /// </summary>
    public int? S2Level { get; set; }

    /// <summary>
    /// Gets or sets the H3 resolution for H3-indexed GeoLocation properties.
    /// Valid range is 0-15 (where 0 means use default 9).
    /// </summary>
    public int? H3Resolution { get; set; }

    /// <summary>
    /// Gets or sets the latitude attribute name for coordinate storage.
    /// When set, the GeoLocation will be serialized with separate latitude and longitude attributes.
    /// </summary>
    public string? LatitudeAttributeName { get; set; }

    /// <summary>
    /// Gets or sets the longitude attribute name for coordinate storage.
    /// When set, the GeoLocation will be serialized with separate latitude and longitude attributes.
    /// </summary>
    public string? LongitudeAttributeName { get; set; }

    /// <summary>
    /// Gets a value indicating whether this property has coordinate storage configured.
    /// </summary>
    public bool HasCoordinateStorage => !string.IsNullOrEmpty(LatitudeAttributeName) && !string.IsNullOrEmpty(LongitudeAttributeName);

    /// <summary>
    /// Gets or sets the normalized key format string for this key property.
    /// Populated by EntityAnalyzer for partition keys and sort keys.
    /// For computed keys: uses the format computed by ComputeFormatString.
    /// For non-computed keys with prefix: "{Prefix}{Separator}{0}".
    /// For non-computed keys without prefix: "{0}".
    /// Null for non-key properties.
    /// </summary>
    public string? NormalizedKeyFormat { get; set; }

    /// <summary>
    /// Gets or sets the discriminator pattern derived from NormalizedKeyFormat.
    /// Computed by replacing each {N} placeholder with *.
    /// Null when NormalizedKeyFormat is "{0}" (no discrimination capability)
    /// or when the property is not a key property.
    /// </summary>
    public string? DerivedDiscriminatorPattern { get; set; }

    /// <summary>
    /// Gets or sets the compile-time constant value for this key property.
    /// Non-null when the property is detected as a Constant_Key via expression-body
    /// returning a string literal/const, or read-only auto-property with string literal/const initializer.
    /// Null for all non-constant key properties.
    /// </summary>
    public string? ConstantKeyValue { get; set; }

    /// <summary>
    /// Gets a value indicating whether this property is a constant key.
    /// </summary>
    public bool IsConstantKey => ConstantKeyValue != null;

    /// <summary>
    /// Gets or sets a value indicating whether this key property is syntactically read-only
    /// but its value could not be resolved as a compile-time constant.
    /// Set to <c>true</c> when a key property uses expression-body or get-only auto-property syntax
    /// AND <see cref="ConstantKeyValue"/> remains null after constant detection.
    /// Downstream generators use this flag to skip property assignment, preventing uncompilable code
    /// (e.g., assigning to a property with no setter).
    /// </summary>
    public bool IsReadOnlyKeyProperty { get; set; }

    /// <summary>
    /// Gets or sets the blind index declaration when this property has <c>[BlindIndex]</c> (the index property); otherwise null.
    /// </summary>
    public BlindIndexModel? BlindIndex { get; set; }
    /// <summary>
    /// Gets or sets the valid blind indexes that have this property as their source (the reverse link), ordered by key version.
    /// Empty when the property is not a source. There is no upper bound: every code path that uses the list handles all entries.
    /// </summary>
    public BlindIndexModel[] BoundBlindIndexes { get; set; } = Array.Empty<BlindIndexModel>();
    /// <summary>
    /// Gets a value indicating whether this property is the index property of a valid blind index. Only a valid declaration is
    /// emitted: the property is written from its source, reads back null and is left out of the update model and the stream
    /// mapper. A declaration with an error keeps the code of a plain string property.
    /// </summary>
    public bool IsEmittedBlindIndex => BlindIndex is { IsValid: true };
    /// <summary>
    /// Returns a shallow copy of this property model. Nested models and arrays are shared with the original,
    /// so the copy is for reading, with the scalar settings changed on the copy only.
    /// </summary>
    internal PropertyModel ShallowCopy() => (PropertyModel)MemberwiseClone();
}
