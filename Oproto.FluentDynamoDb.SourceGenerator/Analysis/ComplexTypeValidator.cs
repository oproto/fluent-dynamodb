using Microsoft.CodeAnalysis;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;

/// <summary>
/// Validates complex type configurations and reports diagnostics for invalid configurations.
/// </summary>
internal class ComplexTypeValidator
{
    private readonly List<Diagnostic> _diagnostics = new();

    /// <summary>
    /// Gets the diagnostics collected during validation.
    /// </summary>
    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    /// <summary>
    /// Validates complex type configuration for a property.
    /// </summary>
    /// <param name="property">The property to validate.</param>
    /// <param name="complexType">The complex type information.</param>
    /// <param name="hasJsonSerializerPackage">Whether a JSON serializer package is referenced.</param>
    /// <param name="hasBlobProviderPackage">Whether a blob provider package is referenced.</param>
    /// <param name="semanticModel">The semantic model for type resolution.</param>
    public void ValidateProperty(
        PropertyModel property,
        ComplexTypeInfo complexType,
        bool hasJsonSerializerPackage,
        bool hasBlobProviderPackage,
        SemanticModel semanticModel)
    {
        // Validate TTL property type
        if (complexType.IsTtl)
        {
            ValidateTtlPropertyType(property);
        }

        // Validate JSON blob requires serializer package
        if (complexType.IsJsonBlob && !hasJsonSerializerPackage)
        {
            ReportDiagnostic(
                DiagnosticDescriptors.MissingJsonSerializer,
                property.PropertyDeclaration?.Identifier.GetLocation(),
                property.PropertyName);
        }

        // Validate BlobStorage attribute
        if (complexType.IsBlobStorage)
        {
            ValidateBlobStorageProperty(property, complexType, hasBlobProviderPackage);
        }

        // Validate attribute combinations
        ValidateAttributeCombinations(property, complexType);

        // Validate collection types
        // The element type of a set matters only when the mapper converts the property (issue #361)
        if (complexType.IsSet && property.HasAttributeMapping)
        {
            ValidateSetType(property, complexType);
        }

        // Validate nested map types have [DynamoDbEntity] for AOT compatibility
        if (complexType.IsMap)
        {
            ValidateNestedMapType(property, semanticModel);
        }
    }

    /// <summary>
    /// Validates that TTL property is DateTime or DateTimeOffset.
    /// </summary>
    private void ValidateTtlPropertyType(PropertyModel property)
    {
        var propertyType = property.PropertyType.TrimEnd('?');

        var validTtlTypes = new[]
        {
            "DateTime", "System.DateTime",
            "DateTimeOffset", "System.DateTimeOffset"
        };

        if (!validTtlTypes.Contains(propertyType))
        {
            ReportDiagnostic(
                DiagnosticDescriptors.InvalidTtlType,
                property.PropertyDeclaration?.Identifier.GetLocation(),
                property.PropertyName,
                property.PropertyType);
        }
    }

    /// <summary>
    /// Validates that attribute combinations are compatible.
    /// </summary>
    private void ValidateAttributeCombinations(PropertyModel property, ComplexTypeInfo complexType)
    {
        // TTL cannot be combined with JsonBlob or BlobStorage
        if (complexType.IsTtl && (complexType.IsJsonBlob || complexType.IsBlobStorage))
        {
            var conflictingAttr = complexType.IsJsonBlob ? "[JsonBlob]" : "[BlobStorage]";
            ReportDiagnostic(
                DiagnosticDescriptors.IncompatibleAttributes,
                property.PropertyDeclaration?.Identifier.GetLocation(),
                property.PropertyName,
                $"[TimeToLive] cannot be combined with {conflictingAttr}");
        }

        // Map/Set/List cannot be combined with TTL
        if (complexType.IsTtl && (complexType.IsMap || complexType.IsSet || complexType.IsList))
        {
            ReportDiagnostic(
                DiagnosticDescriptors.IncompatibleAttributes,
                property.PropertyDeclaration?.Identifier.GetLocation(),
                property.PropertyName,
                "[TimeToLive] cannot be used on collection types");
        }

        // JsonBlob and BlobStorage can be combined - this is a valid pattern
        // When both are present, the property is serialized to JSON then stored as an external blob
        // No validation error needed for this combination
    }

    /// <summary>
    /// Validates that Set element type is supported.
    /// </summary>
    private void ValidateSetType(PropertyModel property, ComplexTypeInfo complexType)
    {
        if (complexType.ElementType == null)
            return;

        var elementType = complexType.ElementType.TrimEnd('?');

        var supportedSetTypes = new[]
        {
            "string", "System.String",
            "int", "System.Int32",
            "long", "System.Int64",
            "decimal", "System.Decimal",
            "double", "System.Double",
            "float", "System.Single",
            "byte[]", "System.Byte[]"
        };

        if (!supportedSetTypes.Contains(elementType))
        {
            ReportDiagnostic(
                DiagnosticDescriptors.UnsupportedCollectionType,
                property.PropertyDeclaration?.Identifier.GetLocation(),
                property.PropertyName,
                $"HashSet<{complexType.ElementType}>");
        }
    }

