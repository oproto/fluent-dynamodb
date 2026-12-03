using Oproto.FluentDynamoDb.SourceGenerator.Models;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Generates the projection file for projection models: the projected attribute names, the mapper and the
/// IReadOnlyEntity members.
/// </summary>
internal static class ProjectionExpressionGenerator
{
    /// <summary>
    /// Gets the stored attribute names a projection model reads, in order and without duplicates.
    /// The names include the coordinate attributes of a GeoLocation and the discriminator attribute if configured,
    /// and exclude [Extracted] properties, so the request asks for exactly what the mapper reads.
    /// The names are not aliased: the Query builder aliases them when it builds the request.
    /// </summary>
    /// <param name="projection">The projection model.</param>
    /// <returns>The attribute names (e.g. "id", "amount", "status", "entity_type").</returns>
    public static IReadOnlyList<string> GetProjectedAttributeNames(ProjectionModel projection)
    {
        var attributeNames = new List<string>(projection.ProjectedAttributeNames);
        // Include entity-level discriminator property if configured
        var discriminatorProp = DiscriminatorCodeGenerator.GetDiscriminatorPropertyName(projection.Discriminator);
        if (!string.IsNullOrEmpty(discriminatorProp) && !attributeNames.Contains(discriminatorProp))
        {
            attributeNames.Add(discriminatorProp);
        }
        return attributeNames;
    }

    /// <summary>
    /// Emits the <c>ProjectedAttributeNames</c> member required by IProjectionModel: a cached array behind a
    /// static property. Fully qualified names keep the generated file independent of ambient usings.
    /// </summary>
    /// <param name="sb">The builder to append to.</param>
    /// <param name="names">The attribute names, emitted as escaped string literals.</param>
    /// <param name="indent">The indentation of the member declarations.</param>
    internal static void EmitProjectedAttributeNames(StringBuilder sb, IReadOnlyList<string> names, string indent)
    {
        var array = names.Count == 0
            ? "global::System.Array.Empty<string>()"
            : "new string[] { " + string.Join(", ", names.Select(n => $"\"{EscapeString(n)}\"")) + " }";
        sb.AppendLine($"{indent}private static readonly global::System.Collections.Generic.IReadOnlyList<string> s_projectedAttributeNames = {array};");
        sb.AppendLine();
        sb.AppendLine($"{indent}/// <summary>");
        sb.AppendLine($"{indent}/// Gets the stored attribute names this projection reads. The Query builder aliases them when it builds the request.");
        sb.AppendLine($"{indent}/// </summary>");
        sb.AppendLine($"{indent}public static global::System.Collections.Generic.IReadOnlyList<string> ProjectedAttributeNames => s_projectedAttributeNames;");
    }

