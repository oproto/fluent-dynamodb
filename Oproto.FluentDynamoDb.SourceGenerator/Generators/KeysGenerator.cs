using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.Utilities;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Generates static key builder methods for DynamoDB entities.
/// </summary>
internal static class KeysGenerator
{
    /// <summary>
    /// Generates a static Keys class containing key builder methods for the entity.
    /// </summary>
    /// <param name="entity">The entity model to generate key builders for.</param>
    /// <returns>The generated C# source code.</returns>
    public static string GenerateKeysClass(EntityModel entity)
    {
        var sb = new StringBuilder();

        // File header with auto-generated comment, nullable directive, timestamp, and version
        FileHeaderGenerator.GenerateFileHeader(sb);
        NamespaceBlock.Open(sb, entity.Namespace);
        sb.AppendLine($"    /// <summary>");
        sb.AppendLine($"    /// Key builder methods for {entity.ClassName} DynamoDB keys.");
        sb.AppendLine($"    /// </summary>");
        sb.AppendLine($"    public static partial class {entity.ClassName}Keys");
        sb.AppendLine("    {");

        // Generate main table key builders
        GenerateMainTableKeyBuilders(sb, entity);

        // Generate extraction helper methods
        GenerateExtractionHelpers(sb, entity);

        // Generate GSI key builder classes
        GenerateGsiKeyBuilderClasses(sb, entity);

        sb.AppendLine("    }");
        NamespaceBlock.Close(sb, entity.Namespace);

        return sb.ToString();
    }

    /// <summary>
    /// Generates a nested Keys class within an entity class.
    /// This method writes the Keys class directly to the provided StringBuilder with proper indentation.
    /// </summary>
    /// <param name="sb">The StringBuilder to write to.</param>
    /// <param name="entity">The entity model to generate key builders for.</param>
    public static void GenerateNestedKeysClass(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine($"        /// Key builder methods for {entity.ClassName} DynamoDB keys.");
        sb.AppendLine("        /// Provides strongly-typed methods to construct partition keys, sort keys, and composite keys");
        sb.AppendLine("        /// with proper formatting, validation, and DynamoDB compatibility.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <remarks>");
        sb.AppendLine($"        /// This class is automatically generated for the {entity.ClassName} entity.");
        sb.AppendLine("        /// Key builder methods ensure:");
        sb.AppendLine("        /// - Consistent key formatting across your application");
        sb.AppendLine("        /// - Compile-time type safety for key parameters");
        sb.AppendLine("        /// - Automatic validation of key values (null checks, length limits, etc.)");
        sb.AppendLine("        /// - Proper handling of different data types (strings, GUIDs, dates, etc.)");
        sb.AppendLine("        /// </remarks>");
        sb.AppendLine("        /// <example>");
        sb.AppendLine("        /// <code>");
        sb.AppendLine($"        /// // Build a partition key");
        sb.AppendLine($"        /// var pk = {entity.ClassName}.Keys.Pk(userId);");
        sb.AppendLine("        /// ");
        sb.AppendLine($"        /// // Build a composite key");
        sb.AppendLine($"        /// var (partitionKey, sortKey) = {entity.ClassName}.Keys.Key(userId, timestamp);");
        sb.AppendLine("        /// ");
        sb.AppendLine($"        /// // Use in a query");
        sb.AppendLine($"        /// var item = await table.Get({entity.ClassName}.Keys.Pk(userId)).ExecuteAsync();");
        sb.AppendLine("        /// </code>");
        sb.AppendLine("        /// </example>");
        sb.AppendLine("        public static partial class Keys");
        sb.AppendLine("        {");

        // Generate main table key builders with nested indentation
        GenerateMainTableKeyBuilders(sb, entity, indentLevel: 3);

        // Generate extraction helper methods with nested indentation
        GenerateExtractionHelpers(sb, entity, indentLevel: 3);

        // Generate GSI key builder classes with nested indentation
        GenerateGsiKeyBuilderClasses(sb, entity, indentLevel: 3);

        sb.AppendLine("        }");
    }

    /// <summary>
    /// Generates key builder methods for the main table partition and sort keys.
    /// </summary>
    private static void GenerateMainTableKeyBuilders(StringBuilder sb, EntityModel entity, int indentLevel = 2)
    {
        // Generate partition key builder
        if (entity.PartitionKeyProperty != null)
        {
            GeneratePartitionKeyBuilder(sb, entity.PartitionKeyProperty, "Pk", isMainTable: true, entity, index: null, indentLevel);
        }

        // Generate sort key builder if exists
        if (entity.SortKeyProperty != null)
        {
            GenerateSortKeyBuilder(sb, entity.SortKeyProperty, "Sk", isMainTable: true, entity, index: null, indentLevel);
        }
    }

    /// <summary>
    /// Generates helper methods for extracting components from composite keys.
    /// </summary>
    private static void GenerateExtractionHelpers(StringBuilder sb, EntityModel entity, int indentLevel = 2)
    {
        var extractedProperties = entity.Properties.Where(p => p.IsExtracted).ToArray();

        // Group by source property to avoid duplicate extraction methods
        var extractionGroups = extractedProperties
            .GroupBy(p => p.ExtractedKey!.SourceProperty)
            .ToArray();

        foreach (var group in extractionGroups)
        {
            GenerateExtractionHelper(sb, group.Key, group.ToArray(), entity, indentLevel);
        }
    }

