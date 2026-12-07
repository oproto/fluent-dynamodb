using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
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
    /// <param name="entityName">The name of the entity that declares the property.</param>
    /// <param name="report">Reports a diagnostic: descriptor, location, message arguments.</param>
    /// <returns>True when an error was reported for the property.</returns>
    public static bool Validate(
        PropertyModel property,
        IPropertySymbol symbol,
        string entityName,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        var location = property.PropertyDeclaration?.Identifier.GetLocation();
        var reported = ValidateAssignable(property, symbol, entityName, location, report);
        if (!property.HasAttributeMapping)
        {
            return reported;
        }
        if (ValidateBlobStorageWithEncrypted(property, symbol, location, report))
        {
            return true;
        }
        if (ValidateEncrypted(property, symbol, location, report))
        {
            return true;
        }
        // The mapper picks the encrypted conversion before the format, map and list conversions, so the rules below do
        // not apply to an [Encrypted] property that DYNDB133 accepted (a Format on it is not applied).
        if (property.Security?.IsEncrypted == true)
        {
            return reported;
        }
        // A constant key is written as the text of its constant and never formatted, so a Format on it is as unused as on
        // any other string (DYNDB145). The other shapes handled elsewhere keep their own rules.
        if (property.IsConstantKey || property.IsReadOnlyKeyProperty)
        {
            return reported | ValidateFormatOnUnformattedType(property, location, report);
        }
        if (IsHandledElsewhere(property, symbol))
        {
            return reported;
        }
        reported |= ValidateEnumFormat(property, location, report);
        reported |= ValidateFormatOnUnformattedType(property, location, report);
        reported |= ValidateMapOrListShape(property, symbol, location, report);
        return reported;
    }
    /// <summary>
    /// Reports an entity that the generated mapper cannot create with <c>new T()</c>: a struct, an abstract class, or a
    /// type whose constructors all need arguments (DYNDB137).
    /// </summary>
    /// <param name="type">The entity type symbol.</param>
    /// <param name="declaration">The entity declaration.</param>
    /// <param name="report">Reports a diagnostic: descriptor, location, message arguments.</param>
    /// <returns>True when an error was reported.</returns>
    public static bool ValidateEntity(
        INamedTypeSymbol type,
        TypeDeclarationSyntax declaration,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        string? reason = null;
        if (type.TypeKind == TypeKind.Struct)
        {
            reason = "it is a struct";
        }
        else if (type.IsAbstract)
        {
            reason = "it is abstract";
        }
        else if (!type.InstanceConstructors.Any(c => c.Parameters.All(p => p.IsOptional || p.IsParams)))
        {
            reason = "it has no parameterless constructor";
        }
        if (reason == null)
        {
            return false;
        }
        report(DiagnosticDescriptors.EntityCannotBeCreated, declaration.Identifier.GetLocation(),
            new object[] { type.Name, reason });
        return true;
    }
    /// <summary>
    /// The mapper assigns the property: <c>entity.X = value</c> after <c>new T()</c>. An init-only setter, no setter and a
    /// <c>required</c> modifier do not compile there (DYNDB136). A <c>required</c> member breaks <c>new T()</c> for every
    /// property of the entity, mapped or not, unless the constructor is marked <c>[SetsRequiredMembers]</c>. A constant key and a read-only key property are not assigned.
    /// </summary>
    private static bool ValidateAssignable(
        PropertyModel property,
        IPropertySymbol symbol,
        string entityName,
        Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        if (symbol.IsStatic || symbol.IsIndexer)
        {
            return false;
        }
        string? reason = null;
        if (symbol.IsRequired && !CreationSetsRequiredMembers(symbol.ContainingType))
        {
            reason = "it is required";
        }
        else if ((property.HasAttributeMapping || property.IsExtracted || property.IsRelatedEntity)
                 && !property.IsConstantKey && !property.IsReadOnlyKeyProperty)
        {
            if (symbol.SetMethod == null)
            {
                reason = "it has no setter";
            }
            else if (symbol.SetMethod.IsInitOnly)
            {
                reason = "its setter is init-only";
            }
        }
        if (reason == null)
        {
            return false;
        }
        report(DiagnosticDescriptors.PropertyNotAssignable, location,
            new object[] { property.PropertyName, entityName, reason });
        return true;
    }
    /// <summary>
    /// Whether <c>new T()</c> is allowed for a type that has required members: the constructor that it calls is marked
    /// <c>[SetsRequiredMembers]</c>. The mapper then assigns a required <c>{ get; set; }</c> property like any other.
    /// </summary>
    private static bool CreationSetsRequiredMembers(INamedTypeSymbol type)
    {
        var constructor = type.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length == 0)
            ?? type.InstanceConstructors.FirstOrDefault(c => c.Parameters.All(p => p.IsOptional || p.IsParams));
        return constructor != null
            && constructor.GetAttributes().Any(a => a.AttributeClass?.Name == "SetsRequiredMembersAttribute");
    }

    /// <summary>
    /// A property that has its own conversion or its own diagnostic: a JSON blob, a blob reference, a time-to-live, a
    /// GeoLocation, a related entity, a key that is not read from the item.
    /// </summary>
    private static bool IsHandledElsewhere(PropertyModel property, IPropertySymbol symbol)
    {
        if (property.IsRelatedEntity || property.IsConstantKey || property.IsReadOnlyKeyProperty)
        {
            return true;
        }
        if (PropertyTypeShapes.HasAttribute(symbol, "JsonBlobAttribute")
            || PropertyTypeShapes.HasAttribute(symbol, "BlobStorageAttribute")
            || PropertyTypeShapes.HasAttribute(symbol, "TimeToLiveAttribute"))
        {
            return true;
        }
        return PropertyTypeShapes.UnwrapNullable(symbol.Type).Name == "GeoLocation";
    }
    /// <summary>
    /// An enum with a <c>Format</c> is stored as the formatted text. G, F and D are read back with
    /// <c>Enum.Parse</c>; X and any other format cannot be reversed (DYNDB138).
    /// </summary>
    private static bool ValidateEnumFormat(
        PropertyModel property,
        Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        if (!property.IsEnum || string.IsNullOrEmpty(property.Format))
        {
            return false;
        }
        // The text reaches Enum.ToString as written, which throws FormatException for " D ", so it is not trimmed
        var format = property.Format!.ToUpperInvariant();
        if (format is "G" or "F" or "D")
        {
            return false;
        }
        report(DiagnosticDescriptors.EnumFormatNotSupported, location,
            new object[] { property.PropertyName, property.Format! });
        return true;
    }
    /// <summary>
    /// A <c>Format</c> on a <c>string</c>, <c>Guid</c>, <c>Ulid</c>, <c>bool</c> or <c>byte[]</c> property: these types have no
    /// format that the mapper applies and reads back (DYNDB145, GitHub issues #340 and #362). Which types they are is
    /// decided by <see cref="ScalarConversionEmitter.HasNoFormat"/>, next to the conversions.
    /// </summary>
    private static bool ValidateFormatOnUnformattedType(
        PropertyModel property,
        Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        if (string.IsNullOrEmpty(property.Format))
        {
            return false;
        }
        var baseType = PropertyMappingEmitter.GetBaseType(property.PropertyType);
        if (property.IsEnum || !ScalarConversionEmitter.HasNoFormat(baseType))
        {
            return false;
        }
        var kind = baseType switch
        {
            "string" or "System.String" or "String" => "string",
            "Guid" or "System.Guid" => "Guid",
            "Ulid" or "System.Ulid" => "Ulid",
            "bool" or "System.Boolean" or "Boolean" => "bool",
            _ => "byte[]"
        };
        report(DiagnosticDescriptors.FormatNotSupportedOnType, location,
            new object[] { property.PropertyName, property.PropertyType, property.Format!, kind });
        return true;
    }

    /// <summary>
    /// Map keys and values, list elements and nested entities that have no conversion (DYNDB134, DYNDB135).
    /// </summary>
    private static bool ValidateMapOrListShape(
        PropertyModel property,
        IPropertySymbol symbol,
        Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        var type = PropertyTypeShapes.UnwrapNullable(symbol.Type);
        var hasMapAttribute = PropertyTypeShapes.HasAttribute(symbol, "DynamoDbMapAttribute");
        if (PropertyTypeShapes.TryGetDictionary(type, out var key, out var value))
        {
            string? reason = null;
            if (key.SpecialType != SpecialType.System_String)
            {
                reason = "the key of a map must be a string";
            }
            else if (PropertyTypeShapes.IsNullableValueType(value))
            {
                reason = NullableReason;
            }
            else if (PropertyTypeShapes.ClassifyMapValue(value, out _, out _) == MapValueKind.Unsupported)
            {
                reason = "the value of a map must be a string, a number, a bool, a date or time, a Guid, an enum, a byte array or an AttributeValue";
            }
            return ReportMapOrList(property, reason, location, report);
        }
        if (PropertyTypeShapes.TryGetList(type, out var element))
        {
            if (hasMapAttribute)
            {
                return false;
            }
            if (PropertyTypeShapes.IsNestedEntity(element))
            {
                return ReportNestedEntity(property, element, location, report);
            }
            string? reason = null;
            if (PropertyTypeShapes.IsNullableValueType(element))
            {
                reason = NullableReason;
            }
            else if (!PropertyTypeShapes.IsSupportedListElement(element))
            {
                reason = "a list element must be a string, a number, a bool, a date or time, a Guid, an enum or a byte array";
            }
            return ReportMapOrList(property, reason, location, report);
        }
        if (!hasMapAttribute && PropertyTypeShapes.IsNestedEntity(type))
        {
            return ReportNestedEntity(property, type, location, report);
        }
        return false;
    }
    private const string NullableReason = "a nullable element or value is not supported";
    private static bool ReportMapOrList(
        PropertyModel property,
        string? reason,
        Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        if (reason == null)
        {
            return false;
        }
        report(DiagnosticDescriptors.UnsupportedMapOrListElementType, location,
            new object[] { property.PropertyName, property.PropertyType, reason });
        return true;
    }
    private static bool ReportNestedEntity(
        PropertyModel property,
        ITypeSymbol entityType,
        Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        report(DiagnosticDescriptors.NestedEntityRequiresDynamoDbMap, location,
            new object[] { property.PropertyName, entityType.ToDisplayString() });
        return true;
    }
    /// <summary>
    /// <c>[BlobStorage]</c> keeps a reference in the item and the content in a blob store, and <c>[Encrypted]</c> encrypts
    /// the value in the item. Encrypting the content before the upload is not implemented, and the encrypted read path
    /// has no conversion for <c>BlobData&lt;T&gt;</c> (DYNDB140, GitHub issue #280).
    /// </summary>
    private static bool ValidateBlobStorageWithEncrypted(
        PropertyModel property,
        IPropertySymbol symbol,
        Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        if (property.Security?.IsEncrypted != true || !HasAttribute(symbol, "BlobStorageAttribute"))
        {
            return false;
        }
        report(DiagnosticDescriptors.BlobStorageWithEncrypted, location, new object[] { property.PropertyName });
        return true;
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
