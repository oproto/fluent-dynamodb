using Microsoft.CodeAnalysis;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.Utilities;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Generates stream conversion methods for entities with [GenerateStreamConversion] attribute.
/// Creates FromDynamoDbStream and FromStreamImage methods that deserialize Lambda AttributeValue dictionaries.
/// </summary>
/// <remarks>
/// <para><strong>Architecture:</strong></para>
/// <para>
/// StreamMapperGenerator creates conversion methods specifically for DynamoDB Streams processing:
/// - FromDynamoDbStream: Converts Lambda AttributeValue dictionaries to C# entities
/// - FromStreamImage: Helper method that selects NewImage or OldImage from StreamRecord
/// - FromDynamoDbStreamAsync and FromStreamImageAsync: the same for an entity with an [Encrypted] property,
///   which has to be decrypted with the asynchronous IFieldEncryptor (the stream counterpart of FromDynamoDbAsync)
/// </para>
/// <para><strong>Key Differences from Standard Mapping:</strong></para>
/// <list type="bullet">
/// <item><description>Uses Amazon.Lambda.DynamoDBEvents.AttributeValue instead of SDK AttributeValue</description></item>
/// <item><description>Validates discriminators when configured</description></item>
/// <item><description>Returns null for null input (stream records may have null images)</description></item>
/// </list>
/// <para>
/// A property is read with the same conversion as the entity mapper reads it with: the expression comes from
/// <see cref="ScalarConversionEmitter"/> and this class only decides which member of the attribute value holds the
/// property and wraps the expression in the null checks. A property that the stream mapper cannot read (a shape that
/// needs the table options, a blob provider or the SDK attribute value) is not assigned and is reported with
/// DYNDB131, and the generated code says so in a comment.
/// </para>
/// </remarks>
internal static class StreamMapperGenerator
{
    /// <summary>The kinds of read that the stream mapper generates for a property.</summary>
    private enum ReadKind
    {
        /// <summary>A constant key: it has no setter, so nothing is read.</summary>
        Constant,
        /// <summary>The property cannot be read by the stream mapper: DYNDB131 and a comment.</summary>
        Unsupported,
        /// <summary>An [Encrypted] property: decrypted by the asynchronous method.</summary>
        Encrypted,
        /// <summary>A [TimeToLive] DateTime or DateTimeOffset: Unix epoch seconds in an N attribute.</summary>
        TimeToLive,
        /// <summary>A scalar: S, N, B or BOOL.</summary>
        Scalar,
        /// <summary>A scalar stored as formatted text in S.</summary>
        Formatted,
        /// <summary>A list: L.</summary>
        List,
        /// <summary>A set: SS, NS or BS.</summary>
        Set,
        /// <summary>A Dictionary&lt;string, string&gt;: M.</summary>
        StringMap,
    }

    /// <summary>How the stream mapper reads one property.</summary>
    private sealed class ReadPlan
    {
        public ReadPlan(PropertyModel property, ReadKind kind, string? reason = null, string? elementType = null)
        {
            Property = property;
            Kind = kind;
            Reason = reason;
            ElementType = elementType;
        }

        public PropertyModel Property { get; }

        public ReadKind Kind { get; }

        public string? Reason { get; }

        public string? ElementType { get; }
    }