    /// <summary>
    /// Generates FromDynamoDb method for a projection model.
    /// Creates a partial class with static method to hydrate projection from DynamoDB response.
    /// Also generates IReadOnlyEntity implementation methods (GetPartitionKey, GetEntityMetadata).
    /// </summary>
    /// <param name="projection">The projection model to generate method for.</param>
    /// <returns>Generated C# source code for the partial class with FromDynamoDb method.</returns>
    public static string GenerateFromDynamoDbMethod(ProjectionModel projection)
    {
        var sb = new StringBuilder();
        
        // File header with auto-generated comment, nullable directive, timestamp, and version
        FileHeaderGenerator.GenerateFileHeader(sb);
        
        // Using statements
        EmitUsingDirectives(sb, projection);
        sb.AppendLine();
        
        // Namespace
        sb.AppendLine($"namespace {projection.Namespace}");
        sb.AppendLine("{");
        
        // Partial class - implement IProjectionModel or IDiscriminatedProjection AND IReadOnlyEntity
        sb.AppendLine($"    /// <summary>");
        sb.AppendLine($"    /// Generated implementation for projection model {projection.ClassName}.");
        sb.AppendLine($"    /// Provides automatic mapping from DynamoDB AttributeValue dictionaries.");
        sb.AppendLine($"    /// Implements both IProjectionModel and IReadOnlyEntity for QueryRequestBuilder compatibility.");
        sb.AppendLine($"    /// </summary>");
        
        // Determine which interface to implement based on discriminator presence
        var hasDiscriminator = projection.Discriminator != null && projection.Discriminator.IsValid;
        var projectionInterface = hasDiscriminator 
            ? $"global::Oproto.FluentDynamoDb.Entities.IDiscriminatedProjection<{projection.ClassName}>"
            : $"global::Oproto.FluentDynamoDb.Entities.IProjectionModel<{projection.ClassName}>";
        
        // Implement both IProjectionModel (or IDiscriminatedProjection) and IReadOnlyEntity
        sb.AppendLine($"    public partial class {projection.ClassName} : {projectionInterface}, global::Oproto.FluentDynamoDb.Entities.IReadOnlyEntity");
        sb.AppendLine("    {");
        
        // Static ProjectedAttributeNames property (required by IProjectionModel)
        EmitProjectedAttributeNames(sb, GetProjectedAttributeNames(projection), "        ");
        sb.AppendLine();
        
        // Add discriminator properties if applicable (required by IDiscriminatedProjection)
        if (hasDiscriminator)
        {
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// Gets the discriminator property name in DynamoDB.");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine($"        public static string? DiscriminatorProperty => \"{projection.Discriminator!.PropertyName}\";");
            sb.AppendLine();
            
            var discriminatorValue = projection.Discriminator.Strategy == DiscriminatorStrategy.ExactMatch 
                ? projection.Discriminator.ExactValue 
                : null;
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// Gets the expected discriminator value for this projection type.");
            sb.AppendLine("        /// </summary>");
            if (!string.IsNullOrEmpty(discriminatorValue))
            {
                sb.AppendLine($"        public static string? DiscriminatorValue => \"{discriminatorValue}\";");
            }
            else
            {
                sb.AppendLine($"        public static string? DiscriminatorValue => null;");
            }
            sb.AppendLine();
        }
        
        // FromDynamoDb mapper: public options-aware convenience overload
        GenerateFromDynamoDbOverloads(sb, projection);

        // Generate IReadOnlyEntity implementation methods
        GenerateReadOnlyEntityMethods(sb, projection);
        
        // Generate the generic FromDynamoDb<TSelf> method required by IReadOnlyEntity
        GenerateGenericFromDynamoDbMethod(sb, projection);
        
        // Close class
        sb.AppendLine("    }");
        
        // Close namespace
        sb.AppendLine("}");
        
        return sb.ToString();
    }
    
