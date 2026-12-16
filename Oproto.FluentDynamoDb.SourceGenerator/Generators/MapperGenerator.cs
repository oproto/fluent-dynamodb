using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.Utilities;
using System.Text;
// Leaf helpers (type-name, escaping and attribute-type functions) that both the write side here and the
// shared read side use now live in PropertyMappingEmitter.
using static Oproto.FluentDynamoDb.SourceGenerator.Generators.PropertyMappingEmitter;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Generates entity mapping code for converting between C# objects and DynamoDB AttributeValue dictionaries.
/// This is the single, consolidated source of truth for all entity mapping code generation.
/// </summary>
/// <remarks>
/// <para><strong>Architecture:</strong></para>
/// <para>
/// MapperGenerator is responsible for generating all entity mapping logic including:
/// - ToDynamoDb: Converts C# entities to DynamoDB AttributeValue dictionaries
/// - FromDynamoDb: Converts DynamoDB items back to C# entities (single and multi-item overloads)
/// - GetPartitionKey: Extracts partition key from DynamoDB items
/// - MatchesEntity: Determines if a DynamoDB item matches this entity type
/// - GetEntityMetadata: Provides metadata for future LINQ support
/// </para>
/// <para><strong>Performance Optimizations:</strong></para>
/// <list type="bullet">
/// <item><description>Pre-allocated dictionaries: Capacity calculated at compile time to avoid resizing</description></item>
/// <item><description>Aggressive inlining: Hot path methods marked with MethodImpl(AggressiveInlining)</description></item>
/// <item><description>Direct property access: No reflection overhead at runtime</description></item>
/// <item><description>Efficient type conversions: Optimized conversion logic for common types</description></item>
/// </list>
/// <para><strong>Why These Patterns:</strong></para>
/// <list type="bullet">
/// <item><description>Pre-allocated capacity: Dictionary resizing is expensive; knowing the exact size eliminates this cost</description></item>
/// <item><description>AggressiveInlining: Mapping is a hot path; inlining reduces call overhead</description></item>
/// <item><description>Partial class: Allows user code and generated code to coexist seamlessly</description></item>
/// <item><description>Static abstract methods: Enables generic constraints while maintaining AOT compatibility</description></item>
/// </list>
/// </remarks>
internal static class MapperGenerator
{
    /// <summary>
    /// Generates the complete entity implementation with IDynamoDbEntity interface methods.
    /// This is the single source of truth for all entity mapping code generation.
    /// </summary>
    /// <param name="entity">The entity model to generate mapping code for.</param>
    /// <returns>The generated C# source code.</returns>
    public static string GenerateEntityImplementation(EntityModel entity)
    {
        var sb = new StringBuilder();

        // Property-level emitters read from a mapping target, built once for the whole entity
        var target = MappingTarget.From(entity);

        // File header with auto-generated comment, nullable directive, timestamp, and version
        FileHeaderGenerator.GenerateFileHeader(sb);

        // All necessary using statements
        PropertyMappingEmitter.EmitUsings(sb, entity.HasGeospatialPackage);

        sb.AppendLine();

        // Namespace declaration
        NamespaceBlock.Open(sb, entity.Namespace);

        // XML documentation
        sb.AppendLine($"    /// <summary>");
        sb.AppendLine($"    /// Generated implementation of IDynamoDbEntity for {entity.ClassName}.");
        sb.AppendLine($"    /// Provides automatic mapping between C# objects and DynamoDB AttributeValue dictionaries.");
        sb.AppendLine($"    /// Includes nested Keys and Fields classes for key building and field name constants.");
        sb.AppendLine($"    /// Table: {entity.TableName}");
        if (entity.IsMultiItemEntity)
        {
            sb.AppendLine($"    /// Multi-item entity: Supports entities that span multiple DynamoDB items.");
        }
        if (entity.Relationships.Length > 0)
        {
            sb.AppendLine($"    /// Related entities: {entity.Relationships.Length} relationship(s) defined.");
        }
        sb.AppendLine($"    /// </summary>");

        // Type declaration - partial class or record with IDynamoDbEntity interface
        var typeKeyword = entity.IsRecord ? "record" : "class";
        var blindIndexInterface = BlindIndexEmitter.EmittedIndexes(entity).Count > 0 ? ", IBlindIndexSource" : string.Empty;
        sb.AppendLine($"    public partial {typeKeyword} {entity.ClassName} : IDynamoDbEntity{blindIndexInterface}");
        sb.AppendLine("    {");

        // Generate dynamic fields support if enabled
        if (entity.EnableDynamicFields)
        {
            GenerateDynamicFieldsSupport(sb, entity);
        }

        // Check if entity has blob storage properties or encrypted properties
        var requiresAsync = entity.Properties.Any(PropertyMappingEmitter.RequiresAsync);

        // Generate all required interface methods
        if (requiresAsync)
        {
            // For entities with blob references or encrypted properties, generate both:
            // 1. Stub synchronous methods (to satisfy interface) that throw NotSupportedException
            // 2. Actual async methods that handle blob storage and/or encryption
            GenerateToDynamoDbStubMethod(sb, entity);
            GenerateFromDynamoDbSingleStubMethod(sb, entity);
            GenerateFromDynamoDbMultiStubMethod(sb, entity);
            
            GenerateToDynamoDbAsyncMethod(sb, entity);
            GenerateFromDynamoDbSingleAsyncMethod(sb, entity, target);
            GenerateFromDynamoDbMultiAsyncMethod(sb, entity, target);
        }
        else
        {
            // Generate synchronous methods for entities without blob references or encryption
            GenerateToDynamoDbMethod(sb, entity);
            GenerateFromDynamoDbSingleMethod(sb, entity, target);
            GenerateFromDynamoDbMultiMethod(sb, entity, target);
            // Generate async delegating methods that wrap sync path (required for composite assembly
            // where parent entities call ChildEntity.FromDynamoDbAsync on non-encrypted children)
            GenerateFromDynamoDbSingleAsyncDelegatingMethod(sb, entity);
            GenerateFromDynamoDbMultiAsyncDelegatingMethod(sb, entity);
        }

        GenerateGetPartitionKeyMethod(sb, entity);
        GenerateMatchesEntityMethod(sb, entity);
        GenerateGetEntityMetadataMethod(sb, entity, target);
        GenerateRequiresWriteTransactionProperty(sb, entity);

        // The source text of each bound blind index, for code that reads an item and compares it with a search text
        if (BlindIndexEmitter.EmittedIndexes(entity).Count > 0)
        {
            BlindIndexEmitter.EmitSourceTextMethod(sb, entity.Properties.Where(p => p.BoundBlindIndexes.Length > 0));
        }

        // Generate helper methods for recursive composite entity assembly if needed
        if (entity.Relationships.Any(r => r.ChildEntityHasRelationships))
        {
            GenerateExtractSortKeyPrefixHelper(sb);
        }

        // Generate nested Keys class (skip for nested entities)
        if (!entity.TableName?.StartsWith("_entity_") == true)
        {
            KeysGenerator.GenerateNestedKeysClass(sb, entity);
        }

        // Generate nested Fields class
        FieldsGenerator.GenerateNestedFieldsClass(sb, entity);

        // Closing braces for class and namespace
        sb.AppendLine("    }");
        NamespaceBlock.Close(sb, entity.Namespace);

        return sb.ToString();
    }

    private static void GenerateDynamicFieldsSupport(StringBuilder sb, EntityModel entity)
    {
        // Generate the DynamicFields property
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Dynamic fields captured from DynamoDB that are not mapped to entity properties.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        public DynamicFieldCollection DynamicFields { get; set; } = new();");
        sb.AppendLine();

        // Generate the static HashSet of mapped attribute names
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Set of DynamoDB attribute names that are mapped to entity properties.");
        sb.AppendLine("        /// Used to identify dynamic fields during deserialization.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        private static readonly HashSet<string> _mappedAttributeNames = new(StringComparer.Ordinal)");
        sb.AppendLine("        {");

        // Add all mapped attribute names
        foreach (var property in entity.Properties.Where(p => p.HasAttributeMapping && !string.IsNullOrEmpty(p.AttributeName)))
        {
            sb.AppendLine($"            \"{property.AttributeName}\",");
        }

        sb.AppendLine("        };");
    }