    /// <summary>
    /// Generates stream conversion methods for an entity.
    /// Only generates if GenerateStreamConversion is true.
    /// </summary>
    /// <param name="entity">The entity model to generate stream conversion for.</param>
    /// <param name="diagnostics">Receives DYNDB131 for each property that the stream mapper does not read. May be null.</param>
    /// <returns>The generated C# source code, or empty string if not applicable.</returns>
    public static string GenerateStreamConversion(EntityModel entity, ICollection<Diagnostic>? diagnostics = null)
    {
        if (!entity.GenerateStreamConversion)
        {
            return string.Empty;
        }

        var plans = entity.Properties
            .Where(p => p.HasAttributeMapping && !p.IsExtracted)
            .Select(p => Plan(p, entity))
            .ToList();

        if (diagnostics != null)
        {
            ReportUnsupported(entity, plans, diagnostics);
        }

        // An encrypted property that the stream mapper cannot read at all (an unsupported type) is only reported
        var hasEncryptedProperties = plans.Any(p => p.Kind == ReadKind.Encrypted);

        var sb = new StringBuilder();

        // File header with auto-generated comment, nullable directive, timestamp, and version
        FileHeaderGenerator.GenerateFileHeader(sb);

        // All necessary using statements
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.Linq;");
        if (hasEncryptedProperties)
        {
            sb.AppendLine("using System.Threading;");
            sb.AppendLine("using System.Threading.Tasks;");
        }

        sb.AppendLine("using Amazon.Lambda.DynamoDBEvents;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Context;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Mapping;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Providers.Encryption;");
        sb.AppendLine();

        // Namespace declaration
        NamespaceBlock.Open(sb, entity.Namespace);

        // XML documentation
        sb.AppendLine($"    /// <summary>");
        sb.AppendLine($"    /// Stream conversion methods for {entity.ClassName}.");
        sb.AppendLine($"    /// Provides deserialization from DynamoDB Stream events using Lambda AttributeValue types.");
        sb.AppendLine($"    /// </summary>");

        // Partial class declaration
        sb.AppendLine($"    public partial class {entity.ClassName}");
        sb.AppendLine("    {");

        if (hasEncryptedProperties)
        {
            // The encrypted property needs the asynchronous IFieldEncryptor: the synchronous methods say so, as the
            // synchronous methods of the entity mapper do, and the asynchronous methods read the image
            GenerateEncryptedSyncStubs(sb, entity);
            GenerateFromDynamoDbStreamMethod(sb, entity, plans, isAsync: true);
            GenerateFromStreamImageAsyncMethod(sb, entity);
        }
        else
        {
            GenerateFromDynamoDbStreamMethod(sb, entity, plans, isAsync: false);
            GenerateFromStreamImageMethod(sb, entity);
        }

        // Closing braces for class and namespace
        sb.AppendLine("    }");
        NamespaceBlock.Close(sb, entity.Namespace);

        return sb.ToString();
    }

    // ---- Planning: which read each property gets ---------------------------------------------------------------

    private static ReadPlan Plan(PropertyModel property, EntityModel entity)
    {
        var propertyType = property.PropertyType;
        var baseType = PropertyMappingEmitter.GetBaseType(propertyType);

        // A constant key has no setter: the entity mapper only validates it
        if (property.IsConstantKey || property.IsReadOnlyKeyProperty)
        {
            return new ReadPlan(property, ReadKind.Constant);
        }

        if (property.Security?.IsEncrypted == true)
        {
            // An encrypted enum is read as its name by the shared encrypted read (Enum.TryParse, issues #314 and #344)
            return ScalarConversionEmitter.IsStreamScalar(baseType, property.IsEnum)
                && baseType is not ("byte[]" or "System.Byte[]")
                ? new ReadPlan(property, ReadKind.Encrypted)
                : Unsupported(property, "[Encrypted] is read for a string, a number, bool, DateTime, DateTimeOffset, DateOnly, TimeOnly, TimeSpan, char, Guid, Ulid and enum property only");
        }

        if (property.ComplexType?.IsBlobStorage == true)
        {
            return Unsupported(property, "[BlobStorage] loads the value from a blob provider, which the stream mapper does not have");
        }

        if (PropertyMappingEmitter.IsGeoLocationType(propertyType))
        {
            return Unsupported(property, "a GeoLocation is stored by the geospatial mapper, which the stream mapper does not use");
        }

        if (property.ComplexType?.IsTtl == true)
        {
            return baseType is "DateTime" or "System.DateTime" or "DateTimeOffset" or "System.DateTimeOffset"
                ? new ReadPlan(property, ReadKind.TimeToLive)
                : Unsupported(property, "[TimeToLive] is read for a DateTime or DateTimeOffset property only");
        }

        if (property.ComplexType?.IsJsonBlob == true)
        {
            return Unsupported(property, "[JsonBlob] is deserialized with the JSON serializer of the table options, which the stream mapper does not have");
        }

        if (property.ComplexType?.IsMap == true)
        {
            return IsStringMap(propertyType)
                ? new ReadPlan(property, ReadKind.StringMap)
                : Unsupported(property, "only a Dictionary<string, string> map is read; another map, or a nested entity, is converted with the SDK attribute value");
        }

        if (property.ComplexType?.IsListOfMaps == true)
        {
            return Unsupported(property, "a list of nested entities is converted with the SDK attribute value");
        }

        // A byte[] is a scalar (B) although it is also a collection
        if (!(baseType is "byte[]" or "System.Byte[]") && TryGetCollection(propertyType, out var isSet, out var elementType))
        {
            return PlanCollection(property, baseType, isSet, elementType);
        }

        if (property.IsCollection && !(baseType is "byte[]" or "System.Byte[]" or "string" or "System.String"))
        {
            return Unsupported(property, "a collection of this type has no stream conversion; use List<T> or HashSet<T>");
        }

        if (!ScalarConversionEmitter.IsStreamScalar(baseType, property.IsEnum))
        {
            return Unsupported(property, "the type has no stream conversion");
        }

        if (!string.IsNullOrEmpty(property.Format))
        {
            if (ScalarConversionEmitter.StreamFormattedTryParse(baseType, "v", property.Format!, property.DateTimeKind) != null)
            {
                return new ReadPlan(property, ReadKind.Formatted);
            }

            // The entity mapper writes a string, a Guid and a Ulid with a format string as their plain text
            if (property.IsEnum)
            {
                // "D" writes the number and "X" hexadecimal digits: no parse reverses every format, so the property is reported
                return Unsupported(property, "a format string on an enum is written as formatted text that has no stream conversion; remove the Format");
            }
            if (!(baseType is "string" or "System.String" or "Guid" or "System.Guid" or "Ulid" or "System.Ulid"))
            {
                return Unsupported(property, "a format string on a property of this type has no stream conversion");
            }
        }

        return new ReadPlan(property, ReadKind.Scalar);
    }

