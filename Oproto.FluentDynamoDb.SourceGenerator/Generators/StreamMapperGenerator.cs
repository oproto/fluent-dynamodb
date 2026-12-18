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
/// property and wraps the expression in the null checks. A property that the entity mapper reads with the SDK attribute
/// value (a nested entity, a list of nested entities, a dictionary of another value type than string, a JSON blob, a
/// GeoLocation) is read by the code of the entity mapper itself: the generated method converts the attributes of those
/// properties to the SDK attribute value and runs that code, so the two mappers cannot differ (issue #341). The dynamic
/// fields are captured the same way. A property that the stream mapper cannot read (a blob reference) is not assigned
/// and is reported with DYNDB131, and the generated code says so in a comment.
/// </para>
/// <para>
/// An entity with such a property gets an overload of each method that takes the <c>FluentDynamoDbOptions</c> of the
/// table (the JSON serializer of a JSON blob, the logger). The methods without options stay, and pass null.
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
        /// <summary>
        /// A property that the entity mapper reads with the SDK attribute value (a nested entity, a list of nested entities,
        /// another dictionary, a JSON blob, a GeoLocation): read by the code of the entity mapper from the converted attribute.
        /// </summary>
        Sdk,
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
            .Where(p => p.HasAttributeMapping && !p.IsExtracted && !p.IsEmittedBlindIndex)
            .Select(p => Plan(p, entity))
            .ToList();

        if (diagnostics != null)
        {
            ReportUnsupported(entity, plans, diagnostics);
        }

        // An encrypted property that the stream mapper cannot read at all (an unsupported type) is only reported
        var hasEncryptedProperties = plans.Any(p => p.Kind == ReadKind.Encrypted);

        // The properties that the entity mapper reads with the SDK attribute value need the options of the table
        // (the JSON serializer, the logger), so their methods get an overload with the options. The dynamic fields are SDK
        // attribute values as well, but need no options.
        var usesOptions = plans.Any(p => p.Kind == ReadKind.Sdk);
        var usesSdk = usesOptions || entity.EnableDynamicFields;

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
        if (usesSdk)
        {
            // What the code of the entity mapper uses
            sb.AppendLine("using System.IO;");
            sb.AppendLine("using Amazon.DynamoDBv2.Model;");
            sb.AppendLine("using Oproto.FluentDynamoDb;");
            sb.AppendLine("using Oproto.FluentDynamoDb.Logging;");
            if (entity.HasGeospatialPackage)
            {
                sb.AppendLine("using Oproto.FluentDynamoDb.Geospatial.GeoHash;");
                sb.AppendLine("using Oproto.FluentDynamoDb.Geospatial.S2;");
                sb.AppendLine("using Oproto.FluentDynamoDb.Geospatial.H3;");
            }
        }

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
            if (usesOptions)
            {
                GenerateOptionsDelegatingMethods(sb, entity, isAsync: true);
            }

            GenerateFromDynamoDbStreamMethod(sb, entity, plans, isAsync: true, withOptions: usesOptions);
            GenerateFromStreamImageAsyncMethod(sb, entity, withOptions: usesOptions);
        }
        else
        {
            if (usesOptions)
            {
                GenerateOptionsDelegatingMethods(sb, entity, isAsync: false);
            }

            GenerateFromDynamoDbStreamMethod(sb, entity, plans, isAsync: false, withOptions: usesOptions);
            GenerateFromStreamImageMethod(sb, entity, withOptions: usesOptions);
        }

        if (usesSdk)
        {
            GenerateSdkConverter(sb, plans);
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
            // An encrypted byte[] is the decrypted bytes as they are (issues #279 and #365)
            return ScalarConversionEmitter.IsStreamScalar(baseType, property.IsEnum)
                ? new ReadPlan(property, ReadKind.Encrypted)
                : Unsupported(property, "[Encrypted] is read for a string, a number, bool, DateTime, DateTimeOffset, DateOnly, TimeOnly, TimeSpan, char, Guid, Ulid, enum and byte[] property only");
        }

        if (property.ComplexType?.IsBlobStorage == true)
        {
            return Unsupported(property, "[BlobStorage] loads the value from a blob provider with an asynchronous read, which the stream mapper does not have; read the blob reference from the image and load it with FromDynamoDbAsync of the entity mapper");
        }

        if (PropertyMappingEmitter.IsGeoLocationType(propertyType))
        {
            // The geospatial decoding of the entity mapper is only generated when the geospatial package is referenced
            return entity.HasGeospatialPackage
                ? new ReadPlan(property, ReadKind.Sdk)
                : Unsupported(property, "a GeoLocation is read when the geospatial package is referenced");
        }

        if (property.ComplexType?.IsTtl == true)
        {
            return baseType is "DateTime" or "System.DateTime" or "DateTimeOffset" or "System.DateTimeOffset"
                ? new ReadPlan(property, ReadKind.TimeToLive)
                : Unsupported(property, "[TimeToLive] is read for a DateTime or DateTimeOffset property only");
        }

        if (property.ComplexType?.IsJsonBlob == true)
        {
            return new ReadPlan(property, ReadKind.Sdk);
        }

        if (property.ComplexType?.IsMap == true)
        {
            return IsStringMap(propertyType)
                ? new ReadPlan(property, ReadKind.StringMap)
                : new ReadPlan(property, ReadKind.Sdk);
        }

        if (property.ComplexType?.IsListOfMaps == true)
        {
            return new ReadPlan(property, ReadKind.Sdk);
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

            // A Format on a string, a Guid or a Ulid is error DYNDB145 and generates no entity code; this arm only keeps the stream mapper total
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
    /// Parses a list or set property type (see <see cref="CollectionTypeText"/>).
    /// </summary>
    private static bool TryGetCollection(string propertyType, out bool isSet, out string elementType)
    {
        var parsed = CollectionTypeText.TryParse(propertyType, out var kind, out _, out elementType);
        isSet = kind == CollectionTypeKind.Set;
        return parsed;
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
    }

    // ---- The methods ---------------------------------------------------------------------------------------------

    private static void GenerateFromDynamoDbStreamMethod(StringBuilder sb, EntityModel entity, List<ReadPlan> plans, bool isAsync, bool withOptions)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Converts a DynamoDB Stream image (Lambda AttributeValue dictionary) to an entity instance.");
        sb.AppendLine("        /// This method is specifically designed for processing DynamoDB Stream events in AWS Lambda.");
        if (isAsync)
        {
            sb.AppendLine("        /// Encrypted properties are decrypted with the field encryptor, as FromDynamoDbAsync does.");
        }

        if (withOptions)
        {
            sb.AppendLine("        /// Nested entities, lists of nested entities, dictionaries and JSON blobs are read with the code of the entity mapper.");
        }

        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"item\">The Lambda AttributeValue dictionary from a stream record image.</param>");

        if (isAsync)
        {
            sb.AppendLine("        /// <param name=\"fieldEncryptor\">The field encryptor that decrypts the encrypted properties.</param>");
        }

        if (withOptions)
        {
            sb.AppendLine("        /// <param name=\"options\">The options of the table: the JSON serializer of a JSON blob and the logger. May be null; a JSON blob in the image then fails with an InvalidOperationException.</param>");
        }

        if (isAsync)
        {
            sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for the decryption.</param>");
        }

        sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the input is null.</returns>");

        if (isAsync)
        {
            sb.AppendLine($"        public static async Task<{entity.ClassName}?> FromDynamoDbStreamAsync(");
            sb.AppendLine("            Dictionary<string, DynamoDBEvent.AttributeValue>? item,");
            if (withOptions)
            {
                sb.AppendLine("            IFieldEncryptor? fieldEncryptor,");
                sb.AppendLine("            FluentDynamoDbOptions? options,");
                sb.AppendLine("            CancellationToken cancellationToken = default)");
            }
            else
            {
                sb.AppendLine("            IFieldEncryptor? fieldEncryptor = null,");
                sb.AppendLine("            CancellationToken cancellationToken = default)");
            }
        }
        else if (withOptions)
        {
            sb.AppendLine($"        public static {entity.ClassName}? FromDynamoDbStream(");
            sb.AppendLine("            Dictionary<string, DynamoDBEvent.AttributeValue>? item,");
            sb.AppendLine("            FluentDynamoDbOptions? options)");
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

        var target = MappingTarget.From(entity);
        if (plans.Any(p => p.Kind == ReadKind.Sdk))
        {
            GenerateSdkItem(sb, plans);
        }

        foreach (var plan in plans)
        {
            GeneratePropertyFromStreamAttributeValue(sb, plan, target);
        }

        // Extracted properties are read from the key that holds them, as the entity mapper does
        var extracted = entity.Properties.Where(p => p.IsExtracted).ToArray();
        if (extracted.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("            // Extract component properties from composite keys");
            PropertyMappingEmitter.EmitExtractedKeys(sb, extracted, target);
        }

        if (entity.EnableDynamicFields)
        {
            GenerateDynamicFieldsCapture(sb);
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

    /// <summary>
    /// Emits the names of the attributes that the entity mapper reads with the SDK attribute value and the conversion of
    /// those attributes of the image: <c>sdkItem</c> is the dictionary that the code of the entity mapper reads from.
    /// </summary>
    private static void GenerateSdkItem(StringBuilder sb, List<ReadPlan> plans)
    {
        var names = plans
            .Where(p => p.Kind == ReadKind.Sdk)
            .SelectMany(p => PropertyMappingEmitter.ReadAttributeNames(p.Property))
            .Distinct(StringComparer.Ordinal)
            .Select(n => $"\"{MapperGenerator.EscapeString(n)}\"");

        sb.AppendLine("            // The properties that the entity mapper reads with the SDK attribute value are converted and read by the same code");
        sb.AppendLine($"            var sdkNames = new[] {{ {string.Join(", ", names)} }};");
        sb.AppendLine("            var sdkItem = new Dictionary<string, AttributeValue>();");
        sb.AppendLine("            foreach (var sdkName in sdkNames)");
        sb.AppendLine("            {");
        sb.AppendLine("                if (item.TryGetValue(sdkName, out var sdkSource))");
        sb.AppendLine("                    sdkItem[sdkName] = ConvertStreamAttributeValue(sdkSource);");
        sb.AppendLine("            }");
        sb.AppendLine();
    }

    /// <summary>
    /// Emits the capture of the dynamic fields: every attribute that no property maps, as the entity mapper captures them.
    /// </summary>
    private static void GenerateDynamicFieldsCapture(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("            // Capture dynamic fields (unmapped attributes)");
        sb.AppendLine("            foreach (var dynamicField in item)");
        sb.AppendLine("            {");
        sb.AppendLine("                if (!_mappedAttributeNames.Contains(dynamicField.Key))");
        sb.AppendLine("                {");
        sb.AppendLine("                    entity.DynamicFields.SetRaw(dynamicField.Key, ConvertStreamAttributeValue(dynamicField.Value));");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            // Start tracking changes for efficient updates");
        sb.AppendLine("            entity.DynamicFields.StartTrackingChanges();");
    }

    /// <summary>
    /// Emits the conversion of a Lambda attribute value to the SDK attribute value. The Streams package is optional for
    /// <c>[GenerateStreamConversion]</c> (only <c>Amazon.Lambda.DynamoDBEvents</c> is required), so the generated code
    /// cannot call a converter of that package: the entity gets its own private one.
    /// </summary>
    private static void GenerateSdkConverter(StringBuilder sb, List<ReadPlan> plans)
    {
        _ = plans;
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Converts a Lambda stream attribute value to the SDK attribute value that the entity mapper reads.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        private static AttributeValue ConvertStreamAttributeValue(DynamoDBEvent.AttributeValue value)");
        sb.AppendLine("        {");
        sb.AppendLine("            var result = new AttributeValue();");
        sb.AppendLine("            if (value.S != null) result.S = value.S;");
        sb.AppendLine("            if (value.N != null) result.N = value.N;");
        sb.AppendLine("            if (value.B != null) result.B = new MemoryStream(value.B.ToArray());");
        sb.AppendLine("            if (value.BOOL.HasValue) result.BOOL = value.BOOL.Value;");
        sb.AppendLine("            if (value.NULL == true) result.NULL = true;");
        sb.AppendLine("            if (value.SS != null) result.SS = new List<string>(value.SS);");
        sb.AppendLine("            if (value.NS != null) result.NS = new List<string>(value.NS);");
        sb.AppendLine("            if (value.BS != null) result.BS = value.BS.Select(b => new MemoryStream(b.ToArray())).ToList();");
        // An empty list or map is a value: the SDK only counts a collection as set when it has an element or IsLSet / IsMSet is true
        sb.AppendLine("            if (value.L != null) { result.L = value.L.Select(ConvertStreamAttributeValue).ToList(); result.IsLSet = true; }");
        sb.AppendLine("            if (value.M != null) { result.M = value.M.ToDictionary(kvp => kvp.Key, kvp => ConvertStreamAttributeValue(kvp.Value)); result.IsMSet = true; }");
        sb.AppendLine("            return result;");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// Emits the methods without options of an entity that has methods with options: they pass null, so the signatures
    /// of the entities that did not need the options stay as they were.
    /// </summary>
    private static void GenerateOptionsDelegatingMethods(StringBuilder sb, EntityModel entity, bool isAsync)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Converts a DynamoDB Stream image (Lambda AttributeValue dictionary) to an entity instance, without the options of the table.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"item\">The Lambda AttributeValue dictionary from a stream record image.</param>");
        if (isAsync)
        {
            sb.AppendLine("        /// <param name=\"fieldEncryptor\">The field encryptor that decrypts the encrypted properties.</param>");
            sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for the decryption.</param>");
            sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the input is null.</returns>");
            sb.AppendLine($"        public static Task<{entity.ClassName}?> FromDynamoDbStreamAsync(");
            sb.AppendLine("            Dictionary<string, DynamoDBEvent.AttributeValue>? item,");
            sb.AppendLine("            IFieldEncryptor? fieldEncryptor = null,");
            sb.AppendLine("            CancellationToken cancellationToken = default)");
            sb.AppendLine("        {");
            sb.AppendLine("            return FromDynamoDbStreamAsync(item, fieldEncryptor, null, cancellationToken);");
            sb.AppendLine("        }");
        }
        else
        {
            sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the input is null.</returns>");
            sb.AppendLine($"        public static {entity.ClassName}? FromDynamoDbStream(Dictionary<string, DynamoDBEvent.AttributeValue>? item)");
            sb.AppendLine("        {");
            sb.AppendLine("            return FromDynamoDbStream(item, null);");
            sb.AppendLine("        }");
        }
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

    private static void GenerateFromStreamImageMethod(StringBuilder sb, EntityModel entity, bool withOptions)
    {
        if (withOptions)
        {
            // The method without options of an entity that has options
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// Helper method to convert a StreamRecord to an entity by selecting the appropriate image, without the options of the table.");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        /// <param name=\"streamRecord\">The DynamoDB stream record.</param>");
            sb.AppendLine("        /// <param name=\"useNewImage\">True to use NewImage, false to use OldImage.</param>");
            sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the selected image is null.</returns>");
            sb.AppendLine($"        public static {entity.ClassName}? FromStreamImage(");
            sb.AppendLine("            DynamoDBEvent.StreamRecord streamRecord,");
            sb.AppendLine("            bool useNewImage)");
            sb.AppendLine("        {");
            sb.AppendLine("            return FromStreamImage(streamRecord, useNewImage, null);");
            sb.AppendLine("        }");
        }

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Helper method to convert a StreamRecord to an entity by selecting the appropriate image.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"streamRecord\">The DynamoDB stream record.</param>");
        sb.AppendLine("        /// <param name=\"useNewImage\">True to use NewImage, false to use OldImage.</param>");
        if (withOptions)
        {
            sb.AppendLine("        /// <param name=\"options\">The options of the table: the JSON serializer of a JSON blob and the logger. May be null.</param>");
        }

        sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the selected image is null.</returns>");
        sb.AppendLine($"        public static {entity.ClassName}? FromStreamImage(");
        sb.AppendLine("            DynamoDBEvent.StreamRecord streamRecord,");
        sb.AppendLine(withOptions ? "            bool useNewImage," : "            bool useNewImage)");
        if (withOptions)
        {
            sb.AppendLine("            FluentDynamoDbOptions? options)");
        }

        sb.AppendLine("        {");
        sb.AppendLine("            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;");
        sb.AppendLine(withOptions ? "            return FromDynamoDbStream(image, options);" : "            return FromDynamoDbStream(image);");
        sb.AppendLine("        }");
    }

    private static void GenerateFromStreamImageAsyncMethod(StringBuilder sb, EntityModel entity, bool withOptions)
    {
        if (withOptions)
        {
            // The method without options of an entity that has options
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// Helper method to convert a StreamRecord to an entity by selecting the appropriate image, without the options of the table.");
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
            sb.AppendLine("            return FromStreamImageAsync(streamRecord, useNewImage, fieldEncryptor, null, cancellationToken);");
            sb.AppendLine("        }");
        }

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Helper method to convert a StreamRecord to an entity by selecting the appropriate image.");
        sb.AppendLine("        /// Encrypted properties are decrypted with the field encryptor.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"streamRecord\">The DynamoDB stream record.</param>");
        sb.AppendLine("        /// <param name=\"useNewImage\">True to use NewImage, false to use OldImage.</param>");
        sb.AppendLine("        /// <param name=\"fieldEncryptor\">The field encryptor that decrypts the encrypted properties.</param>");
        if (withOptions)
        {
            sb.AppendLine("        /// <param name=\"options\">The options of the table: the JSON serializer of a JSON blob and the logger. May be null.</param>");
        }

        sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for the decryption.</param>");
        sb.AppendLine("        /// <returns>The deserialized entity instance, or null if the selected image is null.</returns>");
        sb.AppendLine($"        public static Task<{entity.ClassName}?> FromStreamImageAsync(");
        sb.AppendLine("            DynamoDBEvent.StreamRecord streamRecord,");
        sb.AppendLine("            bool useNewImage,");
        if (withOptions)
        {
            sb.AppendLine("            IFieldEncryptor? fieldEncryptor,");
            sb.AppendLine("            FluentDynamoDbOptions? options,");
            sb.AppendLine("            CancellationToken cancellationToken = default)");
        }
        else
        {
            sb.AppendLine("            IFieldEncryptor? fieldEncryptor = null,");
            sb.AppendLine("            CancellationToken cancellationToken = default)");
        }

        sb.AppendLine("        {");
        sb.AppendLine("            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;");
        sb.AppendLine(withOptions
            ? "            return FromDynamoDbStreamAsync(image, fieldEncryptor, options, cancellationToken);"
            : "            return FromDynamoDbStreamAsync(image, fieldEncryptor, cancellationToken);");
        sb.AppendLine("        }");
    }

    // ---- The properties --------------------------------------------------------------------------------------------

    private static void GeneratePropertyFromStreamAttributeValue(StringBuilder sb, ReadPlan plan, MappingTarget target)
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
            case ReadKind.Sdk:
                // The code of the entity mapper, on the converted attributes
                // A failed read of a member of a nested entity is logged by the mapper of that entity, with the stored text of
                // a member that is not sensitive itself: the nested mappers of a [Sensitive] property get options without the logger
                var nestedOptions = PropertyMappingEmitter.HidesValue(property) ? "options?.WithLogger(null)" : "options";
                PropertyMappingEmitter.GeneratePropertyDeserializationShared(sb, property, target, "sdkItem", "            ", nestedOptions);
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
    /// wrapper for (issue #344). Every exception is replaced, including the <c>DynamoDbMappingException</c> that the
    /// conversion of a format string throws and the one that a property setter throws, because either can hold the
    /// value (issue #349).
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
        sb.AppendLine("                catch (Exception ex)");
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
        PropertyMappingEmitter.EmitDecryptCall(sb, propertyName, $"{propertyName}Plaintext", $"{propertyName}Ciphertext", $"{propertyName}Context", "cancellationToken", "                ");
        sb.AppendLine();
        PropertyMappingEmitter.EmitEncryptedPlaintextRead(sb, property, "                ");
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
        var read = ScalarConversionEmitter.StreamListElementRead(elementType, property.DateTimeKind, property.Format)!;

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