    /// <summary>
    /// Emits the return statement of an extraction helper. For a sensitive key it is inside a <c>try</c> block whose
    /// <c>catch</c> throws the sanitized exception, so that the text of the key is not in the exception (issue #344).
    /// </summary>
    private static void EmitExtractionReturn(StringBuilder sb, string indent, string returnStatement, bool hidesValue, string propertyName, string typeofExpression)
    {
        if (!hidesValue)
        {
            sb.AppendLine($"{indent}    {returnStatement}");
            return;
        }

        sb.AppendLine($"{indent}    try");
        sb.AppendLine($"{indent}    {{");
        sb.AppendLine($"{indent}        {returnStatement}");
        sb.AppendLine($"{indent}    }}");
        sb.AppendLine($"{indent}    catch (System.Exception ex)");
        sb.AppendLine($"{indent}    {{");
        sb.AppendLine($"{indent}        throw Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException.SanitizeSensitiveFailure(\"{propertyName}\", {typeofExpression}, ex);");
        sb.AppendLine($"{indent}    }}");
    }

    /// <summary>
    /// Generates an extraction helper method for a composite key.
    /// </summary>
    private static void GenerateExtractionHelper(StringBuilder sb, string sourcePropertyName, PropertyModel[] extractedProperties, EntityModel entity, int indentLevel = 2)
    {
        var sourceProperty = entity.Properties.FirstOrDefault(p => p.PropertyName == sourcePropertyName);
        if (sourceProperty == null)
            return;

        var methodName = $"Extract{sourcePropertyName}Components";
        var separator = extractedProperties.First().ExtractedKey!.Separator;
        var indent = new string(' ', indentLevel * 4);
        // The text of a component of a sensitive key is its value, and the parse exception of the BCL quotes it (issue #344)
        var hidesValue = PropertyMappingEmitter.HidesValue(sourceProperty) || extractedProperties.Any(PropertyMappingEmitter.HidesValue);

        // Determine return type based on extracted properties
        var returnProperties = extractedProperties.OrderBy(p => p.ExtractedKey!.Index).ToArray();
        var returnType = returnProperties.Length == 1
            ? GetParameterType(returnProperties[0].PropertyType)
            : $"({string.Join(", ", returnProperties.Select(p => $"{GetParameterType(p.PropertyType)} {PropertyMappingEmitter.EscapePropertyName(p.PropertyName, includeDynamoDbReservedWords: false)}"))})";

        sb.AppendLine();
        sb.AppendLine($"{indent}/// <summary>");
        sb.AppendLine($"{indent}/// Extracts component values from the {sourcePropertyName} composite key.");
        sb.AppendLine($"{indent}/// Separator: '{separator}'");
        sb.AppendLine($"{indent}/// </summary>");
        sb.AppendLine($"{indent}/// <param name=\"{GetParameterName(sourcePropertyName).TrimStart('@')}\">The composite key value to extract from.</param>");
        sb.AppendLine($"{indent}/// <returns>The extracted component values.</returns>");
        sb.AppendLine($"{indent}public static {returnType} {methodName}(string {GetParameterName(sourcePropertyName)})");
        sb.AppendLine($"{indent}{{");

        // Parameter validation
        sb.AppendLine($"{indent}    if (string.IsNullOrEmpty({GetParameterName(sourcePropertyName)}))");
        sb.AppendLine($"{indent}        throw new System.ArgumentException(\"Composite key cannot be null or empty.\", nameof({GetParameterName(sourcePropertyName)}));");
        sb.AppendLine();

        // Extract components
        sb.AppendLine($"{indent}    var parts = {GetParameterName(sourcePropertyName)}.Split('{separator}');");
        sb.AppendLine();

        // Build placeholder-to-split-index mapping for format-string computed keys
        Dictionary<int, int>? placeholderMapping = null;
        // The placeholders that have a format specifier: their text was written by string.Format with the specifier,
        // and a date or time type is read with ParseExact of that specifier in the invariant culture instead of
        // ParseExact of the key text.
        if (sourceProperty.ComputedKey?.HasCustomFormat == true)
        {
            placeholderMapping = FormatPlaceholderMapper.BuildPlaceholderToSplitIndexMap(
                sourceProperty.ComputedKey.Format!, separator[0]);
        }

        if (returnProperties.Length == 1)
        {
            var extractedProperty = returnProperties[0];
            var placeholderIndex = extractedProperty.ExtractedKey!.Index;
            var splitIndex = placeholderMapping != null
                && placeholderMapping.TryGetValue(placeholderIndex, out var mapped)
                ? mapped
                : placeholderIndex;
            sb.AppendLine($"{indent}    if (parts.Length <= {splitIndex})");
            sb.AppendLine($"{indent}        throw new System.ArgumentException($\"Composite key does not contain enough components. Expected at least {splitIndex + 1}, got {{parts.Length}}.\");");
            sb.AppendLine();
            EmitExtractionReturn(sb, indent, $"return {ScalarConversionEmitter.KeyTextReadForKeysClass("parts[" + splitIndex + "]", GetBaseType(extractedProperty.PropertyType), FormatSpecifierHelper.GetSpecifierForIndex(sourceProperty.ComputedKey?.Format, placeholderIndex))};",
                hidesValue, sourcePropertyName, $"typeof({GetParameterType(extractedProperty.PropertyType)})");
        }
        else
        {
            var maxIndex = returnProperties.Max(p =>
            {
                var pi = p.ExtractedKey!.Index;
                return placeholderMapping != null && placeholderMapping.TryGetValue(pi, out var m) ? m : pi;
            });
            sb.AppendLine($"{indent}    if (parts.Length <= {maxIndex})");
            sb.AppendLine($"{indent}        throw new System.ArgumentException($\"Composite key does not contain enough components. Expected at least {maxIndex + 1}, got {{parts.Length}}.\");");
            sb.AppendLine();

            var returnValues = returnProperties.Select(p =>
            {
                var pi = p.ExtractedKey!.Index;
                var idx = placeholderMapping != null && placeholderMapping.TryGetValue(pi, out var m) ? m : pi;
                return $"{PropertyMappingEmitter.EscapePropertyName(p.PropertyName, includeDynamoDbReservedWords: false)}: {ScalarConversionEmitter.KeyTextReadForKeysClass($"parts[{idx}]", GetBaseType(p.PropertyType), FormatSpecifierHelper.GetSpecifierForIndex(sourceProperty.ComputedKey?.Format, pi))}";
            });
            EmitExtractionReturn(sb, indent, $"return ({string.Join(", ", returnValues)});", hidesValue, sourcePropertyName, "typeof(System.ValueTuple)");
        }

        sb.AppendLine($"{indent}}}");
    }

