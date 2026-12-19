using Oproto.FluentDynamoDb.SourceGenerator.Utilities;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;

/// <summary>
/// Analyzes projection model classes and validates their configuration.
/// </summary>
internal class ProjectionModelAnalyzer
{
    private readonly List<Diagnostic> _diagnostics = new();
    
    /// <summary>
    /// Gets the diagnostics collected during analysis.
    /// </summary>
    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;
    
    /// <summary>
    /// Analyzes a projection model class and extracts metadata.
    /// </summary>
    /// <param name="typeDecl">The class or record declaration to analyze. A record is reported with PROJ007.</param>
    /// <param name="semanticModel">The semantic model for symbol resolution.</param>
    /// <param name="entityModels">Available entity models for validation.</param>
    /// <param name="rejectedEntityTypes">
    /// The full names of the entity types that are not generated because they have errors. A projection of one of them is
    /// reported with DYNDB160 and not with FDDB060 (GitHub issue #366).
    /// </param>
    /// <returns>The extracted projection model, or null if analysis failed.</returns>
    public ProjectionModel? AnalyzeProjection(
        TypeDeclarationSyntax typeDecl,
        SemanticModel semanticModel,
        IReadOnlyList<EntityModel> entityModels,
        ISet<string>? rejectedEntityTypes = null)
    {
        _diagnostics.Clear();
        
        var classSymbol = semanticModel.GetDeclaredSymbol(typeDecl) as INamedTypeSymbol;
        if (classSymbol == null)
            return null;
        
        // A record cannot be a projection (PROJ007). It used to be skipped without a message.
        if (typeDecl is not ClassDeclarationSyntax classDecl)
        {
            ReportRecordProjection(typeDecl, classSymbol, semanticModel.Compilation);
            return null;
        }
        
        // Check if class is partial
        if (!IsPartialClass(classDecl))
        {
            ReportDiagnostic(
                DiagnosticDescriptors.ProjectionMustBePartial,
                classDecl.Identifier.GetLocation(),
                classSymbol.Name);
            return null;
        }
        
        // Get the DynamoDbProjection attribute
        var projectionAttribute = GetProjectionAttribute(classDecl, semanticModel);
        if (projectionAttribute == null)
            return null;
        
        // Extract source entity type
        var sourceEntityType = ExtractSourceEntityType(projectionAttribute, semanticModel);
        if (string.IsNullOrEmpty(sourceEntityType))
        {
            ReportDiagnostic(
                DiagnosticDescriptors.InvalidProjectionSourceEntity,
                classDecl.Identifier.GetLocation(),
                "Unknown", classSymbol.Name);
            return null;
        }
        
        // Find the source entity model
        var sourceEntity = entityModels.FirstOrDefault(e => 
            e.ClassName == sourceEntityType || 
            $"{e.Namespace}.{e.ClassName}" == sourceEntityType);
        
        if (sourceEntity == null && rejectedEntityTypes != null && rejectedEntityTypes.Contains(sourceEntityType!))
        {
            // DYNDB160: the source entity is an entity of the project that has errors, which are reported already
            ReportDiagnostic(
                DiagnosticDescriptors.ProjectionUsesRejectedEntity,
                classDecl.Identifier.GetLocation(),
                classSymbol.Name, sourceEntityType!.Substring(sourceEntityType.LastIndexOf('.') + 1));
            return null;
        }
        if (sourceEntity == null)
        {
            // FDDB060: Projection source entity not found
            ReportDiagnostic(
                DiagnosticDescriptors.ProjectionSourceEntityNotFound,
                classDecl.Identifier.GetLocation(),
                classSymbol.Name, sourceEntityType);
            return null;
        }
        
        // Validate source entity has required metadata for inheritance
        if (!ValidateSourceEntityMetadata(sourceEntity, classSymbol.Name, classDecl.Identifier.GetLocation()))
        {
            return null;
        }
        
        var projectionModel = new ProjectionModel
        {
            ClassName = classSymbol.Name,
            Namespace = NamespaceBlock.GetName(classSymbol.ContainingNamespace),
            SourceEntityType = sourceEntityType,
            SourceEntity = sourceEntity,
            ClassDeclaration = classDecl,
            Discriminator = sourceEntity.Discriminator,
            // Keep legacy properties for backward compatibility
            DiscriminatorProperty = sourceEntity.EntityDiscriminator != null ? "EntityType" : null,
            DiscriminatorValue = sourceEntity.EntityDiscriminator
        };
        
        // Extract projection properties (P1: match by C# name; PROJ001 when there is no such source property)
        var symbols = ExtractProjectionProperties(classSymbol, semanticModel, projectionModel, sourceEntity);
        
        // P1, P3, P4: matched properties that cannot be mapped (PROJ007)
        var unmappable = ValidateMappableProperties(projectionModel, symbols, classSymbol, semanticModel.Compilation);
        
        // P5: mapping attributes written on projection properties are ignored (PROJ008)
        ReportIgnoredAttributes(projectionModel, symbols);
        
        // P2: validate property types
        ValidatePropertyTypes(projectionModel, sourceEntity, unmappable);
        
        // The namespaces the generated file must import for the types the mapped properties refer to
        projectionModel.ReferencedNamespaces = CollectReferencedNamespaces(projectionModel, symbols);
        
        // Check for suboptimal configurations (warnings)
        CheckForSuboptimalConfigurations(projectionModel, sourceEntity);
        
        
        // Only return null if there are critical errors
        var criticalErrors = _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        return criticalErrors.Length > 0 ? null : projectionModel;
    }
    
