using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

/// <summary>
/// Builds <see cref="ProjectionModel"/> instances for tests that call the projection generators directly.
/// The generators read each projection property through its <see cref="ProjectionPropertyModel.SourceProperty"/>,
/// so every model built here has a <see cref="ProjectionModel.SourceEntity"/> and a source property for each
/// projection property, as the analyzer produces them.
/// </summary>
internal static class ProjectionModelFactory
{
    /// <summary>
    /// Creates a projection property together with the source property it reads.
    /// </summary>
    public static ProjectionPropertyModel Property(
        string propertyName,
        string attributeName,
        string propertyType = "string",
        bool isNullable = false)
    {
        return new ProjectionPropertyModel
        {
            PropertyName = propertyName,
            AttributeName = attributeName,
            PropertyType = propertyType,
            IsNullable = isNullable,
            SourceProperty = new PropertyModel
            {
                PropertyName = propertyName,
                AttributeName = attributeName,
                PropertyType = propertyType,
                IsNullable = isNullable
            }
        };
    }

    /// <summary>
    /// Creates a projection model with a source entity that has the same properties as the projection.
    /// </summary>
    public static ProjectionModel Create(
        string className,
        string sourceEntityType,
        IEnumerable<ProjectionPropertyModel> properties,
        DiscriminatorConfig? discriminator = null,
        string @namespace = "Test",
        bool sourceHasGeospatialPackage = false)
    {
        var projectionProperties = properties.ToArray();
        var simpleSourceName = sourceEntityType.Contains('.')
            ? sourceEntityType.Substring(sourceEntityType.LastIndexOf('.') + 1)
            : sourceEntityType;

        return new ProjectionModel
        {
            ClassName = className,
            Namespace = @namespace,
            SourceEntityType = sourceEntityType,
            SourceEntity = new EntityModel
            {
                ClassName = simpleSourceName,
                Namespace = @namespace,
                HasGeospatialPackage = sourceHasGeospatialPackage,
                Properties = projectionProperties.Select(p => p.SourceProperty).ToArray()
            },
            Properties = projectionProperties,
            Discriminator = discriminator
        };
    }
}