    /// <summary>
    /// Gets the base type name without nullable annotations.
    /// </summary>
    private static string GetBaseType(string propertyType)
    {
        return propertyType.TrimEnd('?');
    }

    /// <summary>
    /// Generates nested key builder classes for Global Secondary Indexes.
    /// </summary>
    private static void GenerateGsiKeyBuilderClasses(StringBuilder sb, EntityModel entity, int indentLevel = 2)
    {
        if (entity.Indexes.Length == 0)
            return;

        foreach (var index in entity.Indexes.OrderBy(i => i.IndexName))
        {
            GenerateGsiKeyBuilderClass(sb, entity, index, indentLevel);
        }
    }

    /// <summary>
    /// Generates a nested key builder class for a specific GSI.
    /// </summary>
    private static void GenerateGsiKeyBuilderClass(StringBuilder sb, EntityModel entity, IndexModel index, int indentLevel = 2)
    {
        // Remove "Keys" suffix for nested classes - just use the index name
        var className = GetSafeClassName(index.IndexName);
        var indent = new string(' ', indentLevel * 4);

        sb.AppendLine();
        sb.AppendLine($"{indent}/// <summary>");
        sb.AppendLine($"{indent}/// Key builder methods for {index.IndexName} Global Secondary Index.");
        sb.AppendLine($"{indent}/// Provides strongly-typed methods to construct GSI partition keys and sort keys");
        sb.AppendLine($"{indent}/// with proper formatting and validation specific to this index.");
        sb.AppendLine($"{indent}/// </summary>");
        sb.AppendLine($"{indent}/// <remarks>");
        sb.AppendLine($"{indent}/// This nested class provides key builders specifically for the {index.IndexName} GSI.");
        sb.AppendLine($"{indent}/// Use these methods when querying or filtering on this Global Secondary Index.");
        sb.AppendLine($"{indent}/// The key format may differ from the main table keys based on your GSI configuration.");
        sb.AppendLine($"{indent}/// </remarks>");
        sb.AppendLine($"{indent}/// <example>");
        sb.AppendLine($"{indent}/// <code>");
        sb.AppendLine($"{indent}/// // Build GSI partition key");
        sb.AppendLine($"{indent}/// var gsiPk = {entity.ClassName}.Keys.{className}.Pk(value);");
        sb.AppendLine($"{indent}/// ");
        sb.AppendLine($"{indent}/// // Use in a GSI query");
        sb.AppendLine($"{indent}/// var results = await table.{index.IndexName}.Query()");
        sb.AppendLine($"{indent}///     .Where(\"gsi_pk = {{0}}\", {entity.ClassName}.Keys.{className}.Pk(value))");
        sb.AppendLine($"{indent}///     .ToListAsync();");
        sb.AppendLine($"{indent}/// </code>");
        sb.AppendLine($"{indent}/// </example>");
        sb.AppendLine($"{indent}public static partial class {className}");
        sb.AppendLine($"{indent}{{");

        // Get partition key property for this GSI
        var partitionKeyProperty = entity.Properties.FirstOrDefault(p => p.PropertyName == index.PartitionKeyProperty);
        if (partitionKeyProperty != null)
        {
            GeneratePartitionKeyBuilder(sb, partitionKeyProperty, "Pk", isMainTable: false, entity, index, indentLevel + 1);
        }

        // Get sort key property for this GSI if exists
        if (!string.IsNullOrEmpty(index.SortKeyProperty))
        {
            var sortKeyProperty = entity.Properties.FirstOrDefault(p => p.PropertyName == index.SortKeyProperty);
            if (sortKeyProperty != null)
            {
                GenerateSortKeyBuilder(sb, sortKeyProperty, "Sk", isMainTable: false, entity, index, indentLevel + 1);
            }
        }

        sb.AppendLine($"{indent}}}");
    }