    private bool IsPartialClass(ClassDeclarationSyntax classDecl)
    {
        return classDecl.Modifiers.Any(m => m.ValueText == "partial");
    }
    
    private AttributeSyntax? GetProjectionAttribute(ClassDeclarationSyntax classDecl, SemanticModel semanticModel)
    {
        return classDecl.AttributeLists
            .SelectMany(al => al.Attributes)
            .FirstOrDefault(attr =>
            {
                var attributeName = attr.Name.ToString();
                return attributeName.Contains("DynamoDbProjection");
            });
    }
    
    private string? ExtractSourceEntityType(AttributeSyntax attribute, SemanticModel semanticModel)
    {
        // Get the first argument which should be typeof(SourceEntity)
        var firstArg = attribute.ArgumentList?.Arguments.FirstOrDefault();
        if (firstArg?.Expression is TypeOfExpressionSyntax typeOfExpr)
        {
            var typeInfo = semanticModel.GetTypeInfo(typeOfExpr.Type);
            if (typeInfo.Type != null)
            {
                return typeInfo.Type.ToDisplayString();
            }
        }
        
        return null;
    }
    
    /// <summary>
    /// Discovers the properties of the projection from the class symbol, so that properties declared in
    /// other partial declarations and inherited properties are seen. Matches each one to a source property by
    /// C# name (case-sensitive) and reports PROJ001 for a property that has no source property.
    /// </summary>
    /// <returns>The symbol of each matched projection property.</returns>
    private Dictionary<ProjectionPropertyModel, IPropertySymbol> ExtractProjectionProperties(
        INamedTypeSymbol classSymbol,
        SemanticModel semanticModel,
        ProjectionModel projectionModel,
        EntityModel sourceEntity)
    {
        var properties = new List<ProjectionPropertyModel>();
        var symbols = new Dictionary<ProjectionPropertyModel, IPropertySymbol>();
        var classLocation = projectionModel.ClassDeclaration?.Identifier.GetLocation();
        
        foreach (var propertySymbol in GetProjectionPropertySymbols(classSymbol, semanticModel.Compilation))
        {
            // Find corresponding property in source entity
            var sourceProperty = sourceEntity.Properties.FirstOrDefault(p => 
                p.PropertyName == propertySymbol.Name);
            
            if (sourceProperty == null)
            {
                ReportDiagnostic(
                    DiagnosticDescriptors.ProjectionPropertyNotFound,
                    GetPropertyLocation(propertySymbol, classLocation),
                    propertySymbol.Name,
                    projectionModel.ClassName,
                    sourceEntity.ClassName);
                continue;
            }
            
            // BIDX011: a blind index property is derived from its source and does not read back, so it cannot be projected
            if (sourceProperty.BlindIndex != null)
            {
                ReportDiagnostic(
                    DiagnosticDescriptors.BlindIndexInProjection,
                    GetPropertyLocation(propertySymbol, classLocation),
                    propertySymbol.Name,
                    projectionModel.ClassName);
                continue;
            }
            
            // Type text and nullability in the representation EntityAnalyzer.AnalyzeProperty uses
            var projectionProperty = new ProjectionPropertyModel
            {
                PropertyName = propertySymbol.Name,
                PropertyType = propertySymbol.Type.ToDisplayString(),
                IsNullable = propertySymbol.Type.CanBeReferencedByName && propertySymbol.NullableAnnotation == NullableAnnotation.Annotated,
                SourceProperty = sourceProperty,
                AttributeName = sourceProperty.AttributeName
            };
            
            properties.Add(projectionProperty);
            symbols[projectionProperty] = propertySymbol;
        }
        
        projectionModel.Properties = properties.ToArray();
        return symbols;
    }
    
