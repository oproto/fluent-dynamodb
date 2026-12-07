using Microsoft.CodeAnalysis;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;
/// <summary>
/// Rejects the entity property shapes that the generated mapper can neither read nor write, with one error that names
/// the property, instead of compile errors in a generated file (GitHub issues #314 and #248).
/// </summary>
/// <remarks>
/// A rule only applies to a property that the mapper reads or writes (it has a <c>[DynamoDbAttribute]</c> name). A
/// property without one is never touched by the generated code, so a shape that is not supported is not an error there.
/// </remarks>
internal static class PropertyShapeValidator
{
    /// <summary>
    /// Validates the shape of a property and reports every error that applies through <paramref name="report"/>.
    /// </summary>
    /// <param name="property">The property model.</param>
    /// <param name="symbol">The property symbol, from the semantic model.</param>
    /// <param name="report">Reports a diagnostic: descriptor, location, message arguments.</param>
    /// <returns>True when an error was reported for the property.</returns>
    public static bool Validate(
        PropertyModel property,
        IPropertySymbol symbol,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        if (!property.HasAttributeMapping)
        {
            return false;
        }
        var location = property.PropertyDeclaration?.Identifier.GetLocation();
        return ValidateEncrypted(property, symbol, location, report);
    }
    /// <summary>
    /// <c>[Encrypted]</c> encrypts one value: the text of a scalar or the raw bytes of a <c>byte[]</c>. A collection, a
    /// map, a nested entity, a GeoLocation and a JSON blob have no single text (DYNDB133).
    /// </summary>
    private static bool ValidateEncrypted(
        PropertyModel property,
        IPropertySymbol symbol,
        Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        if (property.Security?.IsEncrypted != true)
        {
            return false;
        }
        var category = EncryptedShapeCategory(symbol);
        if (category == null)
        {
            return false;
        }
        report(DiagnosticDescriptors.EncryptedPropertyTypeNotSupported, location,
            new object[] { property.PropertyName, property.PropertyType, category });
        return true;
    }
    /// <summary>
    /// The category of a shape that cannot be encrypted, or null for a single value (a scalar, an enum, a
    /// <c>byte[]</c>, or any other type that is read from one text). A <c>[BlobStorage]</c> property is left to the
    /// check of the combination.
    /// </summary>
    private static string? EncryptedShapeCategory(IPropertySymbol symbol)
    {
        if (HasAttribute(symbol, "BlobStorageAttribute"))
        {
            return null;
        }
        var type = symbol.Type;
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }
        if (HasAttribute(symbol, "JsonBlobAttribute"))
        {
            return "a JSON blob";
        }
        if (IsMap(type))
        {
            return "a map";
        }
        if (type is IArrayTypeSymbol array)
        {
            return IsByteArray(array) ? null : "a collection";
        }
        if (type.SpecialType != SpecialType.System_String && ImplementsEnumerable(type))
        {
            return "a collection";
        }
        if (HasAttribute(symbol, "DynamoDbMapAttribute") || HasAttribute(type, "DynamoDbEntityAttribute") || HasAttribute(type, "DynamoDbTableAttribute"))
        {
            return "a nested entity";
        }
        if (type.Name == "GeoLocation")
        {
            return "a GeoLocation";
        }
        return null;
    }
    private static bool IsByteArray(IArrayTypeSymbol array) =>
        array.Rank == 1 && array.ElementType.SpecialType == SpecialType.System_Byte;
    private static bool IsMap(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return false;
        }
        return IsDictionaryInterface(named) || named.AllInterfaces.Any(IsDictionaryInterface);
    }
    private static bool IsDictionaryInterface(INamedTypeSymbol type)
    {
        var definition = type.OriginalDefinition.ToDisplayString();
        return definition is "System.Collections.Generic.IDictionary<TKey, TValue>"
            or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>"
            or "System.Collections.IDictionary";
    }
    private static bool ImplementsEnumerable(ITypeSymbol type) =>
        type.TypeKind == TypeKind.Interface && type.ToDisplayString() == "System.Collections.IEnumerable"
        || type.AllInterfaces.Any(i => i.ToDisplayString() == "System.Collections.IEnumerable");
    private static bool HasAttribute(ISymbol symbol, string attributeName) =>
        symbol.GetAttributes().Any(a => a.AttributeClass?.Name == attributeName);
}
