using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;

/// <summary>
/// Reads the <c>DateTimeEnforcement</c> argument of the generator's attributes, validates it (DYNDB156 for a value that is not a
/// member of the enum, DYNDB157 for a property where it has no effect) and resolves the mode of a property. Nothing consumes the
/// resolved mode yet: a mode other than <see cref="DateTimeEnforcement.Lenient"/> changes neither the generated code nor any
/// other diagnostic.
/// </summary>
/// <remarks>
/// The presence of the named argument decides whether a mode is set (an attribute argument cannot be a nullable enum, and the
/// enum has no sentinel member). The argument is read through the semantic model, so a constant, a static import, a cast and a
/// parenthesis give the same value as <c>DateTimeEnforcement.Strict</c>. The order of resolution is the argument of the
/// property, then the argument of its entity, then <c>Lenient</c>. A nested <c>[DynamoDbEntity]</c> type resolves its own
/// entity argument: the mode of a parent entity does not reach into it.
/// </remarks>
internal static class DateTimeEnforcementAnalysis
{
    /// <summary>The name of the named argument.</summary>
    public const string ArgumentName = "DateTimeEnforcement";

    /// <summary>
    /// Finds the <c>DateTimeEnforcement</c> named argument of an attribute and reads it. Returns <c>null</c> when the argument is
    /// not written, when it is not a constant (DYNDB159) or when its value is not a member of the enum (DYNDB156).
    /// </summary>
    /// <param name="attribute">The attribute, or <c>null</c>.</param>
    /// <param name="attributeName">The attribute name for the DYNDB159 message, without the suffix.</param>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="site">The description of the declaration for the DYNDB156 message, for example <c>entity 'Order'</c>.</param>
    /// <param name="diagnostics">The list that receives the diagnostics.</param>
    public static DateTimeEnforcement? Read(
        AttributeSyntax? attribute,
        string attributeName,
        SemanticModel semanticModel,
        string site,
        List<Diagnostic> diagnostics)
    {
        var argument = attribute?.ArgumentList?.Arguments
            .FirstOrDefault(a => a.NameEquals?.Name.Identifier.ValueText == ArgumentName);
        if (argument == null)
        {
            return null;
        }
        var constant = semanticModel.GetConstantValue(argument.Expression);
        var isEnum = semanticModel.GetTypeInfo(argument.Expression).ConvertedType is { TypeKind: TypeKind.Enum };
        if (!constant.HasValue || constant.Value is null || !isEnum || !TryToInt(constant.Value, out var number))
        {
            new AttributeArgumentReader(semanticModel, diagnostics).Report(argument, attributeName, null, ArgumentName);
            return null;
        }
        if (number is < 0 or > 2)
        {
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.DateTimeEnforcementValueNotAMode,
                argument.GetLocation(),
                site));
            return null;
        }
        return (DateTimeEnforcement)number;
    }

    /// <summary>
    /// Resolves the mode of a property: its own argument, else the default of its entity, else <c>Lenient</c>.
    /// </summary>
    public static DateTimeEnforcement Resolve(DateTimeEnforcement? property, DateTimeEnforcement? entity) =>
        property ?? entity ?? DateTimeEnforcement.Lenient;

    /// <summary>
    /// Reports DYNDB157 for a <c>DateTimeEnforcement</c> argument on a mapped property whose type is not a <c>DateTime</c>, a
    /// <c>DateTime?</c> or a supported collection of <c>DateTime</c>. A collection of <c>DateTime</c> that the mapper does not
    /// support is reported by its own error and not here.
    /// </summary>
    /// <returns>True when DYNDB157 was reported.</returns>
    public static bool ValidateMappedPlacement(
        IPropertySymbol property,
        string entityName,
        Location location,
        List<Diagnostic> diagnostics)
    {
        if (Classify(property.Type) != DateTimeShape.NotDateTime)
        {
            return false;
        }
        diagnostics.Add(Diagnostic.Create(
            DiagnosticDescriptors.DateTimeEnforcementHasNoEffect,
            location,
            $"property '{property.Name}' of '{entityName}'",
            property.Type.ToDisplayString(),
            "a DateTime or a collection of DateTime"));
        return true;
    }

    /// <summary>
    /// Reports DYNDB157 for a <c>DateTimeEnforcement</c> argument on an <c>[Extracted]</c> property that is not a non-nullable
    /// <c>DateTime</c>. A nullable <c>[Extracted]</c> property is the error DYNDB132 and gets nothing from this feature, so it is
    /// skipped (its argument is not read either).
    /// </summary>
    /// <returns>True when DYNDB157 was reported.</returns>
    public static bool ValidateExtractedPlacement(
        IPropertySymbol property,
        string entityName,
        Location location,
        List<Diagnostic> diagnostics)
    {
        if (property.Type.SpecialType == SpecialType.System_DateTime)
        {
            return false;
        }
        diagnostics.Add(Diagnostic.Create(
            DiagnosticDescriptors.DateTimeEnforcementHasNoEffect,
            location,
            $"key component '{property.Name}' of '{entityName}'",
            property.Type.ToDisplayString(),
            "a DateTime"));
        return true;
    }

    /// <summary>Whether the type is a nullable value type (<c>Nullable&lt;T&gt;</c>).</summary>
    public static bool IsNullableValueType(ITypeSymbol type) => PropertyTypeShapes.IsNullableValueType(type);

    /// <summary>The shape of a property type as far as <c>DateTime</c> is concerned.</summary>
    internal enum DateTimeShape
    {
        /// <summary>No <c>DateTime</c> in the type: the setting has no effect.</summary>
        NotDateTime,

        /// <summary><c>DateTime</c>, <c>DateTime?</c> or a collection of <c>DateTime</c> that the mapper supports.</summary>
        Supported,

        /// <summary>
        /// A collection of <c>DateTime</c> that the mapper rejects with its own error: a set, an array, a nullable element or
        /// value, or a map whose key is not a string.
        /// </summary>
        UnsupportedCollection
    }

    /// <summary>Classifies a property type.</summary>
    internal static DateTimeShape Classify(ITypeSymbol type)
    {
        var unwrapped = PropertyTypeShapes.UnwrapNullable(type);
        if (IsDateTime(unwrapped))
        {
            return DateTimeShape.Supported;
        }
        if (PropertyTypeShapes.TryGetList(unwrapped, out var listElement))
        {
            return IsDateTime(listElement) ? DateTimeShape.Supported : ShapeOfUnsupportedElement(listElement);
        }
        if (PropertyTypeShapes.TryGetDictionary(unwrapped, out var key, out var value))
        {
            if (IsDateTime(value))
            {
                return key.SpecialType == SpecialType.System_String ? DateTimeShape.Supported : DateTimeShape.UnsupportedCollection;
            }
            return ShapeOfUnsupportedElement(value);
        }
        if (PropertyTypeShapes.TryGetSet(unwrapped, out var setElement))
        {
            return ShapeOfUnsupportedElement(setElement);
        }
        if (unwrapped is IArrayTypeSymbol array)
        {
            return ShapeOfUnsupportedElement(array.ElementType);
        }
        return DateTimeShape.NotDateTime;
    }

    private static DateTimeShape ShapeOfUnsupportedElement(ITypeSymbol element) =>
        IsDateTime(PropertyTypeShapes.UnwrapNullable(element)) ? DateTimeShape.UnsupportedCollection : DateTimeShape.NotDateTime;

    private static bool IsDateTime(ITypeSymbol type) => type.SpecialType == SpecialType.System_DateTime;

    private static bool TryToInt(object value, out int number)
    {
        switch (value)
        {
            case int i:
                number = i;
                return true;
            case sbyte or byte or short or ushort or uint or long or ulong:
                try
                {
                    number = Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
                    return true;
                }
                catch (OverflowException)
                {
                    // A value outside int is not a member of the enum either: report it as such
                    number = -1;
                    return true;
                }
            default:
                number = 0;
                return false;
        }
    }
}