    /// <summary>
    /// Generates the IReadOnlyEntity interface implementation methods for a projection.
    /// This includes GetPartitionKey (delegating to source entity) and GetEntityMetadata.
    /// </summary>
    private static void GenerateReadOnlyEntityMethods(StringBuilder sb, ProjectionModel projection)
    {
        // Generate GetPartitionKey method that delegates to source entity
        sb.AppendLine("        // ===== IReadOnlyEntity Implementation =====");
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Extracts the partition key value from a DynamoDB item.");
        sb.AppendLine($"        /// Delegates to source entity: {projection.SourceEntityType}.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"item\">The DynamoDB item.</param>");
        sb.AppendLine("        /// <returns>The partition key value.</returns>");
        sb.AppendLine("        public static string GetPartitionKey(Dictionary<string, AttributeValue> item)");
        sb.AppendLine("        {");
        
        // If we have inherited metadata with partition key info, use it directly
        if (projection.InheritedMetadata != null && !string.IsNullOrEmpty(projection.InheritedMetadata.PartitionKeyAttributeName))
        {
            var pkAttrName = projection.InheritedMetadata.PartitionKeyAttributeName;
            sb.AppendLine($"            // Extract partition key from attribute '{pkAttrName}'");
            sb.AppendLine($"            if (item.TryGetValue(\"{pkAttrName}\", out var pkAttr))");
            sb.AppendLine("            {");
            sb.AppendLine("                return pkAttr.S ?? pkAttr.N ?? string.Empty;");
            sb.AppendLine("            }");
            sb.AppendLine("            return string.Empty;");
        }
        else
        {
            // Delegate to source entity's GetPartitionKey method
            sb.AppendLine($"            // Delegate to source entity's GetPartitionKey method");
            sb.AppendLine($"            return {projection.SourceEntityType}.GetPartitionKey(item);");
        }
        
        sb.AppendLine("        }");
        sb.AppendLine();
        
        // Generate GetEntityMetadata method
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Gets the entity metadata for this projection.");
        sb.AppendLine($"        /// Metadata is inherited from source entity: {projection.SourceEntityType}.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <returns>The entity metadata.</returns>");
        sb.AppendLine("        public static global::Oproto.FluentDynamoDb.Metadata.EntityMetadata GetEntityMetadata()");
        sb.AppendLine("        {");
        
        // If we have inherited metadata, generate it inline
        if (projection.InheritedMetadata != null)
        {
            GenerateInlineEntityMetadata(sb, projection);
        }
        else
        {
            // Delegate to source entity and modify for projection
            sb.AppendLine($"            // Get metadata from source entity and modify for projection");
            sb.AppendLine($"            var sourceMetadata = {projection.SourceEntityType}.GetEntityMetadata();");
            sb.AppendLine("            return new global::Oproto.FluentDynamoDb.Metadata.EntityMetadata");
            sb.AppendLine("            {");
            sb.AppendLine("                TableName = sourceMetadata.TableName,");
            sb.AppendLine("                PartitionKeyAttributeName = sourceMetadata.PartitionKeyAttributeName,");
            sb.AppendLine("                PartitionKeyAttributeType = sourceMetadata.PartitionKeyAttributeType,");
            sb.AppendLine("                SortKeyAttributeName = sourceMetadata.SortKeyAttributeName,");
            sb.AppendLine("                SortKeyAttributeType = sourceMetadata.SortKeyAttributeType,");
            sb.AppendLine("                // Projections are read-only - exclude write-specific metadata");
            sb.AppendLine("                RequiresWriteTransaction = false,");
            sb.AppendLine("                IsMultiItemEntity = false,");
            sb.AppendLine("                Properties = Array.Empty<global::Oproto.FluentDynamoDb.Metadata.PropertyMetadata>(),");
            sb.AppendLine("                Indexes = Array.Empty<global::Oproto.FluentDynamoDb.Metadata.IndexMetadata>(),");
            sb.AppendLine("                Relationships = Array.Empty<global::Oproto.FluentDynamoDb.Metadata.RelationshipMetadata>()");
            sb.AppendLine("            };");
        }
        
        sb.AppendLine("        }");
    }
    