    /// <summary>
    /// Validates that nested map types have [DynamoDbEntity] attribute for AOT compatibility.
    /// </summary>
    private void ValidateNestedMapType(PropertyModel property, SemanticModel semanticModel)
    {
        // Only validate custom object maps (not Dictionary<string, string> or Dictionary<string, AttributeValue>)
        var propertyType = property.PropertyType;
        
        // Skip Dictionary types - they don't need [DynamoDbEntity]
        if (propertyType.Contains("Dictionary<"))
            return;

        // For custom types with [DynamoDbMap], verify the nested type has [DynamoDbEntity]
        // This is required for AOT compatibility - we need the nested type's generated ToDynamoDb/FromDynamoDb methods
        
        // Get the type symbol for the property
        if (property.PropertyDeclaration == null)
            return;

        var propertySymbol = semanticModel.GetDeclaredSymbol(property.PropertyDeclaration) as IPropertySymbol;
        if (propertySymbol == null)
            return;

        var nestedTypeSymbol = propertySymbol.Type;
        
        // Handle List<T> types - extract the element type
        if (nestedTypeSymbol is INamedTypeSymbol namedType && 
            namedType.IsGenericType &&
            (namedType.Name == "List" || namedType.Name == "IList" || 
             namedType.Name == "ICollection" || namedType.Name == "IEnumerable"))
        {
            // Get the element type (T in List<T>)
            if (namedType.TypeArguments.Length > 0)
            {
                nestedTypeSymbol = namedType.TypeArguments[0];
            }
        }
        
        // Check if the nested type has [DynamoDbEntity] or [DynamoDbTable] attribute
        var hasEntityAttribute = nestedTypeSymbol.GetAttributes().Any(attr =>
        {
            var attrName = attr.AttributeClass?.Name;
            return attrName == "DynamoDbEntityAttribute" || 
                   attrName == "DynamoDbEntity" ||
                   attrName == "DynamoDbTableAttribute" ||
                   attrName == "DynamoDbTable";
        });

        if (!hasEntityAttribute)
        {
            ReportDiagnostic(
                DiagnosticDescriptors.NestedMapTypeMissingEntity,
                property.PropertyDeclaration?.Identifier.GetLocation(),
                property.PropertyName,
                propertyType);
        }
    }

    /// <summary>
    /// Validates BlobStorage property configuration.
    /// </summary>
    private void ValidateBlobStorageProperty(PropertyModel property, ComplexTypeInfo complexType, bool hasBlobProviderPackage)
    {
        // Check if property type is BlobData<T>
        var propertyType = property.PropertyType.TrimEnd('?');
        var isBlobDataType = propertyType.StartsWith("BlobData<") ||
                             propertyType.StartsWith("Oproto.FluentDynamoDb.Providers.BlobStorage.BlobData<");

        if (!isBlobDataType)
        {
            // Try to suggest the correct type
            var suggestedType = propertyType;
            
            // Remove common wrapper types to get the inner type
            if (propertyType.EndsWith("[]"))
            {
                suggestedType = propertyType; // Keep byte[] as is
            }
            
            ReportDiagnostic(
                DiagnosticDescriptors.BlobStorageRequiresBlobDataType,
                property.PropertyDeclaration?.Identifier.GetLocation(),
                property.PropertyName,
                suggestedType);
        }

        // Check for missing blob provider package
        if (!hasBlobProviderPackage)
        {
            ReportDiagnostic(
                DiagnosticDescriptors.MissingBlobStorageProvider,
                property.PropertyDeclaration?.Identifier.GetLocation(),
                property.PropertyName);
        }
    }

    /// <summary>
    /// Validates that only one TTL field exists per entity.
    /// </summary>
    /// <param name="entityModel">The entity model to validate.</param>
    public void ValidateEntityTtlFields(EntityModel entityModel)
    {
        var ttlProperties = entityModel.Properties
            .Where(p => p.ComplexType?.IsTtl == true)
            .ToArray();

        if (ttlProperties.Length > 1)
        {
            ReportDiagnostic(
                DiagnosticDescriptors.MultipleTtlFields,
                entityModel.ClassDeclaration?.Identifier.GetLocation(),
                entityModel.ClassName);
        }
    }

    /// <summary>
    /// Clears all collected diagnostics.
    /// </summary>
    public void ClearDiagnostics()
    {
        _diagnostics.Clear();
    }

    /// <summary>
    /// Reports a diagnostic.
    /// </summary>
    private void ReportDiagnostic(DiagnosticDescriptor descriptor, Location? location, params object[] messageArgs)
    {
        var diagnostic = Diagnostic.Create(descriptor, location ?? Location.None, messageArgs);
        _diagnostics.Add(diagnostic);
    }
}
