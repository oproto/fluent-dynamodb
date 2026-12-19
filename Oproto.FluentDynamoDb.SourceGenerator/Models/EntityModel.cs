using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;

namespace Oproto.FluentDynamoDb.SourceGenerator.Models;

/// <summary>
/// Represents a complete entity model extracted from source analysis.
/// </summary>
internal class EntityModel
{
    /// <summary>
    /// Gets or sets the class name of the entity.
    /// </summary>
    /// <remarks>
    /// The getter returns the name as it is spelled in generated code: a class whose name is a reserved
    /// C# keyword (declared <c>@do</c>) reads back as <c>@do</c>, so it is valid as a type name in every
    /// generated declaration and reference. A name that is not a keyword is returned unchanged.
    /// Use <c>TrimStart('@')</c> where the name is embedded in a longer identifier (<c>Register@doHydrator</c>).
    /// </remarks>
    public string ClassName
    {
        get => PropertyMappingEmitter.EscapePropertyName(_className, includeDynamoDbReservedWords: false);
        set => _className = value;
    }
    private string _className = string.Empty;

    /// <summary>
    /// Gets or sets the namespace of the entity.
    /// </summary>
    public string Namespace { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the DynamoDB table name.
    /// </summary>
    public string TableName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the custom namespace for the generated table class.
    /// If null, the entity's namespace is used.
    /// </summary>
    public string? TableNamespace { get; set; }

    /// <summary>
    /// Gets or sets the type name of the table class when using type-based table references.
    /// When set, the source generator uses this type name instead of generating one.
    /// </summary>
    /// <remarks>
    /// Like <see cref="ClassName"/>, the getter returns the name as it is spelled in generated code:
    /// a table class declared <c>@class</c> reads back as <c>@class</c>. Use <c>TrimStart('@')</c> for file hint names.
    /// </remarks>
    public string? TableTypeName
    {
        get => _tableTypeName == null ? null : PropertyMappingEmitter.EscapePropertyName(_tableTypeName, includeDynamoDbReservedWords: false);
        set => _tableTypeName = value;
    }
    private string? _tableTypeName;

    /// <summary>
    /// Gets or sets a value indicating whether this entity uses a type-based table reference.
    /// When true, TableTypeName contains the referenced type name.
    /// </summary>
    public bool IsTableTypeReference { get; set; }

    /// <summary>
    /// Gets or sets the optional entity discriminator for multi-type tables.
    /// </summary>
    [Obsolete("Use Discriminator property instead")]
    public string? EntityDiscriminator { get; set; }

    /// <summary>
    /// Gets or sets the discriminator configuration for this entity.
    /// </summary>
    public DiscriminatorConfig? Discriminator { get; set; }

    /// <summary>
    /// Gets or sets the properties of the entity.
    /// </summary>
    public PropertyModel[] Properties { get; set; } = Array.Empty<PropertyModel>();

    /// <summary>
    /// Gets or sets the Global Secondary Indexes defined for the entity.
    /// </summary>
    public IndexModel[] Indexes { get; set; } = Array.Empty<IndexModel>();

    /// <summary>
    /// Gets or sets the related entity relationships.
    /// </summary>
    public RelationshipModel[] Relationships { get; set; } = Array.Empty<RelationshipModel>();

    /// <summary>
    /// Gets or sets a value indicating whether this entity spans multiple DynamoDB items.
    /// </summary>
    public bool IsMultiItemEntity { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this entity requires write operations within a transaction.
    /// When true, Put, Update, Delete, and BatchWrite operations will throw InvalidOperationException
    /// unless performed within a TransactWrite operation.
    /// </summary>
    public bool RequiresWriteTransaction { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this table supports scan operations.
    /// Set to true when the [Scannable] attribute is present on the table class.
    /// When true, the source generator will generate Scan() methods for the table.
    /// </summary>
    public bool IsScannable { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this entity is the default entity for the table.
    /// When multiple entities share the same table, the default entity is used for table-level operations.
    /// </summary>
    public bool IsDefault { get; set; }
    /// <summary>
    /// Gets or sets the <c>DateTimeEnforcement</c> argument of the entity's <c>[DynamoDbTable]</c> (or, for a nested type,
    /// <c>[DynamoDbEntity]</c>), or <c>null</c> when it is not written. It is the default of the properties that do not write
    /// their own. It is not inherited by a nested type. Nothing reads it yet.
    /// </summary>
    public DateTimeEnforcement? DateTimeEnforcement { get; set; }

    /// <summary>
    /// Gets or sets the number of entities sharing the same table.
    /// Used by MatchesEntity generation to determine single-entity vs multi-entity table behavior.
    /// </summary>
    public int TableEntityCount { get; set; } = 1;

    /// <summary>
    /// Gets or sets the entity property configuration.
    /// Controls how the entity accessor property is generated on the table class.
    /// </summary>
    public EntityPropertyConfig EntityPropertyConfig { get; set; } = new();

    /// <summary>
    /// Gets or sets the list of accessor configurations.
    /// Each configuration controls the generation and visibility of specific DynamoDB operations.
    /// </summary>
    public List<AccessorConfig> AccessorConfigs { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether stream conversion methods should be generated for this entity.
    /// When true, the source generator will create FromDynamoDbStream and FromStreamImage methods
    /// that deserialize Lambda AttributeValue dictionaries to entity instances.
    /// Requires the Amazon.Lambda.DynamoDBEvents package to be referenced.
    /// </summary>
    public bool GenerateStreamConversion { get; set; }

    /// <summary>
    /// Gets or sets the original class declaration syntax node.
    /// For backward compatibility - use TypeDeclaration for new code.
    /// </summary>
    public ClassDeclarationSyntax? ClassDeclaration { get; set; }

    /// <summary>
    /// Gets or sets the original type declaration syntax node (class or record).
    /// </summary>
    public TypeDeclarationSyntax? TypeDeclaration { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this entity is a record type.
    /// </summary>
    public bool IsRecord { get; set; }

    /// <summary>
    /// Gets or sets the semantic model for accessing compilation information.
    /// </summary>
    public SemanticModel? SemanticModel { get; set; }

    /// <summary>
    /// Gets or sets the JSON serializer configuration information.
    /// </summary>
    public Oproto.FluentDynamoDb.SourceGenerator.Analysis.JsonSerializerInfo? JsonSerializerInfo { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Oproto.FluentDynamoDb.Geospatial package is referenced.
    /// When true, the source generator will generate GeoLocation serialization/deserialization code.
    /// </summary>
    public bool HasGeospatialPackage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether dynamic fields support is enabled for this entity.
    /// When true, the source generator will generate a DynamicFields property and capture unmapped attributes.
    /// </summary>
    public bool EnableDynamicFields { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether dynamic field values should be treated as sensitive in logs.
    /// When true (default), dynamic field values are redacted in logs while field names are still logged.
    /// </summary>
    public bool DynamicFieldsSensitiveLogging { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether FluentResults API generation is enabled for this entity.
    /// When true, the source generator will generate Result-returning convenience methods
    /// (e.g., GetAsyncResult, PutAsyncResult, DeleteAsyncResult, QueryAsyncResult).
    /// </summary>
    public bool UseFluentResults { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to suppress generation of traditional async methods
    /// when UseFluentResults is enabled.
    /// When true (default), only Result-returning methods are generated.
    /// When false, both traditional async and Result-returning methods are generated.
    /// </summary>
    public bool HideGeneratedAsyncMethods { get; set; } = true;

    /// <summary>
    /// Gets the partition key property, if any.
    /// </summary>
    public PropertyModel? PartitionKeyProperty => Properties.FirstOrDefault(p => p.IsPartitionKey);

    /// <summary>
    /// Gets the sort key property, if any.
    /// </summary>
    public PropertyModel? SortKeyProperty => Properties.FirstOrDefault(p => p.IsSortKey);

    /// <summary>
    /// Gets a value indicating whether this entity has a valid key structure.
    /// </summary>
    public bool HasValidKeyStructure => PartitionKeyProperty != null;
}