    /// <summary>
    /// Generates inline EntityMetadata from the projection's inherited metadata.
    /// </summary>
    private static void GenerateInlineEntityMetadata(StringBuilder sb, ProjectionModel projection)
    {
        var metadata = projection.InheritedMetadata!;
        
        sb.AppendLine("            return new global::Oproto.FluentDynamoDb.Metadata.EntityMetadata");
        sb.AppendLine("            {");
        sb.AppendLine($"                TableName = \"{EscapeString(metadata.TableName)}\",");
        sb.AppendLine($"                PartitionKeyAttributeName = \"{EscapeString(metadata.PartitionKeyAttributeName)}\",");
        sb.AppendLine($"                PartitionKeyAttributeType = \"{EscapeString(metadata.PartitionKeyAttributeType)}\",");
        
        if (!string.IsNullOrEmpty(metadata.SortKeyAttributeName))
        {
            sb.AppendLine($"                SortKeyAttributeName = \"{EscapeString(metadata.SortKeyAttributeName)}\",");
            sb.AppendLine($"                SortKeyAttributeType = \"{EscapeString(metadata.SortKeyAttributeType ?? "S")}\",");
        }
        else
        {
            sb.AppendLine("                SortKeyAttributeName = null,");
            sb.AppendLine("                SortKeyAttributeType = null,");
        }
        
        // Projections are read-only - exclude write-specific metadata
        sb.AppendLine("                RequiresWriteTransaction = false,");
        sb.AppendLine("                IsMultiItemEntity = false,");
        
        // Generate property metadata array
        if (metadata.Properties.Length > 0)
        {
            sb.AppendLine("                Properties = new global::Oproto.FluentDynamoDb.Metadata.PropertyMetadata[]");
            sb.AppendLine("                {");
            foreach (var prop in metadata.Properties)
            {
                sb.AppendLine("                    new global::Oproto.FluentDynamoDb.Metadata.PropertyMetadata");
                sb.AppendLine("                    {");
                sb.AppendLine($"                        PropertyName = \"{EscapeString(prop.PropertyName)}\",");
                sb.AppendLine($"                        AttributeName = \"{EscapeString(prop.AttributeName)}\",");
                sb.AppendLine($"                        PropertyType = {GetTypeOfExpression(prop.PropertyType)},");
                sb.AppendLine($"                        IsPartitionKey = {prop.IsPartitionKey.ToString().ToLower()},");
                sb.AppendLine($"                        IsSortKey = {prop.IsSortKey.ToString().ToLower()},");
                sb.AppendLine($"                        IsNullable = {prop.IsNullable.ToString().ToLower()}");
                sb.AppendLine("                    },");
            }
            sb.AppendLine("                },");
        }
        else
        {
            sb.AppendLine("                Properties = Array.Empty<global::Oproto.FluentDynamoDb.Metadata.PropertyMetadata>(),");
        }
        
        sb.AppendLine("                Indexes = Array.Empty<global::Oproto.FluentDynamoDb.Metadata.IndexMetadata>(),");
        sb.AppendLine("                Relationships = Array.Empty<global::Oproto.FluentDynamoDb.Metadata.RelationshipMetadata>()");
        sb.AppendLine("            };");
    }
    
    /// <summary>
    /// Gets the typeof() expression for a property type string.
    /// </summary>
    private static string GetTypeOfExpression(string propertyType)
    {
        if (string.IsNullOrEmpty(propertyType))
            return "typeof(object)";
        
        // Handle nullable types
        var isNullable = propertyType.EndsWith("?");
        var baseType = propertyType.TrimEnd('?');
        
        // Map common type names to their typeof expressions
        var typeExpression = baseType switch
        {
            "string" or "String" or "System.String" => "typeof(string)",
            "int" or "Int32" or "System.Int32" => "typeof(int)",
            "long" or "Int64" or "System.Int64" => "typeof(long)",
            "double" or "Double" or "System.Double" => "typeof(double)",
            "float" or "Single" or "System.Single" => "typeof(float)",
            "decimal" or "Decimal" or "System.Decimal" => "typeof(decimal)",
            "bool" or "Boolean" or "System.Boolean" => "typeof(bool)",
            "DateTime" or "System.DateTime" => "typeof(DateTime)",
            "DateTimeOffset" or "System.DateTimeOffset" => "typeof(DateTimeOffset)",
            "Guid" or "System.Guid" => "typeof(Guid)",
            "byte[]" or "System.Byte[]" => "typeof(byte[])",
            _ => $"typeof({baseType})"
        };
        
        return typeExpression;
    }
    