    private static ReadPlan PlanCollection(PropertyModel property, string baseType, bool isSet, string elementType)
    {
        var elementBase = PropertyMappingEmitter.GetBaseType(elementType);
        if (!isSet)
        {
            return ScalarConversionEmitter.StreamListElementRead(elementType) != null
                ? new ReadPlan(property, ReadKind.List, elementType: elementType)
                : Unsupported(property, $"the list element type '{elementType}' has no stream conversion");
        }

        var isNullableValue = elementType.EndsWith("?", StringComparison.Ordinal)
            && elementBase is not ("string" or "System.String" or "byte[]" or "System.Byte[]");
        var supported = !isNullableValue
            && (elementBase is "string" or "System.String" or "byte[]" or "System.Byte[]"
                || ScalarConversionEmitter.IsNumber(elementBase));
        return supported
            ? new ReadPlan(property, ReadKind.Set, elementType: elementType)
            : Unsupported(property, $"the set element type '{elementType}' has no stream conversion; a set holds strings, numbers or byte arrays");
    }

    private static ReadPlan Unsupported(PropertyModel property, string reason) =>
        new(property, ReadKind.Unsupported, reason);

    private static bool IsStringMap(string propertyType)
    {
        var type = propertyType.TrimEnd('?');
        // The entity analyzer maps a Dictionary<,> only: an IDictionary<,> property is rejected (DYNDB009) before the stream mapper
        return type is "Dictionary<string, string>" or "System.Collections.Generic.Dictionary<string, string>";
    }

    /// <summary>
    /// Parses a list or set property type (<c>List&lt;T&gt;</c>, <c>IList&lt;T&gt;</c>, <c>ICollection&lt;T&gt;</c>,
    /// <c>IEnumerable&lt;T&gt;</c>, <c>IReadOnlyList&lt;T&gt;</c>, <c>HashSet&lt;T&gt;</c> or <c>ISet&lt;T&gt;</c>, with or
    /// without the <c>System.Collections.Generic.</c> prefix).
    /// </summary>
    private static bool TryGetCollection(string propertyType, out bool isSet, out string elementType)
    {
        isSet = false;
        elementType = string.Empty;
        var type = propertyType.TrimEnd('?');
        const string prefix = "System.Collections.Generic.";
        if (type.StartsWith(prefix, StringComparison.Ordinal))
        {
            type = type.Substring(prefix.Length);
        }

        var open = type.IndexOf('<');
        if (open <= 0 || !type.EndsWith(">", StringComparison.Ordinal))
        {
            return false;
        }

        var name = type.Substring(0, open);
        if (name is "List" or "IList" or "ICollection" or "IEnumerable" or "IReadOnlyList" or "IReadOnlyCollection")
        {
            isSet = false;
        }
        else if (name is "HashSet" or "ISet")
        {
            isSet = true;
        }
        else
        {
            return false;
        }

        elementType = type.Substring(open + 1, type.Length - open - 2).Trim();
        return true;
    }