    private static void GenerateToDynamoDbMethod(StringBuilder sb, EntityModel entity)
    {
        // Generate the existing overload that now delegates to the new one with KeyInputMode.Default
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// High-performance conversion from entity to DynamoDB AttributeValue dictionary.");
        sb.AppendLine("        /// Optimized for minimal allocations and maximum throughput.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"entity\">The entity instance to convert.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger, JSON serializer, etc. If null, default behavior is used.</param>");
        sb.AppendLine("        /// <returns>A dictionary of DynamoDB AttributeValues representing the entity.</returns>");
        sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine($"        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        sb.AppendLine("            return ToDynamoDb(entity, options, KeyInputMode.Default);");
        sb.AppendLine("        }");

        // Generate the new overload with KeyInputMode parameter
        GenerateToDynamoDbMethodWithKeyInputMode(sb, entity);
    }

    private static void GenerateToDynamoDbMethodWithKeyInputMode(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// High-performance conversion from entity to DynamoDB AttributeValue dictionary.");
        sb.AppendLine("        /// Applies key prefix logic based on the resolved KeyInputMode.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"entity\">The entity instance to convert.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger, JSON serializer, etc. If null, default behavior is used.</param>");
        sb.AppendLine("        /// <param name=\"keyInputMode\">The KeyInputMode controlling prefix application behavior.</param>");
        sb.AppendLine("        /// <returns>A dictionary of DynamoDB AttributeValues representing the entity.</returns>");
        sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine($"        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options, KeyInputMode keyInputMode) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        
        // Generate entry logging
        sb.Append(LoggingCodeGenerator.GenerateToDynamoDbEntryLogging(entity.ClassName));
        sb.AppendLine();
        
        sb.AppendLine($"            if (entity is not {entity.ClassName} typedEntity)");
        sb.AppendLine($"                throw new ArgumentException($\"Expected {entity.ClassName}, got {{entity.GetType().Name}}\", nameof(entity));");
        sb.AppendLine();

        // Resolve the KeyInputMode at the top
        sb.AppendLine("            var resolvedMode = Oproto.FluentDynamoDb.Utility.KeyInputModeResolver.Resolve(keyInputMode, options ?? new FluentDynamoDbOptions());");
        sb.AppendLine();

        // Wrap entire mapping operation in try-catch
        sb.AppendLine("            try");
        sb.AppendLine("            {");

        // Pre-compute capacity to avoid dictionary resizing (performance optimization)
        var attributeCount = entity.Properties.Count(p => p.HasAttributeMapping);
        sb.AppendLine($"                // Pre-allocate dictionary with exact capacity to avoid resizing");
        sb.AppendLine($"                var item = new Dictionary<string, AttributeValue>({attributeCount});");
        sb.AppendLine();

        // Generate computed key logic before mapping
        var computedProperties = entity.Properties.Where(p => p.IsComputed).ToArray();
        if (computedProperties.Length > 0)
        {
            sb.AppendLine("                // Compute composite keys before mapping");
            foreach (var computedProperty in computedProperties)
            {
                GenerateComputedKeyLogic(sb, entity, computedProperty);
            }
            sb.AppendLine();
        }

        // Generate property mappings for all properties
        foreach (var property in entity.Properties.Where(p => p.HasAttributeMapping))
        {
            GeneratePropertyToAttributeValue(sb, property, entity);
        }

        // Generate key prefix application for eligible key properties
        GenerateKeyPrefixApplication(sb, entity);

        // Generate dynamic fields inclusion if enabled
        if (entity.EnableDynamicFields)
        {
            GenerateDynamicFieldsInclusion(sb);
        }

        sb.AppendLine();
        
        // Generate exit logging
        sb.Append(LoggingCodeGenerator.GenerateToDynamoDbExitLogging(entity.ClassName, "item"));
        sb.AppendLine();
        
        sb.AppendLine("                return item;");
        sb.AppendLine("            }");
        sb.AppendLine("            catch (Exception ex)");
        sb.AppendLine("            {");
        
        // Generate error logging
        sb.Append(LoggingCodeGenerator.GenerateMappingErrorLogging(entity.ClassName, "", "ex"));
        
        sb.AppendLine("                throw;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// Generates key prefix application logic for eligible key properties.
    /// Applies KeyPrefixHelper.ApplyKeyPrefix for non-computed key properties that have a prefix configured.
    /// Also handles GSI/LSI properties that carry a [PartitionKey]/[SortKey] attribute with a prefix.
    /// </summary>
    private static void GenerateKeyPrefixApplication(StringBuilder sb, EntityModel entity)
    {
        var keyPropertiesWithPrefix = entity.Properties.Where(p =>
            (p.IsPartitionKey || p.IsSortKey) &&
            !p.IsComputed &&
            !p.IsConstantKey &&
            p.KeyFormat != null &&
            !string.IsNullOrEmpty(p.KeyFormat.Prefix)).ToArray();

        if (keyPropertiesWithPrefix.Length == 0)
            return;

        sb.AppendLine();
        sb.AppendLine("                // Apply key prefix logic for eligible key properties");
        foreach (var property in keyPropertiesWithPrefix)
        {
            var attributeName = property.AttributeName;
            var escapedPropertyName = EscapePropertyName(property.PropertyName);
            var prefix = property.KeyFormat!.Prefix!;
            var separator = property.KeyFormat.Separator;
            var valueExpr = ScalarConversionEmitter.KeyTextWrite($"typedEntity.{escapedPropertyName}", property.PropertyType);

            // Null check before prefix application
            sb.AppendLine($"                ArgumentNullException.ThrowIfNull(typedEntity.{escapedPropertyName}, nameof(typedEntity.{escapedPropertyName}));");
            sb.AppendLine($"                item[\"{attributeName}\"] = new AttributeValue {{ S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix({valueExpr}, \"{prefix}\", \"{separator}\", resolvedMode) }};");
        }
    }

    private static void GenerateDynamicFieldsInclusion(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("                // Include dynamic fields (skip any that conflict with mapped property names)");
        sb.AppendLine("                foreach (var kvp in typedEntity.DynamicFields.ToDictionary())");
        sb.AppendLine("                {");
        sb.AppendLine("                    if (!_mappedAttributeNames.Contains(kvp.Key))");
        sb.AppendLine("                    {");
        sb.AppendLine("                        item[kvp.Key] = kvp.Value;");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
    }

    private static void GenerateToDynamoDbStubMethod(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        
        var hasBlobStorage = entity.Properties.Any(p => p.ComplexType?.IsBlobStorage == true);
        var hasEncryptedProperties = entity.Properties.Any(p => p.Security?.IsEncrypted == true);
        
        if (hasBlobStorage && hasEncryptedProperties)
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has blob storage and encrypted properties and requires async methods.");
        }
        else if (hasEncryptedProperties)
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has encrypted properties and requires async methods.");
        }
        else
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has blob storage properties and requires async methods.");
        }
        
        sb.AppendLine("        /// Use ToDynamoDbAsync instead.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine($"        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        
        if (hasBlobStorage && hasEncryptedProperties)
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has blob storage and encrypted properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use ToDynamoDbAsync with an IBlobStorageProvider and IFieldEncryptor instead.\");");
        }
        else if (hasEncryptedProperties)
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has encrypted properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use ToDynamoDbAsync with an IFieldEncryptor instead.\");");
        }
        else
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has blob storage properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use ToDynamoDbAsync with an IBlobStorageProvider instead.\");");
        }
        
        sb.AppendLine("        }");

        // Generate the new overload with KeyInputMode parameter (also a stub for async-only entities)
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Stub method for interface compliance. This entity requires async methods.");
        sb.AppendLine("        /// Use ToDynamoDbAsync instead.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine($"        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options, KeyInputMode keyInputMode) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        
        if (hasBlobStorage && hasEncryptedProperties)
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has blob storage and encrypted properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use ToDynamoDbAsync with an IBlobStorageProvider and IFieldEncryptor instead.\");");
        }
        else if (hasEncryptedProperties)
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has encrypted properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use ToDynamoDbAsync with an IFieldEncryptor instead.\");");
        }
        else
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has blob storage properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use ToDynamoDbAsync with an IBlobStorageProvider instead.\");");
        }
        
        sb.AppendLine("        }");
    }

    private static void GenerateFromDynamoDbSingleStubMethod(StringBuilder sb, EntityModel entity)
    {
        var hasBlobStorage = entity.Properties.Any(p => p.ComplexType?.IsBlobStorage == true);
        var hasEncryptedProperties = entity.Properties.Any(p => p.Security?.IsEncrypted == true);
        
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        
        if (hasBlobStorage && hasEncryptedProperties)
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has blob storage and encrypted properties and requires async methods.");
        }
        else if (hasEncryptedProperties)
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has encrypted properties and requires async methods.");
        }
        else
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has blob storage properties and requires async methods.");
        }
        
        sb.AppendLine("        /// Use FromDynamoDbAsync instead.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine($"        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null) where TSelf : IReadOnlyEntity");
        sb.AppendLine("        {");
        
        if (hasBlobStorage && hasEncryptedProperties)
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has blob storage and encrypted properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use FromDynamoDbAsync with an IBlobStorageProvider and IFieldEncryptor instead.\");");
        }
        else if (hasEncryptedProperties)
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has encrypted properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use FromDynamoDbAsync with an IFieldEncryptor instead.\");");
        }
        else
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has blob reference properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use FromDynamoDbAsync with an IBlobStorageProvider instead.\");");
        }
        
        sb.AppendLine("        }");
    }

    private static void GenerateFromDynamoDbMultiStubMethod(StringBuilder sb, EntityModel entity)
    {
        var hasBlobStorage = entity.Properties.Any(p => p.ComplexType?.IsBlobStorage == true);
        var hasEncryptedProperties = entity.Properties.Any(p => p.Security?.IsEncrypted == true);
        
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        
        if (hasBlobStorage && hasEncryptedProperties)
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has blob storage and encrypted properties and requires async methods.");
        }
        else if (hasEncryptedProperties)
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has encrypted properties and requires async methods.");
        }
        else
        {
            sb.AppendLine("        /// Stub method for interface compliance. This entity has blob storage properties and requires async methods.");
        }
        
        sb.AppendLine("        /// Use FromDynamoDbAsync instead.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine($"        public static TSelf FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        
        if (hasBlobStorage && hasEncryptedProperties)
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has blob storage and encrypted properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use FromDynamoDbAsync with an IBlobStorageProvider and IFieldEncryptor instead.\");");
        }
        else if (hasEncryptedProperties)
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has encrypted properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use FromDynamoDbAsync with an IFieldEncryptor instead.\");");
        }
        else
        {
            sb.AppendLine($"            throw new NotSupportedException(");
            sb.AppendLine($"                \"{entity.ClassName} has blob reference properties and requires async methods. \" +");
            sb.AppendLine($"                \"Use FromDynamoDbAsync with an IBlobStorageProvider instead.\");");
        }
        
        sb.AppendLine("        }");
    }

    private static void GenerateToDynamoDbAsyncMethod(StringBuilder sb, EntityModel entity)
    {
        var hasBlobStorage = entity.Properties.Any(p => p.ComplexType?.IsBlobStorage == true);
        var hasEncrypted = entity.Properties.Any(p => p.Security?.IsEncrypted == true);
        var isEncryptionOnly = hasEncrypted && !hasBlobStorage;

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// High-performance async conversion from entity to DynamoDB AttributeValue dictionary.");
        sb.AppendLine("        /// Handles blob reference properties by storing data externally and saving references.");
        sb.AppendLine("        /// Handles encrypted properties by encrypting data before storage.");
        sb.AppendLine("        /// Optimized for minimal allocations and maximum throughput.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"entity\">The entity instance to convert.</param>");
        sb.AppendLine("        /// <param name=\"blobProvider\">The blob storage provider for handling blob references.</param>");
        sb.AppendLine("        /// <param name=\"fieldEncryptor\">Optional field encryptor for handling encrypted properties.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger. If null, default behavior is used.</param>");
        sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for async operations.</param>");
        sb.AppendLine("        /// <returns>A task that resolves to a dictionary of DynamoDB AttributeValues representing the entity.</returns>");
        sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine($"        public static async Task<Dictionary<string, AttributeValue>> ToDynamoDbAsync<TSelf>(");
        sb.AppendLine("            TSelf entity,");
        sb.AppendLine(isEncryptionOnly
            ? "            IBlobStorageProvider? blobProvider,"
            : "            IBlobStorageProvider blobProvider,");
        sb.AppendLine("            IFieldEncryptor? fieldEncryptor = null,");
        sb.AppendLine("            FluentDynamoDbOptions? options = null,");
        sb.AppendLine("            CancellationToken cancellationToken = default) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        
        // Generate entry logging
        sb.Append(LoggingCodeGenerator.GenerateToDynamoDbEntryLogging(entity.ClassName));
        sb.AppendLine();
        
        sb.AppendLine($"            if (entity is not {entity.ClassName} typedEntity)");
        sb.AppendLine($"                throw new ArgumentException($\"Expected {entity.ClassName}, got {{entity.GetType().Name}}\", nameof(entity));");
        sb.AppendLine();

        // Only generate null guard for blobProvider when entity has blob storage properties
        if (!isEncryptionOnly)
        {
            sb.AppendLine("            if (blobProvider == null)");
            sb.AppendLine("                throw new ArgumentNullException(nameof(blobProvider), \"Blob provider is required for entities with blob reference properties\");");
            sb.AppendLine();
        }

        // Wrap entire mapping operation in try-catch
        sb.AppendLine("            try");
        sb.AppendLine("            {");

        // Pre-compute capacity to avoid dictionary resizing (performance optimization)
        var attributeCount = entity.Properties.Count(p => p.HasAttributeMapping);
        sb.AppendLine($"                // Pre-allocate dictionary with exact capacity to avoid resizing");
        sb.AppendLine($"                var item = new Dictionary<string, AttributeValue>({attributeCount});");
        sb.AppendLine();

        // Generate computed key logic before mapping
        var computedProperties = entity.Properties.Where(p => p.IsComputed).ToArray();
        if (computedProperties.Length > 0)
        {
            sb.AppendLine("                // Compute composite keys before mapping");
            foreach (var computedProperty in computedProperties)
            {
                GenerateComputedKeyLogic(sb, entity, computedProperty);
            }
            sb.AppendLine();
        }

        // Generate property mappings for all properties
        foreach (var property in entity.Properties.Where(p => p.HasAttributeMapping))
        {
            GeneratePropertyToAttributeValueAsync(sb, property, entity);
        }

        // Generate the blind index of every bound index (after the source is encrypted)
        BlindIndexEmitter.EmitWrites(sb, entity);

        // Generate dynamic fields inclusion if enabled
        if (entity.EnableDynamicFields)
        {
            GenerateDynamicFieldsInclusion(sb);
        }

        sb.AppendLine();
        
        // Generate exit logging
        sb.Append(LoggingCodeGenerator.GenerateToDynamoDbExitLogging(entity.ClassName, "item"));
        sb.AppendLine();
        
        sb.AppendLine("                return item;");
        sb.AppendLine("            }");
        sb.AppendLine("            catch (Exception ex)");
        sb.AppendLine("            {");
        
        // Generate error logging
        sb.Append(LoggingCodeGenerator.GenerateMappingErrorLogging(entity.ClassName, "", "ex"));
        
        sb.AppendLine("                throw;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    private static void GeneratePropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        // A blind index property is written from its source (BlindIndexEmitter), never from its own value
        if (property.IsEmittedBlindIndex)
        {
            return;
        }

        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);

        // Handle constant key properties — emit value directly without reading from entity instance
        if (property.IsConstantKey)
        {
            sb.AppendLine($"            item[\"{attributeName}\"] = new AttributeValue {{ S = \"{EscapeString(property.ConstantKeyValue!)}\" }};");
            return;
        }

        // Handle read-only key properties with non-const references — skip serialization
        if (property.IsReadOnlyKeyProperty)
        {
            // Skip serialization — read-only key property with non-compile-time-constant value.
            // The property value may not be deterministic, so don't include it in the item.
            return;
        }

        // Handle encrypted properties - these require async methods
        if (property.Security?.IsEncrypted == true)
        {
            // Encrypted properties cannot be handled in synchronous methods
            // This should have been caught earlier and routed to async methods
            sb.AppendLine($"            // ERROR: {propertyName} is encrypted and requires async methods");
            sb.AppendLine($"            throw new NotSupportedException(\"Property {propertyName} is encrypted and requires async methods. Use ToDynamoDbAsync instead.\");");
            return;
        }

        // Handle GeoLocation properties (requires geospatial package)
        if (IsGeoLocationType(property.PropertyType) && entity.HasGeospatialPackage)
        {
            GenerateGeoLocationPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle TTL properties (Time-To-Live)
        if (property.ComplexType?.IsTtl == true)
        {
            GenerateTtlPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle JSON blob properties
        if (property.ComplexType?.IsJsonBlob == true)
        {
            GenerateJsonBlobPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle Map properties (Dictionary types)
        if (property.ComplexType?.IsMap == true)
        {
            GenerateMapPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle List<T> with [DynamoDbMap] - lists of nested entities
        if (property.ComplexType?.IsListOfMaps == true)
        {
            GenerateListOfMapsPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle collection properties differently for single-item entities
        if (property.IsCollection)
        {
            GenerateCollectionPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Check if property has format string
        // For DateTime: format string is always handled by ScalarConversionEmitter.AttributeValueWrite (which calls DateTimeAttributeValueWrite)
        // For other types: format string requires GenerateFormattedPropertySerialization
        var hasFormatString = !string.IsNullOrEmpty(property.Format);
        var baseType = GetBaseType(property.PropertyType);
        var isDateTime = ScalarConversionEmitter.IsDateTime(baseType);
        var needsFormattedSerialization = hasFormatString && !isDateTime;

        // Handle nullable properties
        if (property.CanBeNullOnWrite)
        {
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null)");
            sb.AppendLine("            {");
            // Generate logging for basic property mapping
            sb.Append(LoggingCodeGenerator.GeneratePropertyMappingLogging(propertyName, GetBaseType(property.PropertyType), "ToDynamoDb"));
            
            // Use formatted serialization if format string is present (non-DateTime types)
            if (needsFormattedSerialization)
            {
                GenerateFormattedPropertySerialization(sb, property, $"typedEntity.{escapedPropertyName}.Value", attributeName);
            }
            else
            {
                sb.AppendLine($"                item[\"{attributeName}\"] = {ScalarConversionEmitter.AttributeValueWrite(property.PropertyType, property.IsEnum, property.DateTimeKind, property.Format, $"typedEntity.{escapedPropertyName}", DateTimeKindCheck.ForProperty(entity, property))};");
            }
            
            sb.AppendLine("            }");
            sb.AppendLine("            else");
            sb.AppendLine("            {");
            // Generate logging for skipped properties
            sb.Append(LoggingCodeGenerator.GeneratePropertySkippedLogging(propertyName, "null value"));
            sb.AppendLine("            }");
        }
        else
        {
            // Generate logging for basic property mapping
            sb.Append(LoggingCodeGenerator.GeneratePropertyMappingLogging(propertyName, GetBaseType(property.PropertyType), "ToDynamoDb"));
            
            // Use formatted serialization if format string is present (non-DateTime types)
            if (needsFormattedSerialization)
            {
                GenerateFormattedPropertySerialization(sb, property, $"typedEntity.{escapedPropertyName}", attributeName);
            }
            else
            {
                sb.AppendLine($"            item[\"{attributeName}\"] = {ScalarConversionEmitter.AttributeValueWrite(property.PropertyType, property.IsEnum, property.DateTimeKind, property.Format, $"typedEntity.{escapedPropertyName}", DateTimeKindCheck.ForProperty(entity, property))};");
            }
        }
    }

    private static void GeneratePropertyToAttributeValueAsync(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        // A blind index property is written from its source (BlindIndexEmitter), never from its own value
        if (property.IsEmittedBlindIndex)
        {
            return;
        }

        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);

        // Handle constant key properties — emit value directly without reading from entity instance
        if (property.IsConstantKey)
        {
            sb.AppendLine($"            item[\"{attributeName}\"] = new AttributeValue {{ S = \"{EscapeString(property.ConstantKeyValue!)}\" }};");
            return;
        }

        // Handle read-only key properties with non-const references — skip serialization
        if (property.IsReadOnlyKeyProperty)
        {
            // Skip serialization — read-only key property with non-compile-time-constant value.
            // The property value may not be deterministic, so don't include it in the item.
            return;
        }

        // Handle encrypted properties (must be before other handlers)
        if (property.Security?.IsEncrypted == true)
        {
            GenerateEncryptedPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle GeoLocation properties (requires geospatial package)
        if (IsGeoLocationType(property.PropertyType) && entity.HasGeospatialPackage)
        {
            GenerateGeoLocationPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle BlobStorage properties with BlobData<T> wrapper
        if (property.ComplexType?.IsBlobStorage == true)
        {
            GenerateBlobStoragePropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle TTL properties (Time-To-Live)
        if (property.ComplexType?.IsTtl == true)
        {
            GenerateTtlPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle JSON blob properties
        if (property.ComplexType?.IsJsonBlob == true)
        {
            GenerateJsonBlobPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle Map properties (Dictionary types)
        if (property.ComplexType?.IsMap == true)
        {
            GenerateMapPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle List<T> with [DynamoDbMap] - lists of nested entities
        if (property.ComplexType?.IsListOfMaps == true)
        {
            GenerateListOfMapsPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Handle collection properties differently for single-item entities
        if (property.IsCollection)
        {
            GenerateCollectionPropertyToAttributeValue(sb, property, entity);
            return;
        }

        // Check if property has format string
        // For DateTime: format string is always handled by ScalarConversionEmitter.AttributeValueWrite
        // For other types: format string requires GenerateFormattedPropertySerialization
        var hasFormatString = !string.IsNullOrEmpty(property.Format);
        var baseType = GetBaseType(property.PropertyType);
        var isDateTime = ScalarConversionEmitter.IsDateTime(baseType);
        var needsFormattedSerialization = hasFormatString && !isDateTime;

        // Handle nullable properties
        if (property.CanBeNullOnWrite)
        {
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null)");
            sb.AppendLine("            {");
            
            // Use formatted serialization if format string is present (non-DateTime types)
            if (needsFormattedSerialization)
            {
                GenerateFormattedPropertySerialization(sb, property, $"typedEntity.{escapedPropertyName}.Value", attributeName);
            }
            else
            {
                sb.AppendLine($"                item[\"{attributeName}\"] = {ScalarConversionEmitter.AttributeValueWrite(property.PropertyType, property.IsEnum, property.DateTimeKind, property.Format, $"typedEntity.{escapedPropertyName}", DateTimeKindCheck.ForProperty(entity, property))};");
            }
            
            sb.AppendLine("            }");
        }
        else
        {
            // Use formatted serialization if format string is present (non-DateTime types)
            if (needsFormattedSerialization)
            {
                GenerateFormattedPropertySerialization(sb, property, $"typedEntity.{escapedPropertyName}", attributeName);
            }
            else
            {
                sb.AppendLine($"            item[\"{attributeName}\"] = {ScalarConversionEmitter.AttributeValueWrite(property.PropertyType, property.IsEnum, property.DateTimeKind, property.Format, $"typedEntity.{escapedPropertyName}", DateTimeKindCheck.ForProperty(entity, property))};");
            }
        }
    }

    private static void GenerateBlobStoragePropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var innerType = property.ComplexType?.BlobDataInnerType ?? "object";
        var isJsonBlob = property.ComplexType?.IsJsonBlob == true;
        // Not reachable: DYNDB140 blocks [BlobStorage] with [Encrypted] until #280 (encrypting the blob content) is implemented
        var isEncrypted = property.Security?.IsEncrypted == true;
        var cacheTtlSeconds = property.Security?.EncryptionConfig?.CacheTtlSeconds ?? 300;
        var keyAlias = property.Security?.EncryptionConfig?.KeyAlias;

        // Generate suggested key based on entity keys
        var partitionKeyProperty = entity.Properties.FirstOrDefault(p => p.IsPartitionKey);
        var sortKeyProperty = entity.Properties.FirstOrDefault(p => p.IsSortKey);
        // The suggested key holds the values of the partition key and of the sort key (when there is a partition key), so a
        // sensitive key hides it as a sensitive blob does (issue #349)
        var hidesBlobKey = HidesValue(property)
            || (partitionKeyProperty != null && (HidesKeyText(entity, partitionKeyProperty) || (sortKeyProperty != null && HidesKeyText(entity, sortKeyProperty))));

        sb.AppendLine($"            // BlobStorage property {propertyName} with BlobData<{innerType}> wrapper");
        if (isEncrypted)
        {
            sb.AppendLine($"            // Combined with [Encrypted] - data will be encrypted before blob storage");
        }

        // Resolve per-property blob provider via options.GetBlobProvider(...)
        var blobProviderName = property.ComplexType?.BlobStorageProviderName;
        var providerNameLiteral = blobProviderName != null ? $"\"{blobProviderName}\"" : "null";
        sb.AppendLine($"            var blobProvider_{propertyName} = options.GetBlobProvider({providerNameLiteral});");

        sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null)");
        sb.AppendLine("            {");
        
        // Check if there's pending data to store
        sb.AppendLine($"                if (typedEntity.{escapedPropertyName}.HasPendingData)");
        sb.AppendLine("                {");
        sb.AppendLine("                    // New data to store - upload to blob storage");
        sb.AppendLine("                    string suggestedKey;");
        
        if (partitionKeyProperty != null)
        {
            if (sortKeyProperty != null)
            {
                sb.AppendLine($"                    suggestedKey = $\"{{typedEntity.{PropertyMappingEmitter.EscapePropertyName(partitionKeyProperty.PropertyName, includeDynamoDbReservedWords: false)}}}/{{typedEntity.{PropertyMappingEmitter.EscapePropertyName(sortKeyProperty.PropertyName, includeDynamoDbReservedWords: false)}}}/{propertyName}\";");
            }
            else
            {
                sb.AppendLine($"                    suggestedKey = $\"{{typedEntity.{PropertyMappingEmitter.EscapePropertyName(partitionKeyProperty.PropertyName, includeDynamoDbReservedWords: false)}}}/{propertyName}\";");
            }
        }
        else
        {
            sb.AppendLine($"                    suggestedKey = $\"{propertyName}/{{Guid.NewGuid()}}\";");
        }
        
        sb.AppendLine("                    try");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        var pendingValue = BlobDataOperations.GetBlobPendingValue(typedEntity.{escapedPropertyName});");
        sb.AppendLine("                        if (pendingValue != null)");
        sb.AppendLine("                        {");
        
        // Handle serialization based on inner type and JsonBlob attribute
        if (isJsonBlob)
        {
            // JSON serialization before blob storage
            sb.AppendLine("                            // Step 1: Serialize to JSON");
            sb.AppendLine("                            if (options?.JsonSerializer == null)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                throw new InvalidOperationException(");
            sb.AppendLine($"                                    \"Property '{propertyName}' has [JsonBlob] attribute but no JSON serializer is configured. \" +");
            sb.AppendLine($"                                    \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
            sb.AppendLine("                            }");
            sb.AppendLine("                            var json = options.JsonSerializer.Serialize(pendingValue);");
            sb.AppendLine("                            var bytes = System.Text.Encoding.UTF8.GetBytes(json);");
        }
        else if (innerType == "byte[]" || innerType == "System.Byte[]")
        {
            // byte[] - use directly
            sb.AppendLine("                            var bytes = pendingValue;");
        }
        else if (innerType == "string" || innerType == "System.String")
        {
            // string - convert to UTF8 bytes
            sb.AppendLine("                            var bytes = System.Text.Encoding.UTF8.GetBytes(pendingValue);");
        }
        else
        {
            // Complex type - serialize to JSON
            sb.AppendLine("                            // Step 1: Serialize complex type to JSON");
            sb.AppendLine("                            if (options?.JsonSerializer == null)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                throw new InvalidOperationException(");
            sb.AppendLine($"                                    \"Property '{propertyName}' is a complex type stored as blob but no JSON serializer is configured. \" +");
            sb.AppendLine($"                                    \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
            sb.AppendLine("                            }");
            sb.AppendLine("                            var json = options.JsonSerializer.Serialize(pendingValue);");
            sb.AppendLine("                            var bytes = System.Text.Encoding.UTF8.GetBytes(json);");
        }
        
        // Handle encryption if [Encrypted] attribute is present
        if (isEncrypted)
        {
            sb.AppendLine();
            sb.AppendLine("                            // Step 2: Encrypt data before blob storage");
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
            sb.AppendLine($"                                CacheTtlSeconds = {cacheTtlSeconds},");
            
            // Add KeyAlias if specified and non-empty/non-whitespace
            if (!string.IsNullOrWhiteSpace(keyAlias))
            {
                sb.AppendLine($"                                KeyAlias = \"{keyAlias}\",");
            }
            
            if (partitionKeyProperty != null)
            {
                sb.AppendLine($"                                EntityId = typedEntity.{PropertyMappingEmitter.EscapePropertyName(partitionKeyProperty.PropertyName, includeDynamoDbReservedWords: false)}?.ToString()");
            }
            else
            {
                sb.AppendLine("                                EntityId = null");
            }
            sb.AppendLine("                            };");
            sb.AppendLine();
            sb.AppendLine("                            byte[] encryptedBytes;");
            sb.AppendLine("                            try");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                encryptedBytes = await fieldEncryptor.EncryptAsync(");
            sb.AppendLine("                                    bytes,");
            sb.AppendLine($"                                    \"{propertyName}\",");
            sb.AppendLine("                                    encryptionContext,");
            sb.AppendLine("                                    cancellationToken).ConfigureAwait(false);");
            sb.AppendLine("                            }");
            sb.AppendLine("                            catch (Exception encryptionFailure)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                throw DynamoDbMappingException.EncryptionFailed(\"{propertyName}\", encryptionFailure);");
            sb.AppendLine("                            }");
            sb.AppendLine();
            sb.AppendLine("                            // Step 3: Store encrypted data in blob storage");
            sb.AppendLine("                            using var stream = new MemoryStream(encryptedBytes);");
        }
        else
        {
            sb.AppendLine("                            using var stream = new MemoryStream(bytes);");
        }
        
        sb.AppendLine($"                            var reference = await blobProvider_{propertyName}.StoreAsync(stream, suggestedKey, cancellationToken).ConfigureAwait(false);");
        sb.AppendLine($"                            BlobDataOperations.SetBlobReferenceKey(typedEntity.{escapedPropertyName}, reference);");
        sb.AppendLine($"                            item[\"{attributeName}\"] = new AttributeValue {{ S = reference }};");
        sb.AppendLine("                        }");
        sb.AppendLine("                    }");
        sb.AppendLine("                    catch (Exception ex)");
        sb.AppendLine("                    {");
        if (hidesBlobKey)
        {
            // The suggested key is built from the key values, and the exception of the serializer or the provider can quote the
            // key and the content of the blob. When the blob property or a key that the suggested key is derived from is
            // [Sensitive] or [Encrypted], neither reaches the exception or the log: they name the property and the type of the
            // cause only, and ReferenceKey is null (issue #349)
            sb.AppendLine("                        var storeFailure = new BlobStorageException(");
            sb.AppendLine($"                            $\"Failed to store blob data for property '{propertyName}' ({{ex.GetType().Name}}). \" +");
            sb.AppendLine("                            \"The reference key and the cause message are not shown because the property or a key it is derived from is marked [Sensitive] or [Encrypted].\");");
            sb.Append(LoggingCodeGenerator.GenerateBlobStorageErrorLogging(propertyName, "\"[redacted]\"", "Store", "storeFailure"));
            sb.AppendLine("                        throw storeFailure;");
        }
        else
        {
            sb.Append(LoggingCodeGenerator.GenerateBlobStorageErrorLogging(propertyName, "suggestedKey", "Store", "ex"));
            sb.AppendLine("                        throw new BlobStorageException(");
            sb.AppendLine($"                            $\"Failed to store blob data for property '{propertyName}'. SuggestedKey: {{suggestedKey}}\",");
            sb.AppendLine("                            suggestedKey,");
            sb.AppendLine("                            ex);");
        }
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine($"                else if (typedEntity.{escapedPropertyName}.ReferenceKey != null)");
        sb.AppendLine("                {");
        sb.AppendLine("                    // Existing reference key - just store the reference");
        sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ S = typedEntity.{escapedPropertyName}.ReferenceKey }};");
        sb.AppendLine("                }");
        sb.AppendLine("                // If no pending data and no reference key, skip this property");
        sb.AppendLine("            }");
    }

    private static void GenerateTtlPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var propertyType = property.PropertyType;
        var baseType = GetBaseType(propertyType);
        // The conversion expressions come from ScalarConversionEmitter; this method adds the surrounding statements
        var utcOfValue = ScalarConversionEmitter.TtlDateTimeToUtc($"typedEntity.{escapedPropertyName}.Value");
        var utcOfNonNullable = ScalarConversionEmitter.TtlDateTimeToUtc($"typedEntity.{escapedPropertyName}");
        var errorTextOfValue = ScalarConversionEmitter.TtlValueErrorText($"typedEntity.{escapedPropertyName}.Value");
        var errorTextOfNonNullable = ScalarConversionEmitter.TtlValueErrorText($"typedEntity.{escapedPropertyName}");
        var attributeValueOfSeconds = ScalarConversionEmitter.TtlAttributeValueWrite();

        sb.AppendLine($"            // Convert TTL property {propertyName} to Unix epoch seconds");
        // Generate logging for TTL conversion
        sb.Append(LoggingCodeGenerator.GenerateTtlConversionLogging(propertyName, "ToDynamoDb"));

        if (baseType == "DateTime" || baseType == "System.DateTime")
        {
            // DateTime TTL conversion. Strict: an Unspecified value is rejected before the try, so that the exception reaches the caller as it is
            var ttlCheck = DateTimeKindCheck.ForTimeToLive(entity, property);
            if (property.IsNullable)
            {
                sb.AppendLine($"            if (typedEntity.{escapedPropertyName}.HasValue)");
                sb.AppendLine("            {");
                if (ttlCheck != null)
                {
                    sb.AppendLine($"                {ttlCheck.RequireInstant($"typedEntity.{escapedPropertyName}.Value")};");
                }
                sb.AppendLine("                try");
                sb.AppendLine("                {");
                sb.AppendLine("                    var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);");
                sb.AppendLine("                    // Validate DateTime is within valid Unix epoch range");
                sb.AppendLine($"                    if ({utcOfValue} < epoch)");
                sb.AppendLine("                    {");
                sb.AppendLine($"                        throw new ArgumentOutOfRangeException(nameof(typedEntity.{escapedPropertyName}), $\"DateTime value {{{utcOfValue}}} is before Unix epoch (1970-01-01). TTL values must be after 1970-01-01.\");");
                sb.AppendLine("                    }");
                sb.AppendLine($"                    if ({utcOfValue} > new DateTime(2038, 1, 19, 3, 14, 7, DateTimeKind.Utc))");
                sb.AppendLine("                    {");
                sb.AppendLine($"                        throw new ArgumentOutOfRangeException(nameof(typedEntity.{escapedPropertyName}), $\"DateTime value {{{utcOfValue}}} exceeds maximum Unix timestamp (2038-01-19). Consider using DateTimeOffset for dates beyond 2038.\");");
                sb.AppendLine("                    }");
                sb.AppendLine($"                    var seconds = {ScalarConversionEmitter.TtlDateTimeSeconds(utcOfValue)};");
                sb.AppendLine($"                    item[\"{attributeName}\"] = {attributeValueOfSeconds};");
                sb.AppendLine("                }");
                sb.AppendLine("                catch (Exception ex)");
                sb.AppendLine("                {");
                EmitSanitizedCatch(sb, property, "                    ");
                sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
                sb.AppendLine($"                        typeof({entity.ClassName}),");
                sb.AppendLine($"                        \"{propertyName}\",");
                sb.AppendLine($"                        new AttributeValue {{ S = {errorTextOfValue} }},");
                sb.AppendLine($"                        typeof({GetTypeForMetadata(propertyType)}),");
                sb.AppendLine("                        ex)");
                // The text of a sensitive TTL value is its value: it stays out of the context
                if (!HidesValue(property))
                {
                    sb.AppendLine($"                        .WithContext(\"TtlValue\", {errorTextOfValue})");
                }
                sb.AppendLine($"                        .WithContext(\"Operation\", \"TtlConversion\");");
                sb.AppendLine("                }");
                sb.AppendLine("            }");
            }
            else
            {
                if (ttlCheck != null)
                {
                    sb.AppendLine($"            {ttlCheck.RequireInstant($"typedEntity.{escapedPropertyName}")};");
                }
                sb.AppendLine("            try");
                sb.AppendLine("            {");
                sb.AppendLine("                var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);");
                sb.AppendLine($"                var dateTimeUtc = {utcOfNonNullable};");
                sb.AppendLine("                // Validate DateTime is within valid Unix epoch range");
                sb.AppendLine("                if (dateTimeUtc < epoch)");
                sb.AppendLine("                {");
                sb.AppendLine($"                    throw new ArgumentOutOfRangeException(nameof(typedEntity.{escapedPropertyName}), $\"DateTime value {{dateTimeUtc}} is before Unix epoch (1970-01-01). TTL values must be after 1970-01-01.\");");
                sb.AppendLine("                }");
                sb.AppendLine("                if (dateTimeUtc > new DateTime(2038, 1, 19, 3, 14, 7, DateTimeKind.Utc))");
                sb.AppendLine("                {");
                sb.AppendLine($"                    throw new ArgumentOutOfRangeException(nameof(typedEntity.{escapedPropertyName}), $\"DateTime value {{dateTimeUtc}} exceeds maximum Unix timestamp (2038-01-19). Consider using DateTimeOffset for dates beyond 2038.\");");
                sb.AppendLine("                }");
                sb.AppendLine($"                var seconds = {ScalarConversionEmitter.TtlDateTimeSeconds("dateTimeUtc")};");
                sb.AppendLine($"                item[\"{attributeName}\"] = {attributeValueOfSeconds};");
                sb.AppendLine("            }");
                sb.AppendLine("            catch (Exception ex)");
                sb.AppendLine("            {");
                EmitSanitizedCatch(sb, property, "                ");
                sb.AppendLine($"                throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
                sb.AppendLine($"                    typeof({entity.ClassName}),");
                sb.AppendLine($"                    \"{propertyName}\",");
                sb.AppendLine($"                    new AttributeValue {{ S = {errorTextOfNonNullable} }},");
                sb.AppendLine($"                    typeof({GetTypeForMetadata(propertyType)}),");
                sb.AppendLine("                    ex)");
                // The text of a sensitive TTL value is its value: it stays out of the context
                if (!HidesValue(property))
                {
                    sb.AppendLine($"                    .WithContext(\"TtlValue\", {errorTextOfNonNullable})");
                }
                sb.AppendLine($"                    .WithContext(\"Operation\", \"TtlConversion\");");
                sb.AppendLine("            }");
            }
        }
        else if (baseType == "DateTimeOffset" || baseType == "System.DateTimeOffset")
        {
            // DateTimeOffset TTL conversion
            if (property.IsNullable)
            {
                sb.AppendLine($"            if (typedEntity.{escapedPropertyName}.HasValue)");
                sb.AppendLine("            {");
                sb.AppendLine("                try");
                sb.AppendLine("                {");
                sb.AppendLine("                    // Validate DateTimeOffset is within valid Unix epoch range");
                sb.AppendLine($"                    if (typedEntity.{escapedPropertyName}.Value < DateTimeOffset.UnixEpoch)");
                sb.AppendLine("                    {");
                sb.AppendLine($"                        throw new ArgumentOutOfRangeException(nameof(typedEntity.{escapedPropertyName}), $\"DateTimeOffset value {{typedEntity.{escapedPropertyName}.Value}} is before Unix epoch (1970-01-01). TTL values must be after 1970-01-01.\");");
                sb.AppendLine("                    }");
                sb.AppendLine($"                    var seconds = {ScalarConversionEmitter.TtlDateTimeOffsetSeconds($"typedEntity.{escapedPropertyName}.Value")};");
                sb.AppendLine($"                    item[\"{attributeName}\"] = {attributeValueOfSeconds};");
                sb.AppendLine("                }");
                sb.AppendLine("                catch (Exception ex)");
                sb.AppendLine("                {");
                EmitSanitizedCatch(sb, property, "                    ");
                sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
                sb.AppendLine($"                        typeof({entity.ClassName}),");
                sb.AppendLine($"                        \"{propertyName}\",");
                sb.AppendLine($"                        new AttributeValue {{ S = {errorTextOfValue} }},");
                sb.AppendLine($"                        typeof({GetTypeForMetadata(propertyType)}),");
                sb.AppendLine("                        ex)");
                // The text of a sensitive TTL value is its value: it stays out of the context
                if (!HidesValue(property))
                {
                    sb.AppendLine($"                        .WithContext(\"TtlValue\", {errorTextOfValue})");
                }
                sb.AppendLine($"                        .WithContext(\"Operation\", \"TtlConversion\");");
                sb.AppendLine("                }");
                sb.AppendLine("            }");
            }
            else
            {
                sb.AppendLine("            try");
                sb.AppendLine("            {");
                sb.AppendLine("                // Validate DateTimeOffset is within valid Unix epoch range");
                sb.AppendLine($"                if (typedEntity.{escapedPropertyName} < DateTimeOffset.UnixEpoch)");
                sb.AppendLine("                {");
                sb.AppendLine($"                    throw new ArgumentOutOfRangeException(nameof(typedEntity.{escapedPropertyName}), $\"DateTimeOffset value {{typedEntity.{escapedPropertyName}}} is before Unix epoch (1970-01-01). TTL values must be after 1970-01-01.\");");
                sb.AppendLine("                }");
                sb.AppendLine($"                var seconds = {ScalarConversionEmitter.TtlDateTimeOffsetSeconds($"typedEntity.{escapedPropertyName}")};");
                sb.AppendLine($"                item[\"{attributeName}\"] = {attributeValueOfSeconds};");
                sb.AppendLine("            }");
                sb.AppendLine("            catch (Exception ex)");
                sb.AppendLine("            {");
                EmitSanitizedCatch(sb, property, "                ");
                sb.AppendLine($"                throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
                sb.AppendLine($"                    typeof({entity.ClassName}),");
                sb.AppendLine($"                    \"{propertyName}\",");
                sb.AppendLine($"                    new AttributeValue {{ S = {errorTextOfNonNullable} }},");
                sb.AppendLine($"                    typeof({GetTypeForMetadata(propertyType)}),");
                sb.AppendLine("                    ex)");
                // The text of a sensitive TTL value is its value: it stays out of the context
                if (!HidesValue(property))
                {
                    sb.AppendLine($"                    .WithContext(\"TtlValue\", {errorTextOfNonNullable})");
                }
                sb.AppendLine($"                    .WithContext(\"Operation\", \"TtlConversion\");");
                sb.AppendLine("            }");
            }
        }
    }

    private static void GenerateJsonBlobPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var baseType = GetBaseType(property.PropertyType);

        sb.AppendLine($"            // Serialize JSON blob property {propertyName}");

        if (property.IsNullable)
        {
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null)");
            sb.AppendLine("            {");
            // Generate null check for JSON serializer
            sb.AppendLine("                if (options?.JsonSerializer == null)");
            sb.AppendLine("                {");
            sb.AppendLine($"                    throw new InvalidOperationException(");
            sb.AppendLine($"                        \"Property '{propertyName}' has [JsonBlob] attribute but no JSON serializer is configured. \" +");
            sb.AppendLine($"                        \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
            sb.AppendLine("                }");
            sb.AppendLine();
            // Generate logging for JSON blob operation
            sb.Append(LoggingCodeGenerator.GenerateJsonBlobLogging(propertyName, baseType, "RuntimeConfigured", "Serialization"));
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    var json = options.JsonSerializer.Serialize(typedEntity.{escapedPropertyName});");
            sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ S = json }};");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            EmitSanitizedCatch(sb, property, "                    ");
            
            // Generate error logging for JSON serialization
            sb.Append(LoggingCodeGenerator.GenerateJsonSerializationErrorLogging(propertyName, baseType, "RuntimeConfigured", "ex"));
            
            sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
            sb.AppendLine($"                        typeof({entity.ClassName}),");
            sb.AppendLine($"                        \"{propertyName}\",");
            sb.AppendLine($"                        new AttributeValue {{ S = \"<json serialization failed>\" }},");
            sb.AppendLine($"                        typeof({GetTypeForMetadata(property.PropertyType)}),");
            sb.AppendLine("                        ex)");
            sb.AppendLine($"                        .WithContext(\"SerializerType\", \"RuntimeConfigured\")");
            sb.AppendLine($"                        .WithContext(\"PropertyType\", \"{baseType}\")");
            sb.AppendLine($"                        .WithContext(\"Operation\", \"JsonSerialization\");");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
        else
        {
            // Generate null check for JSON serializer
            sb.AppendLine("            if (options?.JsonSerializer == null)");
            sb.AppendLine("            {");
            sb.AppendLine($"                throw new InvalidOperationException(");
            sb.AppendLine($"                    \"Property '{propertyName}' has [JsonBlob] attribute but no JSON serializer is configured. \" +");
            sb.AppendLine($"                    \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            try");
            sb.AppendLine("            {");
            sb.AppendLine($"                var json = options.JsonSerializer.Serialize(typedEntity.{escapedPropertyName});");
            sb.AppendLine($"                item[\"{attributeName}\"] = new AttributeValue {{ S = json }};");
            sb.AppendLine("            }");
            sb.AppendLine("            catch (Exception ex)");
            sb.AppendLine("            {");
            EmitSanitizedCatch(sb, property, "                ");
            
            // Generate error logging for JSON serialization
            sb.Append(LoggingCodeGenerator.GenerateJsonSerializationErrorLogging(propertyName, baseType, "RuntimeConfigured", "ex"));
            
            sb.AppendLine($"                throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
            sb.AppendLine($"                    typeof({entity.ClassName}),");
            sb.AppendLine($"                    \"{propertyName}\",");
            sb.AppendLine($"                    new AttributeValue {{ S = \"<json serialization failed>\" }},");
            sb.AppendLine($"                    typeof({GetTypeForMetadata(property.PropertyType)}),");
            sb.AppendLine("                    ex)");
            sb.AppendLine($"                    .WithContext(\"SerializerType\", \"RuntimeConfigured\")");
            sb.AppendLine($"                    .WithContext(\"PropertyType\", \"{baseType}\")");
            sb.AppendLine($"                    .WithContext(\"Operation\", \"JsonSerialization\");");
            sb.AppendLine("            }");
        }
    }

    private static void GenerateJsonBlobPropertyFromAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var propertyType = property.PropertyType;
        var baseType = GetBaseType(propertyType);

        sb.AppendLine($"            // Deserialize JSON blob property {propertyName}");
        sb.AppendLine($"            if (item.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}Value))");
        sb.AppendLine("            {");
        // Generate null check for JSON serializer
        sb.AppendLine("                if (options?.JsonSerializer == null)");
        sb.AppendLine("                {");
        sb.AppendLine($"                    throw new InvalidOperationException(");
        sb.AppendLine($"                        \"Property '{propertyName}' has [JsonBlob] attribute but no JSON serializer is configured. \" +");
        sb.AppendLine($"                        \"Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.\");");
        sb.AppendLine("                }");
        sb.AppendLine();
        sb.AppendLine("                try");
        sb.AppendLine("                {");
        sb.AppendLine($"                    if ({propertyName.ToLowerInvariant()}Value.S != null)");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        entity.{escapedPropertyName} = options.JsonSerializer.Deserialize<{baseType}>({propertyName.ToLowerInvariant()}Value.S);");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("                catch (Exception ex)");
        sb.AppendLine("                {");
        EmitSanitizedCatch(sb, property, "                    ");
        
        // Generate error logging for JSON deserialization
        sb.Append(LoggingCodeGenerator.GenerateJsonSerializationErrorLogging(propertyName, baseType, "RuntimeConfigured", "ex"));
        
        sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"                        typeof({entity.ClassName}),");
        sb.AppendLine($"                        \"{propertyName}\",");
        sb.AppendLine($"                        {propertyName.ToLowerInvariant()}Value,");
        sb.AppendLine($"                        typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine("                        ex)");
        sb.AppendLine($"                        .WithContext(\"SerializerType\", \"RuntimeConfigured\")");
        sb.AppendLine($"                        .WithContext(\"PropertyType\", \"{baseType}\")");
        sb.AppendLine($"                        .WithContext(\"Operation\", \"JsonDeserialization\");");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    private static void GenerateMapPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var propertyType = property.PropertyType;

        sb.AppendLine($"            // Convert Map property {propertyName} to DynamoDB Map (M)");
        sb.AppendLine($"            // Note: Custom types use nested ToDynamoDb calls (NO REFLECTION) for AOT compatibility");

        var mapKind = PropertyMappingEmitter.ResolveMapValueKind(property);
        if (mapKind == MapValueKind.String)
        {
            // Dictionary<string, string> - simple string map
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null && typedEntity.{escapedPropertyName}.Count > 0)");
            sb.AppendLine("            {");
            // Generate logging for Map conversion
            sb.Append(LoggingCodeGenerator.GenerateMapConversionLogging(propertyName, $"typedEntity.{escapedPropertyName}.Count", "ToDynamoDb"));
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    var {propertyName.ToLowerInvariant()}Map = new Dictionary<string, AttributeValue>();");
            sb.AppendLine($"                    foreach (var kvp in typedEntity.{escapedPropertyName})");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        {propertyName.ToLowerInvariant()}Map[kvp.Key] = {ScalarConversionEmitter.DictionaryStringValueWrite("kvp.Value")};");
            sb.AppendLine("                    }");
            sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ M = {propertyName.ToLowerInvariant()}Map }};");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            EmitSanitizedCatch(sb, property, "                    ");
            
            // Generate error logging for Map conversion
            sb.Append(LoggingCodeGenerator.GenerateConversionErrorLogging(propertyName, "Dictionary<string, string>", "DynamoDB Map", "ex"));
            
            sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
            sb.AppendLine($"                        typeof({entity.ClassName}),");
            sb.AppendLine($"                        \"{propertyName}\",");
            sb.AppendLine($"                        new AttributeValue {{ M = new Dictionary<string, AttributeValue>() }},");
            sb.AppendLine($"                        typeof({GetTypeForMetadata(propertyType)}),");
            sb.AppendLine("                        ex)");
            sb.AppendLine($"                        .WithContext(\"MapType\", \"Dictionary<string, string>\")");
            sb.AppendLine($"                        .WithContext(\"Operation\", \"ToDynamoDb\");");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
        // Dictionary<string, object>
        else if (mapKind == MapValueKind.Object)
        {
            // Dictionary<string, object> - convert object to AttributeValue
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null && typedEntity.{escapedPropertyName}.Count > 0)");
            sb.AppendLine("            {");
            // Generate logging for Map conversion
            sb.Append(LoggingCodeGenerator.GenerateMapConversionLogging(propertyName, $"typedEntity.{escapedPropertyName}.Count", "ToDynamoDb"));
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    var {propertyName.ToLowerInvariant()}Map = new Dictionary<string, AttributeValue>();");
            sb.AppendLine($"                    foreach (var kvp in typedEntity.{escapedPropertyName})");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        if (kvp.Value is AttributeValue av)");
            sb.AppendLine($"                            {propertyName.ToLowerInvariant()}Map[kvp.Key] = av;");
            sb.AppendLine($"                        else");
            sb.AppendLine($"                            {propertyName.ToLowerInvariant()}Map[kvp.Key] = {ScalarConversionEmitter.DictionaryObjectValueWrite("kvp.Value")};");
            sb.AppendLine("                    }");
            sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ M = {propertyName.ToLowerInvariant()}Map }};");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            EmitSanitizedCatch(sb, property, "                    ");
            
            // Generate error logging for Map conversion
            sb.Append(LoggingCodeGenerator.GenerateConversionErrorLogging(propertyName, "Dictionary<string, object>", "DynamoDB Map", "ex"));
            
            sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
            sb.AppendLine($"                        typeof({entity.ClassName}),");
            sb.AppendLine($"                        \"{propertyName}\",");
            sb.AppendLine($"                        new AttributeValue {{ M = new Dictionary<string, AttributeValue>() }},");
            sb.AppendLine($"                        typeof({GetTypeForMetadata(propertyType)}),");
            sb.AppendLine("                        ex)");
            sb.AppendLine($"                        .WithContext(\"MapType\", \"Dictionary<string, object>\")");
            sb.AppendLine($"                        .WithContext(\"Operation\", \"ToDynamoDb\");");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
        // Dictionary<string, AttributeValue>
        else if (mapKind == MapValueKind.AttributeValue)
        {
            // Dictionary<string, AttributeValue> - direct map
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null && typedEntity.{escapedPropertyName}.Count > 0)");
            sb.AppendLine("            {");
            // Generate logging for Map conversion
            sb.Append(LoggingCodeGenerator.GenerateMapConversionLogging(propertyName, $"typedEntity.{escapedPropertyName}.Count", "ToDynamoDb"));
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ M = typedEntity.{escapedPropertyName} }};");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            EmitSanitizedCatch(sb, property, "                    ");
            
            // Generate error logging for Map conversion
            sb.Append(LoggingCodeGenerator.GenerateConversionErrorLogging(propertyName, "Dictionary<string, AttributeValue>", "DynamoDB Map", "ex"));
            
            sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
            sb.AppendLine($"                        typeof({entity.ClassName}),");
            sb.AppendLine($"                        \"{propertyName}\",");
            sb.AppendLine($"                        new AttributeValue {{ M = new Dictionary<string, AttributeValue>() }},");
            sb.AppendLine($"                        typeof({GetTypeForMetadata(propertyType)}),");
            sb.AppendLine("                        ex)");
            sb.AppendLine($"                        .WithContext(\"MapType\", \"Dictionary<string, AttributeValue>\")");
            sb.AppendLine($"                        .WithContext(\"Operation\", \"ToDynamoDb\");");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
        // Dictionary<string, T> of a scalar: each value is written like a property of that type (issue #248)
        else if (mapKind == MapValueKind.Scalar)
        {
            var valueType = property.ComplexType!.MapValueType!;
            var mapVar = $"{propertyName.ToLowerInvariant()}Map";
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null && typedEntity.{escapedPropertyName}.Count > 0)");
            sb.AppendLine("            {");
            sb.Append(LoggingCodeGenerator.GenerateMapConversionLogging(propertyName, $"typedEntity.{escapedPropertyName}.Count", "ToDynamoDb"));
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    var {mapVar} = new Dictionary<string, AttributeValue>();");
            sb.AppendLine($"                    foreach (var kvp in typedEntity.{escapedPropertyName})");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        {mapVar}[kvp.Key] = {ScalarConversionEmitter.MapValueWrite(valueType, property.ComplexType.MapValueIsEnum, "kvp.Value", property.DateTimeKind, property.Format, ScalarConversionEmitter.IsDateTime(valueType) ? DateTimeKindCheck.ForProperty(entity, property) : null)};");
            sb.AppendLine("                    }");
            sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ M = {mapVar} }};");
            sb.AppendLine("                }");
            EmitKindCheckRethrow(sb, ScalarConversionEmitter.IsDateTime(valueType) && DateTimeKindCheck.ForProperty(entity, property) != null, "                ");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            EmitSanitizedCatch(sb, property, "                    ");
            sb.Append(LoggingCodeGenerator.GenerateConversionErrorLogging(propertyName, $"Dictionary<string, {valueType}>", "DynamoDB Map", "ex"));
            sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
            sb.AppendLine($"                        typeof({entity.ClassName}),");
            sb.AppendLine($"                        \"{propertyName}\",");
            sb.AppendLine($"                        new AttributeValue {{ M = new Dictionary<string, AttributeValue>() }},");
            sb.AppendLine($"                        typeof({GetTypeForMetadata(propertyType)}),");
            sb.AppendLine("                        ex)");
            sb.AppendLine($"                        .WithContext(\"MapType\", \"Dictionary<string, {valueType}>\")");
            sb.AppendLine($"                        .WithContext(\"Operation\", \"ToDynamoDb\");");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
        else
        {
            // Custom object with [DynamoDbMap] - use nested ToDynamoDb call
            // The nested type must also be marked with [DynamoDbEntity] to have its own mapping generated
            var simpleTypeName = GetSimpleTypeName(propertyType);
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null)");
            sb.AppendLine("            {");
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    // Convert nested entity to map using its generated ToDynamoDb method");
            sb.AppendLine($"                    var {propertyName.ToLowerInvariant()}Map = {simpleTypeName}.ToDynamoDb(typedEntity.{escapedPropertyName});");
            sb.AppendLine($"                    if ({propertyName.ToLowerInvariant()}Map != null && {propertyName.ToLowerInvariant()}Map.Count > 0)");
            sb.AppendLine("                    {");
            // Generate logging for Map conversion (custom object)
            sb.Append(LoggingCodeGenerator.GenerateMapConversionLogging(propertyName, $"{propertyName.ToLowerInvariant()}Map.Count", "ToDynamoDb"));
            sb.AppendLine($"                        item[\"{attributeName}\"] = new AttributeValue {{ M = {propertyName.ToLowerInvariant()}Map }};");
            sb.AppendLine("                    }");
            sb.AppendLine("                }");
            EmitKindCheckRethrow(sb, property.NestedHasStrictDateTime && !PropertyMappingEmitter.HidesValue(property), "                ");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            EmitSanitizedCatch(sb, property, "                    ");
            
            // Generate error logging for Map conversion
            sb.Append(LoggingCodeGenerator.GenerateConversionErrorLogging(propertyName, propertyType, "DynamoDB Map", "ex"));
            
            sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
            sb.AppendLine($"                        typeof({entity.ClassName}),");
            sb.AppendLine($"                        \"{propertyName}\",");
            sb.AppendLine($"                        new AttributeValue {{ M = new Dictionary<string, AttributeValue>() }},");
            sb.AppendLine($"                        typeof({GetTypeForMetadata(propertyType)}),");
            sb.AppendLine("                        ex)");
            sb.AppendLine($"                        .WithContext(\"MapType\", \"CustomObject\")");
            sb.AppendLine($"                        .WithContext(\"NestedType\", \"{propertyType}\")");
            sb.AppendLine($"                        .WithContext(\"Operation\", \"ToDynamoDb\");");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
    }

    /// <summary>
    /// Generates code for serializing a List&lt;T&gt; property with [DynamoDbMap] attribute.
    /// Each element in the list is serialized as a DynamoDB Map using the element type's ToDynamoDb method.
    /// </summary>
    private static void GenerateListOfMapsPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var elementType = property.ComplexType?.ElementType ?? GetCollectionElementType(property.PropertyType);
        var simpleElementType = GetSimpleTypeName(elementType);

        sb.AppendLine($"            // Convert List<{simpleElementType}> with [DynamoDbMap] to DynamoDB List of Maps");
        var source = EmitCollectionSource(sb, property, escapedPropertyName);
        sb.AppendLine($"            if ({source.Expression} != null && {source.Count} > 0)");
        sb.AppendLine("            {");
        sb.AppendLine("                try");
        sb.AppendLine("                {");
        sb.AppendLine($"                    var {propertyName.ToLowerInvariant()}List = new List<AttributeValue>();");
        sb.AppendLine($"                    foreach (var element in {source.Expression})");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        var elementMap = {simpleElementType}.ToDynamoDb(element);");
        sb.AppendLine($"                        {propertyName.ToLowerInvariant()}List.Add(new AttributeValue {{ M = elementMap }});");
        sb.AppendLine("                    }");
        sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ L = {propertyName.ToLowerInvariant()}List }};");
        sb.AppendLine("                }");
        EmitKindCheckRethrow(sb, property.NestedHasStrictDateTime && !PropertyMappingEmitter.HidesValue(property), "                ");
        sb.AppendLine("                catch (Exception ex)");
        sb.AppendLine("                {");
        EmitSanitizedCatch(sb, property, "                    ");
        sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"                        typeof({entity.ClassName}),");
        sb.AppendLine($"                        \"{propertyName}\",");
        sb.AppendLine($"                        new AttributeValue {{ L = new List<AttributeValue>() }},");
        sb.AppendLine($"                        typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine("                        ex)");
        sb.AppendLine($"                        .WithContext(\"CollectionType\", \"ListOfMaps\")");
        sb.AppendLine($"                        .WithContext(\"ElementType\", \"{elementType}\")");
        sb.AppendLine($"                        .WithContext(\"Operation\", \"ToDynamoDb\");");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    private static void GenerateCollectionPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var collectionElementType = GetCollectionElementType(property.PropertyType);
        var source = EmitCollectionSource(sb, property, escapedPropertyName);
        sb.AppendLine($"            if ({source.Expression} != null && {source.Count} > 0)");
        sb.AppendLine("            {");
        sb.AppendLine("                try");
        sb.AppendLine("                {");

        // Check if this is a Set type (HashSet)
        var isSet = CollectionTypeText.IsSet(property.PropertyType);

        if (isSet)
        {
            // Generate Set-specific code (SS, NS, or BS)
            GenerateSetPropertyToAttributeValue(sb, property, entity, attributeName, propertyName, collectionElementType);
        }
        else
        {
            // Generate List-specific code (L)
            GenerateListPropertyToAttributeValue(sb, property, entity, source, attributeName, propertyName, collectionElementType);
        }

        sb.AppendLine("                }");
        // Strict: the exception of the kind check names the element and must reach the caller as it is, not wrapped as a conversion failure
        EmitKindCheckRethrow(sb, !isSet && ScalarConversionEmitter.IsDateTime(GetBaseType(collectionElementType)) && DateTimeKindCheck.ForProperty(entity, property) != null, "                ");
        sb.AppendLine("                catch (Exception ex)");
        sb.AppendLine("                {");
        EmitSanitizedCatch(sb, property, "                    ");
        
        // Generate error logging for collection conversion
        var collectionType = isSet ? "Set" : "List";
        sb.Append(LoggingCodeGenerator.GenerateConversionErrorLogging(propertyName, property.PropertyType, $"DynamoDB {collectionType}", "ex"));
        
        sb.AppendLine($"                    throw DynamoDbMappingException.{ConversionFailedFactory(property)}(");
        sb.AppendLine($"                        typeof({entity.ClassName}),");
        sb.AppendLine($"                        \"{propertyName}\",");
        sb.AppendLine($"                        new AttributeValue {{ L = new List<AttributeValue>() }},");
        sb.AppendLine($"                        typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine("                        ex)");
        sb.AppendLine($"                        .WithContext(\"CollectionType\", \"{collectionType}\")");
        sb.AppendLine($"                        .WithContext(\"ElementType\", \"{collectionElementType}\")");
        sb.AppendLine($"                        .WithContext(\"Operation\", \"ToDynamoDb\");");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    private static void GenerateSetPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity, string attributeName, string propertyName, string collectionElementType)
    {
        var baseElementType = GetBaseType(collectionElementType);
        var escapedPropertyName = EscapePropertyName(propertyName);

        if (baseElementType == "string" || baseElementType == "System.String")
        {
            // String Set (SS)
            // Generate logging for Set conversion
            sb.Append(LoggingCodeGenerator.GenerateSetConversionLogging(propertyName, "String Set", CollectionCount($"typedEntity.{escapedPropertyName}", property.PropertyType), "ToDynamoDb"));
            sb.AppendLine($"                item[\"{attributeName}\"] = new AttributeValue {{ SS = typedEntity.{escapedPropertyName}.ToList() }};");
        }
        else if (IsNumericType(baseElementType))
        {
            // Number Set (NS)
            // Generate logging for Set conversion
            sb.Append(LoggingCodeGenerator.GenerateSetConversionLogging(propertyName, "Number Set", CollectionCount($"typedEntity.{escapedPropertyName}", property.PropertyType), "ToDynamoDb"));
            sb.AppendLine($"                item[\"{attributeName}\"] = new AttributeValue");
            sb.AppendLine("                {");
            sb.AppendLine($"                    NS = typedEntity.{escapedPropertyName}.Select({ScalarConversionEmitter.NumberSetWriteElement()}).ToList()");
            sb.AppendLine("                };");
        }
        else if (baseElementType == "byte[]" || baseElementType == "System.Byte[]")
        {
            // Binary Set (BS)
            // Generate logging for Set conversion
            sb.Append(LoggingCodeGenerator.GenerateSetConversionLogging(propertyName, "Binary Set", CollectionCount($"typedEntity.{escapedPropertyName}", property.PropertyType), "ToDynamoDb"));
            sb.AppendLine($"                item[\"{attributeName}\"] = new AttributeValue");
            sb.AppendLine("                {");
            sb.AppendLine($"                    BS = typedEntity.{escapedPropertyName}.Select({ScalarConversionEmitter.BinarySetWriteElement()}).ToList()");
            sb.AppendLine("                };");
        }
        else
        {
            // Unsupported Set element type - this should be caught by validation
            sb.AppendLine($"                throw new NotSupportedException($\"HashSet<{baseElementType}> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>\");");
        }
    }

    /// <summary>
    /// Where the elements of a list property are read from when the list is written: the property, or a snapshot of it.
    /// </summary>
    /// <remarks>
    /// <c>Expression</c> holds the list (it may be null), <c>Count</c> is the expression for its number of elements.
    /// </remarks>
    private readonly struct CollectionSource
    {
        public CollectionSource(string expression, string count)
        {
            Expression = expression;
            Count = count;
        }

        public string Expression { get; }

        public string Count { get; }
    }

    /// <summary>
    /// The source of the elements of a list or set property. An <c>IEnumerable&lt;T&gt;</c> property can hold a sequence
    /// that can be enumerated once (a stream, a data reader), and it has no <c>Count</c>: counting it for the emptiness
    /// check would use up the sequence before the write. It is copied into a list once, and that list is used for the
    /// check, the log entry and the conversion. Every other collection type has a <c>Count</c> and is read in place.
    /// </summary>
    private static CollectionSource EmitCollectionSource(StringBuilder sb, PropertyModel property, string escapedPropertyName)
    {
        var expression = $"typedEntity.{escapedPropertyName}";
        if (!CollectionTypeText.NeedsCountMethod(property.PropertyType))
        {
            return new CollectionSource(expression, CollectionCount(expression, property.PropertyType));
        }
        var snapshot = $"{property.PropertyName.ToLowerInvariant()}Snapshot";
        sb.AppendLine($"            var {snapshot} = {expression}?.ToList();");
        return new CollectionSource(snapshot, $"{snapshot}.Count");
    }

    /// <summary>
    /// For a <c>Strict</c> property whose elements or values are checked, emits a rethrow of the exception of the check ahead of
    /// the generic catch of the write. The check throws inside that <c>try</c>, and the generic catch would wrap its exception as a
    /// conversion failure and lose the element or key it names. The filter names the exception of the check only (its
    /// <c>Operation</c> context): any other failure keeps the wrapping and the sanitizing of the generic catch. The message of the
    /// check holds no value, and it holds no key when the property that is checked is <c>[Sensitive]</c> or <c>[Encrypted]</c>.
    /// A property that holds a nested type must not call this when it is hidden itself: the nested type decides about its own
    /// property and cannot know that its parent is hidden, so the sanitized catch of the parent handles that failure.
    /// Emits nothing for any other property.
    /// </summary>
    private static void EmitKindCheckRethrow(StringBuilder sb, bool emit, string indentation)
    {
        if (!emit)
        {
            return;
        }
        sb.AppendLine($"{indentation}catch (DynamoDbMappingException kindEx) when (kindEx.Context.TryGetValue(\"Operation\", out var kindOperation) && Equals(kindOperation, \"DateTimeKindCheck\"))");
        sb.AppendLine($"{indentation}{{");
        sb.AppendLine($"{indentation}    throw;");
        sb.AppendLine($"{indentation}}}");
    }
    private static void GenerateListPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity, CollectionSource source, string attributeName, string propertyName, string collectionElementType)
    {
        var baseElementType = GetBaseType(collectionElementType);

        // Add comment for collection conversion
        sb.AppendLine($"                // Convert collection {propertyName} to native DynamoDB type");
        sb.AppendLine($"                // Convert {property.PropertyType} to DynamoDB List (L)");
        
        // Generate logging for List conversion
        sb.Append(LoggingCodeGenerator.GenerateListConversionLogging(propertyName, source.Count, "ToDynamoDb"));
        
        // Use List (L) for all List types
        sb.AppendLine($"                item[\"{attributeName}\"] = new AttributeValue");
        sb.AppendLine("                {");
        
        // Generate the appropriate conversion based on element type
        var elementCheck = ScalarConversionEmitter.IsDateTime(baseElementType) ? DateTimeKindCheck.ForProperty(entity, property) : null;
        var conversionExpression = ScalarConversionEmitter.AttributeValueWriteElement(baseElementType, property.ComplexType?.ElementIsEnum == true, property.DateTimeKind, property.Format, elementCheck);
        // Strict: the element lambda has its index, so that the message names the element
        var elementParameter = elementCheck != null ? "(x, i)" : "x";
        sb.AppendLine($"                    L = {source.Expression}.Select({elementParameter} => {conversionExpression}).ToList()");
        sb.AppendLine("                };");
    }
    
    /// <summary>
    /// Generates code for serializing a property with format string application.
    /// Supports decimal, double, float, int, and IFormattable types. A DateTime property is not formatted here:
    /// its Kind and format string are applied by ScalarConversionEmitter.DateTimeAttributeValueWrite.
    /// Uses CultureInfo.InvariantCulture for all formatting.
    /// </summary>
    private static void GenerateFormattedPropertySerialization(StringBuilder sb, PropertyModel property, string valueExpression, string attributeName)
    {
        var baseType = GetBaseType(property.PropertyType);
        var format = property.Format!;
        var propertyName = property.PropertyName;

        // Generate logging for format string application
        sb.Append(LoggingCodeGenerator.GenerateFormatStringApplicationLogging(propertyName, format, baseType));
        sb.AppendLine();

        sb.AppendLine("                try");
        sb.AppendLine("                {");

        // Handle numeric types
        if (baseType is "int" or "System.Int32" or "long" or "System.Int64" or 
                 "double" or "System.Double" or "float" or "System.Single" or 
                 "decimal" or "System.Decimal" or
                 "ulong" or "System.UInt64" or "uint" or "System.UInt32" or
                 "ushort" or "System.UInt16" or "byte" or "System.Byte" or
                 "sbyte" or "System.SByte" or "short" or "System.Int16")
        {
            sb.AppendLine($"                    var formatted = {ScalarConversionEmitter.NumberFormattedText(valueExpression, format)};");
        }
        // Handle DateTimeOffset
        else if (baseType is "DateTimeOffset" or "System.DateTimeOffset")
        {
            sb.AppendLine($"                    var formatted = {ScalarConversionEmitter.DateTimeOffsetFormattedText(valueExpression, format)};");
        }
        // Handle DateOnly
        else if (baseType is "DateOnly" or "System.DateOnly")
        {
            sb.AppendLine($"                    var formatted = {ScalarConversionEmitter.DateOnlyFormattedText(valueExpression, format)};");
        }
        // Handle TimeOnly
        else if (baseType is "TimeOnly" or "System.TimeOnly")
        {
            sb.AppendLine($"                    var formatted = {ScalarConversionEmitter.TimeOnlyFormattedText(valueExpression, format)};");
        }
        // Handle IFormattable types
        else
        {
            sb.AppendLine($"                    var formatted = {ScalarConversionEmitter.FormattableText(valueExpression, format)};");
        }

        sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ S = formatted }};");
        sb.AppendLine("                }");
        sb.AppendLine("                catch (FormatException ex)");
        sb.AppendLine("                {");
        
        // Generate enhanced error message with examples
        var exampleFormats = ScalarConversionEmitter.FormattedWriteExamples(baseType);
        sb.AppendLine($"                    throw new FormatException(");
        sb.AppendLine($"                        $\"Invalid format string '{ScalarConversionEmitter.InterpolatedLiteralText(format)}' for property '{propertyName}' (DynamoDB attribute: '{attributeName}') of type '{baseType}'. \" +");
        sb.AppendLine($"                        $\"Error: {{ex.Message}}. \" +");
        sb.AppendLine($"                        $\"Common format strings for {baseType}: {exampleFormats}. \" +");
        sb.AppendLine($"                        \"Ensure the format string is valid for the property type.\",");
        sb.AppendLine($"                        ex);");
        sb.AppendLine("                }");
    }

    private static void GenerateFromDynamoDbSingleMethod(StringBuilder sb, EntityModel entity, MappingTarget target)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// High-performance conversion from DynamoDB item to entity with minimal boxing and allocations.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"item\">The DynamoDB item to map from.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger, JSON serializer, etc. If null, default behavior is used.</param>");
        sb.AppendLine("        /// <returns>A mapped entity instance.</returns>");
        sb.AppendLine("        /// <exception cref=\"ArgumentException\">Thrown when the type parameter doesn't match the entity type.</exception>");
        sb.AppendLine("        /// <exception cref=\"DynamoDbMappingException\">Thrown when mapping fails due to data conversion issues.</exception>");
        sb.AppendLine($"        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null) where TSelf : IReadOnlyEntity");
        sb.AppendLine("        {");
        
        // Generate entry logging
        sb.Append(LoggingCodeGenerator.GenerateFromDynamoDbEntryLogging(entity.ClassName, "item"));
        sb.AppendLine();
        
        sb.AppendLine($"            if (typeof(TSelf) != typeof({entity.ClassName}))");
        sb.AppendLine($"                throw new ArgumentException($\"Expected {entity.ClassName}, got {{typeof(TSelf).Name}}\");");
        sb.AppendLine();

        // Wrap entire mapping operation in try-catch
        sb.AppendLine("            try");
        sb.AppendLine("            {");

        sb.AppendLine($"                var entity = new {entity.ClassName}();");
        sb.AppendLine();

        // Generate property mappings
        foreach (var property in entity.Properties.Where(p => p.HasAttributeMapping))
        {
            PropertyMappingEmitter.EmitRead(sb, property, target);
        }

        // Generate extracted key logic
        var extractedProperties = entity.Properties.Where(p => p.IsExtracted).ToArray();
        if (extractedProperties.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("                // Extract component properties from composite keys");
            PropertyMappingEmitter.EmitExtractedKeys(sb, extractedProperties, target);
        }

        // Generate dynamic fields capture if enabled
        if (entity.EnableDynamicFields)
        {
            GenerateDynamicFieldsCapture(sb);
        }

        sb.AppendLine();
        
        // Generate exit logging
        sb.Append(LoggingCodeGenerator.GenerateFromDynamoDbExitLogging(entity.ClassName));
        sb.AppendLine();
        
        sb.AppendLine("                return (TSelf)(object)entity;");
        sb.AppendLine("            }");
        sb.AppendLine("            catch (Exception ex)");
        sb.AppendLine("            {");
        
        // Generate error logging
        sb.Append(LoggingCodeGenerator.GenerateMappingErrorLogging(entity.ClassName, "", "ex"));
        
        sb.AppendLine("                throw;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// The expression of the sort key that the related-entity log calls write: the variable <c>sortKey</c>, or a placeholder
    /// when the sort key of the entity is <c>[Sensitive]</c> or <c>[Encrypted]</c>, or when the related child declares the
    /// same sort key attribute as <c>[Sensitive]</c> or <c>[Encrypted]</c>. A related child item has the sort key attribute of
    /// the table, so the declaration on this entity and the one on the child both describe the value of <c>sortKey</c>
    /// (issues #344 and #349).
    /// </summary>
    private static string SortKeyLogExpression(EntityModel entity, RelationshipModel relationship)
    {
        var sortKey = entity.SortKeyProperty;
        if (sortKey == null)
        {
            return "sortKey";
        }
        return PropertyMappingEmitter.HidesKeyText(entity, sortKey)
            || relationship.ChildSensitiveKeyAttributeNames.Contains(sortKey.AttributeName, StringComparer.Ordinal)
            ? "\"[redacted]\""
            : "sortKey";
    }
    /// <summary>
    /// The expression of the item that <c>EntityConstructionFailed</c> carries: the first item of the group, and for an
    /// entity with a <c>[Sensitive]</c> or <c>[Encrypted]</c> property a copy in which the value of each of those
    /// attributes is replaced by a placeholder, because <c>DynamoDbMappingException.ToString()</c> writes the item as
    /// JSON (issue #344). The first item of a composite entity (<c>IsMultiItemEntity</c>) can be a related child item, whose
    /// sensitive attributes this entity does not know, so only the values of its key attributes are kept, except the ones that a
    /// related child or one of its descendants declares as sensitive (issue #349).
    /// </summary>
    private static string ItemForConstructionError(EntityModel entity)
    {
        const string first = "items.FirstOrDefault() ?? new Dictionary<string, AttributeValue>()";
        if (entity.IsMultiItemEntity)
        {
            var keyAttributes = entity.Properties
                .Where(p => p.HasAttributeMapping && (p.IsPartitionKey || p.IsSortKey) && !PropertyMappingEmitter.HidesKeyText(entity, p))
                .Select(p => p.AttributeName)
                .Distinct()
                .ToList();
            // The first item can be a related child item (or a descendant's): a key attribute that a child declares as
            // [Sensitive] or [Encrypted] is not kept either (issue #349)
            var childHidden = new HashSet<string>(entity.Relationships.SelectMany(r => r.ChildSensitiveKeyAttributeNames), StringComparer.Ordinal);
            keyAttributes.RemoveAll(childHidden.Contains);
            var kept = string.Join(", ", keyAttributes.Select(n => $"\"{n}\""));
            return $"Oproto.FluentDynamoDb.Logging.SensitiveDataRedactor.RedactAllExcept({first}, new HashSet<string> {{ {kept} }})!";
        }
        var sensitiveAttributes = entity.Properties
            .Where(p => p.HasAttributeMapping
                && ((p.IsPartitionKey || p.IsSortKey) ? PropertyMappingEmitter.HidesKeyText(entity, p) : PropertyMappingEmitter.HidesValue(p)))
            .Select(p => p.AttributeName)
            .Distinct()
            .ToList();
        if (sensitiveAttributes.Count == 0)
        {
            return first;
        }

        var names = string.Join(", ", sensitiveAttributes.Select(n => $"\"{n}\""));
        return $"Oproto.FluentDynamoDb.Logging.SensitiveDataRedactor.RedactSensitiveFields({first}, new HashSet<string> {{ {names} }})!";
    }

    private static void GenerateDynamicFieldsCapture(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("                // Capture dynamic fields (unmapped attributes)");
        sb.AppendLine("                foreach (var kvp in item)");
        sb.AppendLine("                {");
        sb.AppendLine("                    if (!_mappedAttributeNames.Contains(kvp.Key))");
        sb.AppendLine("                    {");
        sb.AppendLine("                        entity.DynamicFields.SetRaw(kvp.Key, kvp.Value);");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine();
        sb.AppendLine("                // Start tracking changes for efficient updates");
        sb.AppendLine("                entity.DynamicFields.StartTrackingChanges();");
    }

    private static void GenerateFromDynamoDbSingleAsyncMethod(StringBuilder sb, EntityModel entity, MappingTarget target)
    {
        var hasBlobStorage = entity.Properties.Any(p => p.ComplexType?.IsBlobStorage == true);
        var hasEncrypted = entity.Properties.Any(p => p.Security?.IsEncrypted == true);
        var isEncryptionOnly = hasEncrypted && !hasBlobStorage;

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// High-performance async conversion from DynamoDB item to entity with minimal boxing and allocations.");
        sb.AppendLine("        /// Handles blob reference properties by retrieving data from external storage.");
        sb.AppendLine("        /// Handles encrypted properties by decrypting data after retrieval.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"item\">The DynamoDB item to map from.</param>");
        sb.AppendLine("        /// <param name=\"blobProvider\">The blob storage provider for handling blob references.</param>");
        sb.AppendLine("        /// <param name=\"fieldEncryptor\">Optional field encryptor for handling encrypted properties.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger. If null, default behavior is used.</param>");
        sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for async operations.</param>");
        sb.AppendLine("        /// <returns>A task that resolves to a mapped entity instance.</returns>");
        sb.AppendLine("        /// <exception cref=\"ArgumentException\">Thrown when the type parameter doesn't match the entity type.</exception>");
        sb.AppendLine("        /// <exception cref=\"DynamoDbMappingException\">Thrown when mapping fails due to data conversion issues.</exception>");
        sb.AppendLine($"        public static async Task<TSelf> FromDynamoDbAsync<TSelf>(");
        sb.AppendLine("            Dictionary<string, AttributeValue> item,");
        sb.AppendLine(isEncryptionOnly
            ? "            IBlobStorageProvider? blobProvider,"
            : "            IBlobStorageProvider blobProvider,");
        sb.AppendLine("            IFieldEncryptor? fieldEncryptor = null,");
        sb.AppendLine("            FluentDynamoDbOptions? options = null,");
        sb.AppendLine("            CancellationToken cancellationToken = default) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        
        // Generate entry logging
        sb.Append(LoggingCodeGenerator.GenerateFromDynamoDbEntryLogging(entity.ClassName, "item"));
        sb.AppendLine();
        
        sb.AppendLine($"            if (typeof(TSelf) != typeof({entity.ClassName}))");
        sb.AppendLine($"                throw new ArgumentException($\"Expected {entity.ClassName}, got {{typeof(TSelf).Name}}\");");
        sb.AppendLine();

        // Only generate null guard for blobProvider when entity has blob storage properties
        if (!isEncryptionOnly)
        {
            sb.AppendLine("            if (blobProvider == null)");
            sb.AppendLine("                throw new ArgumentNullException(nameof(blobProvider), \"Blob provider is required for entities with blob reference properties\");");
            sb.AppendLine();
        }

        // Wrap entire mapping operation in try-catch
        sb.AppendLine("            try");
        sb.AppendLine("            {");

        sb.AppendLine($"                var entity = new {entity.ClassName}();");
        sb.AppendLine();

        // Generate property mappings
        foreach (var property in entity.Properties.Where(p => p.HasAttributeMapping))
        {
            PropertyMappingEmitter.EmitReadAsync(sb, property, target);
        }

        // Generate extracted key logic
        var extractedPropertiesAsync = entity.Properties.Where(p => p.IsExtracted).ToArray();
        if (extractedPropertiesAsync.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("                // Extract component properties from composite keys");
            PropertyMappingEmitter.EmitExtractedKeys(sb, extractedPropertiesAsync, target);
        }

        // Generate dynamic fields capture if enabled
        if (entity.EnableDynamicFields)
        {
            GenerateDynamicFieldsCapture(sb);
        }

        sb.AppendLine();
        
        // Generate exit logging
        sb.Append(LoggingCodeGenerator.GenerateFromDynamoDbExitLogging(entity.ClassName));
        sb.AppendLine();
        
        sb.AppendLine("                return (TSelf)(object)entity;");
        sb.AppendLine("            }");
        sb.AppendLine("            catch (Exception ex)");
        sb.AppendLine("            {");
        
        // Generate error logging
        sb.Append(LoggingCodeGenerator.GenerateMappingErrorLogging(entity.ClassName, "", "ex"));
        
        sb.AppendLine("                throw;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    private static void GenerateFromDynamoDbMultiAsyncMethod(StringBuilder sb, EntityModel entity, MappingTarget target)
    {
        var hasBlobStorage = entity.Properties.Any(p => p.ComplexType?.IsBlobStorage == true);
        var hasEncrypted = entity.Properties.Any(p => p.Security?.IsEncrypted == true);
        var isEncryptionOnly = hasEncrypted && !hasBlobStorage;

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Creates an entity instance from multiple DynamoDB items (composite entity support).");
        sb.AppendLine("        /// For single-item entities, uses the first item. For multi-item entities, combines all items.");
        sb.AppendLine("        /// Handles blob reference properties by retrieving data from external storage.");
        sb.AppendLine("        /// Handles encrypted properties by decrypting data after retrieval.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"items\">The collection of DynamoDB items to map from.</param>");
        sb.AppendLine("        /// <param name=\"blobProvider\">The blob storage provider for handling blob references.</param>");
        sb.AppendLine("        /// <param name=\"fieldEncryptor\">Optional field encryptor for handling encrypted properties.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger. If null, default behavior is used.</param>");
        sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token for async operations.</param>");
        sb.AppendLine("        /// <returns>A task that resolves to a mapped entity instance.</returns>");
        sb.AppendLine("        /// <exception cref=\"ArgumentException\">Thrown when items collection is null or empty.</exception>");
        sb.AppendLine("        /// <exception cref=\"DynamoDbMappingException\">Thrown when mapping fails due to data conversion issues.</exception>");
        sb.AppendLine($"        public static async Task<TSelf> FromDynamoDbAsync<TSelf>(");
        sb.AppendLine("            IList<Dictionary<string, AttributeValue>> items,");
        sb.AppendLine(isEncryptionOnly
            ? "            IBlobStorageProvider? blobProvider,"
            : "            IBlobStorageProvider blobProvider,");
        sb.AppendLine("            IFieldEncryptor? fieldEncryptor = null,");
        sb.AppendLine("            FluentDynamoDbOptions? options = null,");
        sb.AppendLine("            CancellationToken cancellationToken = default) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        sb.AppendLine("            if (items == null || items.Count == 0)");
        sb.AppendLine($"                throw new ArgumentException(\"Items collection cannot be null or empty\", nameof(items));");
        sb.AppendLine();

        // Only generate null guard for blobProvider when entity has blob storage properties
        if (!isEncryptionOnly)
        {
            sb.AppendLine("            if (blobProvider == null)");
            sb.AppendLine("                throw new ArgumentNullException(nameof(blobProvider), \"Blob provider is required for entities with blob reference properties\");");
            sb.AppendLine();
        }
        sb.AppendLine("            try");
        sb.AppendLine("            {");

        if (entity.IsMultiItemEntity)
        {
            GenerateMultiItemFromDynamoDbAsync(sb, entity, target);
        }
        else
        {
            sb.AppendLine("                // Single-item entity: use the first item");
            sb.AppendLine("                return await FromDynamoDbAsync<TSelf>(items[0], blobProvider, fieldEncryptor, options, cancellationToken).ConfigureAwait(false);");
        }

        sb.AppendLine("            }");
        sb.AppendLine("            catch (DynamoDbMappingException)");
        sb.AppendLine("            {");
        sb.AppendLine("                // Re-throw mapping exceptions as-is");
        sb.AppendLine("                throw;");
        sb.AppendLine("            }");
        sb.AppendLine("            catch (Exception ex)");
        sb.AppendLine("            {");
        sb.AppendLine("                throw DynamoDbMappingException.EntityConstructionFailed(");
        sb.AppendLine($"                    typeof({entity.ClassName}),");
        sb.AppendLine($"                    {ItemForConstructionError(entity)},");
        sb.AppendLine("                    ex)");
        sb.AppendLine("                    .WithContext(\"ItemCount\", items.Count)");
        sb.AppendLine("                    .WithContext(\"MappingType\", \"MultiItem\");");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// Generates a single-item FromDynamoDbAsync method for entities WITHOUT blob/encryption properties.
    /// This method delegates to the synchronous FromDynamoDb(item) method wrapped in Task.FromResult,
    /// enabling parent entities to call ChildEntity.FromDynamoDbAsync(item, ...) uniformly during
    /// async composite assembly regardless of whether the child has encryption.
    /// </summary>
    private static void GenerateFromDynamoDbSingleAsyncDelegatingMethod(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Asynchronously creates an entity instance from a single DynamoDB item.");
        sb.AppendLine("        /// For entities without blob storage or encryption, this delegates to the synchronous single-item method.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"item\">The DynamoDB item to map from.</param>");
        sb.AppendLine("        /// <param name=\"blobProvider\">Optional blob storage provider (not used for this entity).</param>");
        sb.AppendLine("        /// <param name=\"fieldEncryptor\">Optional field encryptor (not used for this entity).</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger.</param>");
        sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token (not used for synchronous delegation).</param>");
        sb.AppendLine("        /// <returns>A task that resolves to a mapped entity instance.</returns>");
        sb.AppendLine($"        public static Task<TSelf> FromDynamoDbAsync<TSelf>(");
        sb.AppendLine("            Dictionary<string, AttributeValue> item,");
        sb.AppendLine("            IBlobStorageProvider? blobProvider,");
        sb.AppendLine("            IFieldEncryptor? fieldEncryptor,");
        sb.AppendLine("            FluentDynamoDbOptions? options,");
        sb.AppendLine("            CancellationToken cancellationToken) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        sb.AppendLine("            return Task.FromResult(FromDynamoDb<TSelf>(item, options));");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// Generates a FromDynamoDbAsync multi-item method for entities WITHOUT blob/encryption properties.
    /// This method delegates to the synchronous FromDynamoDb(IList) method wrapped in Task.FromResult,
    /// satisfying the IDynamoDbEntity interface contract.
    /// </summary>
    private static void GenerateFromDynamoDbMultiAsyncDelegatingMethod(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Asynchronously creates an entity instance from multiple DynamoDB items.");
        sb.AppendLine("        /// For entities without blob storage or encryption, this delegates to the synchronous multi-item method.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"items\">The collection of DynamoDB items to map from.</param>");
        sb.AppendLine("        /// <param name=\"blobProvider\">Optional blob storage provider (not used for this entity).</param>");
        sb.AppendLine("        /// <param name=\"fieldEncryptor\">Optional field encryptor (not used for this entity).</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger.</param>");
        sb.AppendLine("        /// <param name=\"cancellationToken\">Cancellation token (not used for synchronous delegation).</param>");
        sb.AppendLine("        /// <returns>A task that resolves to a mapped entity instance.</returns>");
        sb.AppendLine($"        public static Task<TSelf> FromDynamoDbAsync<TSelf>(");
        sb.AppendLine("            IList<Dictionary<string, AttributeValue>> items,");
        sb.AppendLine("            IBlobStorageProvider? blobProvider,");
        sb.AppendLine("            IFieldEncryptor? fieldEncryptor,");
        sb.AppendLine("            FluentDynamoDbOptions? options,");
        sb.AppendLine("            CancellationToken cancellationToken) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        sb.AppendLine("            return Task.FromResult(FromDynamoDb<TSelf>(items, options));");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// Generates the full async composite assembly logic for multi-item entities.
    /// Mirrors GenerateMultiItemFromDynamoDb (sync path) but uses async deserialization throughout.
    /// </summary>
    private static void GenerateMultiItemFromDynamoDbAsync(StringBuilder sb, EntityModel entity, MappingTarget target)
    {
        sb.AppendLine("                // Multi-item entity: combine all items into a single entity");
        sb.AppendLine();
        sb.AppendLine("                // Short-circuit: if only one item, use single-item path");
        sb.AppendLine("                if (items.Count == 1)");
        sb.AppendLine("                    return await FromDynamoDbAsync<TSelf>(items[0], blobProvider, fieldEncryptor, options, cancellationToken).ConfigureAwait(false);");
        sb.AppendLine();
        sb.AppendLine($"                var entity = new {entity.ClassName}();");
        sb.AppendLine();

        // Primary entity identification (same logic as sync path)
        var nonCollectionProperties = entity.Properties.Where(p => p.HasAttributeMapping && !p.IsCollection).ToArray();
        if (nonCollectionProperties.Length > 0)
        {
            GenerateAsyncPrimaryEntityIdentification(sb, entity, nonCollectionProperties, target);
        }

        // Generate extracted key logic for multi-item async path
        var extractedPropertiesMulti = entity.Properties.Where(p => p.IsExtracted).ToArray();
        if (extractedPropertiesMulti.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("                // Extract component properties from composite keys");
            PropertyMappingEmitter.EmitExtractedKeys(sb, extractedPropertiesMulti, target);
        }

        // Populate collection properties from items (same as sync)
        var collectionProperties = entity.Properties.Where(p => p.IsCollection && p.HasAttributeMapping).ToArray();
        foreach (var collectionProperty in collectionProperties)
        {
            GenerateCollectionPropertyFromItems(sb, entity, collectionProperty);
        }

        // Populate related entity properties using async deserialization
        if (entity.Relationships.Length > 0)
        {
            GenerateRelatedEntityMappingAsync(sb, entity);
        }

        sb.AppendLine("                return (TSelf)(object)entity;");
    }

    /// <summary>
    /// Generates async primary entity identification and property deserialization.
    /// Handles encrypted properties with await, delegates non-encrypted to shared method.
    /// </summary>
    private static void GenerateAsyncPrimaryEntityIdentification(StringBuilder sb, EntityModel entity, PropertyModel[] nonCollectionProperties, MappingTarget target)
    {
        var sortKeyProperty = entity.SortKeyProperty;

        sb.AppendLine("                // Find the primary entity item based on sort key pattern");
        sb.AppendLine("                Dictionary<string, AttributeValue>? primaryItem = null;");
        sb.AppendLine();

        if (sortKeyProperty != null && entity.Relationships.Length > 0)
        {
            sb.AppendLine("                foreach (var item in items)");
            sb.AppendLine("                {");
            sb.AppendLine($"                    if (item.TryGetValue(\"{sortKeyProperty.AttributeName}\", out var sortKeyValue))");
            sb.AppendLine("                    {");
            sb.AppendLine("                        var sortKey = sortKeyValue.S ?? string.Empty;");

            // Generate regex exclusion for each related entity pattern
            var relatedPatterns = entity.Relationships
                .Select(r => r.SortKeyPattern)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToArray();

            if (relatedPatterns.Length > 0)
            {
                sb.AppendLine("                        // Check if this is the primary entity (not a related entity)");
                sb.AppendLine("                        var isPrimaryEntity = true;");
                sb.AppendLine();

                foreach (var pattern in relatedPatterns)
                {
                    sb.AppendLine($"                        // Exclude items matching related pattern: {pattern}");
                    EmitWildcardPatternMatch(sb, "                        ", "sortKey", pattern);
                    sb.AppendLine("                                isPrimaryEntity = false;");
                    sb.AppendLine("                            }");
                    sb.AppendLine("                        }");
                }

                sb.AppendLine();
                sb.AppendLine("                        if (isPrimaryEntity)");
                sb.AppendLine("                        {");
                sb.AppendLine("                            primaryItem = item;");
                sb.AppendLine("                            break; // Found primary entity");
                sb.AppendLine("                        }");
            }
            else
            {
                var sortKeyPrefix = sortKeyProperty.KeyFormat?.Prefix;
                var separator = sortKeyProperty.KeyFormat?.Separator ?? "#";
                if (!string.IsNullOrEmpty(sortKeyPrefix))
                {
                    sb.AppendLine($"                        if (sortKey.StartsWith(\"{sortKeyPrefix}{separator}\", global::System.StringComparison.Ordinal))");
                    sb.AppendLine("                        {");
                    sb.AppendLine("                            primaryItem = item;");
                    sb.AppendLine("                            break;");
                    sb.AppendLine("                        }");
                }
                else
                {
                    sb.AppendLine("                        primaryItem = item;");
                    sb.AppendLine("                        break;");
                }
            }

            sb.AppendLine("                    }");
            sb.AppendLine("                }");
        }
        else
        {
            sb.AppendLine("                // No relationships defined - use first item as primary");
            sb.AppendLine("                primaryItem = items.FirstOrDefault();");
        }

        sb.AppendLine();
        sb.AppendLine("                // Return default if no primary entity item found");
        sb.AppendLine("                if (primaryItem == null)");
        sb.AppendLine("                {");
        sb.AppendLine("                    options?.Logger?.LogDebug(Oproto.FluentDynamoDb.Logging.LogEventIds.NoPrimaryEntityFound,");
        sb.AppendLine($"                        \"No primary entity item found for {{EntityType}}. Checked {{ItemCount}} items.\",");
        sb.AppendLine($"                        \"{entity.ClassName}\", items.Count);");
        sb.AppendLine("                    return default!;");
        sb.AppendLine("                }");
        sb.AppendLine();

        // Deserialize properties from primaryItem - handle encrypted async, rest via shared
        sb.AppendLine("                // Populate non-collection properties from primary entity item");
        foreach (var property in nonCollectionProperties)
        {
            if (property.Security?.IsEncrypted == true)
            {
                GenerateEncryptedPropertyFromAttributeValueForItem(sb, property, entity, "primaryItem", "                ");
            }
            else if (property.ComplexType?.IsBlobStorage == true)
            {
                GenerateBlobStoragePropertyFromAttributeValueForItem(sb, property, entity, "primaryItem", "                ", target);
            }
            else
            {
                PropertyMappingEmitter.GeneratePropertyDeserializationShared(sb, property, target, "primaryItem", "                ");
            }
        }
        sb.AppendLine();
    }

    /// <summary>
    /// Generates async encrypted property deserialization using a configurable item variable name and indentation.
    /// </summary>
    private static void GenerateEncryptedPropertyFromAttributeValueForItem(StringBuilder sb, PropertyModel property, EntityModel entity, string itemVariableName, string indentation)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var cacheTtlSeconds = property.Security?.EncryptionConfig?.CacheTtlSeconds ?? 300;
        var keyAlias = property.Security?.EncryptionConfig?.KeyAlias;

        sb.AppendLine($"{indentation}// Decrypt {propertyName}");
        sb.AppendLine($"{indentation}if ({itemVariableName}.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}Value))");
        sb.AppendLine($"{indentation}{{");
        sb.AppendLine($"{indentation}    if (fieldEncryptor != null)");
        sb.AppendLine($"{indentation}    {{");
        sb.AppendLine($"{indentation}        try");
        sb.AppendLine($"{indentation}        {{");
        sb.AppendLine($"{indentation}            if ({propertyName.ToLowerInvariant()}Value.B != null)");
        sb.AppendLine($"{indentation}            {{");
        sb.AppendLine($"{indentation}                byte[] {propertyName}Ciphertext;");
        sb.AppendLine($"{indentation}                using (var ms = {propertyName.ToLowerInvariant()}Value.B)");
        sb.AppendLine($"{indentation}                {{");
        sb.AppendLine($"{indentation}                    {propertyName}Ciphertext = ms.ToArray();");
        sb.AppendLine($"{indentation}                }}");
        sb.AppendLine();
        sb.AppendLine($"{indentation}                var encryptionContext = new FieldEncryptionContext");
        sb.AppendLine($"{indentation}                {{");
        sb.AppendLine($"{indentation}                    ContextId = DynamoDbOperationContext.EncryptionContextId,");
        
        // Add KeyAlias if specified and non-empty/non-whitespace
        if (!string.IsNullOrWhiteSpace(keyAlias))
        {
            sb.AppendLine($"{indentation}                    CacheTtlSeconds = {cacheTtlSeconds},");
            sb.AppendLine($"{indentation}                    KeyAlias = \"{keyAlias}\"");
        }
        else
        {
            sb.AppendLine($"{indentation}                    CacheTtlSeconds = {cacheTtlSeconds}");
        }
        
        sb.AppendLine($"{indentation}                }};");
        sb.AppendLine();
        PropertyMappingEmitter.EmitDecryptCall(sb, propertyName, $"{propertyName}Plaintext", $"{propertyName}Ciphertext", "encryptionContext", "cancellationToken", $"{indentation}                ");
        sb.AppendLine();
        PropertyMappingEmitter.EmitEncryptedPlaintextRead(sb, property, $"{indentation}                ");
        sb.AppendLine($"{indentation}            }}");
        sb.AppendLine($"{indentation}        }}");
        sb.AppendLine($"{indentation}        catch (Exception ex)");
        sb.AppendLine($"{indentation}        {{");
        sb.AppendLine($"{indentation}            throw DynamoDbMappingException.PropertyConversionFailed(");
        sb.AppendLine($"{indentation}                typeof({entity.ClassName}),");
        sb.AppendLine($"{indentation}                \"{propertyName}\",");
        sb.AppendLine($"{indentation}                {propertyName.ToLowerInvariant()}Value,");
        sb.AppendLine($"{indentation}                typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine($"{indentation}                ex);");
        sb.AppendLine($"{indentation}        }}");
        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}    else");
        sb.AppendLine($"{indentation}    {{");
        sb.AppendLine($"{indentation}        throw new InvalidOperationException(\"Property {propertyName} is marked with [Encrypted] but no IFieldEncryptor is configured. Add the Oproto.FluentDynamoDb.Encryption.Kms package and configure encryption.\");");
        sb.AppendLine($"{indentation}    }}");
        sb.AppendLine($"{indentation}}}");
    }

    /// <summary>
    /// Generates async blob storage property deserialization using a configurable item variable name and indentation.
    /// Simplified version for multi-item path that retrieves blob data.
    /// </summary>
    private static void GenerateBlobStoragePropertyFromAttributeValueForItem(StringBuilder sb, PropertyModel property, EntityModel entity, string itemVariableName, string indentation, MappingTarget target)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);

        // For multi-item path, delegate to the single-item async method which handles blobs correctly
        // We just need to read the reference key from the primary item
        sb.AppendLine($"{indentation}// BlobStorage property {propertyName} - uses same logic as single-item async path");
        sb.AppendLine($"{indentation}// Blob properties are fully handled during single-item deserialization");
        // For the multi-item assembly, blob properties on the primary entity are handled by
        // reading from the primary item dict - the actual blob retrieval logic is complex
        // and already exists in GenerateBlobStoragePropertyFromAttributeValue.
        // For now, we delegate blob property handling by noting that the primary entity
        // blob properties are already handled via the shared deserialization path for non-blob fields.
        // Blob references need special async handling that we replicate here.
        PropertyMappingEmitter.GeneratePropertyDeserializationShared(sb, property, target, itemVariableName, indentation);
    }

    /// <summary>
    /// Generates async related entity mapping code that uses FromDynamoDbAsync for child entity deserialization.
    /// Mirrors GenerateRelatedEntityMapping but uses async calls throughout.
    /// </summary>
    private static void GenerateRelatedEntityMappingAsync(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine("                // Populate related entity properties based on sort key patterns (async)");

        var sortKeyProperty = entity.SortKeyProperty;
        if (sortKeyProperty == null)
        {
            sb.AppendLine("                // No sort key defined - cannot map related entities");
            return;
        }

        foreach (var relationship in entity.Relationships)
        {
            // Skip relationships with unresolved sort key patterns (bare [RelatedEntity] that failed resolution)
            if (string.IsNullOrEmpty(relationship.SortKeyPattern))
                continue;

            sb.AppendLine();
            sb.AppendLine($"                // Map related entity: {relationship.PropertyName}");

            if (relationship.IsCollection)
            {
                GenerateRelatedEntityCollectionMappingAsync(sb, entity, relationship, sortKeyProperty);
            }
            else
            {
                GenerateRelatedEntitySingleMappingAsync(sb, entity, relationship, sortKeyProperty);
            }
        }
    }

    /// <summary>
    /// Generates async collection mapping for related entities using FromDynamoDbAsync.
    /// </summary>
    private static void GenerateRelatedEntityCollectionMappingAsync(StringBuilder sb, EntityModel entity, RelationshipModel relationship, PropertyModel sortKeyProperty)
    {
        var elementType = GetCollectionElementType(relationship.PropertyType);

        sb.AppendLine($"                var {relationship.PropertyName.ToLowerInvariant()}Items = new List<{elementType}>();");

        if (relationship.ChildEntityHasRelationships && !string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine($"                // Child entity {relationship.EntityType} has nested relationships - prepare for recursive assembly");
            sb.AppendLine($"                var {relationship.PropertyName.ToLowerInvariant()}ItemGroups = new Dictionary<string, List<Dictionary<string, AttributeValue>>>();");
        }

        sb.AppendLine("                foreach (var item in items)");
        sb.AppendLine("                {");
        sb.AppendLine($"                    if (item.TryGetValue(\"{sortKeyProperty.AttributeName}\", out var sortKeyValue))");
        sb.AppendLine("                    {");
        sb.AppendLine("                        var sortKey = sortKeyValue.S != null ? sortKeyValue.S : string.Empty;");

        // Generate pattern matching (reuse same pattern matching as sync)
        var sortKeyPattern = relationship.SortKeyPattern;
        if (string.IsNullOrEmpty(sortKeyPattern))
            return;

        if (sortKeyPattern.Contains("*"))
        {
            // AOT-safe: emit string.Split + segment comparison instead of Regex.IsMatch
            var delimiter = InferDelimiterFromPattern(sortKeyPattern);
            var patternSegments = sortKeyPattern.Split(new[] { delimiter }, StringSplitOptions.None);
            var conditions = new List<string>();
            conditions.Add($"_seg.Length == {patternSegments.Length}");
            for (int i = 0; i < patternSegments.Length; i++)
            {
                if (patternSegments[i] != "*")
                    conditions.Add($"_seg[{i}] == \"{patternSegments[i]}\"");
            }
            var charLiteral = delimiter == "\\" ? "'\\\\'" :
                              delimiter == "'" ? "'\\''" :
                              $"'{delimiter}'";
            sb.AppendLine($"                        var _seg = sortKey.Split({charLiteral});");
            sb.AppendLine($"                        if ({string.Join(" && ", conditions)})");
        }
        else
        {
            sb.AppendLine($"                        if (sortKey == \"{sortKeyPattern}\" || sortKey.StartsWith(\"{sortKeyPattern}#\", global::System.StringComparison.Ordinal))");
        }

        sb.AppendLine("                        {");

        if (!string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine($"                            // Map to specific entity type: {relationship.EntityType}");
            sb.AppendLine("                            try");
            sb.AppendLine("                            {");

            if (relationship.ChildEntityHasRelationships)
            {
                sb.AppendLine($"                                // Extract child entity's sort key prefix for grouping");
                sb.AppendLine($"                                var childSortKeyPrefix = ExtractSortKeyPrefix(sortKey, \"{relationship.SortKeyPattern}\");");
                sb.AppendLine($"                                if (!{relationship.PropertyName.ToLowerInvariant()}ItemGroups.ContainsKey(childSortKeyPrefix))");
                sb.AppendLine($"                                {{");
                sb.AppendLine($"                                    {relationship.PropertyName.ToLowerInvariant()}ItemGroups[childSortKeyPrefix] = new List<Dictionary<string, AttributeValue>>();");
                sb.AppendLine($"                                }}");
                sb.AppendLine($"                                {relationship.PropertyName.ToLowerInvariant()}ItemGroups[childSortKeyPrefix].Add(item);");
            }
            else
            {
                // Use async deserialization for child entity
                sb.AppendLine($"                                var relatedEntity = await {relationship.EntityType}.FromDynamoDbAsync<{relationship.EntityType}>(item, blobProvider, fieldEncryptor, options, cancellationToken).ConfigureAwait(false);");
                sb.AppendLine($"                                {relationship.PropertyName.ToLowerInvariant()}Items.Add(relatedEntity);");
            }

            sb.AppendLine("                            }");
            sb.AppendLine("                            catch (Exception ex)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                    \"Failed to deserialize related entity {{EntityType}} with sort key {{SortKey}}: {{Error}}\",");
            sb.AppendLine($"                                    \"{relationship.EntityType}\", {SortKeyLogExpression(entity, relationship)}, ex.Message);");
            sb.AppendLine("                                // Skip this item and continue processing");
            sb.AppendLine("                            }");
        }
        else
        {
            sb.AppendLine($"                            // Map related entity using inferred type: {elementType}");
            sb.AppendLine("                            try");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                var relatedEntity = await {elementType}.FromDynamoDbAsync<{elementType}>(item, blobProvider, fieldEncryptor, options, cancellationToken).ConfigureAwait(false);");
            sb.AppendLine($"                                {relationship.PropertyName.ToLowerInvariant()}Items.Add(relatedEntity);");
            sb.AppendLine("                            }");
            sb.AppendLine("                            catch (Exception ex)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                    \"Failed to deserialize related entity {{EntityType}} with sort key {{SortKey}}: {{Error}}\",");
            sb.AppendLine($"                                    \"{elementType}\", {SortKeyLogExpression(entity, relationship)}, ex.Message);");
            sb.AppendLine("                            }");
        }

        sb.AppendLine("                        }");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");

        // Recursive assembly for child entities with nested relationships
        if (relationship.ChildEntityHasRelationships && !string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine();
            sb.AppendLine($"                // Recursive assembly: populate nested relationships for each {relationship.EntityType}");
            sb.AppendLine($"                foreach (var group in {relationship.PropertyName.ToLowerInvariant()}ItemGroups)");
            sb.AppendLine("                {");
            sb.AppendLine("                    try");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        var childItems = group.Value;");
            sb.AppendLine($"                        if (childItems.Count > 0)");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            var relatedEntity = await {relationship.EntityType}.FromDynamoDbAsync<{relationship.EntityType}>(childItems, blobProvider, fieldEncryptor, options, cancellationToken).ConfigureAwait(false);");
            sb.AppendLine($"                            {relationship.PropertyName.ToLowerInvariant()}Items.Add(relatedEntity);");
            sb.AppendLine("                        }");
            sb.AppendLine("                    }");
            sb.AppendLine("                    catch (Exception ex)");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                            \"Failed to recursively assemble related entity {{EntityType}}: {{Error}}\",");
            sb.AppendLine($"                            \"{relationship.EntityType}\", ex.Message);");
            sb.AppendLine("                    }");
            sb.AppendLine("                }");
        }

        sb.AppendLine($"                entity.{PropertyMappingEmitter.EscapePropertyName(relationship.PropertyName, includeDynamoDbReservedWords: false)} = {relationship.PropertyName.ToLowerInvariant()}Items;");
    }

    /// <summary>
    /// Generates async single entity mapping for related entities using FromDynamoDbAsync.
    /// </summary>
    private static void GenerateRelatedEntitySingleMappingAsync(StringBuilder sb, EntityModel entity, RelationshipModel relationship, PropertyModel sortKeyProperty)
    {
        var propertyType = relationship.EntityType != null ? relationship.EntityType : GetBaseType(relationship.PropertyType);

        if (relationship.ChildEntityHasRelationships && !string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine($"                // Child entity {relationship.EntityType} has nested relationships - collect items for recursive assembly");
            sb.AppendLine($"                var {relationship.PropertyName.ToLowerInvariant()}Items = new List<Dictionary<string, AttributeValue>>();");
            sb.AppendLine($"                string? {relationship.PropertyName.ToLowerInvariant()}SortKeyPrefix = null;");
        }

        sb.AppendLine("                foreach (var item in items)");
        sb.AppendLine("                {");
        sb.AppendLine($"                    if (item.TryGetValue(\"{sortKeyProperty.AttributeName}\", out var sortKeyValue))");
        sb.AppendLine("                    {");
        sb.AppendLine("                        var sortKey = sortKeyValue.S != null ? sortKeyValue.S : string.Empty;");

        // Pattern matching
        var sortKeyPattern = relationship.SortKeyPattern;
        if (string.IsNullOrEmpty(sortKeyPattern))
            return;

        if (sortKeyPattern.Contains("*"))
        {
            // AOT-safe: emit string.Split + segment comparison instead of Regex.IsMatch
            var delimiter = InferDelimiterFromPattern(sortKeyPattern);
            var patternSegments = sortKeyPattern.Split(new[] { delimiter }, StringSplitOptions.None);
            var conditions = new List<string>();
            conditions.Add($"_seg.Length == {patternSegments.Length}");
            for (int i = 0; i < patternSegments.Length; i++)
            {
                if (patternSegments[i] != "*")
                    conditions.Add($"_seg[{i}] == \"{patternSegments[i]}\"");
            }
            var charLiteral = delimiter == "\\" ? "'\\\\'" :
                              delimiter == "'" ? "'\\''" :
                              $"'{delimiter}'";
            sb.AppendLine($"                        var _seg = sortKey.Split({charLiteral});");
            sb.AppendLine($"                        if ({string.Join(" && ", conditions)})");
        }
        else
        {
            sb.AppendLine($"                        if (sortKey == \"{sortKeyPattern}\" || sortKey.StartsWith(\"{sortKeyPattern}#\", global::System.StringComparison.Ordinal))");
        }

        sb.AppendLine("                        {");

        if (!string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine($"                            // Map to specific entity type: {relationship.EntityType}");
            sb.AppendLine("                            try");
            sb.AppendLine("                            {");

            if (relationship.ChildEntityHasRelationships)
            {
                sb.AppendLine($"                                if ({relationship.PropertyName.ToLowerInvariant()}SortKeyPrefix == null)");
                sb.AppendLine($"                                {{");
                sb.AppendLine($"                                    {relationship.PropertyName.ToLowerInvariant()}SortKeyPrefix = ExtractSortKeyPrefix(sortKey, \"{relationship.SortKeyPattern}\");");
                sb.AppendLine($"                                }}");
                sb.AppendLine($"                                {relationship.PropertyName.ToLowerInvariant()}Items.Add(item);");
            }
            else
            {
                sb.AppendLine($"                                entity.{PropertyMappingEmitter.EscapePropertyName(relationship.PropertyName, includeDynamoDbReservedWords: false)} = await {relationship.EntityType}.FromDynamoDbAsync<{relationship.EntityType}>(item, blobProvider, fieldEncryptor, options, cancellationToken).ConfigureAwait(false);");
                sb.AppendLine("                                break; // Found the related entity");
            }

            sb.AppendLine("                            }");
            sb.AppendLine("                            catch (Exception ex)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                    \"Failed to deserialize related entity {{EntityType}} with sort key {{SortKey}}: {{Error}}\",");
            sb.AppendLine($"                                    \"{relationship.EntityType}\", {SortKeyLogExpression(entity, relationship)}, ex.Message);");
            sb.AppendLine("                            }");
        }
        else
        {
            // Same as the synchronous mapper: read the matching item with the inferred type (it used to assign an empty
            // instance, which dropped the item silently; GitHub issue #282)
            sb.AppendLine($"                            // Map related entity using inferred type: {propertyType}");
            sb.AppendLine("                            try");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                entity.{PropertyMappingEmitter.EscapePropertyName(relationship.PropertyName, includeDynamoDbReservedWords: false)} = await {propertyType}.FromDynamoDbAsync<{propertyType}>(item, blobProvider, fieldEncryptor, options, cancellationToken).ConfigureAwait(false);");
            sb.AppendLine("                            }");
            sb.AppendLine("                            catch (Exception ex)");
            sb.AppendLine("                            {");
            sb.AppendLine($"                                options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                    \"Failed to deserialize related entity {{EntityType}} with sort key {{SortKey}}: {{Error}}\",");
            sb.AppendLine($"                                    \"{propertyType}\", {SortKeyLogExpression(entity, relationship)}, ex.Message);");
            sb.AppendLine("                            }");
            sb.AppendLine("                            break; // Found the related entity");
        }

        sb.AppendLine("                        }");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");

        // Recursive assembly
        if (relationship.ChildEntityHasRelationships && !string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine();
            sb.AppendLine($"                // Recursive assembly: populate nested relationships for {relationship.EntityType}");
            sb.AppendLine($"                if ({relationship.PropertyName.ToLowerInvariant()}Items.Count > 0)");
            sb.AppendLine("                {");
            sb.AppendLine("                    try");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        entity.{PropertyMappingEmitter.EscapePropertyName(relationship.PropertyName, includeDynamoDbReservedWords: false)} = await {relationship.EntityType}.FromDynamoDbAsync<{relationship.EntityType}>({relationship.PropertyName.ToLowerInvariant()}Items, blobProvider, fieldEncryptor, options, cancellationToken).ConfigureAwait(false);");
            sb.AppendLine("                    }");
            sb.AppendLine("                    catch (Exception ex)");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                            \"Failed to recursively assemble related entity {{EntityType}}: {{Error}}\",");
            sb.AppendLine($"                            \"{relationship.EntityType}\", ex.Message);");
            sb.AppendLine("                    }");
            sb.AppendLine("                }");
        }
    }


    /// <summary>
    /// Generates code for deserializing a List&lt;T&gt; property with [DynamoDbMap] attribute.
    /// Each element in the DynamoDB List is deserialized as a Map using the element type's FromDynamoDb method.
    /// </summary>
    private static void GenerateListOfMapsPropertyFromAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var elementType = property.ComplexType?.ElementType ?? GetCollectionElementType(property.PropertyType);
        var simpleElementType = GetSimpleTypeName(elementType);
        var nonNullableElementType = elementType.TrimEnd('?');

        sb.AppendLine($"            // Convert DynamoDB List of Maps to List<{simpleElementType}> with [DynamoDbMap]");
        sb.AppendLine($"            if (item.TryGetValue(\"{attributeName}\", out var {propertyName.ToLowerInvariant()}Value) && {propertyName.ToLowerInvariant()}Value.L != null)");
        sb.AppendLine("            {");
        sb.AppendLine("                try");
        sb.AppendLine("                {");
        sb.AppendLine($"                    entity.{escapedPropertyName} = new List<{nonNullableElementType}>();");
        sb.AppendLine($"                    foreach (var elementValue in {propertyName.ToLowerInvariant()}Value.L)");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        if (elementValue.M != null)");
        sb.AppendLine("                        {");
        sb.AppendLine($"                            var element = {simpleElementType}.FromDynamoDb<{simpleElementType}>(elementValue.M, options);");
        sb.AppendLine($"                            entity.{escapedPropertyName}.Add(element);");
        sb.AppendLine("                        }");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("                catch (Exception ex)");
        sb.AppendLine("                {");
        sb.AppendLine("                    throw DynamoDbMappingException.PropertyConversionFailed(");
        sb.AppendLine($"                        typeof({entity.ClassName}),");
        sb.AppendLine($"                        \"{propertyName}\",");
        sb.AppendLine($"                        {propertyName.ToLowerInvariant()}Value,");
        sb.AppendLine($"                        typeof({GetTypeForMetadata(property.PropertyType)}),");
        sb.AppendLine("                        ex)");
        sb.AppendLine($"                        .WithContext(\"CollectionType\", \"ListOfMaps\")");
        sb.AppendLine($"                        .WithContext(\"ElementType\", \"{elementType}\")");
        sb.AppendLine($"                        .WithContext(\"Operation\", \"FromDynamoDb\");");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
    }

    private static void GenerateFromDynamoDbMultiMethod(StringBuilder sb, EntityModel entity, MappingTarget target)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Creates an entity instance from multiple DynamoDB items (composite entity support).");
        sb.AppendLine("        /// For single-item entities, uses the first item. For multi-item entities, combines all items.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <typeparam name=\"TSelf\">The entity type implementing IDynamoDbEntity.</typeparam>");
        sb.AppendLine("        /// <param name=\"items\">The collection of DynamoDB items to map from.</param>");
        sb.AppendLine("        /// <param name=\"options\">Optional configuration options including logger, JSON serializer, etc. If null, default behavior is used.</param>");
        sb.AppendLine("        /// <returns>A mapped entity instance.</returns>");
        sb.AppendLine("        /// <exception cref=\"ArgumentException\">Thrown when items collection is null or empty.</exception>");
        sb.AppendLine("        /// <exception cref=\"DynamoDbMappingException\">Thrown when mapping fails due to data conversion issues.</exception>");
        sb.AppendLine($"        public static TSelf FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity");
        sb.AppendLine("        {");
        
        // Generate entry logging for multi-item
        sb.AppendLine("            if (options?.Logger?.IsEnabled(LogLevel.Trace) == true)");
        sb.AppendLine("            {");
        sb.AppendLine("                options.Logger.LogTrace(LogEventIds.MappingFromDynamoDbStart,");
        sb.AppendLine($"                    \"Starting FromDynamoDb mapping for {{EntityType}} with {{ItemCount}} items\",");
        sb.AppendLine($"                    \"{entity.ClassName}\", items?.Count ?? 0);");
        sb.AppendLine("            }");
        sb.AppendLine();
        
        sb.AppendLine("            if (items == null || items.Count == 0)");
        sb.AppendLine($"                throw new ArgumentException(\"Items collection cannot be null or empty\", nameof(items));");
        sb.AppendLine();
        sb.AppendLine("            try");
        sb.AppendLine("            {");

        if (entity.IsMultiItemEntity)
        {
            GenerateMultiItemFromDynamoDb(sb, entity, target);
        }
        else
        {
            sb.AppendLine("                // Single-item entity: use the first item");
            sb.AppendLine("                return FromDynamoDb<TSelf>(items[0], options);");
        }

        sb.AppendLine("            }");
        sb.AppendLine("            catch (DynamoDbMappingException)");
        sb.AppendLine("            {");
        sb.AppendLine("                // Re-throw mapping exceptions as-is");
        sb.AppendLine("                throw;");
        sb.AppendLine("            }");
        sb.AppendLine("            catch (Exception ex)");
        sb.AppendLine("            {");
        sb.AppendLine("                throw DynamoDbMappingException.EntityConstructionFailed(");
        sb.AppendLine($"                    typeof({entity.ClassName}),");
        sb.AppendLine($"                    {ItemForConstructionError(entity)},");
        sb.AppendLine("                    ex)");
        sb.AppendLine("                    .WithContext(\"ItemCount\", items.Count)");
        sb.AppendLine("                    .WithContext(\"MappingType\", \"MultiItem\");");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    private static void GenerateMultiItemFromDynamoDb(StringBuilder sb, EntityModel entity, MappingTarget target)
    {
        sb.AppendLine("            // Multi-item entity: combine all items into a single entity");
        sb.AppendLine($"            var entity = new {entity.ClassName}();");
        sb.AppendLine();

        // First, identify and populate from the primary entity item (not related items)
        var nonCollectionProperties = entity.Properties.Where(p => p.HasAttributeMapping && !p.IsCollection).ToArray();
        if (nonCollectionProperties.Length > 0)
        {
            GeneratePrimaryEntityIdentification(sb, entity, nonCollectionProperties, target);
        }

        // Generate extracted key logic for multi-item sync path
        var extractedProperties = entity.Properties.Where(p => p.IsExtracted).ToArray();
        if (extractedProperties.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("            // Extract component properties from composite keys");
            PropertyMappingEmitter.EmitExtractedKeys(sb, extractedProperties, target);
        }

        // Then, populate collection properties by grouping items
        var collectionProperties = entity.Properties.Where(p => p.IsCollection && p.HasAttributeMapping).ToArray();
        foreach (var collectionProperty in collectionProperties)
        {
            GenerateCollectionPropertyFromItems(sb, entity, collectionProperty);
        }

        // Finally, populate related entity properties based on sort key patterns
        if (entity.Relationships.Length > 0)
        {
            GenerateRelatedEntityMapping(sb, entity);
        }

        sb.AppendLine("            return (TSelf)(object)entity;");
    }

    /// <summary>
    /// Generates code to identify the primary entity item from a list of items.
    /// The primary entity item is identified by matching the entity's sort key pattern,
    /// which is distinct from related entity patterns.
    /// </summary>
    private static void GeneratePrimaryEntityIdentification(StringBuilder sb, EntityModel entity, PropertyModel[] nonCollectionProperties, MappingTarget target)
    {
        var sortKeyProperty = entity.SortKeyProperty;
        
        sb.AppendLine("            // Find the primary entity item based on sort key pattern");
        sb.AppendLine("            Dictionary<string, AttributeValue>? primaryItem = null;");
        sb.AppendLine();
        
        if (sortKeyProperty != null && entity.Relationships.Length > 0)
        {
            // Entity has relationships - need to distinguish primary from related items
            var sortKeyPrefix = sortKeyProperty.KeyFormat?.Prefix;
            var separator = sortKeyProperty.KeyFormat?.Separator ?? "#";
            
            sb.AppendLine("            foreach (var item in items)");
            sb.AppendLine("            {");
            sb.AppendLine($"                if (item.TryGetValue(\"{sortKeyProperty.AttributeName}\", out var sortKeyValue))");
            sb.AppendLine("                {");
            sb.AppendLine("                    var sortKey = sortKeyValue.S ?? string.Empty;");
            
            // Generate pattern matching to identify primary entity
            // Primary entity has sort key like "PREFIX#value" but NOT "PREFIX#value#RELATED#..."
            // We need to exclude items that match any related entity pattern
            GeneratePrimaryEntityPatternMatching(sb, entity, sortKeyProperty);
            
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
        else
        {
            // No relationships or no sort key - use first item
            sb.AppendLine("            // No relationships defined - use first item as primary");
            sb.AppendLine("            primaryItem = items.FirstOrDefault();");
        }
        
        sb.AppendLine();
        sb.AppendLine("            // Return null if no primary entity item found");
        sb.AppendLine("            if (primaryItem == null)");
        sb.AppendLine("            {");
        sb.AppendLine("                options?.Logger?.LogDebug(Oproto.FluentDynamoDb.Logging.LogEventIds.NoPrimaryEntityFound,");
        sb.AppendLine($"                    \"No primary entity item found for {{EntityType}}. Checked {{ItemCount}} items.\",");
        sb.AppendLine($"                    \"{entity.ClassName}\", items.Count);");
        sb.AppendLine("                return default!;");
        sb.AppendLine("            }");
        sb.AppendLine();
        
        // Populate non-collection properties from primary item using shared deserialization logic
        sb.AppendLine("            // Populate non-collection properties from primary entity item");
        foreach (var property in nonCollectionProperties)
        {
            // Use the shared property deserialization method to ensure consistent behavior
            // between single-item and multi-item FromDynamoDb methods
            PropertyMappingEmitter.GeneratePropertyDeserializationShared(sb, property, target, "primaryItem", "            ");
        }
        sb.AppendLine();
    }

    /// <summary>
    /// Generates pattern matching code to identify the primary entity item.
    /// The primary entity is identified by having a sort key that matches the entity's
    /// sort key pattern but does NOT match any related entity patterns.
    /// </summary>
    private static void GeneratePrimaryEntityPatternMatching(StringBuilder sb, EntityModel entity, PropertyModel sortKeyProperty)
    {
        var sortKeyPrefix = sortKeyProperty.KeyFormat?.Prefix;
        var separator = sortKeyProperty.KeyFormat?.Separator ?? "#";
        
        // Build conditions to exclude related entity patterns
        var relatedPatterns = entity.Relationships
            .Select(r => r.SortKeyPattern)
            .Where(p => !string.IsNullOrEmpty(p))
            .ToArray();
        
        if (relatedPatterns.Length > 0)
        {
            // Check if item matches primary entity pattern (has prefix) but NOT any related pattern
            sb.AppendLine("                    // Check if this is the primary entity (not a related entity)");
            sb.AppendLine("                    var isPrimaryEntity = true;");
            sb.AppendLine();
            
            // Check each related entity pattern
            foreach (var pattern in relatedPatterns)
            {
                sb.AppendLine($"                    // Exclude items matching related pattern: {pattern}");
                EmitWildcardPatternMatch(sb, "                    ", "sortKey", pattern);
                sb.AppendLine("                            isPrimaryEntity = false;");
                sb.AppendLine("                        }");
                sb.AppendLine("                    }");
            }
            
            sb.AppendLine();
            sb.AppendLine("                    if (isPrimaryEntity)");
            sb.AppendLine("                    {");
            sb.AppendLine("                        primaryItem = item;");
            sb.AppendLine("                        break; // Found primary entity");
            sb.AppendLine("                    }");
        }
        else if (!string.IsNullOrEmpty(sortKeyPrefix))
        {
            // No related patterns but has prefix - match by prefix
            sb.AppendLine($"                    // Match by sort key prefix: {sortKeyPrefix}");
            sb.AppendLine($"                    if (sortKey.StartsWith(\"{sortKeyPrefix}{separator}\", global::System.StringComparison.Ordinal))");
            sb.AppendLine("                    {");
            sb.AppendLine("                        primaryItem = item;");
            sb.AppendLine("                        break; // Found primary entity");
            sb.AppendLine("                    }");
        }
        else
        {
            // No prefix and no related patterns - use first item
            sb.AppendLine("                    // No specific pattern - use first item");
            sb.AppendLine("                    primaryItem = item;");
            sb.AppendLine("                    break;");
        }
    }

    private static void GenerateCollectionPropertyFromItems(StringBuilder sb, EntityModel entity, PropertyModel collectionProperty)
    {
        var elementType = GetCollectionElementType(collectionProperty.PropertyType);

        sb.AppendLine($"            // Populate {collectionProperty.PropertyName} collection from items");
        sb.AppendLine($"            var {collectionProperty.PropertyName.ToLowerInvariant()}List = new List<{elementType}>();");
        sb.AppendLine();

        // Filter items that contain this collection's attribute
        sb.AppendLine("            foreach (var item in items)");
        sb.AppendLine("            {");
        sb.AppendLine($"                if (item.TryGetValue(\"{collectionProperty.AttributeName}\", out var {collectionProperty.PropertyName.ToLowerInvariant()}Value))");
        sb.AppendLine("                {");

        if (IsComplexType(elementType))
        {
            var varPrefix = collectionProperty.PropertyName.ToLowerInvariant();
            // Complex type: deserialize from Map AttributeValue
            sb.AppendLine($"                    if ({varPrefix}Value.M != null && {varPrefix}Value.M.Count > 0)");
            sb.AppendLine("                    {");
            sb.AppendLine("                        try");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            var {varPrefix}Item = {elementType}.FromDynamoDb<{elementType}>({varPrefix}Value.M, options);");
            sb.AppendLine($"                            {varPrefix}List.Add({varPrefix}Item);");
            sb.AppendLine("                        }");
            sb.AppendLine("                        catch (Exception ex)");
            sb.AppendLine("                        {");
            // The contents of a [Sensitive] collection are its value: the message of the element exception can quote it (issue #349)
            PropertyMappingEmitter.EmitSanitizedCatch(sb, collectionProperty, "                            ");
            sb.AppendLine($"                            options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                \"Failed to deserialize collection element {{ElementType}}: {{Error}}\",");
            sb.AppendLine($"                                \"{elementType}\", ex.Message);");
            sb.AppendLine("                        }");
            sb.AppendLine("                    }");
            sb.AppendLine($"                    else if ({varPrefix}Value.L != null && {varPrefix}Value.L.Count > 0)");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        // List of Maps - deserialize each entry");
            sb.AppendLine($"                        foreach (var listEntry in {varPrefix}Value.L)");
            sb.AppendLine("                        {");
            sb.AppendLine("                            if (listEntry.M != null && listEntry.M.Count > 0)");
            sb.AppendLine("                            {");
            sb.AppendLine("                                try");
            sb.AppendLine("                                {");
            sb.AppendLine($"                                    var {varPrefix}Item = {elementType}.FromDynamoDb<{elementType}>(listEntry.M, options);");
            sb.AppendLine($"                                    {varPrefix}List.Add({varPrefix}Item);");
            sb.AppendLine("                                }");
            sb.AppendLine("                                catch (Exception ex)");
            sb.AppendLine("                                {");
            PropertyMappingEmitter.EmitSanitizedCatch(sb, collectionProperty, "                                    ");
            sb.AppendLine($"                                    options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                        \"Failed to deserialize collection element {{ElementType}}: {{Error}}\",");
            sb.AppendLine($"                                        \"{elementType}\", ex.Message);");
            sb.AppendLine("                                }");
            sb.AppendLine("                            }");
            sb.AppendLine("                        }");
            sb.AppendLine("                    }");
        }
        else
        {
            // For primitive types, convert directly
            sb.AppendLine($"                    var {collectionProperty.PropertyName.ToLowerInvariant()}Item = {GetFromAttributeValueExpression(new PropertyModel { PropertyType = elementType, IsNullable = false }, $"{collectionProperty.PropertyName.ToLowerInvariant()}Value")};");
            sb.AppendLine($"                    {collectionProperty.PropertyName.ToLowerInvariant()}List.Add({collectionProperty.PropertyName.ToLowerInvariant()}Item);");
        }

        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine($"            entity.{PropertyMappingEmitter.EscapePropertyName(collectionProperty.PropertyName, includeDynamoDbReservedWords: false)} = {collectionProperty.PropertyName.ToLowerInvariant()}List;");
        sb.AppendLine();
    }

    private static void GenerateGetPartitionKeyMethod(StringBuilder sb, EntityModel entity)
    {
        var partitionKeyProperty = entity.PartitionKeyProperty;
        // A string key (bare, prefixed or computed) is the stored text. A key of another type is read with the attribute
        // value form of the entity mapper and returned as the canonical key text of the value (the text of Keys.Pk and
        // of the keys-only record), so a number key stored as N is not an empty string (issue #356).
        var isStringKey = partitionKeyProperty == null
            || PropertyMappingEmitter.GetBaseType(partitionKeyProperty.PropertyType) is "string" or "String" or "System.String";
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Extracts the partition key value from a DynamoDB item.");
        if (!isStringKey)
        {
            sb.AppendLine("        /// A key that is not a string is returned as its canonical key text (the text of <c>Keys.Pk</c>): the ISO invariant form of the value.");
        }
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        public static string GetPartitionKey(Dictionary<string, AttributeValue> item)");
        sb.AppendLine("        {");
        if (partitionKeyProperty != null)
        {
            sb.AppendLine($"            if (item.TryGetValue(\"{partitionKeyProperty.AttributeName}\", out var pkValue))");
            sb.AppendLine("            {");
            if (isStringKey)
            {
                sb.AppendLine("                return pkValue.S != null ? pkValue.S : string.Empty;");
            }
            else
            {
                var read = ScalarConversionEmitter.KeysOnlyAttributeValueRead(
                    partitionKeyProperty.PropertyType,
                    partitionKeyProperty.IsEnum,
                    partitionKeyProperty.IsNullable,
                    partitionKeyProperty.DateTimeKind,
                    "pkValue",
                    partitionKeyProperty.Format);
                sb.AppendLine($"                var pkKey = {read};");
                sb.AppendLine($"                return {ScalarConversionEmitter.KeyTextWrite("pkKey", partitionKeyProperty.PropertyType)};");
            }
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            return string.Empty;");
        }
        else
        {
            sb.AppendLine("            // No partition key defined");
            sb.AppendLine("            return string.Empty;");
        }
        sb.AppendLine("        }");
    }

    private static void GenerateMatchesEntityMethod(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Determines whether a DynamoDB item matches this entity type.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        public static bool MatchesEntity(Dictionary<string, AttributeValue> item)");
        sb.AppendLine("        {");

        // Tier 1: Entity has discriminator configured → use discriminator as sole check
        if (entity.Discriminator != null && entity.Discriminator.IsValid)
        {
            GenerateDiscriminatorCheck(sb, entity);
        }
        // Tier 2: Single-entity table → minimal structural check (key attributes only)
        else if (entity.TableEntityCount == 1)
        {
            GenerateKeyAttributeOnlyCheck(sb, entity, "Single-entity table: key attributes are sufficient");
        }
        // Tier 3: Multi-entity table without discriminator → key-attribute-only check
        else
        {
            GenerateKeyAttributeOnlyCheck(sb, entity, "Multi-entity table without discriminator: key attributes only");
        }

        sb.AppendLine("        }");

        if (UsesDiscriminatorPartEnd(entity))
        {
            GenerateDiscriminatorPartEndHelper(sb);
        }
    }

    private static void GenerateDiscriminatorCheck(StringBuilder sb, EntityModel entity)
    {
        var disc = entity.Discriminator!;
        var propertyName = disc.PropertyName;

        // First check key attributes exist
        GenerateKeyPresenceChecks(sb, entity);

        sb.AppendLine($"            // Discriminator check on \"{propertyName}\"");
        sb.AppendLine($"            if (!item.TryGetValue(\"{propertyName}\", out var discriminatorValue) || discriminatorValue.S == null)");
        sb.AppendLine("                return false;");
        sb.AppendLine();

        // When there are overlapping patterns or compound constraints, restructure to emit
        // positive match + exclusion guards + compound constraint + return true
        if (disc.OverlappingPatterns.Count > 0 || disc.CompoundConstraint != null)
        {
            GenerateDiscriminatorCheckWithExclusions(sb, disc);
        }
        else
        {
            GenerateDiscriminatorCheckSimple(sb, disc);
        }
    }

    private static void GenerateDiscriminatorCheckSimple(StringBuilder sb, DiscriminatorConfig disc)
    {
        switch (disc.Strategy)
        {
            case DiscriminatorStrategy.ExactMatch:
                sb.AppendLine($"            return discriminatorValue.S == \"{disc.ExactValue}\";");
                break;

            case DiscriminatorStrategy.StartsWith:
                var startsWithText = DiscriminatorAnalyzer.GetPatternText(disc.Pattern!, disc.Strategy);
                sb.AppendLine($"            return discriminatorValue.S.StartsWith(\"{startsWithText}\", global::System.StringComparison.Ordinal);");
                break;

            case DiscriminatorStrategy.EndsWith:
                var endsWithText = DiscriminatorAnalyzer.GetPatternText(disc.Pattern!, disc.Strategy);
                sb.AppendLine($"            return discriminatorValue.S.EndsWith(\"{endsWithText}\", global::System.StringComparison.Ordinal);");
                break;

            case DiscriminatorStrategy.Contains:
                var containsText = DiscriminatorAnalyzer.GetPatternText(disc.Pattern!, disc.Strategy);
                sb.AppendLine($"            return discriminatorValue.S.Contains(\"{containsText}\");");
                break;

            case DiscriminatorStrategy.Complex:
                // For complex patterns with multiple wildcards, generate a compound check
                // using the first segment as StartsWith and internal segments as Contains
                GenerateComplexPatternCheck(sb, disc.Pattern!, "return");
                break;

            default:
                sb.AppendLine("            return true;");
                break;
        }
    }

    private static void GenerateDiscriminatorCheckWithExclusions(StringBuilder sb, DiscriminatorConfig disc)
    {
        // Step 1: Positive match check — return false if this entity's pattern doesn't match
        sb.AppendLine("            // Positive match: this entity's pattern");
        switch (disc.Strategy)
        {
            case DiscriminatorStrategy.ExactMatch:
                sb.AppendLine($"            if (discriminatorValue.S != \"{disc.ExactValue}\")");
                sb.AppendLine("                return false;");
                break;

            case DiscriminatorStrategy.StartsWith:
                var startsWithText = DiscriminatorAnalyzer.GetPatternText(disc.Pattern!, disc.Strategy);
                sb.AppendLine($"            if (!discriminatorValue.S.StartsWith(\"{startsWithText}\", global::System.StringComparison.Ordinal))");
                sb.AppendLine("                return false;");
                break;

            case DiscriminatorStrategy.EndsWith:
                var endsWithText = DiscriminatorAnalyzer.GetPatternText(disc.Pattern!, disc.Strategy);
                sb.AppendLine($"            if (!discriminatorValue.S.EndsWith(\"{endsWithText}\", global::System.StringComparison.Ordinal))");
                sb.AppendLine("                return false;");
                break;

            case DiscriminatorStrategy.Contains:
                var containsText = DiscriminatorAnalyzer.GetPatternText(disc.Pattern!, disc.Strategy);
                sb.AppendLine($"            if (!discriminatorValue.S.Contains(\"{containsText}\"))");
                sb.AppendLine("                return false;");
                break;

            case DiscriminatorStrategy.Complex:
                // For complex patterns, generate compound negative check
                GenerateComplexPatternCheck(sb, disc.Pattern!, "negated");
                break;

            default:
                break;
        }

        sb.AppendLine();

        // Step 2: Exclusion guards — return false if a more-specific pattern matches
        foreach (var exclusion in disc.OverlappingPatterns)
        {
            var score = ComputeExclusionScore(exclusion);
            sb.AppendLine($"            // Exclusion: more-specific pattern from {exclusion.EntityName} (score: {score})");

            // Positional IndexOf exclusions: when OffsetIndex > 0, use IndexOf regardless of strategy
            if (exclusion.OffsetIndex > 0)
            {
                sb.AppendLine($"            if (discriminatorValue.S.IndexOf(\"{exclusion.LiteralText}\", {exclusion.OffsetIndex}, global::System.StringComparison.Ordinal) >= 0{ExactMatchSuffix(exclusion.Pattern, "discriminatorValue.S")})");
                sb.AppendLine("                return false;");
                sb.AppendLine();
                continue;
            }

            switch (exclusion.Strategy)
            {
                case DiscriminatorStrategy.StartsWith:
                    sb.AppendLine($"            if (discriminatorValue.S.StartsWith(\"{exclusion.LiteralText}\", global::System.StringComparison.Ordinal))");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.EndsWith:
                    sb.AppendLine($"            if (discriminatorValue.S.EndsWith(\"{exclusion.LiteralText}\", global::System.StringComparison.Ordinal))");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.Contains:
                    sb.AppendLine($"            if (discriminatorValue.S.Contains(\"{exclusion.LiteralText}\"){ExactMatchSuffix(exclusion.Pattern, "discriminatorValue.S")})");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.ExactMatch:
                    sb.AppendLine($"            if (discriminatorValue.S == \"{exclusion.LiteralText}\")");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.Complex:
                    GenerateComplexExclusionCheck(sb, exclusion.Pattern);
                    break;

                default:
                    sb.AppendLine($"            // Unsupported exclusion strategy for {exclusion.EntityName}");
                    break;
            }

            sb.AppendLine();
        }

        // Step 3: Compound constraint check (if applicable)
        if (disc.CompoundConstraint != null && !disc.CompoundConstraint.IsExclusion)
        {
            GeneratePositiveCompoundConstraintCheck(sb, disc.CompoundConstraint);
        }
        else if (disc.CompoundConstraint != null && disc.CompoundConstraint.IsExclusion)
        {
            GenerateExclusionCompoundConstraintCheck(sb, disc.CompoundConstraint);
        }

        // Step 4: Return true — passed all checks
        sb.AppendLine("            return true;");
    }

    /// <summary>
    /// Generates code for a positive compound constraint check.
    /// This verifies that the cross-key attribute exists with a non-null string value
    /// and matches the compound constraint pattern using the appropriate strategy.
    /// </summary>
    private static void GeneratePositiveCompoundConstraintCheck(StringBuilder sb, CompoundConstraint constraint)
    {
        sb.AppendLine($"            // Compound constraint: {constraint.PropertyName}");
        sb.AppendLine($"            if (!item.TryGetValue(\"{constraint.PropertyName}\", out var compoundValue) || compoundValue.S == null)");
        sb.AppendLine("                return false;");

        var wholePattern = constraint.ExactPattern ?? constraint.Pattern;
        if (IsComplexPattern(wholePattern))
        {
            // The cross-key pattern has an inner wildcard: the whole pattern has to match (the literal check below
            // stays), so that the constraint is the exact counterpart of the exclusion guard of the other entity
            var negated = BuildComplexConditions(wholePattern, "compoundValue.S", negated: true);
            if (negated.Count > 0)
            {
                sb.AppendLine($"            if ({string.Join(" || ", negated)})");
                sb.AppendLine("                return false;");
            }
        }

        if (constraint.OffsetIndex > 0)
        {
            // OffsetIndex > 0 — positional check (internal-segment compound constraint)
            sb.AppendLine($"            if (compoundValue.S.IndexOf(\"{EscapeString(constraint.LiteralText)}\", {constraint.OffsetIndex}, global::System.StringComparison.Ordinal) < 0)");
            sb.AppendLine("                return false;");
        }
        else
        {
            switch (constraint.Strategy)
            {
                case DiscriminatorStrategy.StartsWith:
                    sb.AppendLine($"            if (!compoundValue.S.StartsWith(\"{EscapeString(constraint.LiteralText)}\", global::System.StringComparison.Ordinal))");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.ExactMatch:
                    sb.AppendLine($"            if (compoundValue.S != \"{EscapeString(constraint.LiteralText)}\")");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.EndsWith:
                    sb.AppendLine($"            if (!compoundValue.S.EndsWith(\"{EscapeString(constraint.LiteralText)}\", global::System.StringComparison.Ordinal))");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.Contains:
                    sb.AppendLine($"            if (!compoundValue.S.Contains(\"{EscapeString(constraint.LiteralText)}\"))");
                    sb.AppendLine("                return false;");
                    break;
            }
        }

        sb.AppendLine();
    }

    /// <summary>
    /// Generates code for an exclusion guard compound constraint check.
    /// This returns false if the cross-key value MATCHES the exclusion pattern.
    /// If the cross-key attribute is missing or null, the exclusion does NOT fire
    /// (passes through to return true), because the exclusion only applies when
    /// the cross-key attribute is present with a matching value.
    /// Also handles AdditionalExclusions for multi-entity overlap scenarios.
    /// </summary>
    private static void GenerateExclusionCompoundConstraintCheck(StringBuilder sb, CompoundConstraint constraint)
    {
        // Generate the primary exclusion check
        GenerateSingleExclusionCheck(sb, constraint, "compoundValue");

        // Generate additional exclusion checks if present
        if (constraint.AdditionalExclusions != null)
        {
            var varIndex = 2;
            foreach (var additionalExclusion in constraint.AdditionalExclusions)
            {
                var varName = $"compoundValue{varIndex}";
                GenerateSingleExclusionCheck(sb, additionalExclusion, varName);
                varIndex++;
            }
        }
    }

    /// <summary>
    /// Generates a single exclusion guard check using the specified variable name.
    /// The generated code returns false if the cross-key attribute exists, is non-null,
    /// and matches the exclusion pattern.
    /// </summary>
    private static void GenerateSingleExclusionCheck(StringBuilder sb, CompoundConstraint constraint, string varName)
    {
        var sourceComment = !string.IsNullOrEmpty(constraint.ExclusionSourceEntity)
            ? $" from {constraint.ExclusionSourceEntity}"
            : string.Empty;
        sb.AppendLine($"            // Compound exclusion: {constraint.PropertyName} pattern{sourceComment}");

        // The guard fires exactly when the cross-key value matches the whole pattern of the other entity, so an
        // item is not excluded because of a literal that its value happens to contain
        var exact = ExactMatchSuffix(constraint.ExactPattern ?? constraint.Pattern, $"{varName}.S");

        // OffsetIndex > 0 with Strategy == None: positional exclusion check using IndexOf
        if (constraint.Strategy == DiscriminatorStrategy.None && constraint.OffsetIndex > 0)
        {
            sb.AppendLine($"            if (item.TryGetValue(\"{constraint.PropertyName}\", out var {varName}) && {varName}.S != null");
            sb.AppendLine($"                && {varName}.S.IndexOf(\"{EscapeString(constraint.LiteralText)}\", {constraint.OffsetIndex}, global::System.StringComparison.Ordinal) >= 0{exact})");
            sb.AppendLine("                return false;");
        }
        else if (constraint.Strategy == DiscriminatorStrategy.Complex)
        {
            sb.AppendLine($"            if (item.TryGetValue(\"{constraint.PropertyName}\", out var {varName}) && {varName}.S != null{exact})");
            sb.AppendLine("                return false;");
        }
        else
        {
            switch (constraint.Strategy)
            {
                case DiscriminatorStrategy.StartsWith:
                    sb.AppendLine($"            if (item.TryGetValue(\"{constraint.PropertyName}\", out var {varName}) && {varName}.S != null");
                    sb.AppendLine($"                && {varName}.S.StartsWith(\"{EscapeString(constraint.LiteralText)}\", global::System.StringComparison.Ordinal){exact})");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.ExactMatch:
                    sb.AppendLine($"            if (item.TryGetValue(\"{constraint.PropertyName}\", out var {varName}) && {varName}.S != null");
                    sb.AppendLine($"                && {varName}.S == \"{EscapeString(constraint.LiteralText)}\")");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.EndsWith:
                    sb.AppendLine($"            if (item.TryGetValue(\"{constraint.PropertyName}\", out var {varName}) && {varName}.S != null");
                    sb.AppendLine($"                && {varName}.S.EndsWith(\"{EscapeString(constraint.LiteralText)}\", global::System.StringComparison.Ordinal){exact})");
                    sb.AppendLine("                return false;");
                    break;

                case DiscriminatorStrategy.Contains:
                    sb.AppendLine($"            if (item.TryGetValue(\"{constraint.PropertyName}\", out var {varName}) && {varName}.S != null");
                    sb.AppendLine($"                && {varName}.S.Contains(\"{EscapeString(constraint.LiteralText)}\"){exact})");
                    sb.AppendLine("                return false;");
                    break;
            }
        }

        sb.AppendLine();
    }

    /// <summary>
    /// Computes the specificity score for an exclusion pattern to include in generated code comments.
    /// Uses the same algorithm as PatternOverlapAnalyzer.ComputeSpecificityScore.
    /// </summary>
    private static int ComputeExclusionScore(ExclusionPattern exclusion)
    {
        if (exclusion.Strategy == DiscriminatorStrategy.ExactMatch)
        {
            return int.MaxValue;
        }

        if (string.IsNullOrEmpty(exclusion.Pattern))
        {
            return 0;
        }

        var segments = exclusion.Pattern.Split('*');
        return segments.Count(s => s.Length > 0);
    }

    /// <summary>
    /// Name of the generated private helper that finds a literal part of a discriminator pattern.
    /// </summary>
    private const string DiscriminatorPartEndMethodName = "DiscriminatorPartEnd";

    /// <summary>
    /// Builds the expression that places the literal parts of a pattern from left to right: each part is
    /// searched from the end of the part before it, and the expression is the end of the last part, or a
    /// negative number when a part is missing, overlaps the part before it or is out of order.
    /// For the parts <c>INVOICE#</c> and <c>#LINE#</c> it is
    /// <c>DiscriminatorPartEnd(discriminatorValue.S, DiscriminatorPartEnd(discriminatorValue.S, 0, "INVOICE#"), "#LINE#")</c>.
    /// </summary>
    private static string BuildPartsInOrderExpression(List<string> parts, string value)
    {
        var expression = "0";
        foreach (var part in parts)
        {
            expression = $"{DiscriminatorPartEndMethodName}({value}, {expression}, \"{part}\")";
        }

        return expression;
    }

    /// <summary>
    /// Whether the generated <c>MatchesEntity</c> of the entity calls <see cref="DiscriminatorPartEndMethodName"/>:
    /// a Complex pattern (own or exclusion) with at least two literal parts.
    /// </summary>
    private static bool UsesDiscriminatorPartEnd(EntityModel entity)
    {
        var disc = entity.Discriminator;
        if (disc == null || !disc.IsValid)
        {
            return false;
        }

        static bool HasTwoParts(string? pattern) =>
            IsComplexPattern(pattern) && pattern!.Split('*').Count(s => s.Length > 0) > 1;

        static IEnumerable<CompoundConstraint> Constraints(CompoundConstraint? constraint)
        {
            if (constraint == null)
            {
                yield break;
            }

            yield return constraint;
            foreach (var additional in constraint.AdditionalExclusions ?? new List<CompoundConstraint>())
            {
                yield return additional;
            }
        }

        if (disc.Strategy == DiscriminatorStrategy.Complex && HasTwoParts(disc.Pattern))
        {
            return true;
        }

        return disc.OverlappingPatterns.Any(e => HasTwoParts(e.Pattern))
            || Constraints(disc.CompoundConstraint).Any(c => HasTwoParts(c.ExactPattern ?? c.Pattern));
    }

    private static void GenerateDiscriminatorPartEndHelper(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Finds a literal part of a discriminator pattern at or after <paramref name=\"start\"/> and returns the index");
        sb.AppendLine("        /// after it, or -1 when <paramref name=\"start\"/> is negative or the part is not found. Ordinal comparison.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine($"        private static int {DiscriminatorPartEndMethodName}(string value, int start, string part)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (start < 0)");
        sb.AppendLine("                return -1;");
        sb.AppendLine();
        sb.AppendLine("            var index = value.IndexOf(part, start, global::System.StringComparison.Ordinal);");
        sb.AppendLine("            return index < 0 ? -1 : index + part.Length;");
        sb.AppendLine("        }");
    }

    /// <summary>
    /// Builds the conditions that make a text match a Complex pattern (see docs/reference/DiscriminatorPatternMatching.md),
    /// for the C# expression <paramref name="value"/> (a string). The conditions are meant to be joined with <c>&amp;&amp;</c>,
    /// or, when <paramref name="negated"/> is true, each of them is true when the text does NOT match for that reason and
    /// they are meant to be joined with <c>||</c>.
    /// The first part is a <c>StartsWith</c> (pattern that does not start with a wildcard), a later part is a <c>Contains</c>,
    /// or a positional <c>IndexOf</c> when the part also occurs in the first part (one-plus rule, trailing bare separator rule).
    /// For two or more parts one more condition places the parts in order and without overlap. When the pattern ends with a
    /// literal, the last condition is an <c>EndsWith</c> of the last part.
    /// </summary>
    private static List<string> BuildComplexConditions(string pattern, string value, bool negated)
    {
        var nonEmptySegments = pattern.Split('*').Where(s => s.Length > 0).ToList();
        var conditions = new List<string>();
        if (nonEmptySegments.Count == 0)
        {
            return conditions;
        }

        var not = negated ? "!" : string.Empty;
        var orderCondition = $"{BuildPartsInOrderExpression(nonEmptySegments, value)} {(negated ? "< 0" : ">= 0")}";

        if (!pattern.StartsWith("*", StringComparison.Ordinal))
        {
            var prefixSegment = nonEmptySegments[0];
            conditions.Add($"{not}{value}.StartsWith(\"{prefixSegment}\", global::System.StringComparison.Ordinal)");

            // Ordering and non-overlap of the literal parts. It follows the StartsWith check and comes
            // before every IndexOf, which needs a key that is longer than the first part.
            if (nonEmptySegments.Count > 1)
            {
                conditions.Add(orderCondition);
            }

            for (int i = 1; i < nonEmptySegments.Count; i++)
            {
                var segment = nonEmptySegments[i];
                bool isLastSegment = (i == nonEmptySegments.Count - 1);
                bool patternEndsWithLiteral = !pattern.EndsWith("*", StringComparison.Ordinal);
                bool isTrailingBareSeparator = isLastSegment && patternEndsWithLiteral;

                if (prefixSegment.Contains(segment))
                {
                    var indexOf = $"{value}.IndexOf(\"{segment}\", {prefixSegment.Length + 1}, global::System.StringComparison.Ordinal)";
                    if (isTrailingBareSeparator)
                    {
                        // Trailing bare separator: the pattern ends with this literal (e.g., "EMPLOYEE#*#").
                        // The separator IS the expected terminal character, so we only check that it exists
                        // after the prefix, with no Length-1 constraint, which would reject values where the
                        // separator is the last character.
                        conditions.Add(negated ? $"{indexOf} < 0" : $"{indexOf} >= 0");
                    }
                    else
                    {
                        // Non-trailing bare separator: positional check with one-plus wildcard semantics.
                        // Offset +1 ensures the first wildcard is at least 1 char; the Length-1 bound ensures the
                        // following wildcard also matches at least 1 char.
                        conditions.Add(negated
                            ? $"{indexOf} < 0 || {indexOf} >= {value}.Length - 1"
                            : $"{indexOf} >= 0 && {indexOf} < {value}.Length - 1");
                    }
                }
                else
                {
                    // Meaningful segment: standard Contains
                    conditions.Add($"{not}{value}.Contains(\"{segment}\")");
                }
            }
        }
        else
        {
            // Pattern starts with a wildcard: all segments use Contains, then the order of the parts
            foreach (var segment in nonEmptySegments)
            {
                conditions.Add($"{not}{value}.Contains(\"{segment}\")");
            }

            if (nonEmptySegments.Count > 1)
            {
                conditions.Add(orderCondition);
            }
        }

        // End of the key: a pattern that ends with a literal (no trailing wildcard) needs a key that ends with its
        // last literal part, exactly as written in the pattern ("USER#*#PROFILE" needs "#PROFILE")
        if (!pattern.EndsWith("*", StringComparison.Ordinal))
        {
            conditions.Add($"{not}{value}.EndsWith(\"{nonEmptySegments[nonEmptySegments.Count - 1]}\", global::System.StringComparison.Ordinal)");
        }

        return conditions;
    }

    /// <summary>
    /// Whether the pattern has the Complex shape (several wildcards, or one inside the text), the shape that
    /// <see cref="BuildComplexConditions"/> handles.
    /// </summary>
    private static bool IsComplexPattern(string? pattern) =>
        !string.IsNullOrEmpty(pattern) && DiscriminatorAnalyzer.DeterminePatternStrategy(pattern!) == DiscriminatorStrategy.Complex;

    /// <summary>
    /// Generates code for a Complex pattern (multi-wildcard) discriminator check.
    /// Decomposes the pattern into a StartsWith check for the first segment, Contains checks for each internal
    /// segment and, for two or more segments, a check that the segments are in order and do not overlap.
    /// </summary>
    /// <param name="sb">The StringBuilder to append to.</param>
    /// <param name="pattern">The complex pattern string (e.g., "INVOICE#*#LINE#*").</param>
    /// <param name="mode">"return" generates a return statement; "negated" generates return false if not matching.</param>
    private static void GenerateComplexPatternCheck(StringBuilder sb, string pattern, string mode)
    {
        var conditions = BuildComplexConditions(pattern, "discriminatorValue.S", mode == "negated");

        if (conditions.Count == 0)
        {
            if (mode == "return")
            {
                sb.AppendLine("            return true;");
            }
            return;
        }

        if (mode == "return")
        {
            sb.AppendLine($"            return {string.Join(" && ", conditions)};");
        }
        else if (mode == "negated")
        {
            sb.AppendLine($"            if ({string.Join(" || ", conditions)})");
            sb.AppendLine("                return false;");
        }
    }

    /// <summary>
    /// Generates an exclusion guard for a Complex-strategy pattern.
    /// If the discriminator value matches the more-specific pattern (all segments, in order), returns false.
    /// </summary>
    /// <param name="sb">The StringBuilder to append to.</param>
    /// <param name="pattern">The complex pattern string (e.g., "INVOICE#*#LINE#*").</param>
    private static void GenerateComplexExclusionCheck(StringBuilder sb, string pattern)
    {
        var conditions = BuildComplexConditions(pattern, "discriminatorValue.S", negated: false);
        if (conditions.Count == 0)
        {
            return;
        }

        sb.AppendLine($"            if ({string.Join(" && ", conditions)})");
        sb.AppendLine("                return false;");
    }

    /// <summary>
    /// The text that makes a guard exact: " &amp;&amp; " and the conditions that say the text matches the complete Complex
    /// pattern, or an empty text when the pattern is not Complex (its single literal check is exact already).
    /// A guard that fires when "literal check &amp;&amp; exact conditions" holds fires exactly when the text matches the pattern.
    /// </summary>
    private static string ExactMatchSuffix(string? pattern, string value) =>
        IsComplexPattern(pattern)
            ? " && " + string.Join(" && ", BuildComplexConditions(pattern!, value, negated: false))
            : string.Empty;

    private static void GenerateKeyAttributeOnlyCheck(StringBuilder sb, EntityModel entity, string comment)
    {
        sb.AppendLine($"            // {comment}");
        GenerateKeyPresenceChecks(sb, entity);
        sb.AppendLine("            return true;");
    }

    private static void GenerateKeyPresenceChecks(StringBuilder sb, EntityModel entity)
    {
        var pkProperty = entity.PartitionKeyProperty;
        if (pkProperty != null)
        {
            sb.AppendLine($"            if (!item.ContainsKey(\"{pkProperty.AttributeName}\"))");
            sb.AppendLine("                return false;");
        }

        var skProperty = entity.SortKeyProperty;
        if (skProperty != null)
        {
            sb.AppendLine($"            if (!item.ContainsKey(\"{skProperty.AttributeName}\"))");
            sb.AppendLine("                return false;");
        }

        sb.AppendLine();
    }

    private static void GenerateGetEntityMetadataMethod(StringBuilder sb, EntityModel entity, MappingTarget target)
    {
        // Find partition key, sort key, and TTL properties
        var partitionKeyProperty = entity.Properties.FirstOrDefault(p => p.IsPartitionKey);
        var sortKeyProperty = entity.Properties.FirstOrDefault(p => p.IsSortKey);
        var ttlProperty = entity.Properties.FirstOrDefault(p => p.ComplexType?.IsTtl == true);

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Gets metadata about the entity structure for future LINQ support.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        public static EntityMetadata GetEntityMetadata()");
        sb.AppendLine("        {");
        sb.AppendLine("            return new EntityMetadata");
        sb.AppendLine("            {");
        sb.AppendLine($"                TableName = \"{entity.TableName}\",");

        if (!string.IsNullOrEmpty(entity.EntityDiscriminator))
        {
            sb.AppendLine($"                EntityDiscriminator = \"{entity.EntityDiscriminator}\",");
        }

        sb.AppendLine($"                IsMultiItemEntity = false,");

        // Add partition key attribute name and type
        if (partitionKeyProperty != null)
        {
            sb.AppendLine($"                PartitionKeyAttributeName = \"{partitionKeyProperty.AttributeName}\",");
            sb.AppendLine($"                PartitionKeyAttributeType = \"{GetDynamoDbAttributeType(partitionKeyProperty.PropertyType, partitionKeyProperty.Format)}\",");
        }

        // Add sort key attribute name and type
        if (sortKeyProperty != null)
        {
            sb.AppendLine($"                SortKeyAttributeName = \"{sortKeyProperty.AttributeName}\",");
            sb.AppendLine($"                SortKeyAttributeType = \"{GetDynamoDbAttributeType(sortKeyProperty.PropertyType, sortKeyProperty.Format)}\",");
        }

        // Add TTL attribute name
        if (ttlProperty != null)
        {
            sb.AppendLine($"                TtlAttributeName = \"{ttlProperty.AttributeName}\",");
        }
        sb.AppendLine("                Properties = new PropertyMetadata[]");
        sb.AppendLine("                {");

        // Generate property metadata
        foreach (var property in entity.Properties.Where(p => p.HasAttributeMapping))
        {
            PropertyMappingEmitter.EmitPropertyMetadata(sb, property, target, MetadataMode.Entity);
        }

        sb.AppendLine("                },");
        sb.AppendLine("                Indexes = new IndexMetadata[]");
        sb.AppendLine("                {");

        // Generate index metadata
        foreach (var index in entity.Indexes)
        {
            PropertyMappingEmitter.EmitIndexMetadata(sb, index, target, MetadataMode.Entity);
        }

        sb.AppendLine("                },");
        sb.AppendLine("                Relationships = new RelationshipMetadata[]");
        sb.AppendLine("                {");

        // Generate relationship metadata
        foreach (var relationship in entity.Relationships)
        {
            GenerateRelationshipMetadata(sb, relationship);
        }

        sb.AppendLine("                }");
        sb.AppendLine("            };");
        sb.AppendLine("        }");
    }

    private static void GenerateRequiresWriteTransactionProperty(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Gets whether this entity type requires write operations within a transaction.");
        sb.AppendLine("        /// When true, Put, Update, Delete, and BatchWrite operations will throw");
        sb.AppendLine("        /// <see cref=\"InvalidOperationException\"/> unless performed within a TransactWrite operation.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine($"        public static bool RequiresWriteTransaction => {entity.RequiresWriteTransaction.ToString().ToLowerInvariant()};");
    }

    /// <summary>
    /// Generates the ExtractSortKeyPrefix helper method for recursive composite entity assembly.
    /// This method extracts the prefix portion of a sort key based on a wildcard pattern.
    /// </summary>
    private static void GenerateExtractSortKeyPrefixHelper(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Extracts the sort key prefix from a full sort key based on a wildcard pattern.");
        sb.AppendLine("        /// Used for grouping items during recursive composite entity assembly.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <param name=\"sortKey\">The full sort key value.</param>");
        sb.AppendLine("        /// <param name=\"pattern\">The wildcard pattern (e.g., \"INVOICE#*#LINE#*\").</param>");
        sb.AppendLine("        /// <returns>The prefix portion of the sort key that identifies the parent entity.</returns>");
        sb.AppendLine("        private static string ExtractSortKeyPrefix(string sortKey, string pattern)");
        sb.AppendLine("        {");
        sb.AppendLine("            // Find the position of the first wildcard in the pattern");
        sb.AppendLine("            var wildcardIndex = pattern.IndexOf('*');");
        sb.AppendLine("            if (wildcardIndex <= 0)");
        sb.AppendLine("            {");
        sb.AppendLine("                // No wildcard or wildcard at start - return the full sort key");
        sb.AppendLine("                return sortKey;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            // Get the static prefix before the first wildcard");
        sb.AppendLine("            var staticPrefix = pattern.Substring(0, wildcardIndex);");
        sb.AppendLine();
        sb.AppendLine("            // Find the delimiter (character before the wildcard)");
        sb.AppendLine("            var delimiter = pattern[wildcardIndex - 1];");
        sb.AppendLine();
        sb.AppendLine("            // Find the end of the first dynamic segment in the sort key");
        sb.AppendLine("            // The prefix ends at the next delimiter after the static prefix");
        sb.AppendLine("            var prefixEndIndex = sortKey.IndexOf(delimiter, staticPrefix.Length);");
        sb.AppendLine("            if (prefixEndIndex < 0)");
        sb.AppendLine("            {");
        sb.AppendLine("                // No delimiter found - return the full sort key");
        sb.AppendLine("                return sortKey;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            // Find the next segment after the first wildcard value");
        sb.AppendLine("            // This gives us the unique prefix for this child entity");
        sb.AppendLine("            var nextDelimiterIndex = sortKey.IndexOf(delimiter, prefixEndIndex + 1);");
        sb.AppendLine("            if (nextDelimiterIndex < 0)");
        sb.AppendLine("            {");
        sb.AppendLine("                // No more delimiters - return up to the end");
        sb.AppendLine("                return sortKey;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            // Return the prefix including the first dynamic segment");
        sb.AppendLine("            return sortKey.Substring(0, nextDelimiterIndex);");
        sb.AppendLine("        }");
    }

    private static void GenerateRelationshipMetadata(StringBuilder sb, RelationshipModel relationship)
    {
        sb.AppendLine("                    new RelationshipMetadata");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        PropertyName = \"{relationship.PropertyName}\",");
        sb.AppendLine($"                        SortKeyPattern = \"{relationship.SortKeyPattern ?? string.Empty}\",");

        if (!string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine($"                        EntityType = typeof({relationship.EntityType}),");
        }

        sb.AppendLine($"                        IsCollection = {relationship.IsCollection.ToString().ToLowerInvariant()}");
        sb.AppendLine("                    },");
    }

    private static bool IsComplexType(string typeName)
    {
        var baseType = GetBaseType(typeName);
        var primitiveTypes = new[]
        {
            "string", "int", "long", "double", "float", "decimal", "bool", "DateTime", "DateTimeOffset",
            "Guid", "byte[]", "System.String", "System.Int32", "System.Int64", "System.Double",
            "System.Single", "System.Decimal", "System.Boolean", "System.DateTime", "System.DateTimeOffset",
            "System.Guid", "System.Byte[]", "Ulid", "System.Ulid", "object"
        };

        return !primitiveTypes.Contains(baseType);
    }

    private static void GenerateRelatedEntityMapping(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine("            // Populate related entity properties based on sort key patterns");

        var sortKeyProperty = entity.SortKeyProperty;
        if (sortKeyProperty == null)
        {
            sb.AppendLine("            // No sort key defined - cannot map related entities");
            return;
        }

        foreach (var relationship in entity.Relationships)
        {
            // Skip relationships with unresolved sort key patterns (bare [RelatedEntity] that failed resolution)
            if (string.IsNullOrEmpty(relationship.SortKeyPattern))
                continue;

            sb.AppendLine();
            sb.AppendLine($"            // Map related entity: {relationship.PropertyName}");

            if (relationship.IsCollection)
            {
                GenerateRelatedEntityCollectionMapping(sb, entity, relationship, sortKeyProperty);
            }
            else
            {
                GenerateRelatedEntitySingleMapping(sb, entity, relationship, sortKeyProperty);
            }
        }
    }

    private static void GenerateRelatedEntityCollectionMapping(StringBuilder sb, EntityModel entity, RelationshipModel relationship, PropertyModel sortKeyProperty)
    {
        var elementType = GetCollectionElementType(relationship.PropertyType);

        sb.AppendLine($"            var {relationship.PropertyName.ToLowerInvariant()}Items = new List<{elementType}>();");
        
        // If child entity has relationships, we need to track which items belong to each child
        // for recursive assembly
        if (relationship.ChildEntityHasRelationships && !string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine($"            // Child entity {relationship.EntityType} has nested relationships - prepare for recursive assembly");
            sb.AppendLine($"            var {relationship.PropertyName.ToLowerInvariant()}ItemGroups = new Dictionary<string, List<Dictionary<string, AttributeValue>>>();");
        }
        
        sb.AppendLine("            foreach (var item in items)");
        sb.AppendLine("            {");
        sb.AppendLine($"                if (item.TryGetValue(\"{sortKeyProperty.AttributeName}\", out var sortKeyValue))");
        sb.AppendLine("                {");
        sb.AppendLine("                    var sortKey = sortKeyValue.S != null ? sortKeyValue.S : string.Empty;");

        // Generate pattern matching logic
        GenerateSortKeyPatternMatching(sb, relationship.SortKeyPattern);

        sb.AppendLine("                    {");

        if (!string.IsNullOrEmpty(relationship.EntityType))
        {
            // Use specific entity type for mapping - no MatchesEntity check, use try/catch instead
            sb.AppendLine($"                        // Map to specific entity type: {relationship.EntityType}");
            sb.AppendLine("                        try");
            sb.AppendLine("                        {");
            
            if (relationship.ChildEntityHasRelationships)
            {
                // For entities with nested relationships, we need to:
                // 1. Extract the child's sort key prefix to group items
                // 2. Collect all items that belong to this child entity
                // 3. Later, call the child's multi-item FromDynamoDb for recursive assembly
                sb.AppendLine($"                            // Extract child entity's sort key prefix for grouping");
                sb.AppendLine($"                            var childSortKeyPrefix = ExtractSortKeyPrefix(sortKey, \"{relationship.SortKeyPattern}\");");
                sb.AppendLine($"                            if (!{relationship.PropertyName.ToLowerInvariant()}ItemGroups.ContainsKey(childSortKeyPrefix))");
                sb.AppendLine($"                            {{");
                sb.AppendLine($"                                {relationship.PropertyName.ToLowerInvariant()}ItemGroups[childSortKeyPrefix] = new List<Dictionary<string, AttributeValue>>();");
                sb.AppendLine($"                            }}");
                sb.AppendLine($"                            {relationship.PropertyName.ToLowerInvariant()}ItemGroups[childSortKeyPrefix].Add(item);");
            }
            else
            {
                // Simple case - no nested relationships, just deserialize the single item
                sb.AppendLine($"                            var relatedEntity = {relationship.EntityType}.FromDynamoDb<{relationship.EntityType}>(item, options);");
                sb.AppendLine($"                            {relationship.PropertyName.ToLowerInvariant()}Items.Add(relatedEntity);");
            }
            
            sb.AppendLine("                        }");
            sb.AppendLine("                        catch (Exception ex)");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                \"Failed to deserialize related entity {{EntityType}} with sort key {{SortKey}}: {{Error}}\",");
            sb.AppendLine($"                                \"{relationship.EntityType}\", {SortKeyLogExpression(entity, relationship)}, ex.Message);");
            sb.AppendLine("                            // Skip this item and continue processing");
            sb.AppendLine("                        }");
        }
        else
        {
            // Generic mapping - use inferred element type for deserialization
            sb.AppendLine($"                        // Map related entity using inferred type: {elementType}");
            sb.AppendLine("                        try");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            var relatedEntity = {elementType}.FromDynamoDb<{elementType}>(item, options);");
            sb.AppendLine($"                            {relationship.PropertyName.ToLowerInvariant()}Items.Add(relatedEntity);");
            sb.AppendLine("                        }");
            sb.AppendLine("                        catch (Exception ex)");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                \"Failed to deserialize related entity {{EntityType}} with sort key {{SortKey}}: {{Error}}\",");
            sb.AppendLine($"                                \"{elementType}\", {SortKeyLogExpression(entity, relationship)}, ex.Message);");
            sb.AppendLine("                        }");
        }

        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        
        // If child entity has relationships, perform recursive assembly
        if (relationship.ChildEntityHasRelationships && !string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine();
            sb.AppendLine($"            // Recursive assembly: populate nested relationships for each {relationship.EntityType}");
            sb.AppendLine($"            foreach (var group in {relationship.PropertyName.ToLowerInvariant()}ItemGroups)");
            sb.AppendLine("            {");
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    // Use multi-item FromDynamoDb to recursively assemble the child entity with its nested relationships");
            sb.AppendLine($"                    var childItems = group.Value;");
            sb.AppendLine($"                    if (childItems.Count > 0)");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        var relatedEntity = {relationship.EntityType}.FromDynamoDb<{relationship.EntityType}>(childItems, options);");
            sb.AppendLine($"                        {relationship.PropertyName.ToLowerInvariant()}Items.Add(relatedEntity);");
            sb.AppendLine("                    }");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            sb.AppendLine($"                    options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                        \"Failed to recursively assemble related entity {{EntityType}}: {{Error}}\",");
            sb.AppendLine($"                        \"{relationship.EntityType}\", ex.Message);");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
        
        sb.AppendLine($"            entity.{PropertyMappingEmitter.EscapePropertyName(relationship.PropertyName, includeDynamoDbReservedWords: false)} = {relationship.PropertyName.ToLowerInvariant()}Items;");
    }

    private static void GenerateRelatedEntitySingleMapping(StringBuilder sb, EntityModel entity, RelationshipModel relationship, PropertyModel sortKeyProperty)
    {
        var propertyType = relationship.EntityType != null ? relationship.EntityType : GetBaseType(relationship.PropertyType);

        // If child entity has relationships, we need to collect items for recursive assembly
        if (relationship.ChildEntityHasRelationships && !string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine($"            // Child entity {relationship.EntityType} has nested relationships - collect items for recursive assembly");
            sb.AppendLine($"            var {relationship.PropertyName.ToLowerInvariant()}Items = new List<Dictionary<string, AttributeValue>>();");
            sb.AppendLine($"            string? {relationship.PropertyName.ToLowerInvariant()}SortKeyPrefix = null;");
        }

        sb.AppendLine("            foreach (var item in items)");
        sb.AppendLine("            {");
        sb.AppendLine($"                if (item.TryGetValue(\"{sortKeyProperty.AttributeName}\", out var sortKeyValue))");
        sb.AppendLine("                {");
        sb.AppendLine("                    var sortKey = sortKeyValue.S != null ? sortKeyValue.S : string.Empty;");

        // Generate pattern matching logic
        GenerateSortKeyPatternMatching(sb, relationship.SortKeyPattern);

        sb.AppendLine("                    {");

        if (!string.IsNullOrEmpty(relationship.EntityType))
        {
            // Use specific entity type for mapping - no MatchesEntity check, use try/catch instead
            sb.AppendLine($"                        // Map to specific entity type: {relationship.EntityType}");
            sb.AppendLine("                        try");
            sb.AppendLine("                        {");
            
            if (relationship.ChildEntityHasRelationships)
            {
                // For entities with nested relationships, collect items for later recursive assembly
                sb.AppendLine($"                            // Collect items for recursive assembly");
                sb.AppendLine($"                            if ({relationship.PropertyName.ToLowerInvariant()}SortKeyPrefix == null)");
                sb.AppendLine($"                            {{");
                sb.AppendLine($"                                {relationship.PropertyName.ToLowerInvariant()}SortKeyPrefix = ExtractSortKeyPrefix(sortKey, \"{relationship.SortKeyPattern}\");");
                sb.AppendLine($"                            }}");
                sb.AppendLine($"                            {relationship.PropertyName.ToLowerInvariant()}Items.Add(item);");
            }
            else
            {
                sb.AppendLine($"                            entity.{PropertyMappingEmitter.EscapePropertyName(relationship.PropertyName, includeDynamoDbReservedWords: false)} = {relationship.EntityType}.FromDynamoDb<{relationship.EntityType}>(item, options);");
                sb.AppendLine("                            break; // Found the related entity");
            }
            
            sb.AppendLine("                        }");
            sb.AppendLine("                        catch (Exception ex)");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                \"Failed to deserialize related entity {{EntityType}} with sort key {{SortKey}}: {{Error}}\",");
            sb.AppendLine($"                                \"{relationship.EntityType}\", {SortKeyLogExpression(entity, relationship)}, ex.Message);");
            sb.AppendLine("                            // Skip this item and continue processing");
            sb.AppendLine("                        }");
        }
        else
        {
            // Generic mapping - use inferred type for deserialization
            sb.AppendLine($"                        // Map related entity using inferred type: {propertyType}");
            sb.AppendLine("                        try");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            entity.{PropertyMappingEmitter.EscapePropertyName(relationship.PropertyName, includeDynamoDbReservedWords: false)} = {propertyType}.FromDynamoDb<{propertyType}>(item, options);");
            sb.AppendLine("                        }");
            sb.AppendLine("                        catch (Exception ex)");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                                \"Failed to deserialize related entity {{EntityType}} with sort key {{SortKey}}: {{Error}}\",");
            sb.AppendLine($"                                \"{propertyType}\", {SortKeyLogExpression(entity, relationship)}, ex.Message);");
            sb.AppendLine("                        }");
            sb.AppendLine("                        break; // Found the related entity");
        }

        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        
        // If child entity has relationships, perform recursive assembly
        if (relationship.ChildEntityHasRelationships && !string.IsNullOrEmpty(relationship.EntityType))
        {
            sb.AppendLine();
            sb.AppendLine($"            // Recursive assembly: populate nested relationships for {relationship.EntityType}");
            sb.AppendLine($"            if ({relationship.PropertyName.ToLowerInvariant()}Items.Count > 0)");
            sb.AppendLine("            {");
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine($"                    entity.{PropertyMappingEmitter.EscapePropertyName(relationship.PropertyName, includeDynamoDbReservedWords: false)} = {relationship.EntityType}.FromDynamoDb<{relationship.EntityType}>({relationship.PropertyName.ToLowerInvariant()}Items, options);");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (Exception ex)");
            sb.AppendLine("                {");
            sb.AppendLine($"                    options?.Logger?.LogWarning(Oproto.FluentDynamoDb.Logging.LogEventIds.RelatedEntityMappingFailed,");
            sb.AppendLine($"                        \"Failed to recursively assemble related entity {{EntityType}}: {{Error}}\",");
            sb.AppendLine($"                        \"{relationship.EntityType}\", ex.Message);");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
        }
    }

    private static void GenerateSortKeyPatternMatching(StringBuilder sb, string? sortKeyPattern)
    {
        if (string.IsNullOrEmpty(sortKeyPattern))
            return;

        if (sortKeyPattern.Contains("*"))
        {
            // AOT-safe: emit string.Split + segment comparison instead of Regex.IsMatch
            // Pattern like "INVOICE#*#LINE#*" should match "INVOICE#INV-001#LINE#1"
            var delimiter = InferDelimiterFromPattern(sortKeyPattern);
            var patternSegments = sortKeyPattern.Split(new[] { delimiter }, StringSplitOptions.None);
            var conditions = new List<string>();
            conditions.Add($"_seg.Length == {patternSegments.Length}");
            for (int i = 0; i < patternSegments.Length; i++)
            {
                if (patternSegments[i] != "*")
                    conditions.Add($"_seg[{i}] == \"{patternSegments[i]}\"");
            }
            var charLiteral = delimiter == "\\" ? "'\\\\'" :
                              delimiter == "'" ? "'\\''" :
                              $"'{delimiter}'";
            sb.AppendLine($"                    var _seg = sortKey.Split({charLiteral});");
            sb.AppendLine($"                    if ({string.Join(" && ", conditions)})");
        }
        else
        {
            // Exact pattern matching
            sb.AppendLine($"                    if (sortKey == \"{sortKeyPattern}\" || sortKey.StartsWith(\"{sortKeyPattern}#\", global::System.StringComparison.Ordinal))");
        }
    }

    /// <summary>
    /// Emits AOT-safe wildcard pattern matching code using string.Split + segment comparison.
    /// Replaces Regex.IsMatch emission with plain string operations that are fully AOT-compatible.
    /// 
    /// Opens a block scope { } and an if block. The caller is responsible for:
    /// 1. Emitting the inner logic (what happens when the pattern matches)
    /// 2. Closing the if block with AppendLine($"{indent}    }}")
    /// 3. Closing the block scope with AppendLine($"{indent}}}")
    /// 
    /// Example output for pattern "INVOICE#*#LINE#*" with indent "                    ":
    /// <code>
    ///                     {
    ///                         var _seg = sortKey.Split('#');
    ///                         if (_seg.Length == 4 &amp;&amp; _seg[0] == "INVOICE" &amp;&amp; _seg[2] == "LINE")
    ///                         {
    /// </code>
    /// </summary>
    /// <param name="sb">The StringBuilder to append generated code to.</param>
    /// <param name="indent">The indentation string for the current code level.</param>
    /// <param name="sortKeyVariable">The variable name holding the sort key value (e.g., "sortKey").</param>
    /// <param name="wildcardPattern">The wildcard pattern to match (e.g., "INVOICE#*#LINE#*").</param>
    private static void EmitWildcardPatternMatch(StringBuilder sb, string indent, string sortKeyVariable, string wildcardPattern)
    {
        var delimiter = InferDelimiterFromPattern(wildcardPattern);
        var segments = wildcardPattern.Split(new[] { delimiter }, StringSplitOptions.None);

        // Build the condition: check segment count + all literal segments
        var conditions = new List<string>();
        conditions.Add($"_seg.Length == {segments.Length}");

        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i] != "*")
            {
                conditions.Add($"_seg[{i}] == \"{segments[i]}\"");
            }
        }

        // Escape the delimiter for the char literal in generated code
        var charLiteral = delimiter == "\\" ? "'\\\\'" :
                          delimiter == "'" ? "'\\''" :
                          $"'{delimiter}'";

        // Emit block-scoped code for collision-free variable reuse
        sb.AppendLine($"{indent}{{");
        sb.AppendLine($"{indent}    var _seg = {sortKeyVariable}.Split({charLiteral});");
        sb.AppendLine($"{indent}    if ({string.Join(" && ", conditions)})");
        sb.AppendLine($"{indent}    {{");
    }

    /// <summary>
    /// Converts a wildcard pattern (using * as wildcard) to a regex pattern.
    /// For example: "INVOICE#*#LINE#*" becomes "^INVOICE#[^#]*#LINE#[^#]*$"
    /// The delimiter is inferred from the pattern (defaults to # if not found).
    /// </summary>
    /// <remarks>
    /// No longer used in code generation — emission sites now use <see cref="EmitWildcardPatternMatch"/>
    /// which emits AOT-safe string.Split + segment comparison. Retained for test backward compatibility.
    /// </remarks>
    [System.Obsolete("No longer used in code generation. Retained for test backward compatibility.")]
    internal static string ConvertWildcardPatternToRegex(string wildcardPattern)
    {
        // Infer the delimiter from the pattern by looking at the character before the first *
        var delimiter = InferDelimiterFromPattern(wildcardPattern);
        var escapedDelimiter = System.Text.RegularExpressions.Regex.Escape(delimiter);
        
        // Escape regex special characters except *
        var escaped = System.Text.RegularExpressions.Regex.Escape(wildcardPattern);
        
        // Replace escaped \* with regex pattern that matches any characters except the delimiter
        // This ensures each wildcard matches a single segment
        var regexPattern = escaped.Replace("\\*", $"[^{escapedDelimiter}]*");
        
        // Anchor the pattern to match the entire string
        return "^" + regexPattern + "$";
    }

    /// <summary>
    /// Infers the delimiter character from a wildcard pattern.
    /// Looks for the character immediately before the first * in the pattern.
    /// Defaults to '#' if no delimiter can be inferred.
    /// </summary>
    internal static string InferDelimiterFromPattern(string pattern)
    {
        var wildcardIndex = pattern.IndexOf('*');
        if (wildcardIndex > 0)
        {
            // The character before * is likely the delimiter
            return pattern[wildcardIndex - 1].ToString();
        }
        
        // Default to # if we can't infer
        return "#";
    }

    /// <summary>
    /// Matches a sort key against a wildcard pattern using string.Split and segment comparison.
    /// This is the runtime-equivalent logic that EmitWildcardPatternMatch will later emit as
    /// generated code. It uses only plain string operations (Split, Length, equality) — no regex.
    /// 
    /// The pattern is split by its inferred delimiter. Each segment is either a literal (must match
    /// exactly) or a wildcard "*" (matches any single segment). The sort key must have exactly the
    /// same number of segments as the pattern, and all literal segments must match.
    /// </summary>
    internal static bool MatchesWildcardPattern(string sortKey, string pattern)
    {
        var delimiter = InferDelimiterFromPattern(pattern);
        var patternSegments = pattern.Split(new[] { delimiter }, StringSplitOptions.None);
        var sortKeySegments = sortKey.Split(new[] { delimiter }, StringSplitOptions.None);

        if (patternSegments.Length != sortKeySegments.Length) return false;

        for (int i = 0; i < patternSegments.Length; i++)
        {
            if (patternSegments[i] != "*" && patternSegments[i] != sortKeySegments[i])
                return false;
        }

        return true;
    }

    private static void GenerateComputedKeyLogic(StringBuilder sb, EntityModel entity, PropertyModel computedProperty)
    {
        var entityProperties = entity.Properties;
        var computedKey = computedProperty.ComputedKey!;
        var propertyName = computedProperty.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);

        if (computedKey.HasCustomFormat)
        {
            // Use custom format string. ScalarConversionEmitter.KeyFormatArgument and KeyFormatCall choose the
            // text of every component and the culture, the same code that Keys.Pk/Keys.Sk use (issue #326).
            var specifierIndices = FormatSpecifierHelper.GetIndicesWithFormatSpecifiers(computedKey.Format);
            var anySpecifier = FormatSpecifierHelper.HasAnyFormatSpecifier(computedKey.Format);
            var formatArgs = string.Join(", ", computedKey.SourceProperties.Select((sp, idx) =>
            {
                var expr = $"typedEntity.{EscapePropertyName(sp)}";
                var sourceProperty = entityProperties.FirstOrDefault(p => p.PropertyName == sp);
                if (sourceProperty == null)
                {
                    return expr;
                }
                // Strict: the Kind of a DateTime component is checked before the key text is built (the text itself does not change)
                expr = DateTimeKindCheck.ForKeyComponent(entity, sourceProperty)?.Require(expr) ?? expr;
                return ScalarConversionEmitter.KeyFormatArgument(expr, sourceProperty.PropertyType,
                    specifierIndices.Contains(idx), ScalarConversionEmitter.KeyFormatSide.Mapper);
            }));
            sb.AppendLine($"            typedEntity.{escapedPropertyName} = {ScalarConversionEmitter.KeyFormatCall(computedKey.Format!, formatArgs, anySpecifier)};");
        }
        else
        {
            // Use separator-based concatenation with proper type conversion via ScalarConversionEmitter.KeyTextWrite
            var sourceValues = string.Join($" + \"{computedKey.Separator}\" + ", computedKey.SourceProperties.Select(sp =>
            {
                var sourceProperty = entityProperties.FirstOrDefault(p => p.PropertyName == sp);
                var expr = $"typedEntity.{EscapePropertyName(sp)}";
                if (sourceProperty != null)
                {
                    expr = DateTimeKindCheck.ForKeyComponent(entity, sourceProperty)?.Require(expr) ?? expr;
                    return ScalarConversionEmitter.KeyTextWrite(expr, sourceProperty.PropertyType);
                }
                return expr;
            }));
            sb.AppendLine($"            typedEntity.{escapedPropertyName} = {sourceValues};");
        }
    }

    private static void GenerateEncryptedPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        var cacheTtlSeconds = property.Security?.EncryptionConfig?.CacheTtlSeconds ?? 300;
        var keyAlias = property.Security?.EncryptionConfig?.KeyAlias;

        sb.AppendLine($"            // Encrypt {propertyName}");
        sb.AppendLine("            if (fieldEncryptor != null)");
        sb.AppendLine("            {");

        // Handle nullable properties
        if (property.CanBeNullOnWrite)
        {
            sb.AppendLine($"                if (typedEntity.{escapedPropertyName} != null)");
            sb.AppendLine("                {");
        }

        // Convert property value to bytes - use null-forgiving operator for nullable properties since we've already checked for null
        if (ScalarConversionEmitter.IsByteArray(GetBaseType(property.PropertyType)))
        {
            // A byte array is its own plaintext: a copy of the bytes, no text step (issue #279)
            sb.AppendLine($"                    var {propertyName}Plaintext = {ScalarConversionEmitter.EncryptedBytesWrite($"typedEntity.{EscapePropertyName(propertyName)}", property.CanBeNullOnWrite)};");
        }
        else
        {
            var propertyValueExpression = ScalarConversionEmitter.EncryptedTextWrite(
                GetBaseType(property.PropertyType),
                $"typedEntity.{EscapePropertyName(propertyName)}",
                nullForgiving: property.CanBeNullOnWrite,
                check: DateTimeKindCheck.ForProperty(entity, property),
                kind: property.DateTimeKind,
                format: property.Format,
                isEnum: property.IsEnum);
            sb.AppendLine($"                    var {propertyName}Plaintext = System.Text.Encoding.UTF8.GetBytes({propertyValueExpression});");
        }
        sb.AppendLine();

        // Create encryption context
        sb.AppendLine("                    var encryptionContext = new FieldEncryptionContext");
        sb.AppendLine("                    {");
        sb.AppendLine("                        ContextId = DynamoDbOperationContext.EncryptionContextId,");
        sb.AppendLine($"                        CacheTtlSeconds = {cacheTtlSeconds},");
        
        // Add KeyAlias if specified and non-empty/non-whitespace
        if (!string.IsNullOrWhiteSpace(keyAlias))
        {
            sb.AppendLine($"                        KeyAlias = \"{keyAlias}\",");
        }
        
        // Add EntityId for external blob storage path
        var partitionKeyProperty = entity.PartitionKeyProperty;
        if (partitionKeyProperty != null)
        {
            sb.AppendLine($"                        EntityId = typedEntity.{PropertyMappingEmitter.EscapePropertyName(partitionKeyProperty.PropertyName, includeDynamoDbReservedWords: false)}?.ToString()");
        }
        else
        {
            sb.AppendLine("                        EntityId = null");
        }
        
        sb.AppendLine("                    };");
        sb.AppendLine();

        // Call EncryptAsync. The exception of an encryptor can hold the plaintext, so it is replaced by one that names the
        // property and the type only (issue #349)
        sb.AppendLine($"                    byte[] {propertyName}Ciphertext;");
        sb.AppendLine("                    try");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        {propertyName}Ciphertext = await fieldEncryptor.EncryptAsync(");
        sb.AppendLine($"                            {propertyName}Plaintext,");
        sb.AppendLine($"                            \"{propertyName}\",");
        sb.AppendLine("                            encryptionContext,");
        sb.AppendLine("                            cancellationToken).ConfigureAwait(false);");
        sb.AppendLine("                    }");
        sb.AppendLine("                    catch (Exception encryptionFailure)");
        sb.AppendLine("                    {");
        sb.AppendLine($"                        throw DynamoDbMappingException.EncryptionFailed(\"{propertyName}\", encryptionFailure);");
        sb.AppendLine("                    }");
        sb.AppendLine();

        // Store as Binary (B) AttributeValue
        sb.AppendLine($"                    item[\"{attributeName}\"] = new AttributeValue {{ B = new MemoryStream({propertyName}Ciphertext) }};");

        if (property.CanBeNullOnWrite)
        {
            sb.AppendLine("                }");
        }

        sb.AppendLine("            }");
        sb.AppendLine("            else");
        sb.AppendLine("            {");
        sb.AppendLine($"                throw new InvalidOperationException(\"Property {propertyName} is marked with [Encrypted] but no IFieldEncryptor is configured. Add the Oproto.FluentDynamoDb.Encryption.Kms package and configure encryption.\");");
        sb.AppendLine("            }");
    }

    /// <summary>
    /// Computes the format string for a computed field based on its configuration.
    /// Called at compile time during metadata emission.
    /// </summary>
    /// <param name="computedKey">The computed key model containing separator and format information.</param>
    /// <param name="keyFormat">Optional key format model containing prefix information.</param>
    /// <param name="sourceProperties">Optional array of source property models for Format injection.
    /// When provided, each source property's DynamoDbAttribute.Format is injected into placeholders
    /// that do not already have an explicit format specifier.</param>
    /// <returns>A .NET composite format string for use with string.Format().</returns>
    internal static string ComputeFormatString(ComputedKeyModel computedKey, KeyFormatModel? keyFormat, PropertyModel[]? sourceProperties = null)
    {
        // 1. If explicit Format is specified, use it directly (highest priority)
        if (computedKey.HasCustomFormat)
            return computedKey.Format!;

        // 2. Build format from Separator (+ optional key Prefix)
        var sourceCount = computedKey.SourceProperties.Length;

        // Generate placeholders with source property Format injection
        var placeholders = new string[sourceCount];
        for (int i = 0; i < sourceCount; i++)
        {
            var sourceProperty = sourceProperties != null && sourceProperties.Length > i ? sourceProperties[i] : null;
            var sourceFormat = sourceProperty?.Format;

            // Inject source property's DynamoDbAttribute.Format if available and non-empty
            if (!string.IsNullOrEmpty(sourceFormat))
            {
                placeholders[i] = $"{{{i}:{sourceFormat}}}";
            }
            else
            {
                placeholders[i] = $"{{{i}}}";
            }
        }

        var formatString = string.Join(computedKey.Separator, placeholders);

        // Prepend key prefix if configured
        if (keyFormat != null && !string.IsNullOrEmpty(keyFormat.Prefix))
        {
            return $"{keyFormat.Prefix}{keyFormat.Separator}{formatString}";
        }

        return formatString;
    }

    /// <summary>
    /// Escapes a string for use in generated C# string literals (see <see cref="ScalarConversionEmitter.EscapeLiteralText"/>).
    /// </summary>
    internal static string EscapeString(string value)
    {
        return ScalarConversionEmitter.EscapeLiteralText(value);
    }

    /// <summary>
    /// Generates code to serialize a GeoLocation property to a spatial index string AttributeValue.
    /// Supports GeoHash, S2, and H3 spatial indexing systems.
    /// Optionally stores full-resolution coordinates as separate attributes.
    /// </summary>
    private static void GenerateGeoLocationPropertyToAttributeValue(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var attributeName = property.AttributeName;
        var propertyName = property.PropertyName;
        var escapedPropertyName = EscapePropertyName(propertyName);
        
        // Determine spatial index type (default to GeoHash for backward compatibility)
        var spatialIndexType = property.SpatialIndexType ?? "GeoHash";
        
        // Get precision/level/resolution based on index type
        string encodingCall;
        string indexTypeName;
        
        switch (spatialIndexType)
        {
            case "S2":
                var s2Level = property.S2Level ?? 16; // Default S2 level is 16
                encodingCall = $"ToS2Token({s2Level})";
                indexTypeName = "S2";
                break;
            
            case "H3":
                var h3Resolution = property.H3Resolution ?? 9; // Default H3 resolution is 9
                encodingCall = $"ToH3Index({h3Resolution})";
                indexTypeName = "H3";
                break;
            
            case "GeoHash":
            default:
                var geoHashPrecision = property.GeoHashPrecision ?? 6; // Default GeoHash precision is 6
                encodingCall = $"ToGeoHash({geoHashPrecision})";
                indexTypeName = "GeoHash";
                break;
        }

        // Check if coordinate storage is configured
        var hasCoordinateStorage = property.HasCoordinateStorage;
        
        if (hasCoordinateStorage)
        {
            sb.AppendLine($"            // Serialize GeoLocation property {propertyName} to {indexTypeName} with coordinate storage");
        }
        else
        {
            sb.AppendLine($"            // Serialize GeoLocation property {propertyName} to {indexTypeName}");
        }
        
        // Handle nullable GeoLocation
        if (property.IsNullable)
        {
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName} != null)");
            sb.AppendLine("            {");
            sb.AppendLine($"                var {propertyName.ToLowerInvariant()}Index = typedEntity.{escapedPropertyName}.Value.{encodingCall};");
            sb.AppendLine($"                item[\"{attributeName}\"] = new AttributeValue {{ S = {propertyName.ToLowerInvariant()}Index }};");
            
            // Add coordinate storage if configured
            if (hasCoordinateStorage)
            {
                sb.AppendLine($"                // Store full-resolution coordinates");
                sb.AppendLine($"                item[\"{property.LatitudeAttributeName}\"] = {ScalarConversionEmitter.GeoCoordinateAttributeValueWrite($"typedEntity.{escapedPropertyName}.Value.Latitude")};");
                sb.AppendLine($"                item[\"{property.LongitudeAttributeName}\"] = {ScalarConversionEmitter.GeoCoordinateAttributeValueWrite($"typedEntity.{escapedPropertyName}.Value.Longitude")};");
            }
            
            sb.AppendLine("            }");
        }
        else
        {
            // Check for default value (latitude and longitude both 0)
            sb.AppendLine($"            if (typedEntity.{escapedPropertyName}.Latitude != 0 || typedEntity.{escapedPropertyName}.Longitude != 0)");
            sb.AppendLine("            {");
            sb.AppendLine($"                var {propertyName.ToLowerInvariant()}Index = typedEntity.{escapedPropertyName}.{encodingCall};");
            sb.AppendLine($"                item[\"{attributeName}\"] = new AttributeValue {{ S = {propertyName.ToLowerInvariant()}Index }};");
            
            // Add coordinate storage if configured
            if (hasCoordinateStorage)
            {
                sb.AppendLine($"                // Store full-resolution coordinates");
                sb.AppendLine($"                item[\"{property.LatitudeAttributeName}\"] = {ScalarConversionEmitter.GeoCoordinateAttributeValueWrite($"typedEntity.{escapedPropertyName}.Latitude")};");
                sb.AppendLine($"                item[\"{property.LongitudeAttributeName}\"] = {ScalarConversionEmitter.GeoCoordinateAttributeValueWrite($"typedEntity.{escapedPropertyName}.Longitude")};");
            }
            
            sb.AppendLine("            }");
        }
    }

}
