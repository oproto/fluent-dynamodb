using Oproto.FluentDynamoDb.SourceGenerator.Models;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Generates Keys Only projection records for indexes with ProjectionType = KeysOnly.
/// These records contain only the key attributes (GSI/LSI keys + base table keys).
/// </summary>
internal static class KeysOnlyProjectionGenerator
{
    /// <summary>
    /// Generates a Keys Only projection record for an index.
    /// The record is generated as a nested type within the table class.
    /// </summary>
    /// <param name="sb">The StringBuilder to append to.</param>
    /// <param name="entity">The entity model containing the index.</param>
    /// <param name="index">The index model requiring Keys Only projection.</param>
    /// <param name="tableClassName">The table class name for the parent table.</param>
    public static void GenerateKeysOnlyProjectionRecord(
        StringBuilder sb,
        EntityModel entity,
        IndexModel index,
        string tableClassName)
    {
        var projectionName = $"{index.ResolvedPropertyName}KeysProjection";
        var indexType = index.IsGsi ? "GSI" : "LSI";
        
        // Collect all key properties for this projection
        var keyProperties = CollectKeyProperties(entity, index);
        
        sb.AppendLine();
        sb.AppendLine($"    /// <summary>");
        sb.AppendLine($"    /// Keys-only projection for the {index.IndexName} index.");
        sb.AppendLine($"    /// Contains the {indexType} keys ({GetIndexKeyDescription(index)}) and the base table keys ({GetTableKeyDescription(entity)}).");
        sb.AppendLine($"    /// </summary>");
        sb.AppendLine($"    /// <remarks>");
        sb.AppendLine($"    /// This is a read-only projection that implements <see cref=\"global::Oproto.FluentDynamoDb.Entities.IReadOnlyEntity\"/>");
        sb.AppendLine($"    /// and <see cref=\"global::Oproto.FluentDynamoDb.Entities.IProjectionModel{{TSelf}}\"/>.");
        sb.AppendLine($"    /// It can be used with QueryRequestBuilder (<c>Query&lt;{projectionName}&gt;().ToListAsync()</c>) to retrieve only key attributes from the index.");
        sb.AppendLine($"    /// The GetPartitionKey() and GetSortKey() methods return base table keys for entity lookup.");
        sb.AppendLine($"    /// </remarks>");
        // IProjectionModel<T> (not IDiscriminatedProjection<T>) on purpose: a keys-only index does not project the
        // entity discriminator attribute, so requesting or validating it would fail against DynamoDB.
        sb.AppendLine($"    public sealed record {projectionName} : global::Oproto.FluentDynamoDb.Entities.IProjectionModel<{projectionName}>, global::Oproto.FluentDynamoDb.Entities.IReadOnlyEntity");
        sb.AppendLine("    {");
        
        // Generate properties for each key
        foreach (var keyProp in keyProperties)
        {
            GenerateKeyProperty(sb, keyProp);
        }
        
        // Generate ProjectedAttributeNames static property
        sb.AppendLine();
        ProjectionExpressionGenerator.EmitProjectedAttributeNames(sb, keyProperties.Select(k => k.AttributeName).ToList(), "        ");
        
        // Generate FromDynamoDb method (non-generic)
        GenerateFromDynamoDbMethod(sb, projectionName, keyProperties);
        
        // Generate FromDynamoDb<TSelf> method (required by IReadOnlyEntity)
        GenerateGenericFromDynamoDbMethod(sb, projectionName, keyProperties);
        
        // Generate GetPartitionKey static method (required by IReadOnlyEntity)
        GenerateGetPartitionKeyMethod(sb, entity);
        
        // Generate GetEntityMetadata static method (required by IEntityMetadataProvider)
        GenerateGetEntityMetadataMethod(sb, entity, index, projectionName, keyProperties);
        
        // Generate instance methods for key access
        GenerateInstanceKeyMethods(sb, entity);
        
        sb.AppendLine("    }");
    }

    /// <summary>
    /// Collects all key properties needed for the Keys Only projection.
    /// For GSI: GSI partition key, GSI sort key (if any), base table partition key, base table sort key (if any)
    /// For LSI: Base table partition key, LSI sort key, base table sort key (if different from LSI sort key)
    /// </summary>
    private static List<KeyPropertyInfo> CollectKeyProperties(EntityModel entity, IndexModel index)
        => CollectKeyProperties(MappingTarget.From(entity), index);