    /// <summary>
    /// Escapes a string for use in generated code.
    /// </summary>
    private static string EscapeString(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        
        return value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "\\r")
            .Replace("\t", "\\t");
    }
    

    /// <summary>
    /// Writes the using directives of the projection file: the directives every generated mapper file has,
    /// then the namespaces the mapped properties refer to that the shared set does not already import.
    /// </summary>
    private static void EmitUsingDirectives(StringBuilder sb, ProjectionModel projection)
    {
        var shared = new StringBuilder();
        PropertyMappingEmitter.EmitUsings(shared, projection.SourceHasGeospatialPackage);
        var sharedText = shared.ToString();
        sb.Append(sharedText);
        var emitted = new HashSet<string>(
            sharedText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries),
            StringComparer.Ordinal);
        foreach (var ns in projection.ReferencedNamespaces)
        {
            var directive = $"using {ns};";
            if (emitted.Add(directive))
            {
                sb.AppendLine(directive);
            }
        }
    }

    /// <summary>
    /// Generates the public non-generic <c>FromDynamoDb(item, options)</c> convenience overload. It is not an
    /// interface member: <c>IProjectionModel&lt;T&gt;</c> no longer declares <c>FromDynamoDb(item)</c>, and
    /// the generic mapper required by IReadOnlyEntity does the work.
    /// </summary>
    private static void GenerateFromDynamoDbOverloads(StringBuilder sb, ProjectionModel projection)
    {
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Converts a DynamoDB item to a projection model instance.");
        sb.AppendLine("        /// Reads every property exactly as the source entity's mapper does.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"item\">The DynamoDB item to map from.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger and JSON serializer. If null, default behavior is used.</param>");
        sb.AppendLine($"        /// <returns>A mapped {projection.ClassName} instance.</returns>");
        sb.AppendLine("        /// <exception cref=\"global::Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException\">Thrown when mapping fails due to data conversion issues.</exception>");
        sb.AppendLine($"        public static {projection.ClassName} FromDynamoDb(Dictionary<string, AttributeValue> item, global::Oproto.FluentDynamoDb.FluentDynamoDbOptions? options = null)");
        sb.AppendLine("        {");
        sb.AppendLine($"            return FromDynamoDb<{projection.ClassName}>(item, options);");
        sb.AppendLine("        }");
        sb.AppendLine();
    }

    /// <summary>
    /// Generates the generic FromDynamoDb&lt;TSelf&gt; mapper required by IReadOnlyEntity. The property reads
    /// come from <see cref="PropertyMappingEmitter"/>, the same emitter the entity mapper uses.
    /// A projection with an encrypted or blob storage source property gets a stub that throws
    /// <see cref="NotSupportedException"/>, because the sync mapper cannot read it.
    /// </summary>
    private static void GenerateGenericFromDynamoDbMethod(StringBuilder sb, ProjectionModel projection)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Creates a projection instance from a single DynamoDB item.");
        sb.AppendLine("        /// Required by IReadOnlyEntity interface.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing this interface.</typeparam>");
        sb.AppendLine("        /// <param name=\"item\">The DynamoDB item as an AttributeValue dictionary.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger and JSON serializer. If null, default behavior is used.</param>");
        sb.AppendLine("        /// <returns>The mapped projection instance.</returns>");
        sb.AppendLine("        /// <exception cref=\"ArgumentException\">Thrown when the type parameter doesn't match the projection type.</exception>");
        sb.AppendLine("        /// <exception cref=\"global::Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException\">Thrown when mapping fails due to data conversion issues.</exception>");
        sb.AppendLine("        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, global::Oproto.FluentDynamoDb.FluentDynamoDbOptions? options = null) where TSelf : global::Oproto.FluentDynamoDb.Entities.IReadOnlyEntity");
        sb.AppendLine("        {");

        if (projection.RequiresAsync)
        {
            GenerateAsyncRequiredStubBody(sb, projection);
            sb.AppendLine("        }");
            GenerateAsyncMapper(sb, projection);
            return;
        }

        var target = MappingTarget.From(projection);
        EmitTypeAndItemGuards(sb, projection);
        sb.AppendLine("            try");
        sb.AppendLine("            {");
        var stored = projection.StoredProperties.ToArray();
        EmitDiscriminatorAndRequiredGuards(sb, projection, stored);
        sb.AppendLine($"                var entity = new {projection.ClassName}();");
        sb.AppendLine();

        foreach (var property in stored)
        {
            PropertyMappingEmitter.EmitRead(sb, property, target);
        }

        var extracted = projection.ExtractedProperties.ToArray();
        if (extracted.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("                // Extract component properties from composite keys");
            PropertyMappingEmitter.EmitExtractedKeys(sb, extracted, target);
        }

        sb.AppendLine();
        sb.AppendLine("                return (TSelf)(object)entity;");
        sb.AppendLine("            }");
        sb.AppendLine("            catch (Exception ex) when (ex is not global::Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException)");
        sb.AppendLine("            {");
        sb.AppendLine("                throw global::Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException.ProjectionMappingFailed(");
        sb.AppendLine($"                    typeof({projection.ClassName}),");
        sb.AppendLine($"                    \"{projection.SourceEntityType}\",");
        sb.AppendLine("                    ex);");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// Writes the type guard and the null item guard that start both mappers of a projection.
    /// </summary>
    private static void EmitTypeAndItemGuards(StringBuilder sb, ProjectionModel projection)
    {
        sb.AppendLine($"            if (typeof(TSelf) != typeof({projection.ClassName}))");
        sb.AppendLine("            {");
        sb.AppendLine($"                throw new ArgumentException($\"Type parameter must be {projection.ClassName}, but was {{typeof(TSelf).Name}}\", nameof(TSelf));");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            if (item == null)");
        sb.AppendLine("                throw new ArgumentNullException(nameof(item));");
        sb.AppendLine();
    }

    /// <summary>
    /// Writes the discriminator validation and the required-attribute guards both mappers run before they
    /// read a property. The discriminator comes first, so a mismatching item reports the mismatch and not a
    /// missing attribute.
    /// </summary>
    private static void EmitDiscriminatorAndRequiredGuards(
        StringBuilder sb, ProjectionModel projection, PropertyModel[] stored)
    {
        if (projection.Discriminator != null && projection.Discriminator.IsValid)
        {
            var validationCode = DiscriminatorCodeGenerator.GenerateDiscriminatorValidation(
                projection.Discriminator,
                projection.ClassName);
            sb.Append(validationCode);
        }
        var requiredGuards = stored.Where(IsRequiredAttribute).ToArray();
        foreach (var property in requiredGuards)
        {
            sb.AppendLine($"                if (!item.ContainsKey(\"{property.AttributeName}\"))");
            sb.AppendLine("                    throw global::Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException.RequiredAttributeMissing(");
            sb.AppendLine($"                        typeof({projection.ClassName}),");
            sb.AppendLine($"                        \"{property.AttributeName}\",");
            sb.AppendLine($"                        \"{property.PropertyName}\");");
        }
        if (requiredGuards.Length > 0)
        {
            sb.AppendLine();
        }
    }

    /// <summary>
    /// Generates the async mapper override of a projection that has an encrypted or a blob storage property.
    /// It reads every property through <see cref="PropertyMappingEmitter.EmitReadAsync"/>, the same emitter
    /// the entity async mapper uses, so decrypt, blob load and JSON blob follow the source property.
    /// The field encryptor, the blob providers and the JSON serializer come from <c>options</c>.
    /// There is no mapping-failure wrapper: the Query executor wraps every failure once, and
    /// <see cref="InvalidOperationException"/>, <c>BlobStorageException</c> and
    /// <see cref="OperationCanceledException"/> reach it unchanged.
    /// </summary>
    private static void GenerateAsyncMapper(StringBuilder sb, ProjectionModel projection)
    {
        var target = MappingTarget.From(projection);
        var stored = projection.StoredProperties.ToArray();
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Creates a projection instance from a single DynamoDB item, decrypting encrypted properties and");
        sb.AppendLine("        /// loading blob storage properties with the field encryptor and blob storage providers of <paramref name=\"options\"/>.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing this interface.</typeparam>");
        sb.AppendLine("        /// <param name=\"item\">The DynamoDB item as an AttributeValue dictionary.</param>");
        sb.AppendLine("        /// <param name=\"options\">Configuration options that supply the field encryptor, the blob storage providers and the JSON serializer.</param>");
        sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for the decrypt and blob loads.</param>");
        sb.AppendLine("        /// <returns>A task that resolves to the mapped projection instance.</returns>");
        sb.AppendLine("        /// <exception cref=\"ArgumentException\">Thrown when the type parameter doesn't match the projection type.</exception>");
        sb.AppendLine("        /// <exception cref=\"InvalidOperationException\">Thrown when an encrypted property has no field encryptor, or a blob storage property has no provider.</exception>");
        sb.AppendLine("        public static async Task<TSelf> FromDynamoDbAsync<TSelf>(Dictionary<string, AttributeValue> item, global::Oproto.FluentDynamoDb.FluentDynamoDbOptions? options, CancellationToken cancellationToken) where TSelf : global::Oproto.FluentDynamoDb.Entities.IReadOnlyEntity");
        sb.AppendLine("        {");
        EmitTypeAndItemGuards(sb, projection);
        sb.AppendLine("            options ??= new global::Oproto.FluentDynamoDb.FluentDynamoDbOptions();");
        sb.AppendLine("            var fieldEncryptor = options.FieldEncryptor;");
        sb.AppendLine();
        EmitDiscriminatorAndRequiredGuards(sb, projection, stored);
        sb.AppendLine($"            var entity = new {projection.ClassName}();");
        sb.AppendLine();
        foreach (var property in stored)
        {
            PropertyMappingEmitter.EmitReadAsync(sb, property, target);
        }
        var extracted = projection.ExtractedProperties.ToArray();
        if (extracted.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("            // Extract component properties from composite keys");
            PropertyMappingEmitter.EmitExtractedKeys(sb, extracted, target);
        }
        sb.AppendLine();
        sb.AppendLine("            return (TSelf)(object)entity;");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// Writes the body of the sync mapper of a projection that needs the async mapper
    /// (an encrypted or a blob storage property). The text follows the entity stub.
    /// </summary>
    private static void GenerateAsyncRequiredStubBody(StringBuilder sb, ProjectionModel projection)
    {
        var hasBlobStorage = projection.MappedProperties.Any(p => p.ComplexType?.IsBlobStorage == true);
        var hasEncrypted = projection.MappedProperties.Any(p => p.Security?.IsEncrypted == true);

        sb.AppendLine("            throw new NotSupportedException(");
        if (hasBlobStorage && hasEncrypted)
        {
            sb.AppendLine($"                \"{projection.ClassName} has blob storage and encrypted properties and requires async methods. \" +");
            sb.AppendLine("                \"Use FromDynamoDbAsync with an IBlobStorageProvider and IFieldEncryptor instead.\");");
        }
        else if (hasEncrypted)
        {
            sb.AppendLine($"                \"{projection.ClassName} has encrypted properties and requires async methods. \" +");
            sb.AppendLine("                \"Use FromDynamoDbAsync with an IFieldEncryptor instead.\");");
        }
        else
        {
            sb.AppendLine($"                \"{projection.ClassName} has blob storage properties and requires async methods. \" +");
            sb.AppendLine("                \"Use FromDynamoDbAsync with an IBlobStorageProvider instead.\");");
        }
    }

    private static readonly HashSet<string> RequiredValueTypeNames = new(StringComparer.Ordinal)
    {
        "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong",
        "float", "double", "decimal", "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly",
        "TimeSpan", "Guid", "char", "Ulid"
    };

    /// <summary>
    /// Returns whether the mapper must reject an item that lacks the property's attribute: the property is
    /// non-nullable and is a value-type scalar or an enum, so a missing attribute would silently become a
    /// default value. Strings, collections, maps, blobs, TTL, key constants and nullable properties default.
    /// </summary>
    private static bool IsRequiredAttribute(PropertyModel property)
    {
        if (property.IsNullable || property.IsCollection || property.IsConstantKey || property.IsReadOnlyKeyProperty)
            return false;

        if (property.ComplexType?.HasComplexType == true)
            return false;

        if (property.IsEnum)
            return true;

        var typeName = property.PropertyType;
        if (typeName.StartsWith("global::", StringComparison.Ordinal))
            typeName = typeName.Substring("global::".Length);
        if (typeName.StartsWith("System.", StringComparison.Ordinal))
            typeName = typeName.Substring("System.".Length);

        return RequiredValueTypeNames.Contains(typeName);
    }
}
