using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.Utilities;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Property-level emit functions shared by the entity mapper and, in later stages, the projection mapper.
/// The functions read their inputs from a <see cref="MappingTarget"/> and not from an entity model.
/// </summary>
internal static partial class PropertyMappingEmitter
{
    /// <summary>
    /// Writes the <c>using</c> directives shared by every generated mapper file.
    /// </summary>
    /// <param name="sb">The StringBuilder to append generated code to.</param>
    /// <param name="hasGeospatial">Whether to add the geospatial namespaces.</param>
    internal static void EmitUsings(StringBuilder sb, bool hasGeospatial)
    {
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.IO;");
        sb.AppendLine("using System.Linq;");
        sb.AppendLine("using System.Runtime.CompilerServices;");
        sb.AppendLine("using System.Threading;");
        sb.AppendLine("using System.Threading.Tasks;");
        sb.AppendLine("using Amazon.DynamoDBv2.Model;");
        sb.AppendLine("using Oproto.FluentDynamoDb;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Logging;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Entities;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Metadata;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Hydration;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Providers.Encryption;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Providers.BlobStorage;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Mapping;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Context;");

        // Add geospatial using statements if needed
        if (hasGeospatial)
        {
            sb.AppendLine("using Oproto.FluentDynamoDb.Geospatial.GeoHash;");
            sb.AppendLine("using Oproto.FluentDynamoDb.Geospatial.S2;");
            sb.AppendLine("using Oproto.FluentDynamoDb.Geospatial.H3;");
        }
    }

    /// <summary>
    /// Returns whether reading or writing the property needs an async mapper
    /// (an encrypted property or a blob storage property).
    /// </summary>
    internal static bool RequiresAsync(PropertyModel property)
    {
        return property.Security?.IsEncrypted == true || property.ComplexType?.IsBlobStorage == true;
    }

    /// <summary>
    /// Returns every stored attribute the read emitters touch for a property: the attribute name and, for a
    /// <c>GeoLocation</c> with coordinate storage, the latitude and longitude attribute names (the exact
    /// coordinates are read first, and without them the location is rebuilt from the spatial index value).
    /// Returns nothing for a property without an attribute mapping, such as an <c>[Extracted]</c> property.
    /// </summary>
    internal static IReadOnlyList<string> ReadAttributeNames(PropertyModel property)
    {
        var names = new List<string>();
        if (!property.HasAttributeMapping)
        {
            return names;
        }

        names.Add(property.AttributeName);
        if (IsGeoLocationType(property.PropertyType) && property.HasCoordinateStorage)
        {
            names.Add(property.LatitudeAttributeName!);
            names.Add(property.LongitudeAttributeName!);
        }

        return names;
    }

    /// <summary>
    /// Writes the extraction of each extracted key property from its source key property.
    /// </summary>
    /// <param name="sb">The StringBuilder to append generated code to.</param>
    /// <param name="extracted">The properties marked <c>[Extracted]</c>.</param>
    /// <param name="target">The mapping target that owns the properties.</param>
    internal static void EmitExtractedKeys(StringBuilder sb, IEnumerable<PropertyModel> extracted, MappingTarget target)
    {
        foreach (var extractedProperty in extracted)
        {
            GenerateExtractedKeyLogic(sb, extractedProperty, target);
        }
    }

    private static void GenerateTtlPropertyFromAttributeValue(StringBuilder sb, PropertyModel property, MappingTarget target, string itemVariableName = "item")
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var propertyType = property.PropertyType;
        var baseType = GetBaseType(propertyType);
        var varName = attributeName.ToLowerInvariant().Replace("-", "").Replace("_", "");

        sb.AppendLine($"            // Convert TTL property {propertyName} from Unix epoch seconds");
        sb.AppendLine($"            if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {varName}Value) && {varName}Value.N != null)");
        sb.AppendLine("            {");
        sb.AppendLine("                try");
        sb.AppendLine("                {");

        if (baseType == "DateTime" || baseType == "System.DateTime")
        {
            // DateTime TTL reconstruction
            sb.AppendLine($"                    var seconds = {ScalarConversionEmitter.TtlSecondsRead($"{varName}Value")};");
            sb.AppendLine("                    var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);");
            sb.AppendLine($"                    entity.{escapedPropertyName} = {ScalarConversionEmitter.TtlDateTimeRead()};");
        }
        else if (baseType == "DateTimeOffset" || baseType == "System.DateTimeOffset")
        {
            // DateTimeOffset TTL reconstruction
            sb.AppendLine($"                    var seconds = {ScalarConversionEmitter.TtlSecondsRead($"{varName}Value")};");
            sb.AppendLine($"                    entity.{escapedPropertyName} = {ScalarConversionEmitter.TtlDateTimeOffsetRead()};");
        }

