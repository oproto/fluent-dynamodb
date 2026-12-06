using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;

namespace Oproto.FluentDynamoDb.SourceGenerator.Models;

/// <summary>
/// Represents a projection model during source generation.
/// </summary>
internal class ProjectionModel
{
    /// <summary>
    /// Gets or sets the projection class name.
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
    /// Gets or sets the namespace of the projection class.
    /// </summary>
    public string Namespace { get; set; } = string.Empty;
    
    /// <summary>
    /// Gets or sets the source entity type that this projection derives from.
    /// </summary>
    public string SourceEntityType { get; set; } = string.Empty;
    
    /// <summary>
    /// Gets or sets the properties included in the projection.
    /// </summary>
    public ProjectionPropertyModel[] Properties
    {
        get => _properties;
        set
        {
            _properties = value;
            _mappedProperties = null;
        }
    }

    private ProjectionPropertyModel[] _properties = Array.Empty<ProjectionPropertyModel>();
    private IReadOnlyList<PropertyModel>? _mappedProperties;

    /// <summary>
    /// Gets or sets the source entity model that this projection reads from. <see cref="SourceEntityType"/>
    /// keeps only the type text.
    /// </summary>
    public EntityModel SourceEntity { get; set; } = null!;

    /// <summary>
    /// Gets a value indicating whether the geospatial package is referenced by the source entity's compilation.
    /// </summary>
    public bool SourceHasGeospatialPackage => SourceEntity.HasGeospatialPackage;

    /// <summary>
    /// Gets the property models the shared mapping emitters read, in declaration order. Each one is the
    /// source property with the projection property's type text and nullability
    /// (see <see cref="ProjectionPropertyModel.ToMappingProperty"/>).
    /// </summary>
    public IReadOnlyList<PropertyModel> MappedProperties =>
        _mappedProperties ??= _properties.Select(p => p.ToMappingProperty()).ToArray();

    /// <summary>
    /// Gets the mapped properties that are read from a stored attribute. They are read by the mapper loop,
    /// requested from DynamoDB and listed in the metadata.
    /// </summary>
    public IEnumerable<PropertyModel> StoredProperties => MappedProperties.Where(p => p.HasAttributeMapping);

    /// <summary>
    /// Gets the mapped <c>[Extracted]</c> properties. They are filled after the loop and never requested.
    /// </summary>
    public IEnumerable<PropertyModel> ExtractedProperties => MappedProperties.Where(p => p.IsExtracted);

    /// <summary>
    /// Gets a value indicating whether any mapped property needs the async mapper (encrypted or blob storage).
    /// </summary>
    public bool RequiresAsync => MappedProperties.Any(PropertyMappingEmitter.RequiresAsync);

    /// <summary>
    /// Gets the stored attribute names the mapper reads, in declaration order without duplicates. These are
    /// attribute names, never C# names. The discriminator attribute is not included.
    /// </summary>
    public IReadOnlyList<string> ProjectedAttributeNames =>
        StoredProperties
            .SelectMany(PropertyMappingEmitter.ReadAttributeNames)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Gets or sets the namespaces the generated projection file must import, in ordinal order without
    /// duplicates, excluding the projection's own namespace: the source entity's namespace and the
    /// namespace of every type that a mapped property refers to (nested map types, list-of-map element types,
    /// enums). The shared emitters use those types by simple name.
    /// </summary>
    public IReadOnlyList<string> ReferencedNamespaces { get; set; } = Array.Empty<string>();
    
    /// <summary>
    /// Gets or sets the discriminator property name if source entity uses discriminators.
    /// </summary>
    [Obsolete("Use Discriminator property instead")]
    public string? DiscriminatorProperty { get; set; }
    
    /// <summary>
    /// Gets or sets the discriminator value for the source entity.
    /// </summary>
    [Obsolete("Use Discriminator property instead")]
    public string? DiscriminatorValue { get; set; }

    /// <summary>
    /// Gets or sets the discriminator configuration for the projection (inherited from source entity).
    /// </summary>
    public DiscriminatorConfig? Discriminator { get; set; }

    
    /// <summary>
    /// Gets or sets the original class declaration syntax node.
    /// </summary>
    public ClassDeclarationSyntax? ClassDeclaration { get; set; }
}
