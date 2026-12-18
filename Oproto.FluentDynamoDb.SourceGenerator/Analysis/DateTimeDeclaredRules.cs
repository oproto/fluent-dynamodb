using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;
/// <summary>
/// The compile-time rules of the <c>Declared</c> mode of <c>DateTimeEnforcement</c> (GitHub issue #330, specification section
/// 4.4). Every rule is a diagnostic: nothing is emitted, the generated code and the run-time behavior do not depend on the mode.
/// </summary>
/// <remarks>
/// <para>The mode of a rule is the effective mode of the property that holds the declaration (its argument, else the default of
/// its entity, else <c>Lenient</c>). <c>Lenient</c> reports nothing. <c>Declared</c> reports: DYNDB148 (a <c>DateTime</c> without
/// a declared kind, rules C1 to C3), DYNDB150 (a key component whose kind the key text cannot carry, C5), DYNDB152 (a pattern
/// that writes a zone the value does not have, C6a), DYNDB154 (a pattern that drops the zone of a <c>Local</c> value, C6b) and
/// DYNDB155 (<c>DateTimeKind</c> on a type that has no kind, C7). <c>Strict</c> reports the errors that correspond to the
/// escalating warnings: DYNDB149 for C1 to C3 (a mapped property, collection or key component without a declared kind) and DYNDB153 for C6a,
/// the warnings DYNDB154 and DYNDB155, and DYNDB158 (a nested type with a weaker mode, C10). A <c>Strict</c> key component gets
/// the errors too: DYNDB149 for an <c>[Extracted]</c> <c>DateTime</c> without a declared kind (rule C3) and DYNDB151 for a declared
/// <c>Local</c> or <c>Unspecified</c> component whose placeholder has no format specifier (rule C5).</para>
/// <para>C5, C6a and C6b apply to the key components of a computed table or index key (partition, sort, GSI and LSI keys), not
/// to a computed attribute that is not a key.</para>
/// <para>A nested <c>[DynamoDbEntity]</c> type is analyzed as an entity of its own, so it resolves its own setting. An
/// <c>[Extracted] DateTime?</c> is the error DYNDB132 and gets nothing from these rules.</para>
/// </remarks>
internal static class DateTimeDeclaredRules
{
    private static readonly Regex Placeholder = new(@"\{(\d+)(?::([^}]+))?\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    /// <summary>Runs the rules for an entity or a nested type.</summary>
    /// <param name="entity">The analyzed entity.</param>
    /// <param name="semanticModel">The semantic model of the entity's syntax tree.</param>
    /// <param name="report">Reports a diagnostic: the descriptor, the location and the message arguments.</param>
    public static void Analyze(EntityModel entity, SemanticModel semanticModel, Action<DiagnosticDescriptor, Location, object[]> report)
    {
        if (entity.Properties.All(p => p.EffectiveDateTimeEnforcement == DateTimeEnforcement.Lenient))
        {
            return;
        }
        foreach (var property in entity.Properties)
        {
            if (property.EffectiveDateTimeEnforcement == DateTimeEnforcement.Lenient || property.PropertyDeclaration == null)
            {
                continue;
            }
            if (semanticModel.GetDeclaredSymbol(property.PropertyDeclaration) is not IPropertySymbol symbol)
            {
                continue;
            }
            if (property.ExtractedKey != null)
            {
                AnalyzeExtracted(entity, property, symbol, report);
            }
            else if (property.HasAttributeMapping)
            {
                AnalyzeMapped(entity, property, symbol, report);
            }
        }
        foreach (var property in entity.Properties)
        {
            // Only a computed table or index key has key components. A computed attribute that is not a key is not a site
            if (property.ComputedKey?.Attribute != null
                && (property.IsPartitionKey || property.IsSortKey || property.IsPartOfGsi || property.IsPartOfLsi))
            {
                AnalyzeComputedKey(entity, property, property.ComputedKey, semanticModel, report);
            }
        }
    }
    // C1, C2, C6 and C7 for a mapped property
    private static void AnalyzeMapped(
        EntityModel entity, PropertyModel property, IPropertySymbol symbol, Action<DiagnosticDescriptor, Location, object[]> report)
    {
        var mode = property.EffectiveDateTimeEnforcement;
        // C10: a Strict parent and a [DynamoDbMap] type that resolves a weaker mode (the nested type keeps its own setting)
        if (mode == DateTimeEnforcement.Strict && PropertyTypeShapes.HasAttribute(symbol, "DynamoDbMapAttribute"))
        {
            var nested = DateTimeEnforcementAnalysis.SummarizeNested(symbol.Type);
            if (nested.TypeName != null && nested.HasDateTime && nested.Weakest != DateTimeEnforcement.Strict)
            {
                report(DiagnosticDescriptors.NestedTypeWeakerEnforcement,
                    property.PropertyDeclaration!.Identifier.GetLocation(),
                    new object[] { property.PropertyName, entity.ClassName, nested.TypeName, nested.Weakest.ToString() });
            }
        }
        var shape = DateTimeEnforcementAnalysis.Classify(symbol.Type);
        if (shape == DateTimeEnforcementAnalysis.DateTimeShape.NotDateTime)
        {
            ReportKindHasNoEffect(entity, property.PropertyName, symbol, property.DateTimeKindArgument, mode, report);
            return;
        }
        if (shape == DateTimeEnforcementAnalysis.DateTimeShape.UnsupportedCollection || property.ComplexType?.IsTtl == true)
        {
            // An unsupported collection has its own error. A [TimeToLive] property ignores the declared kind (C4)
            return;
        }
        if (property.DateTimeKindArgument == null)
        {
            if (mode != DateTimeEnforcement.Lenient)
            {
                // C1 and C2: a warning in Declared and an error in Strict (a Strict property needs a kind to check against)
                report(mode == DateTimeEnforcement.Strict
                        ? DiagnosticDescriptors.DateTimeWithoutDeclaredKindStrict
                        : DiagnosticDescriptors.DateTimeWithoutDeclaredKind,
                    property.PropertyDeclaration!.Identifier.GetLocation(),
                    new object[] { "Property", property.PropertyName, entity.ClassName, "its [DynamoDbAttribute]" });
            }
            return;
        }
        // C6: the Format of a scalar. A collection does not apply its Format to the elements, and an [Encrypted] property does
        // not use its Format. A Format that could not be read, or is empty, is not applied either
        if (property.DateTimeKind is not { } kind
            || string.IsNullOrEmpty(property.Format)
            || property.Security?.IsEncrypted == true
            || !IsDateTimeScalar(symbol.Type))
        {
            return;
        }
        ReportPattern(
            "Property", property.PropertyName, entity.ClassName, kind, property.Format!, mode,
            property.PropertyDeclaration!.Identifier.GetLocation(), report);
    }
    // C3 and C7 for an [Extracted] key component
    private static void AnalyzeExtracted(
        EntityModel entity, PropertyModel property, IPropertySymbol symbol, Action<DiagnosticDescriptor, Location, object[]> report)
    {
        // A nullable component is the error DYNDB132 and gets nothing from this feature
        if (DateTimeEnforcementAnalysis.IsNullableValueType(symbol.Type))
        {
            return;
        }
        var extracted = property.ExtractedKey!;
        var mode = property.EffectiveDateTimeEnforcement;
        if (symbol.Type.SpecialType == SpecialType.System_DateTime)
        {
            if (extracted.DateTimeKindArgument == null && mode != DateTimeEnforcement.Lenient && extracted.Attribute != null)
            {
                // C3: a warning in Declared and an error in Strict (a Strict key component needs a kind to check against)
                report(mode == DateTimeEnforcement.Strict
                        ? DiagnosticDescriptors.DateTimeWithoutDeclaredKindStrict
                        : DiagnosticDescriptors.DateTimeWithoutDeclaredKind,
                    extracted.Attribute.GetLocation(),
                    new object[] { "Key component", property.PropertyName, entity.ClassName, "its [Extracted]" });
            }
            return;
        }
        if (DateTimeEnforcementAnalysis.Classify(symbol.Type) == DateTimeEnforcementAnalysis.DateTimeShape.NotDateTime)
        {
            ReportKindHasNoEffect(entity, property.PropertyName, symbol, extracted.DateTimeKindArgument, mode, report);
        }
    }
    // C7: DateTimeKind is written on a type that has no kind. A warning in Declared and Strict
    private static void ReportKindHasNoEffect(
        EntityModel entity,
        string propertyName,
        IPropertySymbol symbol,
        AttributeArgumentSyntax? kindArgument,
        DateTimeEnforcement mode,
        Action<DiagnosticDescriptor, Location, object[]> report)
    {
        if (kindArgument == null || mode == DateTimeEnforcement.Lenient)
        {
            return;
        }
        report(DiagnosticDescriptors.DateTimeKindHasNoEffect,
            kindArgument.GetLocation(),
            new object[] { propertyName, entity.ClassName, symbol.Type.ToDisplayString() });
    }
    // C5, C6a and C6b for the DateTime components of a [Computed] key. One diagnostic for each (component, key) pair, on the
    // [Computed] attribute that holds the placeholder
    private static void AnalyzeComputedKey(
        EntityModel entity,
        PropertyModel keyProperty,
        ComputedKeyModel computed,
        SemanticModel semanticModel,
        Action<DiagnosticDescriptor, Location, object[]> report)
    {
        var location = computed.Attribute!.GetLocation();
        var placeholders = ReadPlaceholders(computed);
        for (var index = 0; index < computed.SourceProperties.Length; index++)
        {
            var component = entity.Properties.FirstOrDefault(p => p.PropertyName == computed.SourceProperties[index]);
            if (component?.PropertyDeclaration == null
                || component.EffectiveDateTimeEnforcement == DateTimeEnforcement.Lenient
                || semanticModel.GetDeclaredSymbol(component.PropertyDeclaration) is not IPropertySymbol symbol
                || symbol.Type.SpecialType != SpecialType.System_DateTime)
            {
                continue;
            }
            var kind = component.ExtractedKey != null ? component.ExtractedKey.DateTimeKind : component.DateTimeKind;
            if (kind is not { } declared)
            {
                // No declared kind: C1 or C3 owns the component, and its pattern is not classified
                continue;
            }
            var mode = component.EffectiveDateTimeEnforcement;
            foreach (var specifier in placeholders.Where(p => p.Index == index).Select(p => p.Specifier))
            {
                if (specifier == null)
                {
                    // C5: the key text of a component without a specifier ends in a literal Z. A warning in Declared, an error in Strict
                    if (declared != DateTimeKind.Utc)
                    {
                        report(mode == DateTimeEnforcement.Strict
                                ? DiagnosticDescriptors.KeyComponentKindNotCarriedByKeyTextStrict
                                : DiagnosticDescriptors.KeyComponentKindNotCarriedByKeyText, location,
                            new object[] { component.PropertyName, entity.ClassName, declared.ToString() });
                        break;
                    }
                }
                else if (ReportPattern("Key component", component.PropertyName, entity.ClassName, declared, specifier, mode, location, report))
                {
                    break;
                }
            }
        }
    }
    // The placeholders of the key, in order. The Separator form has one placeholder without a specifier for each source property
    private static List<(int Index, string? Specifier)> ReadPlaceholders(ComputedKeyModel computed)
    {
        var result = new List<(int, string?)>();
        if (string.IsNullOrEmpty(computed.Format))
        {
            for (var i = 0; i < computed.SourceProperties.Length; i++)
            {
                result.Add((i, null));
            }
            return result;
        }
        foreach (Match match in Placeholder.Matches(computed.Format!))
        {
            if (int.TryParse(match.Groups[1].Value, out var index))
            {
                result.Add((index, match.Groups[2].Success ? match.Groups[2].Value : null));
            }
        }
        return result;
    }
    // C6a and C6b: classifies a pattern for a declared kind and reports a false claim (Declared) or a zone loss (Declared and
    // Strict). Returns true when a diagnostic was reported
    private static bool ReportPattern(
        string subject,
        string name,
        string entityName,
        DateTimeKind kind,
        string pattern,
        DateTimeEnforcement mode,
        Location location,
        Action<DiagnosticDescriptor, Location, object[]> report)
    {
        var zoneClass = DateTimeFormatClassifier.Classify(pattern, out var zoneToken);
        switch (DateTimeFormatClassifier.Verdict(zoneClass, kind))
        {
            case ZoneVerdict.FalseClaim:
                report(mode == DateTimeEnforcement.Strict
                        ? DiagnosticDescriptors.FormatWritesFalseZoneStrict
                        : DiagnosticDescriptors.FormatWritesFalseZone,
                    location,
                    new object[] { subject, name, entityName, kind.ToString(), pattern, FalseClaimPhrase(zoneClass, zoneToken) });
                return true;
            case ZoneVerdict.ZoneLoss:
                report(DiagnosticDescriptors.FormatDropsZoneOfLocalValue, location,
                    new object[]
                    {
                        subject, name, entityName, pattern,
                        zoneClass == ZoneClass.V ? "converts the value to UTC and writes no zone" : "writes no zone"
                    });
                return true;
            default:
                return false;
        }
    }
    private static string FalseClaimPhrase(ZoneClass zoneClass, string? zoneToken) => zoneClass switch
    {
        ZoneClass.C when zoneToken != null => $"writes the zone word '{zoneToken}' without converting the value",
        ZoneClass.C => "writes a literal Z or GMT without converting the value",
        ZoneClass.O => "writes the offset of this machine for an Unspecified value",
        _ => "converts an Unspecified value by the time zone of this machine"
    };
    // A DateTime or a DateTime? (a collection does not apply its Format)
    private static bool IsDateTimeScalar(ITypeSymbol type) =>
        PropertyTypeShapes.UnwrapNullable(type).SpecialType == SpecialType.System_DateTime;
}
