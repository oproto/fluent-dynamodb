namespace Oproto.FluentDynamoDb.SourceGenerator.Models;

/// <summary>
/// Contains information about complex type features for a property.
/// </summary>
internal class ComplexTypeInfo
{
    /// <summary>
    /// Gets or sets the property name.
    /// </summary>
    public string PropertyName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this property is a Map type.
    /// </summary>
    public bool IsMap { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is a Set type.
    /// </summary>
    public bool IsSet { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is a List type.
    /// </summary>
    public bool IsList { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is a List of nested entities
    /// that should be serialized as maps (i.e., List&lt;T&gt; with [DynamoDbMap] attribute).
    /// </summary>
    public bool IsListOfMaps { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is marked with [TimeToLive].
    /// </summary>
    public bool IsTtl { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is marked with [JsonBlob].
    /// </summary>
    public bool IsJsonBlob { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is marked with [BlobStorage].
    /// </summary>
    public bool IsBlobStorage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether lazy loading is enabled for blob storage.
    /// When true, blob data is not loaded until LoadAsync() is explicitly called.
    /// When false (default), blob data is automatically loaded during entity deserialization.
    /// </summary>
    public bool BlobStorageLazyLoad { get; set; }

    /// <summary>
    /// Gets or sets the named blob storage provider from the <c>[BlobStorage(Provider = "x")]</c> attribute value.
    /// When null, the default (unnamed) provider is used during hydration and mapping.
    /// When set, the named provider registered via <c>WithBlobStorage(name, provider)</c> is resolved at runtime.
    /// </summary>
    public string? BlobStorageProviderName { get; set; }

    /// <summary>
    /// Gets or sets the inner type of BlobData&lt;T&gt; for blob storage properties.
    /// </summary>
    public string? BlobDataInnerType { get; set; }

    /// <summary>
    /// Gets or sets the element type for collection types (Set or List).
    /// </summary>
    public string? ElementType { get; set; }

    /// <summary>
    /// Gets or sets how the values of a <c>Dictionary</c> map are converted (issue #248). Set from the property type
    /// symbol; <see cref="MapValueKind.None"/> when the property is not a dictionary or was not analyzed with a
    /// semantic model.
    /// </summary>
    public MapValueKind MapValueKind { get; set; }

    /// <summary>
    /// Gets or sets the value type of a <c>Dictionary&lt;string, T&gt;</c> map whose <see cref="MapValueKind"/> is
    /// <see cref="MapValueKind.Scalar"/>, as written without a nullable marker (for example <c>decimal</c>).
    /// </summary>
    public string? MapValueType { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the value type of a scalar map is an enum.
    /// </summary>
    public bool MapValueIsEnum { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the element type of a <c>List&lt;T&gt;</c> is an enum, from the
    /// type symbol (the elements are stored as the member names).
    /// </summary>
    public bool ElementIsEnum { get; set; }

    /// <summary>
    /// Gets or sets the fully qualified name (with <c>global::</c>) of the nested entity type of a single <c>[DynamoDbMap]</c>
    /// property, for example <c>global::MyApp.Address</c>. It is set only when the type is marked <c>[DynamoDbEntity]</c> or
    /// <c>[DynamoDbTable]</c>, so that it has a generated <c>GetEntityMetadata()</c>; the property metadata then carries a provider
    /// of the nested metadata (issue #382). Null for a dictionary, a list and every other property.
    /// </summary>
    public string? NestedEntityType { get; set; }
    /// <summary>
    /// Gets or sets the JSON serializer type (SystemTextJson or NewtonsoftJson).
    /// </summary>
    public string? JsonSerializerType { get; set; }

    /// <summary>
    /// Gets a value indicating whether this property uses any complex type features.
    /// </summary>
    public bool HasComplexType => IsMap || IsSet || IsList || IsListOfMaps || IsTtl || IsJsonBlob || IsBlobStorage;
}

/// <summary>
/// How the values of a <c>Dictionary</c> property are converted to and from DynamoDB (issue #248).
/// </summary>
internal enum MapValueKind
{
    /// <summary>Not a dictionary, or not classified (the emitters read the type text).</summary>
    None = 0,

    /// <summary><c>Dictionary&lt;string, string&gt;</c>: each value is an <c>S</c>.</summary>
    String,

    /// <summary><c>Dictionary&lt;string, object&gt;</c>: each value is converted from <c>object</c> to an <c>AttributeValue</c>.</summary>
    Object,

    /// <summary><c>Dictionary&lt;string, AttributeValue&gt;</c>: the dictionary is the map itself.</summary>
    AttributeValue,

    /// <summary>A dictionary of strings to a scalar: a number, bool, Guid, date or time, enum or byte array.</summary>
    Scalar,

    /// <summary>A key or value type with no conversion; the entity is rejected with DYNDB134.</summary>
    Unsupported
}