    /// <summary>
    /// Collects the key properties needed for the Keys Only projection from a mapping target.
    /// </summary>
    private static List<KeyPropertyInfo> CollectKeyProperties(MappingTarget target, IndexModel index)
    {
        var keyProperties = new List<KeyPropertyInfo>();
        var addedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        
        // Get base table keys
        var tablePk = target.PartitionKeyProperty;
        var tableSk = target.SortKeyProperty;
        
        if (index.IsGsi)
        {
            // For GSI: Add GSI keys first, then base table keys
            
            // GSI Partition Key
            var gsiPkProp = target.Properties.FirstOrDefault(p => p.PropertyName == index.PartitionKeyProperty);
            if (gsiPkProp != null && !string.IsNullOrEmpty(gsiPkProp.AttributeName))
            {
                keyProperties.Add(new KeyPropertyInfo
                {
                    PropertyName = gsiPkProp.PropertyName,
                    AttributeName = gsiPkProp.AttributeName,
                    PropertyType = gsiPkProp.PropertyType,
                    IsGsiKey = true,
                    IsPartitionKey = true,
                    Description = "GSI partition key"
                });
                addedAttributes.Add(gsiPkProp.AttributeName);
            }
            
            // GSI Sort Key (if any)
            if (index.HasSortKey && !string.IsNullOrEmpty(index.SortKeyProperty))
            {
                var gsiSkProp = target.Properties.FirstOrDefault(p => p.PropertyName == index.SortKeyProperty);
                if (gsiSkProp != null && !string.IsNullOrEmpty(gsiSkProp.AttributeName) && 
                    !addedAttributes.Contains(gsiSkProp.AttributeName))
                {
                    keyProperties.Add(new KeyPropertyInfo
                    {
                        PropertyName = gsiSkProp.PropertyName,
                        AttributeName = gsiSkProp.AttributeName,
                        PropertyType = gsiSkProp.PropertyType,
                        IsGsiKey = true,
                        IsSortKey = true,
                        Description = "GSI sort key"
                    });
                    addedAttributes.Add(gsiSkProp.AttributeName);
                }
            }
            
            // Base table Partition Key
            if (tablePk != null && !string.IsNullOrEmpty(tablePk.AttributeName) && 
                !addedAttributes.Contains(tablePk.AttributeName))
            {
                keyProperties.Add(new KeyPropertyInfo
                {
                    PropertyName = tablePk.PropertyName,
                    AttributeName = tablePk.AttributeName,
                    PropertyType = tablePk.PropertyType,
                    IsTableKey = true,
                    IsPartitionKey = true,
                    Description = "Base table partition key"
                });
                addedAttributes.Add(tablePk.AttributeName);
            }
            
            // Base table Sort Key (if any)
            if (tableSk != null && !string.IsNullOrEmpty(tableSk.AttributeName) && 
                !addedAttributes.Contains(tableSk.AttributeName))
            {
                keyProperties.Add(new KeyPropertyInfo
                {
                    PropertyName = tableSk.PropertyName,
                    AttributeName = tableSk.AttributeName,
                    PropertyType = tableSk.PropertyType,
                    IsTableKey = true,
                    IsSortKey = true,
                    Description = "Base table sort key"
                });
                addedAttributes.Add(tableSk.AttributeName);
            }
        }
        else // LSI
        {
            // For LSI: Base table partition key, LSI sort key, base table sort key (if different)
            
            // Base table Partition Key (LSIs share partition key with base table)
            if (tablePk != null && !string.IsNullOrEmpty(tablePk.AttributeName))
            {
                keyProperties.Add(new KeyPropertyInfo
                {
                    PropertyName = tablePk.PropertyName,
                    AttributeName = tablePk.AttributeName,
                    PropertyType = tablePk.PropertyType,
                    IsTableKey = true,
                    IsPartitionKey = true,
                    Description = "Base table partition key"
                });
                addedAttributes.Add(tablePk.AttributeName);
            }
            
            // LSI Sort Key
            if (!string.IsNullOrEmpty(index.SortKeyProperty))
            {
                var lsiSkProp = target.Properties.FirstOrDefault(p => p.PropertyName == index.SortKeyProperty);
                if (lsiSkProp != null && !string.IsNullOrEmpty(lsiSkProp.AttributeName) && 
                    !addedAttributes.Contains(lsiSkProp.AttributeName))
                {
                    keyProperties.Add(new KeyPropertyInfo
                    {
                        PropertyName = lsiSkProp.PropertyName,
                        AttributeName = lsiSkProp.AttributeName,
                        PropertyType = lsiSkProp.PropertyType,
                        IsLsiKey = true,
                        IsSortKey = true,
                        Description = "LSI sort key"
                    });
                    addedAttributes.Add(lsiSkProp.AttributeName);
                }
            }
            
            // Base table Sort Key (if different from LSI sort key)
            if (tableSk != null && !string.IsNullOrEmpty(tableSk.AttributeName) && 
                !addedAttributes.Contains(tableSk.AttributeName))
            {
                keyProperties.Add(new KeyPropertyInfo
                {
                    PropertyName = tableSk.PropertyName,
                    AttributeName = tableSk.AttributeName,
                    PropertyType = tableSk.PropertyType,
                    IsTableKey = true,
                    IsSortKey = true,
                    Description = "Base table sort key"
                });
                addedAttributes.Add(tableSk.AttributeName);
            }
        }
        
        // The read of a key property is the read of the entity mapper, which needs what the analysis found about the
        // property (enum, nullable, declared DateTimeKind), so the record keeps the property model.
        foreach (var keyProperty in keyProperties)
        {
            keyProperty.Source = target.Properties.FirstOrDefault(p => p.PropertyName == keyProperty.PropertyName);
        }
        return keyProperties;
    }