    /// <summary>
    /// Generates a partition key builder method.
    /// </summary>
    private static void GeneratePartitionKeyBuilder(StringBuilder sb, PropertyModel property, string methodName, bool isMainTable, EntityModel entity, IndexModel? index = null, int indentLevel = 2)
    {
        var indent = new string(' ', indentLevel * 4);

        // Constant key: emit parameterless static property returning the constant value
        if (property.IsConstantKey)
        {
            sb.AppendLine();
            sb.AppendLine($"{indent}/// <summary>");
            sb.AppendLine($"{indent}/// Gets the constant partition key value for {property.PropertyName}.");
            if (!isMainTable && index != null)
            {
                sb.AppendLine($"{indent}/// Used for {index.IndexName} Global Secondary Index.");
            }
            sb.AppendLine($"{indent}/// </summary>");
            sb.AppendLine($"{indent}/// <returns>The constant partition key value.</returns>");
            sb.AppendLine($"{indent}public static string {methodName} => \"{MapperGenerator.EscapeString(property.ConstantKeyValue!)}\";");
            return;
        }

        // Computed key: emit multi-param method using computed format logic
        if (property.IsComputed)
        {
            var computedKey = property.ComputedKey!;

            // Get source property information
            var sourceProperties = computedKey.SourceProperties
                .Select(sp => entity.Properties.FirstOrDefault(p => p.PropertyName == sp))
                .Where(p => p != null)
                .ToArray();

            if (sourceProperties.Length == 0)
                return;

            // Generate method signature
            sb.AppendLine();
            sb.AppendLine($"{indent}/// <summary>");
            sb.AppendLine($"{indent}/// Builds the partition key value for {property.PropertyName}.");
            sb.AppendLine($"{indent}/// Combines: {string.Join(", ", computedKey.SourceProperties)}");
            if (!isMainTable && index != null)
            {
                sb.AppendLine($"{indent}/// Used for {index.IndexName} Global Secondary Index.");
            }
            sb.AppendLine($"{indent}/// </summary>");

            foreach (var sourceProperty in sourceProperties)
            {
                var paramName = GetParameterName(sourceProperty!.PropertyName);
                sb.AppendLine($"{indent}/// <param name=\"{paramName.TrimStart('@')}\">The {sourceProperty.PropertyName} value.</param>");
            }

            sb.AppendLine($"{indent}/// <returns>The formatted partition key value ready for use in DynamoDB operations.</returns>");

            var parameters = sourceProperties.Select(p => $"{GetParameterType(p!.PropertyType)} {GetParameterName(p.PropertyName)}").ToArray();
            sb.AppendLine($"{indent}public static string {methodName}({string.Join(", ", parameters)})");
            sb.AppendLine($"{indent}{{");

            // Generate parameter validation
            foreach (var sourceProperty in sourceProperties)
            {
                var paramName = GetParameterName(sourceProperty!.PropertyName);
                GenerateParameterValidation(sb, paramName, sourceProperty.PropertyType, indentLevel + 1);
                GenerateDateTimeKindCheck(sb, entity, sourceProperty, paramName, indentLevel + 1);
            }

            // Generate key construction logic
            sb.AppendLine($"{indent}    try");
            sb.AppendLine($"{indent}    {{");

            if (computedKey.HasCustomFormat)
            {
                // ScalarConversionEmitter.KeyFormatArgument and KeyFormatCall choose the text of every component and
                // the culture, the same code that the mapper uses (issue #326).
                var specifierIndices = FormatSpecifierHelper.GetIndicesWithFormatSpecifiers(computedKey.Format);
                var anySpecifier = specifierIndices.Count > 0;
                var formatArgs = string.Join(", ", sourceProperties.Select((p, idx) =>
                    ScalarConversionEmitter.KeyFormatArgument(GetParameterName(p!.PropertyName), p.PropertyType,
                        specifierIndices.Contains(idx), ScalarConversionEmitter.KeyFormatSide.Keys)));
                sb.AppendLine($"{indent}        var keyValue = {ScalarConversionEmitter.KeyFormatCall(computedKey.Format!, formatArgs, anySpecifier)};");
            }
            else
            {
                // Use separator-based concatenation
                var sourceValues = string.Join($" + \"{computedKey.Separator}\" + ",
                    sourceProperties.Select(p => ScalarConversionEmitter.KeyTextWrite(GetParameterName(p!.PropertyName), p.PropertyType)));
                sb.AppendLine($"{indent}        var keyValue = {sourceValues};");
            }

            // Add key validation
            sb.AppendLine();
            sb.AppendLine($"{indent}        // Validate generated key");
            sb.AppendLine($"{indent}        if (string.IsNullOrEmpty(keyValue))");
            sb.AppendLine($"{indent}        {{");
            sb.AppendLine($"{indent}            throw new System.ArgumentException(\"Generated key cannot be null or empty. Check input parameters.\");");
            sb.AppendLine($"{indent}        }}");
            sb.AppendLine();
            sb.AppendLine($"{indent}        if (keyValue.Length > 2048)");
            sb.AppendLine($"{indent}        {{");
            sb.AppendLine($"{indent}            throw new System.ArgumentException($\"Generated key length ({{keyValue.Length}}) exceeds DynamoDB limit of 2048 bytes.\");");
            sb.AppendLine($"{indent}        }}");
            sb.AppendLine();
            sb.AppendLine($"{indent}        return keyValue;");
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}    catch (System.ArgumentException)");
            sb.AppendLine($"{indent}    {{");
            sb.AppendLine($"{indent}        throw;");
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}    catch (System.Exception ex)");
            sb.AppendLine($"{indent}    {{");