        sb.AppendLine("                }");
        sb.AppendLine("                catch (Exception ex)");
        sb.AppendLine("                {");
        EmitSanitizedCatch(sb, property, "                    ");
        sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"                        typeof({target.TypeName}),");
        sb.AppendLine($"                        \"{propertyName}\",");
        sb.AppendLine($"                        {varName}Value,");
        sb.AppendLine($"                        typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine("                        ex)");
        // The seconds of a sensitive TTL property are its value: they stay out of the context
        if (!HidesValue(property))
        {
            sb.AppendLine($"                        .WithContext(\"TtlValue\", {varName}Value.N ?? \"<null>\")");
        }
        sb.AppendLine($"                        .WithContext(\"Operation\", \"TtlDeserialization\");");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    internal static void EmitRead(StringBuilder sb, PropertyModel property, MappingTarget target)
    {
        // Delegate to the shared property deserialization method
        // This ensures consistent behavior between single-item and multi-item FromDynamoDb methods
        GeneratePropertyDeserializationShared(sb, property, target, "item", "            ");
    }

    /// <summary>
    /// Shared property deserialization logic that can be used by both single-item and multi-item
    /// FromDynamoDb methods. This is the single source of truth for property deserialization.
    /// </summary>
    /// <param name="sb">The StringBuilder to append generated code to.</param>
    /// <param name="property">The property model containing metadata about the property.</param>
    /// <param name="target">The mapping target (entity or, later, projection source) that owns the property.</param>
    /// <param name="itemVariableName">The variable name for the DynamoDB item dictionary (e.g., "item" or "primaryItem").</param>
    /// <param name="indentation">The indentation string to use for generated code.</param>
    /// <param name="nestedOptionsExpression">The expression that the nested entity mappers of a <c>[DynamoDbMap]</c> property get as their options.</param>
    internal static void GeneratePropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string itemVariableName,
        string indentation,
        string nestedOptionsExpression = "options")
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var varName = propertyName.ToLowerInvariant() + "Value";

        // A blind index property is a hash of its source and reads back null, whatever the item holds
        if (property.IsEmittedBlindIndex)
        {
            BlindIndexEmitter.EmitReadNull(sb, property, indentation);
            return;
        }

        // Handle constant key properties — validate incoming value, skip property assignment
        if (property.IsConstantKey)
        {
            var attrVarName = propertyName.ToLowerInvariant() + "Attr";
            sb.AppendLine($"{indentation}if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {attrVarName}))");
            sb.AppendLine($"{indentation}{{");
            sb.AppendLine($"{indentation}    if (!string.Equals({attrVarName}.S, \"{MapperGenerator.EscapeString(property.ConstantKeyValue!)}\", StringComparison.Ordinal))");
            sb.AppendLine($"{indentation}    {{");
            sb.AppendLine($"{indentation}        options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.ConstantKeyValidationMismatch,");
            sb.AppendLine($"{indentation}            \"Expected constant key '{{AttributeName}}' = \\\"{{ExpectedValue}}\\\" but got \\\"{{ActualValue}}\\\"\",");
            sb.AppendLine($"{indentation}            \"{attributeName}\", \"{MapperGenerator.EscapeString(property.ConstantKeyValue!)}\", {(HidesValue(property) ? "\"[redacted]\"" : attrVarName + ".S")});");
            sb.AppendLine($"{indentation}    }}");
            sb.AppendLine($"{indentation}}}");
            sb.AppendLine($"{indentation}else");
            sb.AppendLine($"{indentation}{{");
            sb.AppendLine($"{indentation}    options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.ConstantKeyAttributeMissing,");
            sb.AppendLine($"{indentation}        \"Expected constant key attribute '{{AttributeName}}' was missing from item\",");
            sb.AppendLine($"{indentation}        \"{attributeName}\");");
            sb.AppendLine($"{indentation}}}");
            // No property assignment — expression-body has no setter,
            // read-only auto-property is set by initializer
            return;
        }

        // Handle read-only key properties with non-const references — skip assignment entirely
        if (property.IsReadOnlyKeyProperty)
        {
            // No property assignment — read-only key property with non-compile-time-constant value.
            // FDDB126 diagnostic prevents this entity from compiling, but this guard ensures
            // no uncompilable assignment is generated if the diagnostic severity is ever downgraded.
            return;
        }

        // Handle GeoLocation properties (requires geospatial package)
        if (IsGeoLocationType(property.PropertyType) && target.HasGeospatialPackage)
        {
            GenerateGeoLocationPropertyDeserializationShared(sb, property, target, itemVariableName, indentation);
            return;
        }

        // Handle TTL properties (Time-To-Live)
        if (property.ComplexType?.IsTtl == true)
        {
            GenerateTtlPropertyDeserializationShared(sb, property, target, itemVariableName, indentation);
            return;
        }

        // Handle JSON blob properties
        if (property.ComplexType?.IsJsonBlob == true)
        {
            GenerateJsonBlobPropertyDeserializationShared(sb, property, target, itemVariableName, indentation);
            return;
        }

        // Handle Map properties (Dictionary types or nested entities)
        if (property.ComplexType?.IsMap == true)
        {
            GenerateMapPropertyDeserializationShared(sb, property, target, itemVariableName, indentation, nestedOptionsExpression);
            return;
        }

        // Handle List<T> with [DynamoDbMap] - lists of nested entities
        if (property.ComplexType?.IsListOfMaps == true)
        {
            GenerateListOfMapsPropertyDeserializationShared(sb, property, target, itemVariableName, indentation, nestedOptionsExpression);
            return;
        }

        // Handle collection properties
        if (property.IsCollection)
        {
            GenerateCollectionPropertyDeserializationShared(sb, property, target, itemVariableName, indentation);
            return;
        }

        // Handle primitive and simple types
        GeneratePrimitivePropertyDeserializationShared(sb, property, target, itemVariableName, indentation);
    }

    /// <summary>
    /// Generates deserialization code for GeoLocation properties.
    /// </summary>
    private static void GenerateGeoLocationPropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string itemVariableName,
        string indentation)
    {
        // Delegate to existing method with standard parameters for now
        // This can be fully parameterized in a future iteration
        GenerateGeoLocationPropertyFromAttributeValue(sb, property, target, itemVariableName);
    }

    /// <summary>
    /// Generates deserialization code for TTL properties.
    /// </summary>
    private static void GenerateTtlPropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string itemVariableName,
        string indentation)
    {
        // Delegate to existing method with standard parameters for now
        GenerateTtlPropertyFromAttributeValue(sb, property, target, itemVariableName);
    }

    /// <summary>
    /// Generates deserialization code for JsonBlob properties.
    /// </summary>
    private static void GenerateJsonBlobPropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string itemVariableName,
        string indentation)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var baseType = GetBaseType(property.PropertyType);
        var varName = propertyName.ToLowerInvariant() + "Value";

        sb.AppendLine($"{indentation}// Deserialize JSON blob property {propertyName}");
        sb.AppendLine($"{indentation}if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {varName}))");
        sb.AppendLine($"{indentation}{{");
        sb.AppendLine($"{indentation}    if (options?.JsonSerializer == null)");
        sb.AppendLine($"{indentation}    {{");
        sb.AppendLine($"{indentation}        throw new InvalidOperationException(");
        sb.AppendLine($"{indentation}            \"Property '{propertyName}' has [JsonBlob] attribute but no JSON serializer is configured. \" +");
        sb.AppendLine($"{indentation}            \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine();
        sb.AppendLine($"{indentation}    try");
        sb.AppendLine($"{indentation}    {{");
        sb.AppendLine($"{indentation}        if ({varName}.S != null)");
        sb.AppendLine($"{indentation}        {{");
        sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = options.JsonSerializer.Deserialize<{baseType}>({varName}.S);");
        sb.AppendLine($"{indentation}        }}");
        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}    catch (Exception ex)");
        sb.AppendLine($"{indentation}    {{");
        EmitSanitizedCatch(sb, property, $"{indentation}        ");
        sb.AppendLine($"{indentation}        throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"{indentation}            typeof({target.TypeName}),");
        sb.AppendLine($"{indentation}            \"{propertyName}\",");
        sb.AppendLine($"{indentation}            {varName},");
        sb.AppendLine($"{indentation}            typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine($"{indentation}            ex)");
        sb.AppendLine($"{indentation}            .WithContext(\"SerializerType\", \"RuntimeConfigured\")");
        sb.AppendLine($"{indentation}            .WithContext(\"PropertyType\", \"{baseType}\")");
        sb.AppendLine($"{indentation}            .WithContext(\"Operation\", \"JsonDeserialization\");");
        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}}}");
    }

    /// <summary>
    /// How the values of a map property are converted. The analysis classifies a dictionary from its type symbol
    /// (<see cref="ComplexTypeInfo.MapValueKind"/>). A model built without a semantic model falls back to the type text.
    /// <see cref="MapValueKind.None"/> is a nested entity.
    /// </summary>
    internal static MapValueKind ResolveMapValueKind(PropertyModel property)
    {
        var classified = property.ComplexType?.MapValueKind ?? MapValueKind.None;
        if (classified != MapValueKind.None)
        {
            return classified;
        }
        var propertyType = property.PropertyType;
        if (propertyType.Contains("Dictionary<string, string>") || propertyType.Contains("Dictionary<System.String, System.String>"))
        {
            return MapValueKind.String;
        }
        if (propertyType.Contains("Dictionary<string, object>") || propertyType.Contains("Dictionary<System.String, System.Object>"))
        {
            return MapValueKind.Object;
        }
        if (propertyType.Contains("Dictionary<string, AttributeValue>")
            || propertyType.Contains("Dictionary<System.String, Amazon.DynamoDBv2.Model.AttributeValue>")
            || propertyType.Contains("Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>"))
        {
            return MapValueKind.AttributeValue;
        }
        return MapValueKind.None;
    }
    /// <summary>
    /// Generates deserialization code for DynamoDbMap properties (nested entities or dictionaries).
    /// </summary>
    private static void GenerateMapPropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string itemVariableName,
        string indentation,
        string nestedOptionsExpression)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var propertyType = property.PropertyType;
        var varName = propertyName.ToLowerInvariant() + "Value";

        sb.AppendLine($"{indentation}// Deserialize DynamoDbMap property {propertyName}");
        sb.AppendLine($"{indentation}if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {varName}) && {varName}.M != null)");
        sb.AppendLine($"{indentation}{{");
        
        // Generate logging for Map conversion
        sb.Append(LoggingCodeGenerator.GenerateMapConversionLogging(propertyName, $"{varName}.M.Count", "FromDynamoDb"));
        
        sb.AppendLine($"{indentation}    try");
        sb.AppendLine($"{indentation}    {{");

        var mapKind = ResolveMapValueKind(property);
        if (mapKind == MapValueKind.String)
        {
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = {varName}.M.ToDictionary(");
            sb.AppendLine($"{indentation}            kvp => kvp.Key,");
            sb.AppendLine($"{indentation}            kvp => {ScalarConversionEmitter.DictionaryStringValueRead("kvp.Value")});");
        }
        else if (mapKind == MapValueKind.Object)
        {
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = {varName}.M.ToDictionary(");
            sb.AppendLine($"{indentation}            kvp => kvp.Key,");
            sb.AppendLine($"{indentation}            kvp => {ScalarConversionEmitter.DictionaryObjectValueRead("kvp.Value")});");
        }
        else if (mapKind == MapValueKind.AttributeValue)
        {
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = {varName}.M;");
        }
        else if (mapKind == MapValueKind.Scalar)
        {
            // Dictionary<string, T> of a scalar: each value is read like a property of that type (issue #248)
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = {varName}.M.ToDictionary(");
            sb.AppendLine($"{indentation}            kvp => kvp.Key,");
            sb.AppendLine($"{indentation}            kvp => {ScalarConversionEmitter.MapValueRead(property.ComplexType!.MapValueType!, property.ComplexType.MapValueIsEnum, "kvp.Value", property.DateTimeKind, property.Format)});");
        }
        else
        {
            // Custom object with [DynamoDbMap] - use nested FromDynamoDb call
            var simpleTypeName = GetSimpleTypeName(propertyType);
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = {simpleTypeName}.FromDynamoDb<{simpleTypeName}>({varName}.M, {nestedOptionsExpression});");
        }

        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}    catch (Exception ex)");
        sb.AppendLine($"{indentation}    {{");
        EmitSanitizedCatch(sb, property, $"{indentation}        ");
        
        // Generate error logging for Map conversion
        sb.Append(LoggingCodeGenerator.GenerateConversionErrorLogging(propertyName, "DynamoDB Map", propertyType, "ex"));
        
        // Log the DynamoDbMap deserialization failure with enhanced details
        sb.AppendLine($"{indentation}        options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.DynamoDbMapDeserializationFailed,");
        sb.AppendLine($"{indentation}            \"Failed to deserialize DynamoDbMap property {{PropertyName}} of type {{PropertyType}} for entity {{EntityType}}. Actual DynamoDB type: {{ActualType}}. Error: {{Error}}\",");
        sb.AppendLine($"{indentation}            \"{propertyName}\", \"{property.PropertyType}\", \"{target.TypeName}\", {varName}.M != null ? \"M (Map)\" : \"null\", ex.Message);");
        
        sb.AppendLine($"{indentation}        throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"{indentation}            typeof({target.TypeName}),");
        sb.AppendLine($"{indentation}            \"{propertyName}\",");
        sb.AppendLine($"{indentation}            {varName},");
        sb.AppendLine($"{indentation}            typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine($"{indentation}            ex)");
        sb.AppendLine($"{indentation}            .WithContext(\"PropertyType\", \"{property.PropertyType}\")");
        sb.AppendLine($"{indentation}            .WithContext(\"Operation\", \"MapDeserialization\");");
        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}}}");

        // Handle nullable map properties when the attribute exists but M is null
        if (property.IsNullable)
        {
            sb.AppendLine($"{indentation}else if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {varName}Null) && {varName}Null.NULL == true)");
            sb.AppendLine($"{indentation}{{");
            sb.AppendLine($"{indentation}    entity.{escapedPropertyName} = null;");
            sb.AppendLine($"{indentation}}}");
        }
    }

    /// <summary>
    /// Generates deserialization code for List&lt;T&gt; properties with [DynamoDbMap] attribute.
    /// </summary>
    private static void GenerateListOfMapsPropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string itemVariableName,
        string indentation,
        string nestedOptionsExpression)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var propertyType = property.PropertyType;
        var elementType = property.ComplexType?.ElementType ?? GetCollectionElementType(propertyType);
        var simpleElementType = GetSimpleTypeName(elementType);
        var nonNullableElementType = elementType.TrimEnd('?');
        var varName = propertyName.ToLowerInvariant() + "Value";

        sb.AppendLine($"{indentation}// Deserialize List<{simpleElementType}> with [DynamoDbMap] property {propertyName}");
        sb.AppendLine($"{indentation}if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {varName}) && {varName}.L != null)");
        sb.AppendLine($"{indentation}{{");
        sb.AppendLine($"{indentation}    try");
        sb.AppendLine($"{indentation}    {{");
        // IEnumerable<T>, IReadOnlyList<T> and IReadOnlyCollection<T> have no Add: fill a local list, then assign it (issue #339)
        var listTarget = CollectionTypeText.IsReadOnly(propertyType) ? $"{varName}Elements" : $"entity.{escapedPropertyName}";
        if (CollectionTypeText.IsReadOnly(propertyType))
        {
            sb.AppendLine($"{indentation}        var {listTarget} = new List<{nonNullableElementType}>();");
        }
        else
        {
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = new List<{nonNullableElementType}>();");
        }
        sb.AppendLine($"{indentation}        foreach (var elementValue in {varName}.L)");
        sb.AppendLine($"{indentation}        {{");
        sb.AppendLine($"{indentation}            if (elementValue.M != null)");
        sb.AppendLine($"{indentation}            {{");
        sb.AppendLine($"{indentation}                var element = {simpleElementType}.FromDynamoDb<{simpleElementType}>(elementValue.M, {nestedOptionsExpression});");
        sb.AppendLine($"{indentation}                {listTarget}.Add(element);");
        sb.AppendLine($"{indentation}            }}");
        sb.AppendLine($"{indentation}        }}");
        if (CollectionTypeText.IsReadOnly(propertyType))
        {
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = {listTarget};");
        }
        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}    catch (Exception ex)");
        sb.AppendLine($"{indentation}    {{");
        EmitSanitizedCatch(sb, property, $"{indentation}        ");
        
        // Log the DynamoDbMap list deserialization failure with enhanced details
        sb.AppendLine($"{indentation}        options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.DynamoDbMapDeserializationFailed,");
        sb.AppendLine($"{indentation}            \"Failed to deserialize List<DynamoDbMap> property {{PropertyName}} with element type {{ElementType}} for entity {{EntityType}}. Error: {{Error}}\",");
        sb.AppendLine($"{indentation}            \"{propertyName}\", \"{elementType}\", \"{target.TypeName}\", ex.Message);");
        
        sb.AppendLine($"{indentation}        throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"{indentation}            typeof({target.TypeName}),");
        sb.AppendLine($"{indentation}            \"{propertyName}\",");
        sb.AppendLine($"{indentation}            {varName},");
        sb.AppendLine($"{indentation}            typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine($"{indentation}            ex)");
        sb.AppendLine($"{indentation}            .WithContext(\"CollectionType\", \"ListOfMaps\")");
        sb.AppendLine($"{indentation}            .WithContext(\"ElementType\", \"{elementType}\")");
        sb.AppendLine($"{indentation}            .WithContext(\"Operation\", \"FromDynamoDb\");");
        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}}}");
    }

    /// <summary>
    /// Generates deserialization code for collection properties (List, HashSet, etc.).
    /// </summary>
    private static void GenerateCollectionPropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string itemVariableName,
        string indentation)
    {
        // Delegate to existing method for now - collections use standard "item" variable
        // This can be fully parameterized in a future iteration if needed
        GenerateCollectionPropertyFromAttributeValue(sb, property, target, itemVariableName);
    }

    /// <summary>
    /// Generates deserialization code for primitive and simple types.
    /// </summary>
    private static void GeneratePrimitivePropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string itemVariableName,
        string indentation)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var varName = propertyName.ToLowerInvariant() + "Value";

        // Check if property has format string
        var hasFormatString = !string.IsNullOrEmpty(property.Format);

        sb.AppendLine($"{indentation}if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {varName}))");
        sb.AppendLine($"{indentation}{{");

        // For nullable properties, check if DynamoDB stored a NULL value
        if (property.IsNullable)
        {
            sb.AppendLine($"{indentation}    if ({varName}.NULL == true)");
            sb.AppendLine($"{indentation}    {{");
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = null;");
            sb.AppendLine($"{indentation}    }}");
            sb.AppendLine($"{indentation}    else");
            sb.AppendLine($"{indentation}    {{");
        }

        var innerIndent = indentation + (property.IsNullable ? "    " : "");

        if (hasFormatString)
        {
            GenerateFormattedPropertyDeserializationShared(sb, property, target, varName, escapedPropertyName, innerIndent);
        }
        else
        {
            sb.AppendLine($"{innerIndent}    try");
            sb.AppendLine($"{innerIndent}    {{");
            sb.AppendLine($"{innerIndent}        entity.{escapedPropertyName} = {GetFromAttributeValueExpression(property, varName)};");
            sb.AppendLine($"{innerIndent}    }}");
            sb.AppendLine($"{innerIndent}    catch (Exception ex)");
            sb.AppendLine($"{innerIndent}    {{");
            EmitSanitizedCatch(sb, property, $"{innerIndent}        ");
            sb.AppendLine($"{innerIndent}        throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
            sb.AppendLine($"{innerIndent}            typeof({target.TypeName}),");
            sb.AppendLine($"{innerIndent}            \"{propertyName}\",");
            sb.AppendLine($"{innerIndent}            {varName},");
            sb.AppendLine($"{innerIndent}            typeof({GetTypeForMetadata(property.PropertyType)}),");
            sb.AppendLine($"{innerIndent}            ex);");
            sb.AppendLine($"{innerIndent}    }}");
        }

        // Close the else block for nullable properties
        if (property.IsNullable)
        {
            sb.AppendLine($"{indentation}    }}");
        }

        sb.AppendLine($"{indentation}}}");
    }

    /// <summary>
    /// Generates deserialization code for formatted primitive types.
    /// Uses TryParse for safe parsing with proper error handling.
    /// </summary>
    private static void GenerateFormattedPropertyDeserializationShared(
        StringBuilder sb,
        PropertyModel property,
        MappingTarget target,
        string varName,
        string escapedPropertyName,
        string indentation)
    {
        var propertyName = property.PropertyName;
        var baseType = GetBaseType(property.PropertyType);
        var format = property.Format!;

        // Generate logging for format string parsing
        sb.Append(LoggingCodeGenerator.GenerateFormatStringParsingLogging(propertyName, format, baseType));
        sb.AppendLine();

        sb.AppendLine($"{indentation}    try");
        sb.AppendLine($"{indentation}    {{");

        // Handle DateTime with format
        if (ScalarConversionEmitter.IsDateTime(baseType))
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.DateTimeFormattedTryParse(varName, format, property.DateTimeKind)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = {ScalarConversionEmitter.DateTimeFormattedParsedValue(property.DateTimeKind)};");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse DateTime value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}') using format '{ScalarConversionEmitter.InterpolatedLiteralText(format)}'. \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value matches the format string. \" +");
            sb.AppendLine($"{indentation}                $\"Common DateTime formats: {ScalarConversionEmitter.DateTimeFormatExamples}.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        // Handle DateTimeOffset
        else if (baseType is "DateTimeOffset" or "System.DateTimeOffset")
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.DateTimeOffsetFormattedTryParse(varName, format)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = parsed;");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse DateTimeOffset value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}') using format '{ScalarConversionEmitter.InterpolatedLiteralText(format)}'. \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value matches the format string. \" +");
            sb.AppendLine($"{indentation}                $\"Common DateTimeOffset formats: {ScalarConversionEmitter.DateTimeOffsetFormatExamples}.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        // Handle DateOnly
        else if (baseType is "DateOnly" or "System.DateOnly")
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.DateOnlyFormattedTryParse(varName, format)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = parsed;");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse DateOnly value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}') using format '{ScalarConversionEmitter.InterpolatedLiteralText(format)}'. \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value matches the format string. \" +");
            sb.AppendLine($"{indentation}                $\"Common DateOnly formats: {ScalarConversionEmitter.DateOnlyFormatExamples}.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        // Handle TimeOnly
        else if (baseType is "TimeOnly" or "System.TimeOnly")
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.TimeOnlyFormattedTryParse(varName, format)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = parsed;");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse TimeOnly value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}') using format '{ScalarConversionEmitter.InterpolatedLiteralText(format)}'. \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value matches the format string. \" +");
            sb.AppendLine($"{indentation}                $\"Common TimeOnly formats: {ScalarConversionEmitter.TimeOnlyFormatExamples}.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        // Handle int
        else if (baseType is "int" or "System.Int32")
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.NumberFormattedTryParse("int", varName)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = parsed;");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse int value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}'). \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value is a valid integer. \" +");
            sb.AppendLine($"{indentation}                $\"If using a format string, verify it matches the stored data format.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        // Handle long
        else if (baseType is "long" or "System.Int64")
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.NumberFormattedTryParse("long", varName)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = parsed;");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse long value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}'). \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value is a valid long integer. \" +");
            sb.AppendLine($"{indentation}                $\"If using a format string, verify it matches the stored data format.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        // Handle double
        else if (baseType is "double" or "System.Double")
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.NumberFormattedTryParse("double", varName)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = parsed;");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse double value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}'). \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value is a valid double-precision number. \" +");
            sb.AppendLine($"{indentation}                $\"If using a format string, verify it matches the stored data format.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        // Handle float
        else if (baseType is "float" or "System.Single")
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.NumberFormattedTryParse("float", varName)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = parsed;");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse float value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}'). \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value is a valid single-precision number. \" +");
            sb.AppendLine($"{indentation}                $\"If using a format string, verify it matches the stored data format.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        // Handle decimal
        else if (baseType is "decimal" or "System.Decimal")
        {
            sb.AppendLine($"{indentation}        if ({ScalarConversionEmitter.NumberFormattedTryParse("decimal", varName)})");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            entity.{escapedPropertyName} = parsed;");
            sb.AppendLine($"{indentation}        }}");
            sb.AppendLine($"{indentation}        else");
            sb.AppendLine($"{indentation}        {{");
            sb.AppendLine($"{indentation}            throw new DynamoDbMappingException(");
            sb.AppendLine($"{indentation}                $\"Failed to parse decimal value '{{{varName}.S}}' for property '{propertyName}' (DynamoDB attribute: '{property.AttributeName}'). \" +");
            sb.AppendLine($"{indentation}                $\"Ensure the stored value is a valid decimal number. \" +");
            sb.AppendLine($"{indentation}                $\"If using a format string, verify it matches the stored data format.\");");
            sb.AppendLine($"{indentation}        }}");
        }
        else if (property.IsEnum)
        {
            // An enum with Format D, G or F is stored as the formatted text; Enum.Parse reads the name, the number and a
            // list of flag names. Another format is rejected by DYNDB138 (issue #248).
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = {ScalarConversionEmitter.EnumFormattedAttributeValueRead(baseType, varName)};");
        }
        else
        {
            // Fallback to string
            sb.AppendLine($"{indentation}        entity.{escapedPropertyName} = {ScalarConversionEmitter.FormattedReadFallback(varName)};");
        }

        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}    catch (Exception ex)");
        sb.AppendLine($"{indentation}    {{");
        EmitSanitizedCatch(sb, property, $"{indentation}        ");
        sb.AppendLine($"{indentation}        throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"{indentation}            typeof({target.TypeName}),");
        sb.AppendLine($"{indentation}            \"{propertyName}\",");
        sb.AppendLine($"{indentation}            {varName},");
        sb.AppendLine($"{indentation}            typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine($"{indentation}            ex)");
        sb.AppendLine($"{indentation}            .WithContext(\"Format\", {ScalarConversionEmitter.StringLiteral(format)})");
        sb.AppendLine($"{indentation}            .WithContext(\"Operation\", \"FormattedDeserialization\");");
        sb.AppendLine($"{indentation}    }}");
    }

    internal static void EmitReadAsync(StringBuilder sb, PropertyModel property, MappingTarget target)
    {
        // Handle encrypted properties (must be before other handlers)
        // These require async operations and are not part of the shared method
        if (property.Security?.IsEncrypted == true)
        {
            GenerateEncryptedPropertyFromAttributeValue(sb, property, target);
            return;
        }

        // Handle BlobStorage properties with BlobData<T> wrapper
        // These require async operations and are not part of the shared method
        if (property.ComplexType?.IsBlobStorage == true)
        {
            GenerateBlobStoragePropertyFromAttributeValue(sb, property, target);
            return;
        }

        // Delegate to the shared property deserialization method for all other property types
        // This ensures consistent behavior between sync and async FromDynamoDb methods
        GeneratePropertyDeserializationShared(sb, property, target, "item", "            ");
    }

    private static void GenerateBlobStoragePropertyFromAttributeValue(StringBuilder sb, PropertyModel property, MappingTarget target)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var innerType = property.ComplexType?.BlobDataInnerType ?? "object";
        var isJsonBlob = property.ComplexType?.IsJsonBlob == true;
        var lazyLoad = property.ComplexType?.BlobStorageLazyLoad ?? false;
        // Not reachable: DYNDB140 blocks [BlobStorage] with [Encrypted] until #280 (encrypting the blob content) is implemented
        var isEncrypted = property.Security?.IsEncrypted == true;
        var cacheTtlSeconds = property.Security?.EncryptionConfig?.CacheTtlSeconds ?? 300;
        var keyAlias = property.Security?.EncryptionConfig?.KeyAlias;

        // Resolve per-property blob provider via options.GetBlobProvider(...)
        var blobProviderName = property.ComplexType?.BlobStorageProviderName;
        var providerNameLiteral = blobProviderName != null ? $"\"{blobProviderName}\"" : "null";

        sb.AppendLine($"            // BlobStorage property {propertyName} with BlobData<{innerType}> wrapper");
        if (isEncrypted)
        {
            sb.AppendLine($"            // Combined with [Encrypted] - data will be decrypted after blob retrieval");
        }
        sb.AppendLine($"            var blobProvider_{propertyName} = options.GetBlobProvider({providerNameLiteral});");
        sb.AppendLine($"            if (item.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}Value))");
        sb.AppendLine("            {");
        sb.AppendLine("                try");
        sb.AppendLine("                {");
        sb.AppendLine($"                    if ({propertyName.ToLowerInvariant()}Value.S != null)");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        var referenceKey = {propertyName.ToLowerInvariant()}Value.S;");
        sb.AppendLine();

        // Create deserializer function based on inner type and encryption
        sb.AppendLine("                        // Create deserializer function for BlobData<T>");
        
        if (isEncrypted)
        {
            // Encrypted deserialization - decrypt first, then JSON deserialize if needed
            sb.AppendLine($"                        Func<Stream, CancellationToken, Task<{innerType}>> deserializer = async (stream, ct) =>");
            sb.AppendLine("                        {");
            sb.AppendLine("                            // Step 1: Read encrypted bytes from blob storage");
            sb.AppendLine("                            using var memoryStream = new MemoryStream();");
            sb.AppendLine("                            await stream.CopyToAsync(memoryStream, ct).ConfigureAwait(false);");
            sb.AppendLine("                            var encryptedBytes = memoryStream.ToArray();");
            sb.AppendLine();
            sb.AppendLine("                            // Step 2: Decrypt the data");
            sb.AppendLine("                            if (fieldEncryptor == null)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                throw new Oproto.FluentDynamoDb.Expressions.EncryptionRequiredException(");
            sb.AppendLine($"                                    \"Property '{propertyName}' has [Encrypted] attribute but no IFieldEncryptor is configured. \" +");
            sb.AppendLine($"                                    \"Call FluentDynamoDbOptions.WithEncryption() to configure an encryptor.\",");
            sb.AppendLine($"                                    \"{propertyName}\",");
            sb.AppendLine($"                                    \"{attributeName}\");");
            sb.AppendLine("                            }");
            sb.AppendLine();
            sb.AppendLine("                            var encryptionContext = new FieldEncryptionContext");
            sb.AppendLine("                            {");
            sb.AppendLine("                                ContextId = DynamoDbOperationContext.EncryptionContextId,");
            
            // Add KeyAlias if specified and non-empty/non-whitespace
            if (!string.IsNullOrWhiteSpace(keyAlias))
            {
                sb.AppendLine($"                                CacheTtlSeconds = {cacheTtlSeconds},");
                sb.AppendLine($"                                KeyAlias = \"{keyAlias}\"");
            }
            else
            {
                sb.AppendLine($"                                CacheTtlSeconds = {cacheTtlSeconds}");
            }
            
            sb.AppendLine("                            };");
            sb.AppendLine();

            EmitDecryptCall(sb, propertyName, "decryptedBytes", "encryptedBytes", "encryptionContext", "ct", "                            ");
            sb.AppendLine();
            
            if (isJsonBlob)
            {
                // Decrypt then JSON deserialize
                sb.AppendLine("                            // Step 3: Deserialize from JSON");
                sb.AppendLine("                            if (options?.JsonSerializer == null)");
                sb.AppendLine("                            {");
                sb.AppendLine($"                                throw new InvalidOperationException(");
                sb.AppendLine($"                                    \"Property '{propertyName}' has [JsonBlob] attribute but no JSON serializer is configured. \" +");
                sb.AppendLine($"                                    \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
                sb.AppendLine("                            }");
                sb.AppendLine("                            var json = System.Text.Encoding.UTF8.GetString(decryptedBytes);");
                EmitBlobJsonDeserialize(sb, property, innerType, "                            ");
            }
            else if (innerType == "byte[]" || innerType == "System.Byte[]")
            {
                sb.AppendLine("                            // Return decrypted bytes directly");
                sb.AppendLine("                            return decryptedBytes;");
            }
            else if (innerType == "string" || innerType == "System.String")
            {
                sb.AppendLine("                            // Convert decrypted bytes to string");
                sb.AppendLine("                            return System.Text.Encoding.UTF8.GetString(decryptedBytes);");
            }
            else
            {
                // Complex type - JSON deserialization
                sb.AppendLine("                            // Step 3: Deserialize complex type from JSON");
                sb.AppendLine("                            if (options?.JsonSerializer == null)");
                sb.AppendLine("                            {");
                sb.AppendLine($"                                throw new InvalidOperationException(");
                sb.AppendLine($"                                    \"Property '{propertyName}' is a complex type stored as blob but no JSON serializer is configured. \" +");
                sb.AppendLine($"                                    \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
                sb.AppendLine("                            }");
                sb.AppendLine("                            var json = System.Text.Encoding.UTF8.GetString(decryptedBytes);");
                EmitBlobJsonDeserialize(sb, property, innerType, "                            ");
            }
            sb.AppendLine("                        };");
        }
        else if (isJsonBlob)
        {
            // JSON deserialization (no encryption)
            sb.AppendLine($"                        Func<Stream, CancellationToken, Task<{innerType}>> deserializer = async (stream, ct) =>");
            sb.AppendLine("                        {");
            sb.AppendLine("                            if (options?.JsonSerializer == null)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                throw new InvalidOperationException(");
            sb.AppendLine($"                                    \"Property '{propertyName}' has [JsonBlob] attribute but no JSON serializer is configured. \" +");
            sb.AppendLine($"                                    \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
            sb.AppendLine("                            }");
            sb.AppendLine("                            using var reader = new StreamReader(stream);");
            sb.AppendLine("                            var json = await reader.ReadToEndAsync().ConfigureAwait(false);");
            EmitBlobJsonDeserialize(sb, property, innerType, "                            ");
            sb.AppendLine("                        };");
        }
        else if (innerType == "byte[]" || innerType == "System.Byte[]")
        {
            // byte[] deserialization
            sb.AppendLine($"                        Func<Stream, CancellationToken, Task<{innerType}>> deserializer = async (stream, ct) =>");
            sb.AppendLine("                        {");
            sb.AppendLine("                            using var memoryStream = new MemoryStream();");
            sb.AppendLine("                            await stream.CopyToAsync(memoryStream, ct).ConfigureAwait(false);");
            sb.AppendLine("                            return memoryStream.ToArray();");
            sb.AppendLine("                        };");
        }
        else if (innerType == "string" || innerType == "System.String")
        {
            // string deserialization
            sb.AppendLine($"                        Func<Stream, CancellationToken, Task<{innerType}>> deserializer = async (stream, ct) =>");
            sb.AppendLine("                        {");
            sb.AppendLine("                            using var reader = new StreamReader(stream);");
            sb.AppendLine("                            return await reader.ReadToEndAsync().ConfigureAwait(false);");
            sb.AppendLine("                        };");
        }
        else
        {
            // Complex type - JSON deserialization
            sb.AppendLine($"                        Func<Stream, CancellationToken, Task<{innerType}>> deserializer = async (stream, ct) =>");
            sb.AppendLine("                        {");
            sb.AppendLine("                            if (options?.JsonSerializer == null)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                throw new InvalidOperationException(");
            sb.AppendLine($"                                    \"Property '{propertyName}' is a complex type stored as blob but no JSON serializer is configured. \" +");
            sb.AppendLine($"                                    \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
            sb.AppendLine("                            }");
            sb.AppendLine("                            using var reader = new StreamReader(stream);");
            sb.AppendLine("                            var json = await reader.ReadToEndAsync().ConfigureAwait(false);");
            EmitBlobJsonDeserialize(sb, property, innerType, "                            ");
            sb.AppendLine("                        };");
        }

        sb.AppendLine();
        sb.AppendLine($"                        // Create BlobData<{innerType}> from reference key");
        sb.AppendLine($"                        entity.{escapedPropertyName} = BlobDataOperations.CreateFromReferenceKey<{innerType}>(");
        sb.AppendLine("                            referenceKey,");
        sb.AppendLine($"                            blobProvider_{propertyName},");
        if (HidesValue(property))
        {
            // A load that fails later (lazy loading) must not show the reference key either (issue #344)
            sb.AppendLine("                            deserializer,");
            sb.AppendLine($"                            \"{propertyName}\");");
        }
        else
        {
            sb.AppendLine("                            deserializer);");
        }
        sb.AppendLine();

        // Handle eager loading (LazyLoad = false is default)
        if (!lazyLoad)
        {
            sb.AppendLine("                        // Eager loading: load blob data immediately");
            sb.AppendLine($"                        await entity.{escapedPropertyName}.LoadAsync(cancellationToken).ConfigureAwait(false);");
        }
        else
        {
            sb.AppendLine("                        // Lazy loading: blob data will be loaded when LoadAsync() is called");
        }

        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("                catch (Exception ex)");
        sb.AppendLine("                {");
        if (HidesValue(property))
        {
            // The reference key is the stored value of a sensitive property, and so is the content that the provider or the
            // deserializer can quote: neither the log call nor the exception of the read holds them (issue #344)
            EmitSanitizedCatch(sb, property, "                    ");
            sb.Append(LoggingCodeGenerator.GenerateBlobStorageErrorLogging(propertyName, "\"[redacted]\"", "Retrieve", "ex"));
            sb.AppendLine("                    throw new BlobStorageException(");
            sb.AppendLine($"                        \"Failed to load blob data for property '{propertyName}'. The reference key is not shown because the property is marked [Sensitive].\",");
            sb.AppendLine("                        ex);");
        }
        else
        {
            sb.Append(LoggingCodeGenerator.GenerateBlobStorageErrorLogging(propertyName, $"{propertyName.ToLowerInvariant()}Value.S ?? \"<null>\"", "Retrieve", "ex"));
            sb.AppendLine("                    throw new BlobStorageException(");
            sb.AppendLine($"                        $\"Failed to load blob data for property '{propertyName}'. ReferenceKey: {{{propertyName.ToLowerInvariant()}Value.S ?? \"<null>\"}}\",");
            sb.AppendLine($"                        {propertyName.ToLowerInvariant()}Value.S,");
            sb.AppendLine("                        ex);");
        }
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    private static void GenerateCollectionPropertyFromAttributeValue(StringBuilder sb, PropertyModel property, MappingTarget target, string itemVariableName = "item")
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var collectionElementType = GetCollectionElementType(property.PropertyType);
        var baseElementType = GetBaseType(collectionElementType);

        sb.AppendLine($"            // Convert collection {propertyName} from native DynamoDB type");
        sb.AppendLine($"            if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}Value))");
        sb.AppendLine("            {");
        sb.AppendLine($"                try");
        sb.AppendLine("                {");

        // Check if this is a Set type (HashSet)
        var isSet = CollectionTypeText.IsSet(property.PropertyType);

        if (isSet)
        {
            // Generate Set-specific code (SS, NS, or BS)
            GenerateSetPropertyFromAttributeValue(sb, property, propertyName, baseElementType);
        }
        else
        {
            // Generate List-specific code (L)
            GenerateListPropertyFromAttributeValue(sb, property, propertyName, collectionElementType);
        }

        sb.AppendLine("                }");
        sb.AppendLine("                catch (Exception ex)");
        sb.AppendLine("                {");
        EmitSanitizedCatch(sb, property, "                    ");
        
        // Generate error logging for collection conversion
        var isSetType = CollectionTypeText.IsSet(property.PropertyType);
        var collectionType = isSetType ? "Set" : "List";
        sb.Append(LoggingCodeGenerator.GenerateConversionErrorLogging(propertyName, $"DynamoDB {collectionType}", property.PropertyType, "ex"));
        
        sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"                        typeof({target.TypeName}),");
        sb.AppendLine($"                        \"{propertyName}\",");
        sb.AppendLine($"                        {propertyName.ToLowerInvariant()}Value,");
        sb.AppendLine($"                        typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine("                        ex);");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine("            // If attribute not found in DynamoDB item, leave property as null (DynamoDB null semantics)");
    }

    private static void GenerateSetPropertyFromAttributeValue(StringBuilder sb, PropertyModel property, string propertyName, string baseElementType)
    {
        // Strip nullable markers from both the property type and element type for instantiation
        // We need to rebuild the collection type with non-nullable element type
        var collectionElementType = GetCollectionElementType(property.PropertyType);
        var nonNullableElementType = collectionElementType.TrimEnd('?');
        var nonNullablePropertyType = $"HashSet<{nonNullableElementType}>";
        var escapedPropertyName = EscapePropertyName(propertyName);
        
        if (baseElementType == "string" || baseElementType == "System.String")
        {
            // String Set (SS)
            sb.AppendLine($"                    // Convert DynamoDB String Set (SS) to HashSet<string>");
            sb.AppendLine($"                    if ({propertyName.ToLowerInvariant()}Value.SS != null && {propertyName.ToLowerInvariant()}Value.SS.Count > 0)");
            sb.AppendLine("                    {");
            // Generate logging for Set conversion
            sb.Append(LoggingCodeGenerator.GenerateSetConversionLogging(propertyName, "String Set", $"{propertyName.ToLowerInvariant()}Value.SS.Count", "FromDynamoDb"));
            sb.AppendLine($"                        entity.{escapedPropertyName} = new {nonNullablePropertyType}({propertyName.ToLowerInvariant()}Value.SS);");
            sb.AppendLine("                    }");
            sb.AppendLine("                    // else: leave as null (DynamoDB null semantics - missing or empty set means null)");
        }
        else if (IsNumericType(baseElementType))
        {
            // Number Set (NS)
            sb.AppendLine($"                    // Convert DynamoDB Number Set (NS) to HashSet<{baseElementType}>");
            sb.AppendLine($"                    if ({propertyName.ToLowerInvariant()}Value.NS != null && {propertyName.ToLowerInvariant()}Value.NS.Count > 0)");
            sb.AppendLine("                    {");
            // Generate logging for Set conversion
            sb.Append(LoggingCodeGenerator.GenerateSetConversionLogging(propertyName, "Number Set", $"{propertyName.ToLowerInvariant()}Value.NS.Count", "FromDynamoDb"));
            sb.AppendLine($"                        entity.{escapedPropertyName} = new {nonNullablePropertyType}({propertyName.ToLowerInvariant()}Value.NS.Select({ScalarConversionEmitter.NumberSetReadElement(baseElementType)}));");
            sb.AppendLine("                    }");
            sb.AppendLine("                    // else: leave as null (DynamoDB null semantics - missing or empty set means null)");
        }
        else if (baseElementType == "byte[]" || baseElementType == "System.Byte[]")
        {
            // Binary Set (BS)
            sb.AppendLine($"                    // Convert DynamoDB Binary Set (BS) to HashSet<byte[]>");
            sb.AppendLine($"                    if ({propertyName.ToLowerInvariant()}Value.BS != null && {propertyName.ToLowerInvariant()}Value.BS.Count > 0)");
            sb.AppendLine("                    {");
            // Generate logging for Set conversion
            sb.Append(LoggingCodeGenerator.GenerateSetConversionLogging(propertyName, "Binary Set", $"{propertyName.ToLowerInvariant()}Value.BS.Count", "FromDynamoDb"));
            sb.AppendLine($"                        entity.{escapedPropertyName} = new {nonNullablePropertyType}({propertyName.ToLowerInvariant()}Value.BS.Select({ScalarConversionEmitter.BinarySetReadElement()}));");
            sb.AppendLine("                    }");
            sb.AppendLine("                    // else: leave as null (DynamoDB null semantics - missing or empty set means null)");
        }
        else
        {
            // Unsupported Set element type
            sb.AppendLine($"                    // ERROR: Unsupported Set element type: {baseElementType}");
            sb.AppendLine($"                    throw new NotSupportedException($\"HashSet<{baseElementType}> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>\");");
        }
    }

    private static void GenerateListPropertyFromAttributeValue(StringBuilder sb, PropertyModel property, string propertyName, string collectionElementType)
    {
        var baseElementType = GetBaseType(collectionElementType);
        var escapedPropertyName = EscapePropertyName(propertyName);
        
        // Handle List (L) for all List types
        sb.AppendLine($"                    // Convert DynamoDB List (L) to List<{collectionElementType}>");
        sb.AppendLine($"                    if ({propertyName.ToLowerInvariant()}Value.L != null && {propertyName.ToLowerInvariant()}Value.L.Count > 0)");
        sb.AppendLine("                    {");
        
        // Generate logging for List conversion
        sb.Append(LoggingCodeGenerator.GenerateListConversionLogging(propertyName, $"{propertyName.ToLowerInvariant()}Value.L.Count", "FromDynamoDb"));
        
        // Strip nullable markers from both the property type and element type for instantiation
        // We need to rebuild the collection type with non-nullable element type
        var nonNullableElementType = collectionElementType.TrimEnd('?');
        var collectionTypeName = GetCollectionTypeName(property.PropertyType);
        var nonNullablePropertyType = $"{collectionTypeName}<{nonNullableElementType}>";
        
        var conversionExpression = ScalarConversionEmitter.AttributeValueReadElement(baseElementType, property.ComplexType?.ElementIsEnum == true, property.DateTimeKind, property.Format);
        sb.AppendLine($"                        entity.{escapedPropertyName} = new {nonNullablePropertyType}({propertyName.ToLowerInvariant()}Value.L.Select({conversionExpression}));");
        sb.AppendLine("                    }");
        sb.AppendLine("                    // else: leave as null (DynamoDB null semantics - missing or empty list means null)");
    }
    
    internal static string GetFromAttributeValueExpression(PropertyModel property, string valueExpression)
    {
        return ScalarConversionEmitter.AttributeValueRead(property.PropertyType, property.IsEnum, property.IsNullable, property.DateTimeKind, valueExpression);
    }

    /// <summary>
    /// Emits one <c>PropertyMetadata</c> initializer: the key flags, <c>SupportedOperations</c>, key format,
    /// format string, encryption and sensitivity flags and <c>DateTimeKind</c> of a property. The entity and
    /// every projection of it emit the same text for these members, so a lambda is validated and converted the
    /// same way on both (invariant I6).
    /// </summary>
    /// <param name="sb">The builder to append to.</param>
    /// <param name="property">The property. For a projection it is the mapped copy of the source property.</param>
    /// <param name="target">The mapping target that supplies the other properties and the indexes.</param>
    /// <param name="mode">
    /// <see cref="MetadataMode.Entity"/> emits everything. <see cref="MetadataMode.Projection"/> omits
    /// <c>ComputedField</c>, <c>ExtractedField</c> and <c>ComputedFieldTargets</c>: projections are read-only.
    /// </param>
    internal static void EmitPropertyMetadata(StringBuilder sb, PropertyModel property, MappingTarget target, MetadataMode mode)
    {
        var isEntity = mode == MetadataMode.Entity;
        // Projection output is fully qualified: a keys-only record sits in the table file, which has no using
        // directive for the metadata namespace. Entity output keeps the unqualified names it always had.
        var md = isEntity ? string.Empty : "global::Oproto.FluentDynamoDb.Metadata.";
        var op = isEntity ? string.Empty : "global::Oproto.FluentDynamoDb.Attributes.";
        var dateTimeKindType = isEntity ? "DateTimeKind" : "global::System.DateTimeKind";
        sb.AppendLine($"                    new {md}PropertyMetadata");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        PropertyName = \"{property.PropertyName}\",");
        sb.AppendLine($"                        AttributeName = \"{property.AttributeName}\",");
        sb.AppendLine($"                        PropertyType = typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine($"                        IsPartitionKey = {property.IsPartitionKey.ToString().ToLowerInvariant()},");
        sb.AppendLine($"                        IsSortKey = {property.IsSortKey.ToString().ToLowerInvariant()},");
        sb.AppendLine($"                        IsCollection = {property.IsCollection.ToString().ToLowerInvariant()},");
        sb.AppendLine($"                        IsNullable = {property.IsNullable.ToString().ToLowerInvariant()},");

        // Add supported operations derived from key attributes
        if (property.IsPartitionKey)
        {
            // Partition keys only support equality in key conditions
            sb.AppendLine($"                        SupportedOperations = new[] {{ {op}DynamoDbOperation.Equals }},");
        }
        else if (property.IsSortKey)
        {
            // Sort keys support range operations in key conditions
            sb.AppendLine($"                        SupportedOperations = new[] {{ {op}DynamoDbOperation.Equals, {op}DynamoDbOperation.BeginsWith, {op}DynamoDbOperation.Between, {op}DynamoDbOperation.GreaterThan, {op}DynamoDbOperation.LessThan }},");
        }
        else
        {
            // Non-key properties support all operations in filter expressions
            sb.AppendLine($"                        SupportedOperations = new[] {{ {op}DynamoDbOperation.Equals, {op}DynamoDbOperation.GreaterThan, {op}DynamoDbOperation.LessThan, {op}DynamoDbOperation.Contains, {op}DynamoDbOperation.In }},");
        }

        // Add key format if available
        if (property.KeyFormat != null)
        {
            sb.AppendLine($"                        KeyFormat = new {md}KeyFormatMetadata");
            sb.AppendLine("                        {");
            if (!string.IsNullOrEmpty(property.KeyFormat.Prefix))
            {
                sb.AppendLine($"                            Prefix = \"{property.KeyFormat.Prefix}\",");
            }
            if (property.KeyFormat.Separator != "#")
            {
                sb.AppendLine($"                            Separator = \"{property.KeyFormat.Separator}\"");
            }
            sb.AppendLine("                        },");
        }

        // Add format string if available
        if (!string.IsNullOrEmpty(property.Format))
        {
            sb.AppendLine($"                        Format = {ScalarConversionEmitter.StringLiteral(property.Format!)},");
        }

        // Add IsEncrypted flag if property is encrypted
        if (property.Security?.IsEncrypted == true)
        {
            sb.AppendLine($"                        IsEncrypted = true,");
        }

        // Add IsSensitive flag if property is marked as sensitive
        if (property.Security?.IsSensitive == true)
        {
            sb.AppendLine($"                        IsSensitive = true,");
        }

        // Add the blind index declaration of an index property and the declarations that have this property as their source
        BlindIndexEmitter.EmitMetadata(sb, property, md, op);

        // Add IsBlobStored for a property that is stored as one JSON string or as a blob reference, so that a condition on a
        // projection (whose property has no [JsonBlob] or [BlobStorage] of its own) knows the stored shape of the source property
        if (property.ComplexType?.IsJsonBlob == true || property.ComplexType?.IsBlobStorage == true)
        {
            sb.AppendLine($"                        IsBlobStored = true,");
        }
        // Add the provider of the nested metadata for a [DynamoDbMap] property of a nested entity type (issue #382)
        if (property.ComplexType?.NestedEntityType is { } nestedEntityType)
        {
            sb.AppendLine($"                        NestedMetadata = static () => {nestedEntityType}.GetEntityMetadata(),");
        }

        // Add DateTimeKind if specified
        if (property.DateTimeKind.HasValue)
        {
            sb.AppendLine($"                        DateTimeKind = {dateTimeKindType}.{property.DateTimeKind.Value},");
        }

        // Strict only: the mode, for the expression translators (Lenient and Declared emit nothing, so their metadata is unchanged)
        if (DateTimeKindCheck.EmitsEnforcementMetadata(property))
        {
            sb.AppendLine("                        DateTimeEnforcement = global::Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement.Strict,");
        }

        // Add ComputedField metadata for non-key computed properties
        if (isEntity && property.IsComputed && !property.IsPartitionKey && !property.IsSortKey)
        {
            var computedKey = property.ComputedKey!;
            var sourcePropsArray = string.Join(", ", computedKey.SourceProperties.Select(s => $"\"{MapperGenerator.EscapeString(s)}\""));

            // Determine the effective key format for format string computation
            var effectiveKeyFormat = property.KeyFormat;
            if (effectiveKeyFormat == null || string.IsNullOrEmpty(effectiveKeyFormat.Prefix))
            {
                // Check if this computed property is a GSI key with prefix from index configuration
                var matchingIndex = target.Indexes.FirstOrDefault(idx =>
                    idx.PartitionKeyProperty == property.PropertyName && !string.IsNullOrEmpty(idx.PartitionKeyFormat));
                if (matchingIndex != null)
                {
                    // Parse the prefix from the index format string
                    var indexFormat = matchingIndex.PartitionKeyFormat!;
                    var firstPlaceholder = indexFormat.IndexOf("{0}");
                    if (firstPlaceholder > 0)
                    {
                        var prefix = indexFormat.Substring(0, firstPlaceholder).TrimEnd('#', '_', '-', ':', '|');
                        if (!string.IsNullOrEmpty(prefix))
                        {
                            var separator = indexFormat.Substring(prefix.Length, firstPlaceholder - prefix.Length);
                            effectiveKeyFormat = new KeyFormatModel { Prefix = prefix, Separator = separator };
                        }
                    }
                }
            }

            var formatString = MapperGenerator.ComputeFormatString(computedKey, effectiveKeyFormat,
                computedKey.SourceProperties
                    .Select(name => target.Properties.FirstOrDefault(p => p.PropertyName == name))
                    .ToArray()!);

            sb.AppendLine("                        ComputedField = new ComputedFieldMetadata");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            SourceProperties = new[] {{ {sourcePropsArray} }},");
            sb.AppendLine($"                            Format = \"{MapperGenerator.EscapeString(formatString)}\"");
            sb.AppendLine("                        },");
        }

        // Add ExtractedField metadata for extracted properties
        if (isEntity && property.ExtractedKey != null)
        {
            sb.AppendLine("                        ExtractedField = new ExtractedFieldMetadata");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            SourceProperty = \"{MapperGenerator.EscapeString(property.ExtractedKey.SourceProperty)}\",");
            sb.AppendLine($"                            Index = {property.ExtractedKey.Index}");
            sb.AppendLine("                        },");
        }

        // Add ComputedFieldTargets for source properties of non-key computed fields
        var targetComputedFields = isEntity
            ? target.Properties
                .Where(p => p.IsComputed && !p.IsPartitionKey && !p.IsSortKey &&
                            p.ComputedKey!.SourceProperties.Contains(property.PropertyName))
                .Select(p => p.PropertyName)
                .ToArray()
            : Array.Empty<string>();
        if (targetComputedFields.Length > 0)
        {
            var targets = string.Join(", ", targetComputedFields.Select(t => $"\"{MapperGenerator.EscapeString(t)}\""));
            sb.AppendLine($"                        ComputedFieldTargets = new[] {{ {targets} }},");
        }

        sb.AppendLine("                    },");
    }

    /// <summary>
    /// Emits one <c>IndexMetadata</c> initializer. <paramref name="mode"/> only selects the spelling of the
    /// type names: <see cref="MetadataMode.Projection"/> output is fully qualified, because a keys-only record
    /// sits in the table file, which has no using directive for the metadata namespace.
    /// </summary>
    internal static void EmitIndexMetadata(StringBuilder sb, IndexModel index, MappingTarget target, MetadataMode mode)
    {
        var isEntity = mode == MetadataMode.Entity;
        var md = isEntity ? string.Empty : "global::Oproto.FluentDynamoDb.Metadata.";
        var emptyStrings = isEntity ? "Array.Empty<string>()" : "global::System.Array.Empty<string>()";
        // Look up property information for attribute names and types
        var partitionKeyProperty = target.Properties.FirstOrDefault(p => p.PropertyName == index.PartitionKeyProperty);
        var sortKeyProperty = !string.IsNullOrEmpty(index.SortKeyProperty) 
            ? target.Properties.FirstOrDefault(p => p.PropertyName == index.SortKeyProperty) 
            : null;

        sb.AppendLine($"                    new {md}IndexMetadata");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        IndexName = \"{index.IndexName}\",");
        
        // Add IndexType (use full namespace to avoid potential ambiguity)
        var global = isEntity ? string.Empty : "global::";
        var indexTypeValue = index.IndexType == Models.IndexType.LocalSecondaryIndex 
            ? $"{global}Oproto.FluentDynamoDb.Metadata.IndexType.LocalSecondaryIndex" 
            : $"{global}Oproto.FluentDynamoDb.Metadata.IndexType.GlobalSecondaryIndex";
        sb.AppendLine($"                        IndexType = {indexTypeValue},");
        
        sb.AppendLine($"                        PartitionKeyProperty = \"{index.PartitionKeyProperty}\",");

        if (!string.IsNullOrEmpty(index.SortKeyProperty))
        {
            sb.AppendLine($"                        SortKeyProperty = \"{index.SortKeyProperty}\",");
        }

        // For Keys Only projections, populate ProjectedProperties with all key attribute names
        if (index.RequiresKeysOnlyProjection)
        {
            var keyAttributeNames = KeysOnlyProjectionGenerator.GetKeyAttributeNames(target, index);
            var projectedProps = string.Join(", ", keyAttributeNames.Select(p => $"\"{p}\""));
            sb.AppendLine($"                        ProjectedProperties = new[] {{ {projectedProps} }},");
        }
        else if (index.ProjectedProperties.Length > 0)
        {
            var projectedProps = string.Join(", ", index.ProjectedProperties.Select(p => $"\"{p}\""));
            sb.AppendLine($"                        ProjectedProperties = new[] {{ {projectedProps} }},");
        }
        else
        {
            sb.AppendLine($"                        ProjectedProperties = {emptyStrings},");
        }

        if (!string.IsNullOrEmpty(index.PartitionKeyFormat))
        {
            sb.AppendLine($"                        KeyFormat = {ScalarConversionEmitter.StringLiteral(index.PartitionKeyFormat!)},");
        }

        // Add partition key attribute name and type
        if (partitionKeyProperty != null)
        {
            sb.AppendLine($"                        PartitionKeyAttributeName = \"{partitionKeyProperty.AttributeName}\",");
            sb.AppendLine($"                        PartitionKeyAttributeType = \"{GetDynamoDbAttributeType(partitionKeyProperty.PropertyType, partitionKeyProperty.Format)}\",");
        }

        // Add sort key attribute name and type
        if (sortKeyProperty != null)
        {
            sb.AppendLine($"                        SortKeyAttributeName = \"{sortKeyProperty.AttributeName}\",");
            sb.AppendLine($"                        SortKeyAttributeType = \"{GetDynamoDbAttributeType(sortKeyProperty.PropertyType, sortKeyProperty.Format)}\",");
        }

        // Add projection type from the index model (use full namespace to avoid ambiguity with Amazon.DynamoDBv2.ProjectionType)
        var projectionTypeValue = index.ProjectionType switch
        {
            Models.ProjectionType.KeysOnly => $"{global}Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly",
            Models.ProjectionType.Include => $"{global}Oproto.FluentDynamoDb.Metadata.ProjectionType.Include",
            _ => $"{global}Oproto.FluentDynamoDb.Metadata.ProjectionType.All"
        };
        sb.AppendLine($"                        ProjectionType = {projectionTypeValue},");
        
        // HasProjectionModel - true for Keys Only projections (auto-generated), false otherwise
        var hasProjectionModel = index.RequiresKeysOnlyProjection ? "true" : "false";
        sb.AppendLine($"                        HasProjectionModel = {hasProjectionModel}");

        sb.AppendLine("                    },");
    }

    internal static string GetBaseType(string typeName)
    {
        // Remove nullable annotations and generic type parameters
        var baseType = typeName.TrimEnd('?');

        // Handle nullable value types like int?, bool?, etc.
        if (baseType.StartsWith("System.Nullable<") && baseType.EndsWith(">"))
        {
            var innerType = baseType.Substring(16, baseType.Length - 17); // Remove "System.Nullable<" and ">"
            return innerType;
        }

        return baseType;
    }

    /// <summary>
    /// Gets the DynamoDB attribute type (S, N, B) that the mapper writes for a property: the type that table creation
    /// and the entity, index, projection and keys-only record metadata declare for a key.
    /// </summary>
    /// <param name="propertyType">The C# property type.</param>
    /// <param name="format">
    /// The <c>Format</c> of the property. A number with a format is written as formatted text (S), see
    /// <c>ScalarConversionEmitter.FormattedAttributeValueWrite</c> (GitHub issue #355).
    /// </param>
    internal static string GetDynamoDbAttributeType(string propertyType, string? format = null)
    {
        var baseType = GetBaseType(propertyType);
        var attributeType = baseType switch
        {
            // Numeric types -> N
            "int" or "Int32" or "System.Int32" => "N",
            "long" or "Int64" or "System.Int64" => "N",
            "short" or "Int16" or "System.Int16" => "N",
            "byte" or "Byte" or "System.Byte" => "N",
            "sbyte" or "SByte" or "System.SByte" => "N",
            "double" or "Double" or "System.Double" => "N",
            "float" or "Single" or "System.Single" => "N",
            "decimal" or "Decimal" or "System.Decimal" => "N",
            "uint" or "UInt32" or "System.UInt32" => "N",
            "ulong" or "UInt64" or "System.UInt64" => "N",
            "ushort" or "UInt16" or "System.UInt16" => "N",
            // TimeSpan is stored as its tick count (a Format on it is DYNDB128)
            "TimeSpan" or "System.TimeSpan" => "N",
            // Binary types -> B
            "byte[]" or "Byte[]" or "System.Byte[]" => "B",
            "MemoryStream" or "System.IO.MemoryStream" => "B",
            "Stream" or "System.IO.Stream" => "B",
            // Everything else (string, DateTime, Guid, etc.) -> S
            _ => "S"
        };
        // A number with a Format is stored as the formatted text, not as N
        if (attributeType == "N" && !string.IsNullOrEmpty(format) && baseType is not ("TimeSpan" or "System.TimeSpan"))
        {
            return "S";
        }
        return attributeType;
    }
    internal static string GetSimpleTypeName(string fullTypeName)
    {
        // Remove nullable annotations
        var typeName = fullTypeName.TrimEnd('?');
        
        // Extract simple type name without namespace
        // e.g., "TestNamespace.ProductAttributes" -> "ProductAttributes"
        var lastDotIndex = typeName.LastIndexOf('.');
        if (lastDotIndex >= 0 && lastDotIndex < typeName.Length - 1)
        {
            return typeName.Substring(lastDotIndex + 1);
        }
        
        return typeName;
    }

    internal static string GetTypeForMetadata(string typeName)
    {
        // For metadata, we need the actual type without nullable annotations
        // The typeof operator cannot be used with nullable reference types (e.g., List<string>?)
        // so we strip the trailing ? for reference types
        var baseType = typeName.TrimEnd('?');

        // Convert common type aliases to full type names for typeof()
        return baseType switch
        {
            "string" => "string",
            "int" => "int",
            "long" => "long",
            "double" => "double",
            "float" => "float",
            "decimal" => "decimal",
            "bool" => "bool",
            "byte[]" => "byte[]",
            _ => baseType
        };
    }


    internal static string GetCollectionElementType(string collectionType)
    {
        // The element type of a list or set type, with or without the System.Collections.Generic. prefix (issue #339).
        // "object" when the element type cannot be determined.
        return CollectionTypeText.GetElementType(collectionType);
    }
    private static string GetCollectionTypeName(string collectionType)
    {
        // The concrete type that the mapper creates: a List for every list type (List, IList, ICollection,
        // IEnumerable, IReadOnlyList, IReadOnlyCollection), a HashSet for every set type. Default to List.
        return CollectionTypeText.IsSet(collectionType) ? "HashSet" : "List";
    }
    /// <summary>
    /// The number of elements of a list or set property: <c>Count</c>, or <c>Count()</c> for an
    /// <c>IEnumerable&lt;T&gt;</c> property, which has no <c>Count</c> property (issue #339).
    /// </summary>
    internal static string CollectionCount(string valueExpression, string propertyType) =>
        CollectionTypeText.NeedsCountMethod(propertyType) ? $"{valueExpression}.Count()" : $"{valueExpression}.Count";
    internal static bool IsNumericType(string typeName)
    {
        var baseType = GetBaseType(typeName);
        var numericTypes = new[]
        {
            "int", "long", "double", "float", "decimal", "byte", "short", "uint", "ulong", "ushort",
            "System.Int32", "System.Int64", "System.Double", "System.Single", "System.Decimal",
            "System.Byte", "System.Int16", "System.UInt32", "System.UInt64", "System.UInt16"
        };

        return numericTypes.Contains(baseType);
    }

    private static void GenerateExtractedKeyLogic(StringBuilder sb, PropertyModel extractedProperty, MappingTarget target)
    {
        var extractedKey = extractedProperty.ExtractedKey!;
        var propertyName = extractedProperty.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var sourcePropertyName = extractedKey.SourceProperty;
        var escapedSourceProperty = EscapePropertyName(sourcePropertyName);
        var index = extractedKey.Index;
        var separator = extractedKey.Separator;

        // Look up the source property to check for custom format strings
        var sourcePropertyModel = target.Properties.FirstOrDefault(p => p.PropertyName == sourcePropertyName);

        // Map placeholder index to actual split index when the source property uses a custom format
        var actualIndex = index;
        if (sourcePropertyModel?.ComputedKey?.HasCustomFormat == true)
        {
            actualIndex = FormatPlaceholderMapper.GetSplitIndex(
                sourcePropertyModel.ComputedKey.Format!, separator[0], index);
        }

        var partsVariable = $"{sourcePropertyName.ToLowerInvariant()}Parts";
        var valueExpression = $"{partsVariable}[{actualIndex}]";
        // A placeholder with a format specifier was written by string.Format with that specifier (see KeyTextReadForMapper)
        var specifier = sourcePropertyModel?.ComputedKey?.HasCustomFormat == true
            ? FormatSpecifierHelper.GetSpecifierForIndex(sourcePropertyModel.ComputedKey.Format, index)
            : null;
        var conversionExpression = ScalarConversionEmitter.KeyTextReadForMapper(valueExpression, GetBaseType(extractedProperty.PropertyType), extractedProperty.IsEnum, specifier);

        sb.AppendLine($"            if (!string.IsNullOrEmpty(entity.{escapedSourceProperty}))");
        sb.AppendLine("            {");
        sb.AppendLine($"                var {partsVariable} = entity.{escapedSourceProperty}.Split('{separator}');");
        sb.AppendLine($"                if ({partsVariable}.Length > {actualIndex})");
        sb.AppendLine("                {");
        if (HidesValue(extractedProperty) || (sourcePropertyModel != null && HidesValue(sourcePropertyModel)))
        {
            // The text of a component of a sensitive key is its value: the parse exception of the BCL quotes it (issue #344)
            sb.AppendLine("                    try");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        entity.{escapedPropertyName} = {conversionExpression};");
            sb.AppendLine("                    }");
            sb.AppendLine("                    catch (Exception ex)");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        throw DynamoDbMappingException.SanitizeSensitiveFailure(\"{propertyName}\", typeof({GetTypeForMetadata(extractedProperty.PropertyType)}), ex);");
            sb.AppendLine("                    }");
        }
        else
        {
            sb.AppendLine($"                    entity.{escapedPropertyName} = {conversionExpression};");
        }
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    private static void GenerateEncryptedPropertyFromAttributeValue(StringBuilder sb, PropertyModel property, MappingTarget target)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var cacheTtlSeconds = property.Security?.EncryptionConfig?.CacheTtlSeconds ?? 300;
        var keyAlias = property.Security?.EncryptionConfig?.KeyAlias;

        sb.AppendLine($"            // Decrypt {propertyName}");
        sb.AppendLine($"            if (item.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}Value))");
        sb.AppendLine("            {");
        sb.AppendLine("                if (fieldEncryptor != null)");
        sb.AppendLine("                {");
        sb.AppendLine("                    try");
        sb.AppendLine("                    {");
        
        // Read Binary (B) AttributeValue
        sb.AppendLine($"                        if ({propertyName.ToLowerInvariant()}Value.B != null)");
        sb.AppendLine("                        {");
        sb.AppendLine($"                            byte[] {propertyName}Ciphertext;");
        sb.AppendLine($"                            using (var ms = {propertyName.ToLowerInvariant()}Value.B)");
        sb.AppendLine("                            {");
        sb.AppendLine($"                                {propertyName}Ciphertext = ms.ToArray();");
        sb.AppendLine("                            }");
        sb.AppendLine();

        // Create encryption context
        sb.AppendLine("                            var encryptionContext = new FieldEncryptionContext");
        sb.AppendLine("                            {");
        sb.AppendLine("                                ContextId = DynamoDbOperationContext.EncryptionContextId,");
        
        // Add KeyAlias if specified and non-empty/non-whitespace
        if (!string.IsNullOrWhiteSpace(keyAlias))
        {
            sb.AppendLine($"                                CacheTtlSeconds = {cacheTtlSeconds},");
            sb.AppendLine($"                                KeyAlias = \"{keyAlias}\"");
        }
        else
        {
            sb.AppendLine($"                                CacheTtlSeconds = {cacheTtlSeconds}");
        }
        
        sb.AppendLine("                            };");
        sb.AppendLine();

        // Call DecryptAsync
        EmitDecryptCall(sb, propertyName, $"{propertyName}Plaintext", $"{propertyName}Ciphertext", "encryptionContext", "cancellationToken", "                            ");
        sb.AppendLine();

        // Convert bytes back to property type
        EmitEncryptedPlaintextRead(sb, property, "                            ");
        
        sb.AppendLine("                        }");
        sb.AppendLine("                    }");
        sb.AppendLine("                    catch (Exception ex)");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        throw DynamoDbMappingException.PropertyConversionFailed(");
        sb.AppendLine($"                            typeof({target.TypeName}),");
        sb.AppendLine($"                            \"{propertyName}\",");
        sb.AppendLine($"                            {propertyName.ToLowerInvariant()}Value,");
        sb.AppendLine($"                            typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine("                            ex);");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("                else");
        sb.AppendLine("                {");
        sb.AppendLine($"                    throw new InvalidOperationException(\"Property {propertyName} is marked with [Encrypted] but no IFieldEncryptor is configured. Add the Oproto.FluentDynamoDb.Encryption.Kms package and configure encryption.\");");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    /// <summary>
    /// Whether the value of the property must not reach an exception message, <c>Data</c>, <c>ToString()</c> or a log:
    /// a <c>[Sensitive]</c> property, and an <c>[Encrypted]</c> property, which the analyzer treats as sensitive (issue #344).
    /// </summary>
    internal static bool HidesValue(PropertyModel property)
    {
        return property.Security?.IsSensitive == true;
    }

    /// <summary>
    /// Whether the text of a key property of the entity must not reach an exception or a log: the key is itself
    /// <c>[Sensitive]</c> or <c>[Encrypted]</c>, or it is a <c>[Computed]</c> key with a source property or an
    /// <c>[Extracted]</c> component that is, because the key text holds that value. The same rule as the key helpers of
    /// <c>KeysGenerator</c> (issues #344 and #349).
    /// </summary>
    internal static bool HidesKeyText(EntityModel entity, PropertyModel key)
    {
        if (HidesValue(key))
        {
            return true;
        }
        if (entity.Properties.Any(p => p.ExtractedKey != null && p.ExtractedKey.SourceProperty == key.PropertyName && HidesValue(p)))
        {
            return true;
        }
        var sources = key.ComputedKey?.SourceProperties;
        return sources != null && sources.Any(name => entity.Properties.Any(p => p.PropertyName == name && HidesValue(p)));
    }

    /// <summary>
    /// The factory of <c>DynamoDbMappingException</c> for the conversion failure of a property: the one that redacts the
    /// stored value for a sensitive property, <c>PropertyConversionFailed</c> for any other. The encrypted read does not use
    /// it, because it throws its own sanitized exception and the failure of the encryptor must stay visible.
    /// </summary>
    internal static string ConversionFailedFactory(PropertyModel property)
    {
        return HidesValue(property) ? "SensitivePropertyConversionFailed" : "PropertyConversionFailed";
    }

    /// <summary>
    /// For a sensitive property, the first statement of a <c>catch (Exception ex)</c> block that reads it: <c>ex</c> becomes
    /// the sanitized exception, so that the log calls and the exception that follow use it and not the BCL exception,
    /// whose message quotes the stored text (issue #344). Emits nothing for any other property.
    /// </summary>
    /// <param name="sb">The builder.</param>
    /// <param name="property">The property that is read.</param>
    /// <param name="indentation">The indentation of the statement.</param>
    internal static void EmitSanitizedCatch(StringBuilder sb, PropertyModel property, string indentation)
    {
        if (!HidesValue(property))
        {
            return;
        }

        sb.AppendLine($"{indentation}ex = DynamoDbMappingException.SanitizeSensitiveFailure(\"{property.PropertyName}\", typeof({GetTypeForMetadata(property.PropertyType)}), ex);");
    }

    /// <summary>
    /// Emits the JSON deserialization of the blob of a property. For a sensitive or encrypted property a failure of the
    /// serializer is replaced by the sanitized exception: the message of a serializer can quote the value (Newtonsoft.Json:
    /// <c>Error converting value "..." to type 'System.Int32'</c>) and the JSON is the value of the property (issue #344).
    /// </summary>
    /// <param name="sb">The builder.</param>
    /// <param name="property">The blob property.</param>
    /// <param name="innerType">The type that the JSON is deserialized to.</param>
    /// <param name="indentation">The indentation of the statements.</param>
    private static void EmitBlobJsonDeserialize(StringBuilder sb, PropertyModel property, string innerType, string indentation)
    {
        if (!HidesValue(property))
        {
            sb.AppendLine($"{indentation}return options.JsonSerializer.Deserialize<{innerType}>(json);");
            return;
        }

        sb.AppendLine($"{indentation}try");
        sb.AppendLine($"{indentation}{{");
        sb.AppendLine($"{indentation}    return options.JsonSerializer.Deserialize<{innerType}>(json);");
        sb.AppendLine($"{indentation}}}");
        sb.AppendLine($"{indentation}catch (Exception ex)");
        sb.AppendLine($"{indentation}{{");
        sb.AppendLine($"{indentation}    throw DynamoDbMappingException.SanitizeSensitiveFailure(\"{property.PropertyName}\", typeof({innerType}), ex);");
        sb.AppendLine($"{indentation}}}");
    }

    /// <summary>
    /// Emits the throw of a failed read of a sensitive <c>GeoLocation</c>: the redacted mapping exception, which holds neither
    /// the coordinates, nor the spatial index text, nor the message of the exception that the decoding raised (issue #344).
    /// </summary>
    /// <param name="sb">The builder.</param>
    /// <param name="property">The <c>GeoLocation</c> property.</param>
    /// <param name="target">The mapping target that owns the property.</param>
    /// <param name="indentation">The indentation of the statement.</param>
    /// <param name="attributeValueVariable">The variable that holds the attribute value that was read.</param>
    private static void EmitSensitiveGeoFailure(StringBuilder sb, PropertyModel property, MappingTarget target, string indentation, string attributeValueVariable)
    {
        sb.AppendLine($"{indentation}throw DynamoDbMappingException.SensitivePropertyConversionFailed(");
        sb.AppendLine($"{indentation}    typeof({target.TypeName}),");
        sb.AppendLine($"{indentation}    \"{property.PropertyName}\",");
        sb.AppendLine($"{indentation}    {attributeValueVariable},");
        sb.AppendLine($"{indentation}    typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine($"{indentation}    ex);");
    }

    /// <summary>
    /// Emits the call of <c>IFieldEncryptor.DecryptAsync</c> and the assignment of its result to <paramref name="resultVariable"/>.
    /// A failure of the encryptor is replaced by <c>DynamoDbMappingException.DecryptionFailed</c>: the exception of an
    /// encryptor can hold the decrypted text in its message, <c>Data</c> or inner exceptions, so it is not kept, and the
    /// replacement names the property and the type of the exception only (issue #344). A cancellation is replaced too
    /// (issue #349): <c>DecryptionFailed</c> returns an <c>OperationCanceledException</c> with the same token and no cause
    /// message, <c>Data</c> or inner exception, so a caller that tests for a cancellation still matches.
    /// </summary>
    /// <param name="sb">The builder.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="resultVariable">The variable that receives the plaintext bytes, declared by this method.</param>
    /// <param name="ciphertextExpression">The expression of the ciphertext.</param>
    /// <param name="contextExpression">The expression of the <c>FieldEncryptionContext</c>.</param>
    /// <param name="cancellationExpression">The expression of the cancellation token.</param>
    /// <param name="indentation">The indentation of the statements.</param>
    internal static void EmitDecryptCall(
        StringBuilder sb, string propertyName, string resultVariable, string ciphertextExpression,
        string contextExpression, string cancellationExpression, string indentation)
    {
        sb.AppendLine($"{indentation}byte[] {resultVariable};");
        sb.AppendLine($"{indentation}try");
        sb.AppendLine($"{indentation}{{");
        sb.AppendLine($"{indentation}    {resultVariable} = await fieldEncryptor.DecryptAsync(");
        sb.AppendLine($"{indentation}        {ciphertextExpression},");
        sb.AppendLine($"{indentation}        \"{propertyName}\",");
        sb.AppendLine($"{indentation}        {contextExpression},");
        sb.AppendLine($"{indentation}        {cancellationExpression}).ConfigureAwait(false);");
        sb.AppendLine($"{indentation}}}");
        sb.AppendLine($"{indentation}catch (Exception decryptionFailure)");
        sb.AppendLine($"{indentation}{{");
        sb.AppendLine($"{indentation}    throw DynamoDbMappingException.DecryptionFailed(\"{propertyName}\", decryptionFailure);");
        sb.AppendLine($"{indentation}}}");
    }

    /// <summary>
    /// Emits the statements that assign the decrypted bytes in <c>{propertyName}Plaintext</c> to the property of
    /// <c>entity</c>. A <c>byte[]</c> property takes the bytes as they are (issue #279). Every other type is decoded as
    /// UTF-8 text into <c>{propertyName}String</c> and read by <see cref="EmitEncryptedTextRead"/>.
    /// </summary>
    /// <param name="sb">The builder.</param>
    /// <param name="property">The encrypted property.</param>
    /// <param name="indentation">The indentation of the statements.</param>
    internal static void EmitEncryptedPlaintextRead(StringBuilder sb, PropertyModel property, string indentation)
    {
        var propertyName = property.PropertyName;
        if (ScalarConversionEmitter.IsByteArray(GetBaseType(property.PropertyType)))
        {
            // The setter of the property gets the decrypted bytes: an exception that it throws can hold them (issue #349)
            foreach (var line in ScalarConversionEmitter.SanitizedAssignmentLines(
                ScalarConversionEmitter.EncryptedBytesRead($"entity.{EscapePropertyName(propertyName)}", $"{propertyName}Plaintext"),
                propertyName, GetTypeForMetadata(property.PropertyType)))
            {
                sb.AppendLine(indentation + line);
            }
            return;
        }
        sb.AppendLine($"{indentation}var {propertyName}String = System.Text.Encoding.UTF8.GetString({propertyName}Plaintext);");
        EmitEncryptedTextRead(sb, property, indentation);
    }
    /// <summary>
    /// Emits the statements that read the decrypted text in <c>{propertyName}String</c> into the property of
    /// <c>entity</c>. A text that is not valid for the type throws a <see cref="FormatException"/> that names the property
    /// and the type and does not hold the text (issue #344, see <see cref="ScalarConversionEmitter.EncryptedTextReadLines"/>).
    /// The assignment to the property is guarded too: an exception that the setter throws can hold the value that it was given,
    /// so it is replaced by the sanitized exception (issue #349).
    /// Every encrypted read of the entity mapper, the multi-item mapper and the stream mapper emits it.
    /// </summary>
    /// <param name="sb">The builder.</param>
    /// <param name="property">The encrypted property.</param>
    /// <param name="indentation">The indentation of the statements.</param>
    internal static void EmitEncryptedTextRead(StringBuilder sb, PropertyModel property, string indentation)
    {
        var propertyName = property.PropertyName;
        var lines = ScalarConversionEmitter.EncryptedTextReadLines(
            GetBaseType(property.PropertyType),
            property.DateTimeKind,
            $"{propertyName}String",
            propertyName,
            $"entity.{EscapePropertyName(propertyName)}",
            $"{propertyName}Parsed",
            property.IsEnum,
            GetTypeForMetadata(property.PropertyType),
            property.Format);
        foreach (var line in lines)
        {
            sb.AppendLine(indentation + line);
        }
    }

    /// <summary>
    /// Escapes a property name if it's a C# reserved keyword (<c>as</c>, <c>class</c>, ...) or, by default,
    /// a DynamoDB reserved word by adding @ prefix. Contextual keywords (<c>value</c>, <c>var</c>, ...)
    /// are valid identifiers and are never escaped.
    /// Pass <c>includeDynamoDbReservedWords: false</c> for an identifier that is only a C# name (accessor
    /// properties, update model properties, parameters, locals): a DynamoDB reserved word such as
    /// <c>Users</c> is a valid C# name there and must not change.
    /// </summary>
    /// <param name="propertyName">The property name to escape.</param>
    /// <param name="includeDynamoDbReservedWords">Whether DynamoDB reserved words are escaped too.</param>
    /// <returns>The escaped property name.</returns>
    internal static string EscapePropertyName(string propertyName, bool includeDynamoDbReservedWords = true)
    {
        // Check if it's a C# keyword (case-sensitive)
        if (SyntaxFacts.GetKeywordKind(propertyName) != SyntaxKind.None)
        {
            return "@" + propertyName;
        }

        if (!includeDynamoDbReservedWords)
        {
            return propertyName;
        }

        // DynamoDB reserved words that might also be used as property names
        var dynamoDbKeywords = new HashSet<string>
        {
            "ABORT", "ABSOLUTE", "ACTION", "ADD", "AFTER", "AGENT", "AGGREGATE", "ALL", "ALLOCATE",
            "ALTER", "ANALYZE", "AND", "ANY", "ARCHIVE", "ARE", "ARRAY", "AS", "ASC", "ASCII",
            "ASENSITIVE", "ASSERTION", "ASYMMETRIC", "AT", "ATOMIC", "ATTACH", "ATTRIBUTE", "AUTH",
            "AUTHORIZATION", "AUTHORIZE", "AUTO", "AVG", "BACK", "BACKUP", "BASE", "BATCH", "BEFORE",
            "BEGIN", "BETWEEN", "BIGINT", "BINARY", "BIT", "BLOB", "BLOCK", "BOOLEAN", "BOTH",
            "BREADTH", "BUCKET", "BULK", "BY", "BYTE", "CALL", "CALLED", "CALLING", "CAPACITY",
            "CASCADE", "CASCADED", "CASE", "CAST", "CATALOG", "CHAR", "CHARACTER", "CHECK", "CLASS",
            "CLOB", "CLOSE", "CLUSTER", "CLUSTERED", "CLUSTERING", "CLUSTERS", "COALESCE", "COLLATE",
            "COLLATION", "COLLECTION", "COLUMN", "COLUMNS", "COMBINE", "COMMENT", "COMMIT", "COMPACT",
            "COMPILE", "COMPRESS", "CONDITION", "CONFLICT", "CONNECT", "CONNECTION", "CONSISTENCY",
            "CONSISTENT", "CONSTRAINT", "CONSTRAINTS", "CONSTRUCTOR", "CONSUMED", "CONTINUE",
            "CONVERT", "COPY", "CORRESPONDING", "COUNT", "COUNTER", "CREATE", "CROSS", "CUBE",
            "CURRENT", "CURSOR", "CYCLE", "DATA", "DATABASE", "DATE", "DATETIME", "DAY", "DEALLOCATE",
            "DEC", "DECIMAL", "DECLARE", "DEFAULT", "DEFERRABLE", "DEFERRED", "DEFINE", "DEFINED",
            "DEFINITION", "DELETE", "DELIMITED", "DEPTH", "DEREF", "DESC", "DESCRIBE", "DESCRIPTOR",
            "DETACH", "DETERMINISTIC", "DIAGNOSTICS", "DIRECTORIES", "DISABLE", "DISCONNECT",
            "DISTINCT", "DISTRIBUTE", "DO", "DOMAIN", "DOUBLE", "DROP", "DUMP", "DURATION", "DYNAMIC",
            "EACH", "ELEMENT", "ELSE", "ELSEIF", "EMPTY", "ENABLE", "END", "EQUAL", "EQUALS", "ERROR",
            "ESCAPE", "ESCAPED", "EVAL", "EVALUATE", "EXCEEDED", "EXCEPT", "EXCEPTION", "EXCEPTIONS",
            "EXCLUSIVE", "EXEC", "EXECUTE", "EXISTS", "EXIT", "EXPLAIN", "EXPLODE", "EXPORT",
            "EXPRESSION", "EXTENDED", "EXTERNAL", "EXTRACT", "FAIL", "FALSE", "FAMILY", "FETCH",
            "FIELDS", "FILE", "FILTER", "FILTERING", "FINAL", "FINISH", "FIRST", "FIXED", "FLATTERN",
            "FLOAT", "FOR", "FORCE", "FOREIGN", "FORMAT", "FORWARD", "FOUND", "FREE", "FROM", "FULL",
            "FUNCTION", "FUNCTIONS", "GENERAL", "GENERATE", "GET", "GLOB", "GLOBAL", "GO", "GOTO",
            "GRANT", "GREATER", "GROUP", "GROUPING", "HANDLER", "HASH", "HAVE", "HAVING", "HEAP",
            "HIDDEN", "HOLD", "HOUR", "IDENTIFIED", "IDENTITY", "IF", "IGNORE", "IMMEDIATE", "IMPORT",
            "IN", "INCLUDING", "INCLUSIVE", "INCREMENT", "INCREMENTAL", "INDEX", "INDEXED", "INDEXES",
            "INDICATOR", "INFINITE", "INITIALLY", "INLINE", "INNER", "INNTER", "INOUT", "INPUT",
            "INSENSITIVE", "INSERT", "INSTEAD", "INT", "INTEGER", "INTERSECT", "INTERVAL", "INTO",
            "INVALIDATE", "IS", "ISOLATION", "ITEM", "ITEMS", "ITERATE", "JOIN", "KEY", "KEYS",
            "LAG", "LANGUAGE", "LARGE", "LAST", "LATERAL", "LEAD", "LEADING", "LEAVE", "LEFT",
            "LENGTH", "LESS", "LEVEL", "LIKE", "LIMIT", "LIMITED", "LINES", "LIST", "LOAD", "LOCAL",
            "LOCALTIME", "LOCALTIMESTAMP", "LOCATION", "LOCATOR", "LOCK", "LOCKS", "LOG", "LOGED",
            "LONG", "LOOP", "LOWER", "MAP", "MATCH", "MATERIALIZED", "MAX", "MAXLEN", "MEMBER",
            "MERGE", "METHOD", "METRICS", "MIN", "MINUS", "MINUTE", "MISSING", "MOD", "MODE",
            "MODIFIES", "MODIFY", "MODULE", "MONTH", "MULTI", "MULTISET", "NAME", "NAMES", "NATIONAL",
            "NATURAL", "NCHAR", "NCLOB", "NEW", "NEXT", "NO", "NONE", "NOT", "NULL", "NULLIF",
            "NUMBER", "NUMERIC", "OBJECT", "OF", "OFFLINE", "OFFSET", "OLD", "ON", "ONLINE", "ONLY",
            "OPAQUE", "OPEN", "OPERATOR", "OPTION", "OR", "ORDER", "ORDINALITY", "OTHER", "OTHERS",
            "OUT", "OUTER", "OUTPUT", "OVER", "OVERLAPS", "OVERRIDE", "OWNER", "PAD", "PARALLEL",
            "PARAMETER", "PARAMETERS", "PARTIAL", "PARTITION", "PARTITIONED", "PARTITIONS", "PATH",
            "PERCENT", "PERCENTILE", "PERMISSION", "PERMISSIONS", "PIPE", "PIPELINED", "PLAN", "POOL",
            "POSITION", "PRECISION", "PREPARE", "PRESERVE", "PRIMARY", "PRIOR", "PRIVATE", "PRIVILEGES",
            "PROCEDURE", "PROCESSED", "PROJECT", "PROJECTION", "PROPERTY", "PROVISIONING", "PUBLIC",
            "PUT", "QUERY", "QUIT", "QUORUM", "RAISE", "RANDOM", "RANGE", "RANK", "RAW", "READ",
            "READS", "REAL", "REBUILD", "RECORD", "RECURSIVE", "REDUCE", "REF", "REFERENCE",
            "REFERENCES", "REFERENCING", "REGEXP", "REGION", "REINDEX", "RELATIVE", "RELEASE",
            "REMAINDER", "RENAME", "REPEAT", "REPLACE", "REQUEST", "RESET", "RESIGNAL", "RESOURCE",
            "RESPONSE", "RESTORE", "RESTRICT", "RESULT", "RETURN", "RETURNING", "RETURNS", "REVERSE",
            "REVOKE", "RIGHT", "ROLE", "ROLES", "ROLLBACK", "ROLLUP", "ROUTINE", "ROW", "ROWS",
            "RULE", "RULES", "SAMPLE", "SATISFIES", "SAVE", "SAVEPOINT", "SCAN", "SCHEMA", "SCOPE",
            "SCROLL", "SEARCH", "SECOND", "SECTION", "SEGMENT", "SEGMENTS", "SELECT", "SELF",
            "SEMI", "SENSITIVE", "SEPARATE", "SEQUENCE", "SERIALIZABLE", "SESSION", "SET", "SETS",
            "SHARD", "SHARE", "SHARED", "SHORT", "SHOW", "SIGNAL", "SIMILAR", "SIZE", "SKEWED",
            "SMALLINT", "SNAPSHOT", "SOME", "SOURCE", "SPACE", "SPACES", "SPARSE", "SPECIFIC",
            "SPECIFICTYPE", "SPLIT", "SQL", "SQLCODE", "SQLERROR", "SQLEXCEPTION", "SQLSTATE",
            "SQLWARNING", "START", "STATE", "STATIC", "STATUS", "STORAGE", "STORE", "STORED",
            "STREAM", "STRING", "STRUCT", "STYLE", "SUB", "SUBMULTISET", "SUBPARTITION", "SUBSTRING",
            "SUBTYPE", "SUM", "SUPER", "SYMMETRIC", "SYNONYM", "SYSTEM", "TABLE", "TABLESAMPLE",
            "TEMP", "TEMPORARY", "TERMINATED", "TEXT", "THAN", "THEN", "THROUGHPUT", "TIME",
            "TIMESTAMP", "TIMEZONE", "TINYINT", "TO", "TOKEN", "TOTAL", "TOUCH", "TRAILING",
            "TRANSACTION", "TRANSFORM", "TRANSLATE", "TRANSLATION", "TREAT", "TRIGGER", "TRIM",
            "TRUE", "TRUNCATE", "TTL", "TUPLE", "TYPE", "UNDER", "UNDO", "UNION", "UNIQUE", "UNIT",
            "UNKNOWN", "UNLOGGED", "UNNEST", "UNPROCESSED", "UNSIGNED", "UNTIL", "UPDATE", "UPPER",
            "URL", "USAGE", "USE", "USER", "USERS", "USING", "UUID", "VACUUM", "VALUE", "VALUED",
            "VALUES", "VARCHAR", "VARIABLE", "VARIANCE", "VARINT", "VARYING", "VIEW", "VIEWS",
            "VIRTUAL", "VOID", "WAIT", "WHEN", "WHENEVER", "WHERE", "WHILE", "WINDOW", "WITH",
            "WITHIN", "WITHOUT", "WORK", "WRAPPED", "WRITE", "YEAR", "ZONE"
        };

        // Check if it's a C# keyword (case-sensitive)
        // Check if it's a DynamoDB reserved word (case-insensitive)
        if (dynamoDbKeywords.Contains(propertyName.ToUpperInvariant()))
        {
            return "@" + propertyName;
        }

        return propertyName;
    }

    /// <summary>
    /// Checks if a property type is GeoLocation.
    /// </summary>
    internal static bool IsGeoLocationType(string propertyType)
    {
        var baseType = GetBaseType(propertyType);
        return baseType == "GeoLocation" || 
               baseType == "Oproto.FluentDynamoDb.Geospatial.GeoLocation";
    }

    /// <summary>
    /// Generates code to deserialize a GeoLocation property from a spatial index string AttributeValue.
    /// Supports GeoHash, S2, and H3 spatial indexing systems.
    /// When coordinate storage is configured, prefers exact coordinates over spatial index decoding.
    /// </summary>
    private static void GenerateGeoLocationPropertyFromAttributeValue(StringBuilder sb, PropertyModel property, MappingTarget target, string itemVariableName = "item")
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        
        // Use property name as suffix for decoded variable to avoid conflicts with multiple GeoLocation properties
        var decodedVarName = $"decoded{propertyName}";
        
        // Determine spatial index type (default to GeoHash for backward compatibility)
        var spatialIndexType = property.SpatialIndexType ?? "GeoHash";
        
        // Get decoding method and index type name based on index type
        string decodingCall;
        string indexTypeName;
        
        switch (spatialIndexType)
        {
            case "S2":
                decodingCall = "S2Extensions.FromS2Token";
                indexTypeName = "S2 token";
                break;
            
            case "H3":
                decodingCall = "H3Extensions.FromH3Index";
                indexTypeName = "H3 index";
                break;
            
            case "GeoHash":
            default:
                decodingCall = "GeoHashExtensions.FromGeoHash";
                indexTypeName = "GeoHash";
                break;
        }

        // Check if coordinate storage is configured
        var hasCoordinateStorage = property.HasCoordinateStorage;
        
        if (hasCoordinateStorage)
        {
            sb.AppendLine($"            // Deserialize GeoLocation property {propertyName} from coordinates (if available) or {indexTypeName}");
            sb.AppendLine($"            // Priority: 1) Exact coordinates, 2) Spatial index decoding");
            sb.AppendLine($"            if ({itemVariableName}.TryGetValue(\"{property.LatitudeAttributeName}\", out var {propertyName.ToLowerInvariant()}LatValue) && ");
            sb.AppendLine($"                {itemVariableName}.TryGetValue(\"{property.LongitudeAttributeName}\", out var {propertyName.ToLowerInvariant()}LonValue) &&");
            sb.AppendLine($"                {propertyName.ToLowerInvariant()}LatValue.N != null && {propertyName.ToLowerInvariant()}LonValue.N != null)");
            sb.AppendLine("            {");
            sb.AppendLine("                // Reconstruct from exact coordinates");
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    var latitude = {ScalarConversionEmitter.GeoCoordinateFromText($"{propertyName.ToLowerInvariant()}LatValue.N")};");
            sb.AppendLine($"                    var longitude = {ScalarConversionEmitter.GeoCoordinateFromText($"{propertyName.ToLowerInvariant()}LonValue.N")};");
            sb.AppendLine($"                    // Also read the spatial index if available to preserve it");
            sb.AppendLine($"                    string? spatialIndexValue = null;");
            sb.AppendLine($"                    if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}IndexValue) && {propertyName.ToLowerInvariant()}IndexValue.S != null)");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        spatialIndexValue = {propertyName.ToLowerInvariant()}IndexValue.S;");
            sb.AppendLine("                    }");
            sb.AppendLine($"                    entity.{escapedPropertyName} = new Oproto.FluentDynamoDb.Geospatial.GeoLocation(latitude, longitude, spatialIndexValue);");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            if (HidesValue(property))
            {
                // A sensitive location: neither the coordinates nor the message of the parse are part of the exception (issue #344)
                EmitSensitiveGeoFailure(sb, property, target, "                    ", $"{propertyName.ToLowerInvariant()}LatValue");
            }
            else
            {
                sb.AppendLine($"                    throw new DynamoDbMappingException(");
                sb.AppendLine($"                        $\"Failed to deserialize GeoLocation property '{propertyName}' from coordinate attributes ('{property.LatitudeAttributeName}', '{property.LongitudeAttributeName}'). \" +");
                sb.AppendLine($"                        $\"Latitude: '{{{propertyName.ToLowerInvariant()}LatValue.N}}', Longitude: '{{{propertyName.ToLowerInvariant()}LonValue.N}}'. \" +");
                sb.AppendLine($"                        $\"Error: {{ex.Message}}\",");
                sb.AppendLine("                        ex);");
            }
            sb.AppendLine("                }");
            sb.AppendLine("            }");
            sb.AppendLine($"            else if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}Value) && {propertyName.ToLowerInvariant()}Value.S != null)");
            sb.AppendLine("            {");
            sb.AppendLine($"                // Fallback to spatial index decoding (for backward compatibility or when coordinates are missing)");
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    var spatialIndexString = {propertyName.ToLowerInvariant()}Value.S;");
            sb.AppendLine($"                    var {decodedVarName} = {decodingCall}(spatialIndexString);");
            sb.AppendLine($"                    // Preserve the spatial index by passing it to the constructor");
            sb.AppendLine($"                    entity.{escapedPropertyName} = new Oproto.FluentDynamoDb.Geospatial.GeoLocation({decodedVarName}.Latitude, {decodedVarName}.Longitude, spatialIndexString);");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            if (HidesValue(property))
            {
                EmitSensitiveGeoFailure(sb, property, target, "                    ", $"{propertyName.ToLowerInvariant()}Value");
            }
            else
            {
                sb.AppendLine($"                    throw new DynamoDbMappingException(");
                sb.AppendLine($"                        $\"Failed to deserialize GeoLocation property '{propertyName}' (DynamoDB attribute: '{attributeName}') from {indexTypeName} string '{{{propertyName.ToLowerInvariant()}Value.S}}'. \" +");
                sb.AppendLine($"                        $\"Error: {{ex.Message}}. \" +");
                sb.AppendLine($"                        $\"Ensure the stored value is a valid {indexTypeName} string.\",");
                sb.AppendLine("                        ex);");
            }
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
        else
        {
            sb.AppendLine($"            // Deserialize GeoLocation property {propertyName} from {indexTypeName}");
            sb.AppendLine($"            if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}Value))");
            sb.AppendLine("            {");
            sb.AppendLine($"                if ({propertyName.ToLowerInvariant()}Value.S != null)");
            sb.AppendLine("                {");
            sb.AppendLine("                    try");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        var spatialIndexString = {propertyName.ToLowerInvariant()}Value.S;");
            sb.AppendLine($"                        var {decodedVarName} = {decodingCall}(spatialIndexString);");
            sb.AppendLine($"                        // Preserve the spatial index by passing it to the constructor");
            sb.AppendLine($"                        entity.{escapedPropertyName} = new Oproto.FluentDynamoDb.Geospatial.GeoLocation({decodedVarName}.Latitude, {decodedVarName}.Longitude, spatialIndexString);");
            sb.AppendLine("                    }");
            sb.AppendLine("                    catch (Exception ex)");
            sb.AppendLine("                    {");
            if (HidesValue(property))
            {
                EmitSensitiveGeoFailure(sb, property, target, "                        ", $"{propertyName.ToLowerInvariant()}Value");
            }
            else
            {
                sb.AppendLine($"                        throw new DynamoDbMappingException(");
                sb.AppendLine($"                            $\"Failed to deserialize GeoLocation property '{propertyName}' (DynamoDB attribute: '{attributeName}') from {indexTypeName} string '{{{propertyName.ToLowerInvariant()}Value.S}}'. \" +");
                sb.AppendLine($"                            $\"Error: {{ex.Message}}. \" +");
                sb.AppendLine($"                            $\"Ensure the stored value is a valid {indexTypeName} string.\",");
                sb.AppendLine("                            ex);");
            }
            sb.AppendLine("                    }");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
    }
}
