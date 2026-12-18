using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// The run-time check that <c>DateTimeEnforcement.Strict</c> adds to the write of one <c>DateTime</c> property (GitHub issue #330):
/// the code that wraps a value expression in a call of <c>DateTimeKindGuard</c>. A check exists only for a property that
/// resolves to <c>Strict</c> and declares a kind, so every other property is written by the code that it always had.
/// </summary>
/// <remarks>
/// The guard is the first step of the write. It validates the raw value, and the conversion of the declared kind, the
/// <c>Format</c> and the <c>AttributeValue</c> follow on the value it returns, so the text of a value that passes is the text of
/// <c>Lenient</c>. The generated code names the guard with its full name, so it needs no <c>using</c>.
/// </remarks>
internal sealed class DateTimeKindCheck
{
    private const string Guard = "Oproto.FluentDynamoDb.Utility.DateTimeKindGuard";

    private readonly string? _entityType;
    private readonly string _name;
    private readonly bool _hidesValue;

    private DateTimeKindCheck(DateTimeKind declared, string? entityType, string name, bool hidesValue)
    {
        Declared = declared;
        _entityType = entityType;
        _name = name;
        _hidesValue = hidesValue;
    }

    /// <summary>The kind that the property declares.</summary>
    public DateTimeKind Declared { get; }

    /// <summary>
    /// The check of a mapped property, or <c>null</c> when the property is not <c>Strict</c> or declares no kind (a <c>Strict</c>
    /// property without a declared kind is the build error DYNDB149, and no code of it is used).
    /// </summary>
    /// <param name="entity">The entity that holds the property.</param>
    /// <param name="property">The property.</param>
    public static DateTimeKindCheck? ForProperty(EntityModel entity, PropertyModel property)
    {
        if (property.EffectiveDateTimeEnforcement != DateTimeEnforcement.Strict || property.DateTimeKind is not { } kind)
        {
            return null;
        }
        return new DateTimeKindCheck(kind, entity.ClassName, property.PropertyName, PropertyMappingEmitter.HidesValue(property));
    }

    /// <summary>The check of a time-to-live property, or <c>null</c> when the property is not <c>Strict</c>. It needs no declared kind (decision D11).</summary>
    public static DateTimeKindCheck? ForTimeToLive(EntityModel entity, PropertyModel property)
    {
        if (property.EffectiveDateTimeEnforcement != DateTimeEnforcement.Strict)
        {
            return null;
        }
        return new DateTimeKindCheck(DateTimeKind.Utc, entity.ClassName, property.PropertyName, PropertyMappingEmitter.HidesValue(property));
    }

    /// <summary>The check of a typed key parameter of a generated method, or <c>null</c> when the key is not <c>Strict</c> or declares no kind.</summary>
    /// <param name="key">The key property.</param>
    /// <param name="parameterName">The name of the parameter of the generated method.</param>
    public static DateTimeKindCheck? ForArgument(PropertyModel key, string parameterName)
    {
        if (key.EffectiveDateTimeEnforcement != DateTimeEnforcement.Strict || key.DateTimeKind is not { } kind)
        {
            return null;
        }
        return new DateTimeKindCheck(kind, null, parameterName, false);
    }