            if (sourceProperties.Any(p => PropertyMappingEmitter.HidesValue(p!)))
            {
                // The parameters are the components of a sensitive key, and the cause can quote them (issue #344)
                sb.AppendLine($"{indent}        throw new System.InvalidOperationException(");
                sb.AppendLine($"{indent}            \"Failed to generate partition key {property.PropertyName}. The parameters and the cause are not shown because a component is marked [Sensitive] or [Encrypted].\",");
                sb.AppendLine($"{indent}            Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException.SanitizeSensitiveFailure(\"{property.PropertyName}\", typeof(string), ex));");
            }
            else
            {
                var parameterInfo = string.Join(", ", sourceProperties.Select(p => $"{GetParameterName(p!.PropertyName).TrimStart('@')}: {{{GetParameterName(p.PropertyName)}}}"));
                sb.AppendLine($"{indent}        throw new System.InvalidOperationException(");
                sb.AppendLine($"{indent}            $\"Failed to generate partition key {property.PropertyName} with parameters: {parameterInfo}. {{ex.Message}}\", ex);");
            }
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}}}");
            return;
        }

        var keyFormat = GetKeyFormat(property, index, isPartitionKey: true);
        var parameterType = GetParameterType(property.PropertyType);
        var parameterName = GetParameterName(property.PropertyName);

        // Bare key (no prefix, not computed): no useful builder needed
        if (string.IsNullOrEmpty(keyFormat.Prefix))
            return;

        sb.AppendLine();
        sb.AppendLine($"{indent}/// <summary>");
        sb.AppendLine($"{indent}/// Builds the partition key value for {property.PropertyName}.");
        if (!isMainTable && index != null)
        {
            sb.AppendLine($"{indent}/// Used for {index.IndexName} Global Secondary Index.");
        }
        sb.AppendLine($"{indent}/// </summary>");
        sb.AppendLine($"{indent}/// <param name=\"{parameterName.TrimStart('@')}\">The {property.PropertyName} value. Must not be null or empty.</param>");
        sb.AppendLine($"{indent}/// <returns>The formatted partition key value ready for use in DynamoDB operations.</returns>");
        sb.AppendLine($"{indent}/// <exception cref=\"System.ArgumentNullException\">Thrown when {parameterName} is null.</exception>");
        sb.AppendLine($"{indent}/// <exception cref=\"System.ArgumentException\">Thrown when {parameterName} is invalid (empty, whitespace, or contains invalid characters).</exception>");
        sb.AppendLine($"{indent}/// <remarks>");
        sb.AppendLine($"{indent}/// This method automatically formats the key value according to the configured key format.");
        sb.AppendLine($"{indent}/// The generated key is validated to ensure it meets DynamoDB requirements (max 2048 bytes).");
        sb.AppendLine($"{indent}/// </remarks>");
        sb.AppendLine($"{indent}public static string {methodName}({parameterType} {parameterName})");
        sb.AppendLine($"{indent}{{");

        GenerateKeyBuilderBody(sb, keyFormat, new[] { (parameterName, property.PropertyType) }, indentLevel + 1);

        sb.AppendLine($"{indent}}}");
    }

    /// <summary>
    /// Generates a sort key builder method.
    /// </summary>
    private static void GenerateSortKeyBuilder(StringBuilder sb, PropertyModel property, string methodName, bool isMainTable, EntityModel entity, IndexModel? index = null, int indentLevel = 2)
    {
        var indent = new string(' ', indentLevel * 4);

        // Constant key: emit parameterless static property returning the constant value
        if (property.IsConstantKey)
        {
            sb.AppendLine();
            sb.AppendLine($"{indent}/// <summary>");
            sb.AppendLine($"{indent}/// Gets the constant sort key value for {property.PropertyName}.");
            if (!isMainTable && index != null)
            {
                sb.AppendLine($"{indent}/// Used for {index.IndexName} Global Secondary Index.");
            }
            sb.AppendLine($"{indent}/// </summary>");
            sb.AppendLine($"{indent}/// <returns>The constant sort key value.</returns>");
            sb.AppendLine($"{indent}public static string {methodName} => \"{MapperGenerator.EscapeString(property.ConstantKeyValue!)}\";");
            return;
        }

        // Computed key: emit multi-param method using computed format logic
        if (property.IsComputed)
        {
            var computedKey = property.ComputedKey!;

            // Get source property information
            var sourceProperties = computedKey.SourceProperties
                .Select(sp => entity.Properties.FirstOrDefault(p => p.PropertyName == sp))
                .Where(p => p != null)
                .ToArray();

            if (sourceProperties.Length == 0)
                return;

            // Generate method signature
            sb.AppendLine();
            sb.AppendLine($"{indent}/// <summary>");
            sb.AppendLine($"{indent}/// Builds the sort key value for {property.PropertyName}.");
            sb.AppendLine($"{indent}/// Combines: {string.Join(", ", computedKey.SourceProperties)}");
            if (!isMainTable && index != null)
            {
                sb.AppendLine($"{indent}/// Used for {index.IndexName} Global Secondary Index.");
            }
            sb.AppendLine($"{indent}/// </summary>");

            foreach (var sourceProperty in sourceProperties)
            {
                var paramName = GetParameterName(sourceProperty!.PropertyName);
                sb.AppendLine($"{indent}/// <param name=\"{paramName.TrimStart('@')}\">The {sourceProperty.PropertyName} value.</param>");
            }

            sb.AppendLine($"{indent}/// <returns>The formatted sort key value ready for use in DynamoDB operations.</returns>");

            var parameters = sourceProperties.Select(p => $"{GetParameterType(p!.PropertyType)} {GetParameterName(p.PropertyName)}").ToArray();
            sb.AppendLine($"{indent}public static string {methodName}({string.Join(", ", parameters)})");
            sb.AppendLine($"{indent}{{");

            // Generate parameter validation
            foreach (var sourceProperty in sourceProperties)
            {
                var paramName = GetParameterName(sourceProperty!.PropertyName);
                GenerateParameterValidation(sb, paramName, sourceProperty.PropertyType, indentLevel + 1);
                GenerateDateTimeKindCheck(sb, entity, sourceProperty, paramName, indentLevel + 1);
            }

            // Generate key construction logic
            sb.AppendLine($"{indent}    try");
            sb.AppendLine($"{indent}    {{");

            if (computedKey.HasCustomFormat)
            {
                // ScalarConversionEmitter.KeyFormatArgument and KeyFormatCall choose the text of every component and
                // the culture, the same code that the mapper uses (issue #326).
                var specifierIndices = FormatSpecifierHelper.GetIndicesWithFormatSpecifiers(computedKey.Format);
                var anySpecifier = specifierIndices.Count > 0;
                var formatArgs = string.Join(", ", sourceProperties.Select((p, idx) =>
                    ScalarConversionEmitter.KeyFormatArgument(GetParameterName(p!.PropertyName), p.PropertyType,
                        specifierIndices.Contains(idx), ScalarConversionEmitter.KeyFormatSide.Keys)));
                sb.AppendLine($"{indent}        var keyValue = {ScalarConversionEmitter.KeyFormatCall(computedKey.Format!, formatArgs, anySpecifier)};");
            }
            else
            {
                // Use separator-based concatenation
                var sourceValues = string.Join($" + \"{computedKey.Separator}\" + ",
                    sourceProperties.Select(p => ScalarConversionEmitter.KeyTextWrite(GetParameterName(p!.PropertyName), p.PropertyType)));
                sb.AppendLine($"{indent}        var keyValue = {sourceValues};");
            }

            // Add key validation
            sb.AppendLine();
            sb.AppendLine($"{indent}        // Validate generated key");
            sb.AppendLine($"{indent}        if (string.IsNullOrEmpty(keyValue))");
            sb.AppendLine($"{indent}        {{");
            sb.AppendLine($"{indent}            throw new System.ArgumentException(\"Generated key cannot be null or empty. Check input parameters.\");");
            sb.AppendLine($"{indent}        }}");
            sb.AppendLine();
            sb.AppendLine($"{indent}        if (keyValue.Length > 2048)");
            sb.AppendLine($"{indent}        {{");
            sb.AppendLine($"{indent}            throw new System.ArgumentException($\"Generated key length ({{keyValue.Length}}) exceeds DynamoDB limit of 2048 bytes.\");");
            sb.AppendLine($"{indent}        }}");
            sb.AppendLine();
            sb.AppendLine($"{indent}        return keyValue;");
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}    catch (System.ArgumentException)");
            sb.AppendLine($"{indent}    {{");
            sb.AppendLine($"{indent}        throw;");
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}    catch (System.Exception ex)");
            sb.AppendLine($"{indent}    {{");

            if (sourceProperties.Any(p => PropertyMappingEmitter.HidesValue(p!)))
            {
                // The parameters are the components of a sensitive key, and the cause can quote them (issue #344)
                sb.AppendLine($"{indent}        throw new System.InvalidOperationException(");
                sb.AppendLine($"{indent}            \"Failed to generate sort key {property.PropertyName}. The parameters and the cause are not shown because a component is marked [Sensitive] or [Encrypted].\",");
                sb.AppendLine($"{indent}            Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException.SanitizeSensitiveFailure(\"{property.PropertyName}\", typeof(string), ex));");
            }
            else
            {
                var parameterInfo = string.Join(", ", sourceProperties.Select(p => $"{GetParameterName(p!.PropertyName).TrimStart('@')}: {{{GetParameterName(p.PropertyName)}}}"));
                sb.AppendLine($"{indent}        throw new System.InvalidOperationException(");
                sb.AppendLine($"{indent}            $\"Failed to generate sort key {property.PropertyName} with parameters: {parameterInfo}. {{ex.Message}}\", ex);");
            }
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}}}");
            return;
        }

        var keyFormat = GetKeyFormat(property, index, isPartitionKey: false);
        var parameterType = GetParameterType(property.PropertyType);
        var parameterName = GetParameterName(property.PropertyName);

        // Bare key (no prefix, not computed): no useful builder needed
        if (string.IsNullOrEmpty(keyFormat.Prefix))
            return;

        sb.AppendLine();
        sb.AppendLine($"{indent}/// <summary>");
        sb.AppendLine($"{indent}/// Builds the sort key value for {property.PropertyName}.");
        if (!isMainTable && index != null)
        {
            sb.AppendLine($"{indent}/// Used for {index.IndexName} Global Secondary Index.");
        }
        sb.AppendLine($"{indent}/// </summary>");
        sb.AppendLine($"{indent}/// <param name=\"{parameterName.TrimStart('@')}\">The {property.PropertyName} value. Must not be null or empty.</param>");
        sb.AppendLine($"{indent}/// <returns>The formatted sort key value ready for use in DynamoDB operations.</returns>");
        sb.AppendLine($"{indent}/// <exception cref=\"System.ArgumentNullException\">Thrown when {parameterName} is null.</exception>");
        sb.AppendLine($"{indent}/// <exception cref=\"System.ArgumentException\">Thrown when {parameterName} is invalid (empty, whitespace, or contains invalid characters).</exception>");
        sb.AppendLine($"{indent}/// <remarks>");
        sb.AppendLine($"{indent}/// This method automatically formats the key value according to the configured key format.");
        sb.AppendLine($"{indent}/// The generated key is validated to ensure it meets DynamoDB requirements (max 2048 bytes).");
        sb.AppendLine($"{indent}/// Sort keys enable range queries and ordered retrieval of items.");
        sb.AppendLine($"{indent}/// </remarks>");
        sb.AppendLine($"{indent}public static string {methodName}({parameterType} {parameterName})");
        sb.AppendLine($"{indent}{{");

        GenerateKeyBuilderBody(sb, keyFormat, new[] { (parameterName, property.PropertyType) }, indentLevel + 1);

        sb.AppendLine($"{indent}}}");
    }

    /// <summary>
    /// Gets the key format information for a property, considering GSI-specific formats.
    /// </summary>
    private static KeyFormatInfo GetKeyFormat(PropertyModel property, IndexModel? index, bool isPartitionKey)
    {
        // Use property-level key format if available
        if (property.KeyFormat != null)
        {
            return new KeyFormatInfo
            {
                Prefix = property.KeyFormat.Prefix,
                Separator = property.KeyFormat.Separator
            };
        }

        // Default format
        return new KeyFormatInfo
        {
            Prefix = null,
            Separator = "#"
        };
    }

    /// <summary>
    /// Parses a key format string into components.
    /// </summary>
    private static KeyFormatInfo ParseKeyFormat(string keyFormat)
    {
        // Simple parsing for now - can be enhanced for more complex formats
        // Format examples: "tenant#{0}", "{0}#{1}", "prefix_{0}"

        var info = new KeyFormatInfo { Separator = "#" };

        // Extract prefix if format starts with text before {0}
        var firstPlaceholder = keyFormat.IndexOf("{0}");
        if (firstPlaceholder > 0)
        {
            var prefix = keyFormat.Substring(0, firstPlaceholder);
            // Remove common separators from the end of prefix
            prefix = prefix.TrimEnd('#', '_', '-', ':', '|');
            info.Prefix = prefix;

            // Determine separator from what was trimmed
            var separatorStart = prefix.Length;
            if (separatorStart < firstPlaceholder)
            {
                info.Separator = keyFormat.Substring(separatorStart, firstPlaceholder - separatorStart);
            }
        }

        return info;
    }

    /// <summary>
    /// Generates the method body for a key builder with simple, direct key construction.
    /// </summary>
    private static void GenerateKeyBuilderBody(StringBuilder sb, KeyFormatInfo keyFormat, (string parameterName, string propertyType)[] parameters, int indentLevel = 3)
    {
        var indent = new string(' ', indentLevel * 4);

        // Generate parameter validation for all parameters
        foreach (var (parameterName, propertyType) in parameters)
        {
            GenerateParameterValidation(sb, parameterName, propertyType, indentLevel);
        }

        // Generate simple, direct key construction logic
        if (parameters.Length == 1)
        {
            var (parameterName, propertyType) = parameters[0];
            var valueExpression = ScalarConversionEmitter.KeyTextWrite(parameterName, propertyType);

            if (!string.IsNullOrEmpty(keyFormat.Prefix))
            {
                sb.AppendLine($"{indent}var keyValue = \"{keyFormat.Prefix}{keyFormat.Separator}\" + {valueExpression};");
            }
            else
            {
                sb.AppendLine($"{indent}var keyValue = {valueExpression};");
            }

            sb.AppendLine($"{indent}return keyValue;");
        }
        else
        {
            // Multiple parameters - build composite key
            var valueExpressions = parameters.Select(p => ScalarConversionEmitter.KeyTextWrite(p.parameterName, p.propertyType)).ToArray();
            var separator = keyFormat.Separator;

            if (!string.IsNullOrEmpty(keyFormat.Prefix))
            {
                sb.AppendLine($"{indent}var keyValue = \"{keyFormat.Prefix}{separator}\" + string.Join(\"{separator}\", {string.Join(", ", valueExpressions)});");
            }
            else
            {
                sb.AppendLine($"{indent}var keyValue = string.Join(\"{separator}\", {string.Join(", ", valueExpressions)});");
            }

            sb.AppendLine($"{indent}return keyValue;");
        }
    }

    /// <summary>
    /// Under <c>DateTimeEnforcement.Strict</c>, checks that a <c>DateTime</c> component of a computed key has the kind that it declares
    /// (GitHub issue #330). The statement follows the check of <c>default</c> and is outside the <c>try</c> of the key construction. The
    /// typed <c>Get</c>, <c>Delete</c> and <c>Update</c> overloads of a computed key call these builders, so they are checked too.
    /// A component that is not <c>Strict</c> gets no statement.
    /// </summary>
    private static void GenerateDateTimeKindCheck(StringBuilder sb, EntityModel entity, PropertyModel component, string parameterName, int indentLevel)
    {
        var check = DateTimeKindCheck.ForKeyComponent(entity, component);
        if (check == null)
        {
            return;
        }
        var indent = new string(' ', indentLevel * 4);
        sb.AppendLine($"{indent}{check.RequireParameterStatement(parameterName)}");
        sb.AppendLine();
    }
    /// <summary>
    /// Generates comprehensive parameter validation for key builder methods.
    /// </summary>
    private static void GenerateParameterValidation(StringBuilder sb, string parameterName, string propertyType, int indentLevel = 3)
    {
        var indent = new string(' ', indentLevel * 4);

        // Null checks for nullable parameters
        if (IsNullableType(propertyType))
        {
            sb.AppendLine($"{indent}if ({parameterName} == null)");
            sb.AppendLine($"{indent}    throw new System.ArgumentNullException(nameof({parameterName}), \"Key parameter cannot be null.\");");
            sb.AppendLine();
        }

        // String-specific validation
        if (propertyType == "string" || propertyType.EndsWith("?"))
        {
            sb.AppendLine($"{indent}if (string.IsNullOrWhiteSpace({parameterName}))");
            sb.AppendLine($"{indent}    throw new System.ArgumentException(\"String key parameter cannot be null, empty, or whitespace.\", nameof({parameterName}));");
            sb.AppendLine();

            // Check for problematic characters in string keys
            sb.AppendLine($"{indent}if ({parameterName}.Contains('\\0'))");
            sb.AppendLine($"{indent}    throw new System.ArgumentException(\"Key parameter cannot contain null characters.\", nameof({parameterName}));");
            sb.AppendLine();
        }

        // Guid-specific validation
        if (propertyType.Contains("Guid"))
        {
            sb.AppendLine($"{indent}if ({parameterName} == System.Guid.Empty)");
            sb.AppendLine($"{indent}    throw new System.ArgumentException(\"Guid key parameter cannot be empty.\", nameof({parameterName}));");
            sb.AppendLine();
        }

        // DateTime-specific validation
        if (propertyType.Contains("DateTime"))
        {
            sb.AppendLine($"{indent}if ({parameterName} == default)");
            sb.AppendLine($"{indent}    throw new System.ArgumentException(\"DateTime key parameter cannot be default value.\", nameof({parameterName}));");
            sb.AppendLine();
        }

        // Numeric validation for negative values that might be problematic
        if (IsNumericType(propertyType) && !propertyType.Contains("uint") && !propertyType.Contains("UInt"))
        {
            sb.AppendLine($"{indent}if ({parameterName} < 0)");
            sb.AppendLine($"{indent}    System.Diagnostics.Debug.WriteLine($\"Warning: Negative value {{{{parameterName}}}} used in key generation may cause sorting issues.\");");
            sb.AppendLine();
        }
    }

    /// <summary>
    /// Gets the appropriate parameter type for a property type.
    /// </summary>
    private static string GetParameterType(string propertyType)
    {
        // Handle nullable types
        if (propertyType.EndsWith("?"))
        {
            return propertyType;
        }

        // Handle generic nullable types
        if (propertyType.StartsWith("System.Nullable<") || propertyType.StartsWith("Nullable<"))
        {
            return propertyType;
        }

        return propertyType;
    }

    /// <summary>
    /// Gets a safe parameter name from a property name. A name that is a reserved C# keyword is escaped with @.
    /// </summary>
    private static string GetParameterName(string propertyName)
    {
        // Convert to camelCase
        if (string.IsNullOrEmpty(propertyName))
            return "value";

        return PropertyMappingEmitter.EscapePropertyName(char.ToLowerInvariant(propertyName[0]) + propertyName.Substring(1), includeDynamoDbReservedWords: false);
    }

    /// <summary>
    /// Determines if a type is nullable.
    /// </summary>
    private static bool IsNullableType(string propertyType)
    {
        return propertyType.EndsWith("?") ||
               propertyType.StartsWith("System.Nullable<") ||
               propertyType.StartsWith("Nullable<") ||
               propertyType == "string"; // strings are reference types and nullable by default
    }

    /// <summary>
    /// Determines if a type is numeric.
    /// </summary>
    private static bool IsNumericType(string propertyType)
    {
        var numericTypes = new HashSet<string>
        {
            "int", "int?", "System.Int32", "System.Int32?",
            "long", "long?", "System.Int64", "System.Int64?",
            "short", "short?", "System.Int16", "System.Int16?",
            "byte", "byte?", "System.Byte", "System.Byte?",
            "uint", "uint?", "System.UInt32", "System.UInt32?",
            "ulong", "ulong?", "System.UInt64", "System.UInt64?",
            "ushort", "ushort?", "System.UInt16", "System.UInt16?",
            "sbyte", "sbyte?", "System.SByte", "System.SByte?",
            "decimal", "decimal?", "System.Decimal", "System.Decimal?",
            "double", "double?", "System.Double", "System.Double?",
            "float", "float?", "System.Single", "System.Single?"
        };

        return numericTypes.Contains(propertyType);
    }

    /// <summary>
    /// Converts a name to a safe class name.
    /// </summary>
    private static string GetSafeClassName(string name)
    {
        // Remove invalid characters and ensure it starts with a letter or underscore
        var safeName = new StringBuilder();

        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];

            if (i == 0)
            {
                // First character must be letter or underscore
                if (char.IsLetter(c) || c == '_')
                {
                    safeName.Append(c);
                }
                else if (char.IsDigit(c))
                {
                    safeName.Append('_').Append(c);
                }
                else
                {
                    safeName.Append('_');
                }
            }
            else
            {
                // Subsequent characters can be letters, digits, or underscores
                if (char.IsLetterOrDigit(c) || c == '_')
                {
                    safeName.Append(c);
                }
                else
                {
                    safeName.Append('_');
                }
            }
        }

        var result = safeName.ToString();

        // Ensure we don't have an empty result
        if (string.IsNullOrEmpty(result))
        {
            result = "_Keys";
        }

        // An index named like a reserved keyword ("class") must still be a valid nested class name
        return PropertyMappingEmitter.EscapePropertyName(result, includeDynamoDbReservedWords: false);
    }

    /// <summary>
    /// Represents key formatting information.
    /// </summary>
    private class KeyFormatInfo
    {
        public string Prefix { get; set; }
        public string Separator { get; set; } = "#";
    }
}