    private static void ReportUnsupported(EntityModel entity, List<ReadPlan> plans, ICollection<Diagnostic> diagnostics)
    {
        foreach (var plan in plans.Where(p => p.Kind == ReadKind.Unsupported))
        {
            var location = plan.Property.PropertyDeclaration?.Identifier.GetLocation()
                ?? entity.ClassDeclaration?.Identifier.GetLocation()
                ?? Location.None;
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.StreamPropertyNotSupported,
                location,
                plan.Property.PropertyName,
                entity.ClassName,
                plan.Property.PropertyType,
                plan.Reason));
        }

        if (entity.EnableDynamicFields)
        {
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.StreamPropertyNotSupported,
                entity.ClassDeclaration?.Identifier.GetLocation() ?? Location.None,
                "DynamicFields",
                entity.ClassName,
                "DynamicFields",
                DynamicFieldsReason));
        }
    }

    private const string DynamicFieldsReason = "the dynamic fields are captured from the SDK attribute values of the entity mapper";

    // ---- The methods ---------------------------------------------------------------------------------------------

    private static void GenerateFromDynamoDbStreamMethod(StringBuilder sb, EntityModel entity, List<ReadPlan> plans, bool isAsync)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Converts a DynamoDB Stream image (Lambda AttributeValue dictionary) to an entity instance.");
        sb.AppendLine("        /// This method is specifically designed for processing DynamoDB Stream events in AWS Lambda.");
        if (isAsync)
        {
            sb.AppendLine("        /// Encrypted properties are decrypted with the field encryptor, as FromDynamoDbAsync does.");
        }

        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"item\">The Lambda AttributeValue dictionary from a stream record image.</param>");

        if (isAsync)
        {
            sb.AppendLine("        /// <param name=\"fieldEncryptor\">The field encryptor that decrypts the encrypted properties.</param>");
            sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for the decryption.</param>");
        }

        sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the input is null.</returns>");

        if (isAsync)
        {
            sb.AppendLine($"        public static async Task<{entity.ClassName}?> FromDynamoDbStreamAsync(");
            sb.AppendLine("            Dictionary<string, DynamoDBEvent.AttributeValue>? item,");
            sb.AppendLine("            IFieldEncryptor? fieldEncryptor = null,");
            sb.AppendLine("            CancellationToken cancellationToken = default)");
        }
        else
        {
            sb.AppendLine($"        public static {entity.ClassName}? FromDynamoDbStream(Dictionary<string, DynamoDBEvent.AttributeValue>? item)");
        }

        sb.AppendLine("        {");
        sb.AppendLine("            if (item == null) return null;");
        sb.AppendLine();
        sb.AppendLine($"            var entity = new {entity.ClassName}();");
        sb.AppendLine();

        foreach (var plan in plans)
        {
            GeneratePropertyFromStreamAttributeValue(sb, plan);
        }

        // Extracted properties are read from the key that holds them, as the entity mapper does
        var extracted = entity.Properties.Where(p => p.IsExtracted).ToArray();
        if (extracted.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("            // Extract component properties from composite keys");
            PropertyMappingEmitter.EmitExtractedKeys(sb, extracted, MappingTarget.From(entity));
        }

        if (entity.EnableDynamicFields)
        {
            sb.AppendLine();
            sb.AppendLine($"            // DynamicFields is not read by the stream mapper: {DynamicFieldsReason}");
        }

        // Generate discriminator validation if configured
        if (entity.Discriminator != null)
        {
            GenerateDiscriminatorValidation(sb, entity);
        }

        sb.AppendLine();
        sb.AppendLine("            return entity;");
        sb.AppendLine("        }");
    }

    private static void GenerateEncryptedSyncStubs(StringBuilder sb, EntityModel entity)
    {
        const string message = "FromDynamoDbStream cannot decrypt the encrypted properties of {0}. Use FromDynamoDbStreamAsync with an IFieldEncryptor instead.";
        var text = string.Format(System.Globalization.CultureInfo.InvariantCulture, message, entity.ClassName);

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Not supported: the entity has encrypted properties, which need the asynchronous field encryptor.");
        sb.AppendLine("        /// Use <see cref=\"FromDynamoDbStreamAsync\"/> instead.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"item\">The Lambda AttributeValue dictionary from a stream record image.</param>");
        sb.AppendLine($"        public static {entity.ClassName}? FromDynamoDbStream(Dictionary<string, DynamoDBEvent.AttributeValue>? item)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new NotSupportedException(");
        sb.AppendLine($"                \"{text}\");");
        sb.AppendLine("        }");

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Not supported: the entity has encrypted properties, which need the asynchronous field encryptor.");
        sb.AppendLine("        /// Use <see cref=\"FromStreamImageAsync\"/> instead.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"streamRecord\">The DynamoDB stream record.</param>");
        sb.AppendLine("        /// <param name=\"useNewImage\">True to use NewImage, false to use OldImage.</param>");
        sb.AppendLine($"        public static {entity.ClassName}? FromStreamImage(");
        sb.AppendLine("            DynamoDBEvent.StreamRecord streamRecord,");
        sb.AppendLine("            bool useNewImage)");
        sb.AppendLine("        {");
        sb.AppendLine("            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;");
        sb.AppendLine("            return FromDynamoDbStream(image);");
        sb.AppendLine("        }");
    }

    private static void GenerateFromStreamImageMethod(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Helper method to convert a StreamRecord to an entity by selecting the appropriate image.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"streamRecord\">The DynamoDB stream record.</param>");
        sb.AppendLine("        /// <param name=\"useNewImage\">True to use NewImage, false to use OldImage.</param>");
        sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the selected image is null.</returns>");
        sb.AppendLine($"        public static {entity.ClassName}? FromStreamImage(");
        sb.AppendLine("            DynamoDBEvent.StreamRecord streamRecord,");
        sb.AppendLine("            bool useNewImage)");
        sb.AppendLine("        {");
        sb.AppendLine("            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;");
        sb.AppendLine("            return FromDynamoDbStream(image);");
        sb.AppendLine("        }");
    }

    private static void GenerateFromStreamImageAsyncMethod(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Helper method to convert a StreamRecord to an entity by selecting the appropriate image.");
        sb.AppendLine("        /// Encrypted properties are decrypted with the field encryptor.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"streamRecord\">The DynamoDB stream record.</param>");
        sb.AppendLine("        /// <param name=\"useNewImage\">True to use NewImage, false to use OldImage.</param>");
        sb.AppendLine("        /// <param name=\"fieldEncryptor\">The field encryptor that decrypts the encrypted properties.</param>");
        sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for the decryption.</param>");
        sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the selected image is null.</returns>");
        sb.AppendLine($"        public static Task<{entity.ClassName}?> FromStreamImageAsync(");
        sb.AppendLine("            DynamoDBEvent.StreamRecord streamRecord,");
        sb.AppendLine("            bool useNewImage,");
        sb.AppendLine("            IFieldEncryptor? fieldEncryptor = null,");
        sb.AppendLine("            CancellationToken cancellationToken = default)");
        sb.AppendLine("        {");
        sb.AppendLine("            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;");
        sb.AppendLine("            return FromDynamoDbStreamAsync(image, fieldEncryptor, cancellationToken);");
        sb.AppendLine("        }");
    }

    // ---- The properties --------------------------------------------------------------------------------------------

    private static void GeneratePropertyFromStreamAttributeValue(StringBuilder sb, ReadPlan plan)
    {
        var property = plan.Property;
        var propertyName = property.PropertyName;
        var attributeName = property.AttributeName;
        var varName = propertyName.ToLowerInvariant() + "Value";

        switch (plan.Kind)
        {
            case ReadKind.Constant:
                sb.AppendLine($"            // {propertyName} is a constant key and has no setter: it is not read by the stream mapper");
                return;
            case ReadKind.Unsupported:
                sb.AppendLine($"            // {propertyName} is not read by the stream mapper: {plan.Reason}");
                return;
            case ReadKind.Encrypted:
                GenerateEncryptedPropertyFromStream(sb, property);
                return;
        }

        sb.AppendLine($"            // Map {propertyName} from stream attribute");
        sb.AppendLine($"            if (item.TryGetValue(\"{attributeName}\", out var {varName}))");
        sb.AppendLine("            {");

        // The conversion of a sensitive property is emitted into its own builder, so that it can be wrapped (issue #344)
        var conversion = PropertyMappingEmitter.HidesValue(property) ? new StringBuilder() : sb;
        switch (plan.Kind)
        {
            case ReadKind.Scalar:
                GenerateScalarConversion(conversion, property, varName);
                break;
            case ReadKind.Formatted:
                GenerateFormattedConversion(conversion, property, varName);
                break;
            case ReadKind.TimeToLive:
                GenerateTtlConversion(conversion, property, varName);
                break;
            case ReadKind.List:
                GenerateListConversion(conversion, property, varName, plan.ElementType!);
                break;
            case ReadKind.Set:
                GenerateSetConversion(conversion, property, varName, plan.ElementType!);
                break;
            case ReadKind.StringMap:
                GenerateMapConversion(conversion, property, varName);
                break;
        }

        if (!ReferenceEquals(conversion, sb))
        {
            EmitSanitizedConversion(sb, property, conversion.ToString());
        }

        sb.AppendLine("            }");
    }

    /// <summary>
    /// Emits the conversion of a <c>[Sensitive]</c> property inside a <c>try</c> block whose <c>catch</c> throws the
    /// sanitized exception: the BCL exception of a failed parse quotes the stored text, which the stream mapper has no
    /// wrapper for (issue #344). The exception that the conversion of a format string throws itself is not caught.
    /// </summary>
    private static void EmitSanitizedConversion(StringBuilder sb, PropertyModel property, string conversion)
    {
        sb.AppendLine("                try");
        sb.AppendLine("                {");
        foreach (var line in conversion.Split('\n'))
        {
            var text = line.TrimEnd('\r');
            if (text.Length > 0)
            {
                sb.AppendLine("    " + text);
            }
        }

        sb.AppendLine("                }");
        sb.AppendLine("                catch (Exception ex) when (ex is not DynamoDbMappingException)");
        sb.AppendLine("                {");
        sb.AppendLine($"                    throw DynamoDbMappingException.SanitizeSensitiveFailure(\"{property.PropertyName}\", typeof({PropertyMappingEmitter.GetTypeForMetadata(property.PropertyType)}), ex);");
        sb.AppendLine("                }");
    }

    private static void GenerateScalarConversion(StringBuilder sb, PropertyModel property, string varName)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(property.PropertyType);
        var propertyName = PropertyMappingEmitter.EscapePropertyName(property.PropertyName);
        var member = ScalarConversionEmitter.StreamAttributeMember(baseType, hasFormat: false);
        var read = ScalarConversionEmitter.StreamAttributeValueRead(property.PropertyType, property.IsEnum, property.DateTimeKind, varName);

        // A BOOL is a nullable bool that has a value or not
        sb.AppendLine(member == "BOOL"
            ? $"                if ({varName}.BOOL.HasValue)"
            : $"                if ({varName}.{member} != null)");
        sb.AppendLine($"                    entity.{propertyName} = {read};");
    }

    private static void GenerateFormattedConversion(StringBuilder sb, PropertyModel property, string varName)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(property.PropertyType);
        var propertyName = PropertyMappingEmitter.EscapePropertyName(property.PropertyName);
        var format = property.Format!;
        var tryParse = ScalarConversionEmitter.StreamFormattedTryParse(baseType, varName, format, property.DateTimeKind)!;
        var parsed = ScalarConversionEmitter.StreamFormattedParsedValue(baseType, property.DateTimeKind);

        sb.AppendLine($"                if ({varName}.S != null)");
        sb.AppendLine("                {");
        sb.AppendLine($"                    if ({tryParse})");
        sb.AppendLine($"                        entity.{propertyName} = {parsed};");
        sb.AppendLine("                    else");
        sb.AppendLine("                        throw new DynamoDbMappingException(");
        // The format is not repeated in the message: it is a user string that may hold characters of a string literal
        // The value of a sensitive property is not part of the message (issue #344)
        var valueText = PropertyMappingEmitter.HidesValue(property) ? string.Empty : $"value '{{{varName}.S}}' of ";
        sb.AppendLine($"                            $\"Failed to parse the {baseType.Replace("System.", string.Empty)} {valueText}property '{property.PropertyName}' (DynamoDB attribute: '{property.AttributeName}') with the declared format string.\");");
        sb.AppendLine("                }");
    }

    private static void GenerateTtlConversion(StringBuilder sb, PropertyModel property, string varName)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(property.PropertyType);
        var propertyName = PropertyMappingEmitter.EscapePropertyName(property.PropertyName);

        sb.AppendLine($"                if ({varName}.N != null)");
        sb.AppendLine("                {");
        sb.AppendLine($"                    var seconds = {ScalarConversionEmitter.TtlSecondsRead(varName)};");
        if (baseType is "DateTime" or "System.DateTime")
        {
            sb.AppendLine($"                    {ScalarConversionEmitter.TtlEpochDeclaration()}");
            sb.AppendLine($"                    entity.{propertyName} = {ScalarConversionEmitter.TtlDateTimeRead()};");
        }
        else
        {
            sb.AppendLine($"                    entity.{propertyName} = {ScalarConversionEmitter.TtlDateTimeOffsetRead()};");
        }

        sb.AppendLine("                }");
    }

    private static void GenerateEncryptedPropertyFromStream(StringBuilder sb, PropertyModel property)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var varName = propertyName.ToLowerInvariant() + "Value";
        var cacheTtlSeconds = property.Security?.EncryptionConfig?.CacheTtlSeconds ?? 300;
        var keyAlias = property.Security?.EncryptionConfig?.KeyAlias;

        // The stored form is the one of the entity mapper: the ciphertext of the invariant text, in B
        sb.AppendLine($"            // Decrypt encrypted property {propertyName}");
        sb.AppendLine($"            if (item.TryGetValue(\"{attributeName}\", out var {varName}) && {varName}.B != null)");
        sb.AppendLine("            {");
        sb.AppendLine("                if (fieldEncryptor == null)");
        sb.AppendLine("                {");
        sb.AppendLine("                    throw new InvalidOperationException(");
        sb.AppendLine($"                        \"Property {propertyName} is marked with [Encrypted] but no IFieldEncryptor was provided. \" +");
        sb.AppendLine("                        \"Pass an IFieldEncryptor to FromDynamoDbStreamAsync to decrypt encrypted properties.\");");
        sb.AppendLine("                }");
        sb.AppendLine();
        sb.AppendLine($"                var {propertyName}Ciphertext = {varName}.B.ToArray();");
        sb.AppendLine();
        sb.AppendLine($"                var {propertyName}Context = new FieldEncryptionContext");
        sb.AppendLine("                {");
        sb.AppendLine("                    ContextId = DynamoDbOperationContext.EncryptionContextId,");
        if (!string.IsNullOrWhiteSpace(keyAlias))
        {
            sb.AppendLine($"                    CacheTtlSeconds = {cacheTtlSeconds},");
            sb.AppendLine($"                    KeyAlias = \"{keyAlias}\"");
        }
        else
        {
            sb.AppendLine($"                    CacheTtlSeconds = {cacheTtlSeconds}");
        }

        sb.AppendLine("                };");
        sb.AppendLine();
        sb.AppendLine($"                var {propertyName}Plaintext = await fieldEncryptor.DecryptAsync(");
        sb.AppendLine($"                    {propertyName}Ciphertext,");
        sb.AppendLine($"                    \"{propertyName}\",");
        sb.AppendLine($"                    {propertyName}Context,");
        sb.AppendLine("                    cancellationToken).ConfigureAwait(false);");
        sb.AppendLine();
        sb.AppendLine($"                var {propertyName}String = System.Text.Encoding.UTF8.GetString({propertyName}Plaintext);");
        PropertyMappingEmitter.EmitEncryptedTextRead(sb, property, "                ");
        sb.AppendLine("            }");
    }

    private static void GenerateDiscriminatorValidation(StringBuilder sb, EntityModel entity)
    {
        var discriminator = entity.Discriminator!;
        var property = entity.Properties.FirstOrDefault(p => p.AttributeName == discriminator.PropertyName);

        if (property == null || !discriminator.IsValid)
        {
            return;
        }

        // The condition and the expected text are those of the projection mapper (DiscriminatorCodeGenerator)
        sb.AppendLine();
        sb.AppendLine("            // Validate discriminator");
        sb.AppendLine($"            if (item.TryGetValue(\"{discriminator.PropertyName}\", out var discriminatorValue) && discriminatorValue.S != null)");
        sb.AppendLine("            {");
        sb.AppendLine("                var actualDiscriminator = discriminatorValue.S;");
        sb.AppendLine($"                if (!({DiscriminatorCodeGenerator.GenerateMatchCondition(discriminator)}))");
        sb.AppendLine("                {");
        sb.AppendLine("                    throw global::Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException.Create(");
        sb.AppendLine($"                        typeof({entity.ClassName}),");
        sb.AppendLine($"                        \"{DiscriminatorCodeGenerator.GetExpectedValueForError(discriminator)}\",");
        sb.AppendLine("                        actualDiscriminator);");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    private static void GenerateListConversion(StringBuilder sb, PropertyModel property, string varName, string elementType)
    {
        var propertyName = PropertyMappingEmitter.EscapePropertyName(property.PropertyName);
        var read = ScalarConversionEmitter.StreamListElementRead(elementType)!;

        sb.AppendLine($"                if ({varName}.L != null)");
        sb.AppendLine($"                    entity.{propertyName} = new List<{elementType}>({varName}.L.Select({read}));");
    }

    private static void GenerateSetConversion(StringBuilder sb, PropertyModel property, string varName, string elementType)
    {
        var propertyName = PropertyMappingEmitter.EscapePropertyName(property.PropertyName);
        var elementBase = PropertyMappingEmitter.GetBaseType(elementType);

        if (elementBase is "string" or "System.String")
        {
            sb.AppendLine($"                if ({varName}.SS != null)");
            sb.AppendLine($"                    entity.{propertyName} = new HashSet<{elementType}>({varName}.SS);");
        }
        else if (ScalarConversionEmitter.IsNumber(elementBase))
        {
            sb.AppendLine($"                if ({varName}.NS != null)");
            sb.AppendLine($"                    entity.{propertyName} = new HashSet<{elementType}>({varName}.NS.Select({ScalarConversionEmitter.StreamNumberSetReadElement(elementBase)}));");
        }
        else
        {
            sb.AppendLine($"                if ({varName}.BS != null)");
            sb.AppendLine($"                    entity.{propertyName} = new HashSet<{elementType}>({varName}.BS.Select({ScalarConversionEmitter.BinarySetReadElement()}));");
        }
    }

    private static void GenerateMapConversion(StringBuilder sb, PropertyModel property, string varName)
    {
        var propertyName = PropertyMappingEmitter.EscapePropertyName(property.PropertyName);

        sb.AppendLine($"                if ({varName}.M != null)");
        sb.AppendLine("                {");
        sb.AppendLine("                    var dict = new Dictionary<string, string>();");
        sb.AppendLine($"                    foreach (var kvp in {varName}.M)");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        if ({ScalarConversionEmitter.DictionaryStringValueRead("kvp.Value")} != null)");
        sb.AppendLine($"                            dict[kvp.Key] = {ScalarConversionEmitter.DictionaryStringValueRead("kvp.Value")};");
        sb.AppendLine("                    }");
        sb.AppendLine($"                    entity.{propertyName} = dict;");
        sb.AppendLine("                }");
    }
}
