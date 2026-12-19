using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// The part of a mapped type that the property-level emit functions in <see cref="PropertyMappingEmitter"/> read.
/// An entity supplies its own values through <see cref="From(EntityModel)"/>. A later stage supplies the
/// values of a projection's source entity for the properties, indexes and geospatial flag.
/// </summary>
/// <remarks>
/// This is a sealed class and not a record: the generator targets netstandard2.0, which has no
/// <c>IsExternalInit</c>, and nothing compares targets by value.
/// </remarks>
internal sealed class MappingTarget
{
    /// <summary>
    /// Creates a mapping target.
    /// </summary>
    /// <param name="typeName">The C# type name used in <c>typeof(...)</c> in generated exception and log text.</param>
    /// <param name="hasGeospatialPackage">Whether the geospatial package is referenced.</param>
    /// <param name="properties">All properties of the entity (for a projection: of the source entity).</param>
    /// <param name="indexes">All indexes of the entity (for a projection: of the source entity).</param>
    public MappingTarget(
        string typeName,
        bool hasGeospatialPackage,
        IReadOnlyList<PropertyModel> properties,
        IReadOnlyList<IndexModel> indexes)
    {
        TypeName = typeName;
        HasGeospatialPackage = hasGeospatialPackage;
        Properties = properties;
        Indexes = indexes;
    }

    /// <summary>Gets the C# type name used in <c>typeof(...)</c> in generated exception and log text.</summary>
    public string TypeName { get; }

    /// <summary>Gets a value indicating whether the geospatial package is referenced.</summary>
    public bool HasGeospatialPackage { get; }

    /// <summary>Gets all properties of the entity (for a projection: of the source entity).</summary>
    public IReadOnlyList<PropertyModel> Properties { get; }

    /// <summary>Gets all indexes of the entity (for a projection: of the source entity).</summary>
    public IReadOnlyList<IndexModel> Indexes { get; }

    /// <summary>Gets the partition key property. Same definition as <see cref="EntityModel.PartitionKeyProperty"/>.</summary>
    public PropertyModel? PartitionKeyProperty => Properties.FirstOrDefault(p => p.IsPartitionKey);

    /// <summary>Gets the sort key property. Same definition as <see cref="EntityModel.SortKeyProperty"/>.</summary>
    public PropertyModel? SortKeyProperty => Properties.FirstOrDefault(p => p.IsSortKey);

    /// <summary>
    /// Creates the mapping target of an entity.
    /// </summary>
    public static MappingTarget From(EntityModel entity) =>
        new(entity.ClassName, entity.HasGeospatialPackage, entity.Properties, entity.Indexes);

    /// <summary>
    /// Creates the mapping target of a projection. The properties, indexes and geospatial flag
    /// are those of the projection's source entity.
    /// </summary>
    public static MappingTarget From(ProjectionModel projection) =>
        new(projection.ClassName, projection.SourceHasGeospatialPackage, projection.SourceEntity.Properties, projection.SourceEntity.Indexes);
}
