using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;
/// <summary>
/// Reads <c>[BlindIndex]</c> and validates the blind indexes of a table entity (BIDX001 to BIDX007, BIDX009 and BIDX010).
/// BIDX008 (a type that is not a table entity) is reported by <c>BlindIndexTypeAnalyzer</c> and BIDX011 (a projection) by
/// <see cref="ProjectionModelAnalyzer"/>. Nothing here emits code: the analysis only checks the declaration and records it in the
/// property models (<see cref="PropertyModel.BlindIndex"/> and the reverse link <see cref="PropertyModel.BoundBlindIndexes"/>).
/// </summary>
internal static class BlindIndexAnalyzer
{
    internal const int MinBits = 8;
    internal const int MaxBits = 256;
    internal const int MaxProviderLength = 64;
    internal static readonly HashSet<string> Normalizations = new(StringComparer.Ordinal)
    {
        "None", "Trim", "AsciiLowercase", "Email", "DigitsOnly"
    };
    /// <summary>
    /// Reads the <c>[BlindIndex]</c> attribute of a property with the semantic model, so that a constant, <c>nameof</c>, a
    /// concatenation and a static import give the same value as a literal. An argument that cannot be read is reported with
    /// DYNDB159 and keeps its default. Returns null when the property has no <c>[BlindIndex]</c>.
    /// </summary>
    public static BlindIndexModel? Read(
        PropertyDeclarationSyntax propertyDecl, PropertyModel property, SemanticModel semanticModel, AttributeArgumentReader reader)
    {
        var attribute = propertyDecl.AttributeLists
            .SelectMany(list => list.Attributes)
            .FirstOrDefault(IsBlindIndexAttribute);
        if (attribute == null)
        {
            return null;
        }
        var model = new BlindIndexModel
        {
            PropertyName = property.PropertyName,
            Label = property.AttributeName,
            Location = attribute.GetLocation()
        };
        if (attribute.ArgumentList == null)
        {
            return model;
        }
        foreach (var argument in attribute.ArgumentList.Arguments)
        {
            switch (argument.NameEquals?.Name.Identifier.ValueText)
            {
                case "Source":
                    model.SourcePropertyName = reader.ReadString(argument, "BlindIndex");
                    break;
                case "KeyVersion":
                    model.KeyVersion = reader.ReadInt(argument, "BlindIndex") ?? model.KeyVersion;
                    break;
                case "Provider":
                    model.ProviderName = reader.ReadString(argument, "BlindIndex");
                    break;
                case "Normalization":
                    var name = reader.ReadEnumName(argument, "BlindIndex", "BlindIndexNormalization", "Normalization");
                    if (name != null && Normalizations.Contains(name))
                    {
                        model.Normalization = name;
                    }
                    break;
                case "Bits":
                    model.Bits = reader.ReadInt(argument, "BlindIndex") ?? model.Bits;
                    break;
            }
        }
        return model;
    }
    private static bool IsBlindIndexAttribute(AttributeSyntax attribute)
    {
        var name = attribute.Name.ToString();
        return name == "BlindIndexAttribute" || name == "BlindIndex"
            || name.EndsWith(".BlindIndexAttribute", StringComparison.Ordinal) || name.EndsWith(".BlindIndex", StringComparison.Ordinal);
    }
    /// <summary>
    /// Validates the blind indexes of a table entity and sets the reverse link on the source properties. Call it after the
    /// indexes and their projections are resolved. A declaration with an error is marked invalid and is not linked.
    /// </summary>
    public static void Validate(EntityModel entity, Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        var indexProperties = entity.Properties.Where(p => p.BlindIndex != null).ToArray();
        if (indexProperties.Length == 0)
        {
            return;
        }
        foreach (var property in indexProperties)
        {
            ValidateDeclaration(entity, property, property.BlindIndex!, report);
        }
        ReportDuplicates(indexProperties, report);
        foreach (var property in indexProperties.Where(p => p.BlindIndex!.IsValid))
        {
            var model = property.BlindIndex!;
            var location = model.Location ?? property.PropertyDeclaration?.Identifier.GetLocation();
            if (!property.IsPartOfGsi)
            {
                // Information only: a filter on the index is valid
                report(DiagnosticDescriptors.BlindIndexWithoutGsi, location, new object[] { property.PropertyName });
            }
            ValidateProjections(entity, property, model, location, report);
        }
        // The reverse link: the valid indexes of each source, by key version
        var sources = indexProperties
            .Where(p => p.BlindIndex!.IsValid)
            .GroupBy(p => p.BlindIndex!.SourcePropertyName!, StringComparer.Ordinal);
        foreach (var group in sources)
        {
            var source = entity.Properties.First(p => p.PropertyName == group.Key);
            source.BoundBlindIndexes = group.Select(p => p.BlindIndex!).OrderBy(i => i.KeyVersion).ToArray();
        }
    }
    private static void ValidateDeclaration(
        EntityModel entity, PropertyModel property, BlindIndexModel model, Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        var location = model.Location ?? property.PropertyDeclaration?.Identifier.GetLocation();
        var name = property.PropertyName;
        // BIDX001: a string, mapped with [DynamoDbAttribute]
        if (!IsString(property) || !property.HasAttributeMapping)
        {
            model.IsValid = false;
            report(DiagnosticDescriptors.BlindIndexPropertyInvalid, location, new object[] { name });
        }
        // BIDX004: attributes that give the property another storage form or role
        foreach (var conflict in ConflictingAttributes(property))
        {
            model.IsValid = false;
            report(DiagnosticDescriptors.BlindIndexAttributeConflict, location, new object[] { name, conflict });
        }
        // BIDX005: ranges
        if (model.Bits < MinBits || model.Bits > MaxBits)
        {
            model.IsValid = false;
            report(DiagnosticDescriptors.BlindIndexValueOutOfRange, location,
                new object[] { name, "Bits", model.Bits.ToString(System.Globalization.CultureInfo.InvariantCulture), "use 8 to 256" });
        }
        if (model.KeyVersion < 1)
        {
            model.IsValid = false;
            report(DiagnosticDescriptors.BlindIndexValueOutOfRange, location,
                new object[] { name, "KeyVersion", model.KeyVersion.ToString(System.Globalization.CultureInfo.InvariantCulture), "use 1 to 2147483647" });
        }
        if (model.ProviderName != null && (string.IsNullOrWhiteSpace(model.ProviderName) || model.ProviderName.Length > MaxProviderLength))
        {
            model.IsValid = false;
            var reason = string.IsNullOrWhiteSpace(model.ProviderName) ? "empty or white space" : "longer than 64 characters";
            report(DiagnosticDescriptors.BlindIndexValueOutOfRange, location,
                new object[] { name, "Provider", $"({reason})", "use a name of 1 to 64 characters, or omit it for the default provider" });
        }
        // BIDX006: the source
        if (model.SourcePropertyName == null)
        {
            model.IsValid = false;
            report(DiagnosticDescriptors.BlindIndexSourceMissing, location, new object[] { name });
            return;
        }
        // BIDX004: the property is its own source (reported there, not as a missing source)
        if (model.SourcePropertyName == property.PropertyName)
        {
            model.IsValid = false;
            report(DiagnosticDescriptors.BlindIndexAttributeConflict, location, new object[] { name, "itself as its Source" });
            return;
        }
        // BIDX002 and BIDX003: the source is a mapped string property that is [Encrypted]
        var source = entity.Properties.FirstOrDefault(p => p.PropertyName == model.SourcePropertyName);
        if (source == null || !source.HasAttributeMapping || !IsString(source) || source.IsRelatedEntity)
        {
            model.IsValid = false;
            report(DiagnosticDescriptors.BlindIndexSourceNotFound, location,
                new object[] { name, model.SourcePropertyName, entity.ClassName });
        }
        else if (source.Security?.IsEncrypted != true)
        {
            model.IsValid = false;
            report(DiagnosticDescriptors.BlindIndexSourceNotEncrypted, location, new object[] { name, source.PropertyName });
        }
    }
    private static void ReportDuplicates(PropertyModel[] indexProperties, Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        // BIDX007: one bound index per (source, key version), and one attribute name per blind index
        var firstByVersion = new Dictionary<(string Source, int Version), PropertyModel>();
        var firstByLabel = new Dictionary<string, PropertyModel>(StringComparer.Ordinal);
        foreach (var property in indexProperties)
        {
            var model = property.BlindIndex!;
            var location = model.Location ?? property.PropertyDeclaration?.Identifier.GetLocation();
            if (model.SourcePropertyName != null && model.KeyVersion >= 1)
            {
                var key = (model.SourcePropertyName, model.KeyVersion);
                if (firstByVersion.TryGetValue(key, out var first))
                {
                    model.IsValid = false;
                    first.BlindIndex!.IsValid = false;
                    report(DiagnosticDescriptors.BlindIndexDuplicate, location, new object[]
                    {
                        first.PropertyName, property.PropertyName,
                        $"of '{model.SourcePropertyName}' both use key version {model.KeyVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)}: a search by it would be ambiguous"
                    });
                }
                else
                {
                    firstByVersion[key] = property;
                }
            }
            if (model.Label.Length > 0)
            {
                if (firstByLabel.TryGetValue(model.Label, out var first))
                {
                    model.IsValid = false;
                    first.BlindIndex!.IsValid = false;
                    report(DiagnosticDescriptors.BlindIndexDuplicate, location, new object[]
                    {
                        first.PropertyName, property.PropertyName,
                        $"both have the attribute name '{model.Label}', which is hashed into the index: use a different [DynamoDbAttribute] name for each"
                    });
                }
                else
                {
                    firstByLabel[model.Label] = property;
                }
            }
        }
    }
    private static void ValidateProjections(
        EntityModel entity, PropertyModel property, BlindIndexModel model, Location? location,
        Action<DiagnosticDescriptor, Location?, object[]> report)
    {
        // BIDX010: the index that serves the search must project the source (the re-check needs it)
        var source = entity.Properties.FirstOrDefault(p => p.PropertyName == model.SourcePropertyName);
        if (source == null)
        {
            return;
        }
        foreach (var index in entity.Indexes)
        {
            if (index.PartitionKeyProperty != property.PropertyName && index.SortKeyProperty != property.PropertyName)
            {
                continue;
            }
            var projectsSource = index.ProjectionType switch
            {
                ProjectionType.KeysOnly => false,
                ProjectionType.Include => index.ProjectedProperties.Contains(source.AttributeName, StringComparer.Ordinal),
                _ => true
            };
            if (!projectsSource)
            {
                model.IsValid = false;
                report(DiagnosticDescriptors.BlindIndexSourceNotProjected, location,
                    new object[] { property.PropertyName, index.IndexName, source.PropertyName });
            }
        }
    }
    private static bool IsString(PropertyModel property) => property.PropertyType.TrimEnd('?') is "string" or "System.String" or "String";
    private static IEnumerable<string> ConflictingAttributes(PropertyModel property)
    {
        if (property.Security?.IsEncrypted == true) yield return "[Encrypted]";
        if (property.IsPartitionKey) yield return "[PartitionKey]";
        if (property.IsSortKey) yield return "[SortKey]";
        if (property.IsComputed) yield return "[Computed]";
        if (property.IsExtracted) yield return "[Extracted]";
        if (property.ComplexType?.IsBlobStorage == true) yield return "[BlobStorage]";
        if (property.ComplexType?.IsJsonBlob == true) yield return "[JsonBlob]";
        if (property.ComplexType?.IsMap == true) yield return "[DynamoDbMap]";
        if (property.ComplexType?.IsTtl == true) yield return "[TimeToLive]";
        if (property.HasCoordinateStorage || property.SpatialIndexType != null || property.PropertyType.Contains("GeoLocation"))
        {
            yield return "a spatial property";
        }
        if (property.IsRelatedEntity) yield return "[RelatedEntity]";
    }
}