    private static void GenerateKeyProperty(StringBuilder sb, KeyPropertyInfo keyProp)
    {
        sb.AppendLine();
        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// Gets or sets the {keyProp.Description} value.");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(\"{keyProp.AttributeName}\")]");
        sb.AppendLine($"        public {keyProp.PropertyType} {PropertyMappingEmitter.EscapePropertyName(keyProp.PropertyName, includeDynamoDbReservedWords: false)} {{ get; init; }} = {GetDefaultValue(keyProp.PropertyType)};");
    }

    private static void GenerateFromDynamoDbMethod(StringBuilder sb, string projectionName, List<KeyPropertyInfo> keyProperties)
    {
        sb.AppendLine();
        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// Creates an instance from DynamoDB attributes.");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <param name=\"attributes\">The DynamoDB item attributes.</param>");
        sb.AppendLine($"        /// <param name=\"options\">Optional configuration options.</param>");
        sb.AppendLine($"        /// <returns>A new {projectionName} instance.</returns>");
        sb.AppendLine($"        public static {projectionName} FromDynamoDb(");
        sb.AppendLine($"            Dictionary<string, AttributeValue> attributes,");
        sb.AppendLine($"            global::Oproto.FluentDynamoDb.FluentDynamoDbOptions? options = null)");
        sb.AppendLine("        {");
        sb.AppendLine($"            return new {projectionName}");
        sb.AppendLine("            {");
        
        foreach (var keyProp in keyProperties)
        {
            var conversion = GetAttributeValueConversion(keyProp);
            sb.AppendLine($"                {PropertyMappingEmitter.EscapePropertyName(keyProp.PropertyName, includeDynamoDbReservedWords: false)} = attributes.TryGetValue(\"{keyProp.AttributeName}\", out var {keyProp.PropertyName.ToLower()}Attr) ? {conversion} : {GetDefaultValue(keyProp.PropertyType)},");
        }
        
        sb.AppendLine("            };");
        sb.AppendLine("        }");
    }