    /// <summary>
    /// The check of a <c>DateTime</c> component of a computed key, or <c>null</c> when the component is not <c>Strict</c>, declares no
    /// kind (a <c>Strict</c> component without one is the build error DYNDB149) or is not a non-nullable <c>DateTime</c>. The component
    /// is an <c>[Extracted]</c> property (its kind is the argument of <c>[Extracted]</c>) or a mapped property (its kind is the
    /// argument of <c>[DynamoDbAttribute]</c>). The declared kind is an assertion about the value and never converts it: the key text
    /// is built from the value as it is, so the check is the only thing that <c>Strict</c> adds to the key.
    /// </summary>
    /// <param name="entity">The entity that holds the key.</param>
    /// <param name="component">The property that is a component of the key.</param>
    public static DateTimeKindCheck? ForKeyComponent(EntityModel entity, PropertyModel component)
    {
        if (component.EffectiveDateTimeEnforcement != DateTimeEnforcement.Strict
            || !ScalarConversionEmitter.IsDateTime(component.PropertyType))
        {
            return null;
        }
        var kind = component.ExtractedKey != null ? component.ExtractedKey.DateTimeKind : component.DateTimeKind;
        return kind is { } declared
            ? new DateTimeKindCheck(declared, entity.ClassName, component.PropertyName, hidesValue: false)
            : null;
    }
    /// <summary>
    /// Whether the property metadata carries <c>DateTimeEnforcement = Strict</c> for the expression translators (GitHub issue #330): the
    /// property is <c>Strict</c> and is a <c>DateTime</c>, <c>DateTime?</c>, a list of <c>DateTime</c> or a <c>Dictionary&lt;string, DateTime&gt;</c>
    /// that the mapper writes as a native attribute. A <c>[JsonBlob]</c> or <c>[BlobStorage]</c> property is serialized by its provider and
    /// is not checked, and a key component (<c>[Extracted]</c>) is checked where the key text is built, not here.
    /// </summary>
    /// <param name="property">The property.</param>
    public static bool EmitsEnforcementMetadata(PropertyModel property)
    {
        if (property.EffectiveDateTimeEnforcement != DateTimeEnforcement.Strict
            || property.ExtractedKey != null
            || property.ComplexType is { IsJsonBlob: true } or { IsBlobStorage: true })
        {
            return false;
        }
        if (ScalarConversionEmitter.IsDateTime(property.PropertyType.TrimEnd('?')))
        {
            return true;
        }
        if (property.ComplexType is { MapValueKind: MapValueKind.Scalar, MapValueType: { } mapValueType })
        {
            return ScalarConversionEmitter.IsDateTime(mapValueType);
        }
        return Utilities.CollectionTypeText.TryParse(property.PropertyType, out var kind, out _, out var element)
            && kind == Utilities.CollectionTypeKind.List
            && ScalarConversionEmitter.IsDateTime(element.TrimEnd('?'));
    }
    /// <summary>The expression of the declared kind, for example <c>DateTimeKind.Utc</c>.</summary>
    private string KindLiteral => $"DateTimeKind.{Declared}";

    /// <summary>Wraps the expression of a scalar value. The result is a <c>DateTime</c>, so a conversion call can follow it.</summary>
    /// <param name="valueExpression">The expression of the <c>DateTime</c> (already unwrapped from a nullable).</param>
    public string Require(string valueExpression)
    {
        return _entityType == null
            ? $"{Guard}.RequireArgument({valueExpression}, {KindLiteral}, {ScalarConversionEmitter.StringLiteral(_name)})"
            : $"{Guard}.Require({valueExpression}, {KindLiteral}, typeof({_entityType}), {ScalarConversionEmitter.StringLiteral(_name)})";
    }

    /// <summary>
    /// The statement that checks a <c>DateTime</c> parameter of a generated key builder, in the same place as the existing check of
    /// <c>default</c>. It throws an <see cref="System.ArgumentException"/> that names the parameter.
    /// </summary>
    /// <param name="parameterName">The name of the parameter as it is declared (it can start with <c>@</c>).</param>
    public string RequireParameterStatement(string parameterName)
    {
        return $"{Guard}.RequireArgument({parameterName}, {KindLiteral}, nameof({parameterName}));";
    }
    /// <summary>Wraps the expression of a time-to-live value (rejects <c>Unspecified</c> only).</summary>
    /// <param name="valueExpression">The expression of the <c>DateTime</c> (already unwrapped from a nullable).</param>
    public string RequireInstant(string valueExpression)
    {
        return $"{Guard}.RequireInstant({valueExpression}, typeof({_entityType}), {ScalarConversionEmitter.StringLiteral(_name)})";
    }

    /// <summary>Wraps the expression of one element of a list. The element lambda has the index <c>i</c>.</summary>
    /// <param name="valueExpression">The expression of the element.</param>
    public string RequireElement(string valueExpression)
    {
        return $"{Guard}.RequireElement({valueExpression}, {KindLiteral}, typeof({_entityType}), {ScalarConversionEmitter.StringLiteral(_name)}, i)";
    }

    /// <summary>Wraps the expression of one value of a map. The key is named in the message unless the property hides its values.</summary>
    /// <param name="valueExpression">The expression of the value.</param>
    /// <param name="keyExpression">The expression of the key.</param>
    public string RequireMapValue(string valueExpression, string keyExpression)
    {
        var includeKey = _hidesValue ? "false" : "true";
        return $"{Guard}.RequireMapValue({valueExpression}, {KindLiteral}, typeof({_entityType}), {ScalarConversionEmitter.StringLiteral(_name)}, {keyExpression}, {includeKey})";
    }
}
