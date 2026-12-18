namespace Oproto.FluentDynamoDb.SourceGenerator.Models;

/// <summary>
/// Represents a property in a projection model.
/// </summary>
internal class ProjectionPropertyModel
{
    /// <summary>
    /// Gets or sets the property name in the projection class.
    /// </summary>
    public string PropertyName { get; set; } = string.Empty;
    
    /// <summary>
    /// Gets or sets the property type.
    /// </summary>
    public string PropertyType { get; set; } = string.Empty;
    
    /// <summary>
    /// Gets or sets the DynamoDB attribute name.
    /// </summary>
    public string AttributeName { get; set; } = string.Empty;
    
    /// <summary>
    /// Gets or sets whether the property is nullable.
    /// </summary>
    public bool IsNullable { get; set; }
    
    /// <summary>
    /// Gets or sets the corresponding property on the source entity. The analyzer sets it for every
    /// property of a projection it returns, and it is the source of every mapping setting except the
    /// property type and nullability.
    /// </summary>
    public PropertyModel SourceProperty { get; set; } = null!;

    /// <summary>
    /// Returns the property model that the shared mapping emitters read for this projection property.
    /// It is a copy of <see cref="SourceProperty"/> (attribute name, format, security, complex type,
    /// geospatial and key settings), except that the type text and the nullability are the projection
    /// property's, in the representation <c>EntityAnalyzer.AnalyzeProperty</c> produces
    /// (<c>ToDisplayString()</c> text such as <c>int?</c>, never a fully qualified name).
    /// </summary>
    public PropertyModel ToMappingProperty()
    {
        var mapped = SourceProperty.ShallowCopy();
        mapped.PropertyName = PropertyName;
        mapped.PropertyType = PropertyType;
        mapped.IsNullable = IsNullable;
        return mapped;
    }
}