    private static void GenerateGenericFromDynamoDbMethod(StringBuilder sb, string projectionName, List<KeyPropertyInfo> keyProperties)
    {
        sb.AppendLine();
        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// Creates an entity instance from a single DynamoDB item.");
        sb.AppendLine($"        /// Required by IReadOnlyEntity interface.");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <typeparam name=\"TSelf\">The entity type implementing this interface.</typeparam>");
        sb.AppendLine($"        /// <param name=\"item\">The DynamoDB item as an AttributeValue dictionary.</param>");
        sb.AppendLine($"        /// <param name=\"options\">Optional configuration options.</param>");
        sb.AppendLine($"        /// <returns>The mapped projection instance.</returns>");
        sb.AppendLine($"        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, global::Oproto.FluentDynamoDb.FluentDynamoDbOptions? options = null) where TSelf : global::Oproto.FluentDynamoDb.Entities.IReadOnlyEntity");
        sb.AppendLine("        {");
        sb.AppendLine($"            if (typeof(TSelf) != typeof({projectionName}))");
        sb.AppendLine("            {");
        sb.AppendLine($"                throw new ArgumentException($\"Type parameter must be {projectionName}, but was {{typeof(TSelf).Name}}\", nameof(TSelf));");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine($"            return (TSelf)(object)FromDynamoDb(item, options);");
        sb.AppendLine("        }");
    }

    private static void GenerateGetPartitionKeyMethod(StringBuilder sb, EntityModel entity)
    {
        var tablePk = entity.PartitionKeyProperty;
        var pkAttrName = tablePk?.AttributeName ?? "pk";
        var pkType = tablePk?.PropertyType ?? "string";
        // The attribute is read with the attribute value form of the entity mapper for the key type and returned as the
        // canonical key text of the value, the text of the instance GetPartitionKey() and of Keys.Pk (issue #293).
        var read = ScalarConversionEmitter.KeysOnlyAttributeValueRead(
            pkType,
            tablePk?.IsEnum ?? false,
            tablePk?.IsNullable ?? pkType.EndsWith("?"),
            tablePk?.DateTimeKind,
            "pkAttr",
            tablePk?.Format);
        var text = ScalarConversionEmitter.KeyTextWrite("pkValue", pkType);
        sb.AppendLine();
        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// Extracts the partition key value from a DynamoDB item.");
        // A string key keeps its text and its read (the output is byte-identical to before issue #293).
        var isStringKey = text == "pkValue";
        sb.AppendLine(isStringKey
            ? $"        /// Returns the base table partition key for entity lookup."
            : $"        /// Returns the base table partition key for entity lookup, as the canonical key text of its value.");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <param name=\"item\">The DynamoDB item.</param>");
        sb.AppendLine($"        /// <returns>The partition key value.</returns>");
        sb.AppendLine($"        public static string GetPartitionKey(Dictionary<string, AttributeValue> item)");
        sb.AppendLine("        {");
        sb.AppendLine($"            if (item.TryGetValue(\"{pkAttrName}\", out var pkAttr))");
        sb.AppendLine("            {");
        if (isStringKey)
        {
            sb.AppendLine("                return pkAttr.S ?? pkAttr.N ?? string.Empty;");
        }
        else
        {
            sb.AppendLine($"                var pkValue = {read};");
            sb.AppendLine($"                return {text};");
        }
        sb.AppendLine("            }");
        sb.AppendLine("            return string.Empty;");
        sb.AppendLine("        }");
    }

    private static void GenerateGetEntityMetadataMethod(
        StringBuilder sb, 
        EntityModel entity, 
        IndexModel index, 
        string projectionName,
        List<KeyPropertyInfo> keyProperties)
    {
        var tablePk = entity.PartitionKeyProperty;
        var tableSk = entity.SortKeyProperty;
        
        sb.AppendLine();
        sb.AppendLine($"        /// <summary>");
        sb.AppendLine($"        /// Gets the entity metadata for this projection.");
        sb.AppendLine($"        /// Metadata is derived from the source entity: {entity.ClassName}.");
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <returns>The entity metadata.</returns>");
        sb.AppendLine($"        public static global::Oproto.FluentDynamoDb.Metadata.EntityMetadata GetEntityMetadata()");
        sb.AppendLine("        {");
        sb.AppendLine("            return new global::Oproto.FluentDynamoDb.Metadata.EntityMetadata");
        sb.AppendLine("            {");
        sb.AppendLine($"                TableName = \"{EscapeString(entity.TableName)}\",");
        sb.AppendLine($"                PartitionKeyAttributeName = \"{EscapeString(tablePk?.AttributeName ?? "pk")}\",");
        sb.AppendLine($"                PartitionKeyAttributeType = \"{GetAttributeType(tablePk?.PropertyType ?? "string", tablePk?.Format)}\",");
        
        if (tableSk != null && !string.IsNullOrEmpty(tableSk.AttributeName))
        {
            sb.AppendLine($"                SortKeyAttributeName = \"{EscapeString(tableSk.AttributeName)}\",");
            sb.AppendLine($"                SortKeyAttributeType = \"{GetAttributeType(tableSk.PropertyType, tableSk.Format)}\",");
        }
        else
        {
            sb.AppendLine("                SortKeyAttributeName = null,");
            sb.AppendLine("                SortKeyAttributeType = null,");
        }
        
        sb.AppendLine("                RequiresWriteTransaction = false,");
        sb.AppendLine("                IsMultiItemEntity = false,");
        
        // The metadata of the key properties and of the owning index come from the same emitters as the entity's,
        // so a lambda on the record is validated and converted exactly as on the entity (#259).
        var target = MappingTarget.From(entity);
        sb.AppendLine("                Properties = new global::Oproto.FluentDynamoDb.Metadata.PropertyMetadata[]");
        sb.AppendLine("                {");
        foreach (var keyProp in keyProperties)
        {
            var property = target.Properties.FirstOrDefault(p => p.PropertyName == keyProp.PropertyName);
            if (property != null)
            {
                PropertyMappingEmitter.EmitPropertyMetadata(sb, property, target, MetadataMode.Projection);
            }
        }
        sb.AppendLine("                },");

        // Only the owning index: the record holds this index's keys and the table keys.
        sb.AppendLine("                Indexes = new global::Oproto.FluentDynamoDb.Metadata.IndexMetadata[]");
        sb.AppendLine("                {");
        PropertyMappingEmitter.EmitIndexMetadata(sb, index, target, MetadataMode.Projection);
        sb.AppendLine("                },");
        sb.AppendLine("                Relationships = Array.Empty<global::Oproto.FluentDynamoDb.Metadata.RelationshipMetadata>()");
        sb.AppendLine("            };");
        sb.AppendLine("        }");
    }

    private static void GenerateInstanceKeyMethods(StringBuilder sb, EntityModel entity)
    {
        var tablePk = entity.PartitionKeyProperty;
        var tableSk = entity.SortKeyProperty;
        
        // GetPartitionKey instance method
        sb.AppendLine();
        sb.AppendLine($"        /// <summary>");
        var pkName = PropertyMappingEmitter.EscapePropertyName(tablePk?.PropertyName ?? "Pk", includeDynamoDbReservedWords: false);
        var pkText = ScalarConversionEmitter.KeyTextWrite(pkName, tablePk?.PropertyType ?? "string");
        if (pkText == pkName)
        {
            sb.AppendLine($"        /// Gets the base table partition key value for entity lookup.");
        }
        else
        {
            sb.AppendLine($"        /// Gets the base table partition key value for entity lookup. A key that is not a string is returned as");
            sb.AppendLine($"        /// its canonical key text (the text of <c>Keys.Pk</c>): the ISO invariant form of the value.");
        }
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <returns>The partition key value.</returns>");
        sb.AppendLine($"        public string GetPartitionKey() => {pkText};");
        
        // GetSortKey instance method
        sb.AppendLine();
        sb.AppendLine($"        /// <summary>");
        var skName = tableSk != null ? PropertyMappingEmitter.EscapePropertyName(tableSk.PropertyName, includeDynamoDbReservedWords: false) : null;
        var skText = tableSk != null ? ScalarConversionEmitter.KeyTextWrite(skName!, tableSk.PropertyType) : null;
        if (tableSk == null || skText == skName)
        {
            sb.AppendLine($"        /// Gets the base table sort key value for entity lookup.");
        }
        else
        {
            sb.AppendLine($"        /// Gets the base table sort key value for entity lookup. A key that is not a string is returned as");
            sb.AppendLine($"        /// its canonical key text (the text of <c>Keys.Sk</c>): the ISO invariant form of the value.");
        }
        sb.AppendLine($"        /// </summary>");
        sb.AppendLine($"        /// <returns>The sort key value, or null if no sort key.</returns>");
        if (tableSk != null)
        {
            sb.AppendLine($"        public string? GetSortKey() => {skText};");
        }
        else
        {
            sb.AppendLine($"        public string? GetSortKey() => null;");
        }
    }

    private static string GetIndexKeyDescription(IndexModel index)
    {
        if (index.HasSortKey)
        {
            return $"{index.PartitionKeyAttribute}, {index.SortKeyAttribute}";
        }
        return index.PartitionKeyAttribute;
    }

    private static string GetTableKeyDescription(EntityModel entity)
    {
        var tablePk = entity.PartitionKeyProperty;
        var tableSk = entity.SortKeyProperty;
        
        if (tableSk != null)
        {
            return $"{tablePk?.AttributeName ?? "pk"}, {tableSk.AttributeName}";
        }
        return tablePk?.AttributeName ?? "pk";
    }

    private static string GetDefaultValue(string propertyType)
    {
        var baseType = GetBaseType(propertyType);
        return baseType switch
        {
            "string" or "String" or "System.String" => "string.Empty",
            "int" or "Int32" or "System.Int32" => "0",
            "long" or "Int64" or "System.Int64" => "0L",
            "double" or "Double" or "System.Double" => "0.0",
            "decimal" or "Decimal" or "System.Decimal" => "0m",
            "bool" or "Boolean" or "System.Boolean" => "false",
            _ => "default!"
        };
    }

    private static string GetAttributeValueConversion(KeyPropertyInfo keyProp)
    {
        var varName = $"{keyProp.PropertyName.ToLower()}Attr";
        // The same inputs the entity mapper gives its read (PropertyMappingEmitter.GetFromAttributeValueExpression).
        var source = keyProp.Source;
        return ScalarConversionEmitter.KeysOnlyAttributeValueRead(
            keyProp.PropertyType,
            source?.IsEnum ?? false,
            source?.IsNullable ?? keyProp.PropertyType.EndsWith("?"),
            source?.DateTimeKind,
            varName,
            source?.Format);
    }

    private static string GetBaseType(string propertyType)
    {
        if (string.IsNullOrEmpty(propertyType))
            return "string";
        
        return propertyType.TrimEnd('?');
    }

    private static string GetAttributeType(string propertyType, string? format)
    {
        // The same attribute type as the entity metadata and the table creation give the key (N for every number type
        // and TimeSpan, S for the rest and for a number with a Format).
        return PropertyMappingEmitter.GetDynamoDbAttributeType(propertyType, format);
    }

    private static string GetTypeForMetadata(string propertyType)
    {
        var baseType = GetBaseType(propertyType);
        return baseType switch
        {
            "string" or "String" or "System.String" => "string",
            "int" or "Int32" or "System.Int32" => "int",
            "long" or "Int64" or "System.Int64" => "long",
            "double" or "Double" or "System.Double" => "double",
            "decimal" or "Decimal" or "System.Decimal" => "decimal",
            "bool" or "Boolean" or "System.Boolean" => "bool",
            _ => "string"
        };
    }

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
    /// Gets all key attribute names for an index (used for IndexMetadata.ProjectedProperties).
    /// </summary>
    public static string[] GetKeyAttributeNames(EntityModel entity, IndexModel index)
        => GetKeyAttributeNames(MappingTarget.From(entity), index);

    /// <summary>
    /// Gets all key attribute names for an index of a mapping target (used for IndexMetadata.ProjectedProperties).
    /// </summary>
    public static string[] GetKeyAttributeNames(MappingTarget target, IndexModel index)
    {
        var keyProperties = CollectKeyProperties(target, index);
        return keyProperties.Select(k => k.AttributeName).ToArray();
    }

    /// <summary>
    /// Internal class to hold key property information.
    /// </summary>
    private class KeyPropertyInfo
    {
        public string PropertyName { get; set; } = string.Empty;
        public string AttributeName { get; set; } = string.Empty;
        public string PropertyType { get; set; } = "string";
        public bool IsGsiKey { get; set; }
        public bool IsLsiKey { get; set; }
        public bool IsTableKey { get; set; }
        public bool IsPartitionKey { get; set; }
        public bool IsSortKey { get; set; }
        public string Description { get; set; } = string.Empty;
        /// <summary>The property model of the key, set once all key properties are collected.</summary>
        public PropertyModel? Source { get; set; }
    }
}