    /// <summary>
    /// Returns the instance properties (no indexers) that belong to the projection class: declared in any
    /// partial declaration, or inherited and accessible from the class. A derived property hides a base
    /// property of the same name.
    /// </summary>
    private static IEnumerable<IPropertySymbol> GetProjectionPropertySymbols(INamedTypeSymbol classSymbol, Compilation compilation)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var type = classSymbol; type != null && type.SpecialType != SpecialType.System_Object; type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.IsStatic || property.IsIndexer || property.IsImplicitlyDeclared)
                    continue;
                
                if (!compilation.IsSymbolAccessibleWithin(property, classSymbol))
                    continue;
                
                if (seen.Add(property.Name))
                    yield return property;
            }
        }
    }
    
    /// <summary>
    /// Reports PROJ007 for matched properties that cannot be mapped (rules P1, P3 and P4).
    /// </summary>
    /// <returns>The properties that were reported.</returns>
    private HashSet<ProjectionPropertyModel> ValidateMappableProperties(
        ProjectionModel projection,
        Dictionary<ProjectionPropertyModel, IPropertySymbol> symbols,
        INamedTypeSymbol classSymbol,
        Compilation compilation)
    {
        var unmappable = new HashSet<ProjectionPropertyModel>();
        var classLocation = projection.ClassDeclaration?.Identifier.GetLocation();
        var projectedNames = new HashSet<string>(projection.Properties.Select(p => p.PropertyName), StringComparer.Ordinal);
        
        foreach (var property in projection.Properties)
        {
            var source = property.SourceProperty;
            var symbol = symbols[property];
            string? reason = null;
            
            // P1: the source property is stored or [Extracted], and is not a related entity
            if (source.IsRelatedEntity)
            {
                reason = $"source property '{source.PropertyName}' is a related entity, not a stored attribute";
            }
            else if (!source.HasAttributeMapping && !source.IsExtracted)
            {
                reason = $"source property '{source.PropertyName}' has no [DynamoDbAttribute], so no attribute is stored for it";
            }
            // P3: a setter that the generated partial class can call (constant keys are validated, never assigned)
            else if (!source.IsConstantKey)
            {
                var setter = symbol.SetMethod;
                if (setter == null)
                    reason = "it has no setter, and the generated mapper assigns it. Declare it with '{ get; set; }'";
                else if (setter.IsInitOnly)
                    reason = "its setter is 'init', which the generated mapper cannot call. Declare it with '{ get; set; }'";
                else if (!compilation.IsSymbolAccessibleWithin(setter, classSymbol))
                    reason = "its setter is not accessible from the projection class";
            }
            
            // P4: an [Extracted] property is projected only with the stored property it is extracted from
            if (reason == null && source.IsExtracted && !projectedNames.Contains(source.ExtractedKey!.SourceProperty))
            {
                reason = $"it is extracted from '{source.ExtractedKey.SourceProperty}', which the projection does not include. Add property '{source.ExtractedKey.SourceProperty}' to the projection";
            }
            
            if (reason != null)
            {
                unmappable.Add(property);
                ReportDiagnostic(
                    DiagnosticDescriptors.ProjectionPropertyCannotBeMapped,
                    GetPropertyLocation(symbol, classLocation),
                    property.PropertyName,
                    projection.ClassName,
                    reason);
            }
        }
        
        return unmappable;
    }
    
    /// <summary>
    /// Attributes that configure how a property is stored and read. On a projection property they have no
    /// effect, because the source property is authoritative (rule P5).
    /// </summary>
    private static readonly HashSet<string> IgnoredAttributeNames = new(StringComparer.Ordinal)
    {
        "EncryptedAttribute",
        "BlobStorageAttribute",
        "JsonBlobAttribute",
        "DynamoDbMapAttribute",
        "SensitiveAttribute",
        "ComputedAttribute",
        "ExtractedAttribute"
    };
    
    /// <summary>
    /// Reports PROJ008 for mapping attributes written on projection properties: <c>[Encrypted]</c>,
    /// <c>[BlobStorage]</c>, <c>[JsonBlob]</c>, <c>[DynamoDbMap]</c>, <c>[Sensitive]</c>, <c>[Computed]</c>,
    /// <c>[Extracted]</c> and a <c>[DynamoDbAttribute]</c> whose name differs from the source property's.
    /// </summary>
    private void ReportIgnoredAttributes(
        ProjectionModel projection,
        Dictionary<ProjectionPropertyModel, IPropertySymbol> symbols)
    {
        var classLocation = projection.ClassDeclaration?.Identifier.GetLocation();
        
        foreach (var property in projection.Properties)
        {
            var symbol = symbols[property];
            foreach (var attribute in symbol.GetAttributes())
            {
                var attributeClass = attribute.AttributeClass;
                if (attributeClass == null)
                    continue;
                
                var ignored = IgnoredAttributeNames.Contains(attributeClass.Name);
                if (!ignored && attributeClass.Name == "DynamoDbAttributeAttribute")
                {
                    // A [DynamoDbAttribute] that repeats the source property's attribute name is harmless
                    var declaredName = attribute.ConstructorArguments.FirstOrDefault().Value as string;
                    ignored = declaredName != property.SourceProperty.AttributeName;
                }
                
                if (!ignored)
                    continue;
                
                var attributeName = attributeClass.Name.Substring(0, attributeClass.Name.Length - "Attribute".Length);
                var location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation()
                    ?? GetPropertyLocation(symbol, classLocation);
                ReportDiagnostic(
                    DiagnosticDescriptors.ProjectionPropertyAttributeIgnored,
                    location,
                    attributeName,
                    property.PropertyName,
                    property.SourceProperty.PropertyName);
            }
        }
    }
    
    /// <summary>
    /// Reports PROJ007 for a record projection, once per declared property (or once for the record when it
    /// declares none).
    /// </summary>
    private void ReportRecordProjection(TypeDeclarationSyntax typeDecl, INamedTypeSymbol symbol, Compilation compilation)
    {
        const string reason = "records are not supported as projections. Declare the projection as a partial class";
        var classLocation = typeDecl.Identifier.GetLocation();
        var properties = GetProjectionPropertySymbols(symbol, compilation).ToArray();
        
        if (properties.Length == 0)
        {
            ReportDiagnostic(DiagnosticDescriptors.ProjectionPropertyCannotBeMapped, classLocation, "(none)", symbol.Name, reason);
            return;
        }
        
        foreach (var property in properties)
        {
            ReportDiagnostic(
                DiagnosticDescriptors.ProjectionPropertyCannotBeMapped,
                GetPropertyLocation(property, classLocation),
                property.Name,
                symbol.Name,
                reason);
        }
    }
    
    /// <summary>
    /// Resolves the namespaces of the source entity and of every type the mapped properties refer to,
    /// excluding the projection's own namespace and the System namespaces.
    /// </summary>
    private static IReadOnlyList<string> CollectReferencedNamespaces(
        ProjectionModel projection,
        Dictionary<ProjectionPropertyModel, IPropertySymbol> symbols)
    {
        var namespaces = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(projection.SourceEntity.Namespace))
            namespaces.Add(projection.SourceEntity.Namespace);
        
        foreach (var property in projection.Properties)
            AddNamespaces(symbols[property].Type, namespaces);
        
        namespaces.Remove(projection.Namespace);
        namespaces.RemoveWhere(n => n == "System" || n.StartsWith("System.", StringComparison.Ordinal));
        return namespaces.OrderBy(n => n, StringComparer.Ordinal).ToArray();
    }
    
    private static void AddNamespaces(ITypeSymbol type, HashSet<string> namespaces)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                AddNamespaces(array.ElementType, namespaces);
                break;
            case INamedTypeSymbol named:
                if (named.ContainingNamespace is { IsGlobalNamespace: false } ns)
                    namespaces.Add(ns.ToDisplayString());
                foreach (var argument in named.TypeArguments)
                    AddNamespaces(argument, namespaces);
                break;
        }
    }
    
    private static Location? GetPropertyLocation(IPropertySymbol property, Location? fallback)
    {
        return property.Locations.FirstOrDefault(l => l.IsInSource) ?? fallback;
    }
    
    /// <summary>
    /// Validates that property types match between projection and source.
    /// </summary>
    private void ValidatePropertyTypes(ProjectionModel projection, EntityModel sourceEntity, HashSet<ProjectionPropertyModel> unmappable)
    {
        foreach (var property in projection.Properties)
        {
            // Already reported with PROJ007
            if (unmappable.Contains(property))
                continue;
            
            // Normalize type names for comparison (handle nullable, fully qualified names, etc.)
            var projectionType = NormalizeTypeName(property.PropertyType);
            var sourceType = NormalizeTypeName(property.SourceProperty.PropertyType);
            
            if (projectionType != sourceType)
            {
                ReportDiagnostic(
                    DiagnosticDescriptors.ProjectionPropertyTypeMismatch,
                    projection.ClassDeclaration?.Identifier.GetLocation(),
                    property.PropertyName,
                    property.PropertyType,
                    projection.ClassName,
                    property.SourceProperty.PropertyType);
            }
        }
    }
    
    /// <summary>
    /// Checks for suboptimal projection configurations and emits warnings.
    /// </summary>
    private void CheckForSuboptimalConfigurations(ProjectionModel projection, EntityModel sourceEntity)
    {
        // PROJ101: Warn if projection includes all properties from source entity
        var sourcePropertyCount = sourceEntity.Properties.Length;
        var projectionPropertyCount = projection.Properties.Length;
        
        if (projectionPropertyCount >= sourcePropertyCount && sourcePropertyCount > 0)
        {
            ReportDiagnostic(
                DiagnosticDescriptors.ProjectionIncludesAllProperties,
                projection.ClassDeclaration?.Identifier.GetLocation(),
                projection.ClassName,
                sourceEntity.ClassName);
        }
        
        // PROJ102: Warn if projection has many properties (threshold: 20)
        const int manyPropertiesThreshold = 20;
        if (projectionPropertyCount > manyPropertiesThreshold)
        {
            ReportDiagnostic(
                DiagnosticDescriptors.ProjectionHasManyProperties,
                projection.ClassDeclaration?.Identifier.GetLocation(),
                projection.ClassName,
                projectionPropertyCount);
        }
    }
    
    private string NormalizeTypeName(string typeName)
    {
        // Remove nullable annotations
        var normalized = typeName.TrimEnd('?');
        
        // Remove System. prefix for common types
        normalized = normalized
            .Replace("System.String", "string")
            .Replace("System.Int32", "int")
            .Replace("System.Int64", "long")
            .Replace("System.Double", "double")
            .Replace("System.Single", "float")
            .Replace("System.Decimal", "decimal")
            .Replace("System.Boolean", "bool")
            .Replace("System.DateTime", "DateTime")
            .Replace("System.DateTimeOffset", "DateTimeOffset")
            .Replace("System.Guid", "Guid")
            .Replace("System.Byte[]", "byte[]");
        
        return normalized;
    }
    
    /// <summary>
    /// Validates that the source entity has the required metadata for projection inheritance.
    /// </summary>
    /// <param name="sourceEntity">The source entity to validate.</param>
    /// <param name="projectionName">The name of the projection for error reporting.</param>
    /// <param name="location">The location for diagnostic reporting.</param>
    /// <returns>True if validation passes, false otherwise.</returns>
    private bool ValidateSourceEntityMetadata(EntityModel sourceEntity, string projectionName, Location? location)
    {
        // Check if source entity has a table name
        if (string.IsNullOrEmpty(sourceEntity.TableName))
        {
            // FDDB061: Metadata inheritance failure - missing table name
            ReportDiagnostic(
                DiagnosticDescriptors.ProjectionMetadataInheritanceFailure,
                location,
                projectionName, sourceEntity.ClassName);
            return false;
        }
        
        // Check if source entity has a partition key
        if (sourceEntity.PartitionKeyProperty == null)
        {
            // FDDB061: Metadata inheritance failure - missing partition key
            ReportDiagnostic(
                DiagnosticDescriptors.ProjectionMetadataInheritanceFailure,
                location,
                projectionName, sourceEntity.ClassName);
            return false;
        }
        
        return true;
    }
    
    /// <summary>
    /// Public wrapper for ValidateSourceEntityMetadata for testing purposes.
    /// Validates that the source entity has the required metadata for projection inheritance.
    /// </summary>
    /// <param name="sourceEntity">The source entity to validate.</param>
    /// <param name="projectionName">The name of the projection for error reporting.</param>
    /// <param name="location">The location for diagnostic reporting.</param>
    /// <returns>True if validation passes, false otherwise.</returns>
    public bool ValidateSourceEntityMetadataPublic(EntityModel sourceEntity, string projectionName, Location? location)
    {
        _diagnostics.Clear();
        return ValidateSourceEntityMetadata(sourceEntity, projectionName, location);
    }
    
    private void ReportDiagnostic(DiagnosticDescriptor descriptor, Location? location, params object[] messageArgs)
    {
        var diagnostic = Diagnostic.Create(descriptor, location ?? Location.None, messageArgs);
        _diagnostics.Add(diagnostic);
    }
}
