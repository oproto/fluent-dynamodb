using Oproto.FluentDynamoDb.SourceGenerator.Utilities;
using Microsoft.CodeAnalysis;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Generates UpdateExpressions and UpdateModel classes for type-safe update operations.
/// </summary>
/// <remarks>
/// <para>
/// For each entity with [DynamoDbTable] attribute, this generator creates two helper classes:
/// </para>
/// <list type="bullet">
/// <item><description>{Entity}UpdateExpressions: Contains UpdateExpressionProperty&lt;T&gt; properties for use in expressions</description></item>
/// <item><description>{Entity}UpdateModel: Contains nullable properties representing values to update</description></item>
/// </list>
/// <para>
/// These classes enable type-safe, expression-based update operations with IntelliSense support
/// and compile-time validation.
/// </para>
/// </remarks>
internal static class UpdateExpressionsGenerator
{
    /// <summary>
    /// Generates the UpdateExpressions class for an entity.
    /// </summary>
    /// <param name="entity">The entity model to generate the UpdateExpressions class for.</param>
    /// <returns>The generated C# source code.</returns>
    public static string GenerateUpdateExpressionsClass(EntityModel entity)
    {
        var sb = new StringBuilder();

        // File header
        FileHeaderGenerator.GenerateFileHeader(sb);

        // Using statements
        sb.AppendLine("using Oproto.FluentDynamoDb.Expressions;");
        sb.AppendLine();

        // Namespace
        NamespaceBlock.Open(sb, entity.Namespace);

        // Class XML documentation
        sb.AppendLine("    /// <summary>");
        sb.AppendLine($"    /// Expression parameter class for {entity.ClassName} update operations.");
        sb.AppendLine("    /// Properties are wrapped in UpdateExpressionProperty&lt;T&gt; to enable type-safe extension methods.");
        sb.AppendLine("    /// </summary>");
        sb.AppendLine("    /// <remarks>");
        sb.AppendLine("    /// <para>");
        sb.AppendLine("    /// This class is used as the parameter type in update expression lambdas. Each property");
        sb.AppendLine("    /// is wrapped in UpdateExpressionProperty&lt;T&gt; which enables extension methods like Add(),");
        sb.AppendLine("    /// Remove(), Delete(), and DynamoDB functions to be available based on the property type.");
        sb.AppendLine("    /// </para>");
        sb.AppendLine("    /// <para><strong>Usage:</strong></para>");
        sb.AppendLine("    /// <code>");
        sb.AppendLine($"    /// table.{entity.ClassName}.Update(key)");
        sb.AppendLine($"    ///     .Set(x => new {entity.ClassName}UpdateModel");
        sb.AppendLine("    ///     {");
        sb.AppendLine("    ///         // Use x.PropertyName to access UpdateExpressionProperty&lt;T&gt; for operations");
        sb.AppendLine("    ///     })");
        sb.AppendLine("    ///     .UpdateAsync();");
        sb.AppendLine("    /// </code>");
        sb.AppendLine("    /// </remarks>");

        // Class declaration
        sb.AppendLine($"    public partial class {entity.ClassName}UpdateExpressions");
        sb.AppendLine("    {");

        // Generate properties with exclusion/inclusion filtering
        var alreadyGenerated = new HashSet<string>();

        foreach (var property in entity.Properties.Where(p => p.HasAttributeMapping && !p.IsEmittedBlindIndex))
        {
            // EXCLUSION: Skip blind index properties: the library writes them from their source
            // EXCLUSION: Skip key properties (Req 1)
            if (property.IsPartitionKey || property.IsSortKey)
                continue;

            // EXCLUSION: Skip constant key properties — value cannot change (Req 8.1, 8.2, 8.3)
            // Independent of existing key exclusion logic (belt-and-suspenders)
            if (property.IsConstantKey)
                continue;

            // EXCLUSION: Skip extracted properties whose source is a key (Req 2)
            if (property.IsExtracted && IsExtractedFromKeyProperty(property, entity))
                continue;

            // EXCLUSION: Skip source properties of key-based computed fields (Req 3.5)
            if (IsSourcePropertyOfKeyComputed(property, entity))
                continue;

            // EXCLUSION: Skip extracted properties of key-based computed fields (Req 3.5)
            if (IsExtractedPropertyOfKeyComputed(property, entity))
                continue;

            GenerateUpdateExpressionProperty(sb, property, entity);
            alreadyGenerated.Add(property.PropertyName);
        }

        // INCLUSION: Add source properties of non-key computed fields (Req 3.2)
        // These may not have HasAttributeMapping (they're virtual properties)
        foreach (var computedProp in GetNonKeyComputedProperties(entity))
        {
            foreach (var sourcePropName in computedProp.ComputedKey!.SourceProperties)
            {
                if (alreadyGenerated.Contains(sourcePropName))
                    continue;

                var sourceProp = entity.Properties.FirstOrDefault(p => p.PropertyName == sourcePropName);
                if (sourceProp != null)
                {
                    GenerateUpdateExpressionProperty(sb, sourceProp, entity);
                    alreadyGenerated.Add(sourcePropName);
                }
            }
        }

        // Skips this member of the parent when the class is the type of a nested map: x.MailingAddress.NoUpdate() (issue #452).
        // A property named NoUpdate keeps its place: the method is not emitted, so the generated class always compiles.
        if (!entity.Properties.Any(p => p.PropertyName == NoUpdateMethodName))
        {
            GenerateNoUpdateMethod(sb, entity);
        }

        // Close class
        sb.AppendLine("    }");

        // Close namespace
        NamespaceBlock.Close(sb, entity.Namespace);

        return sb.ToString();
    }

    /// <summary>
    /// The name of the method that skips a nested map member in an update lambda.
    /// </summary>
    internal const string NoUpdateMethodName = "NoUpdate";

    /// <summary>
    /// Emits <c>NoUpdate()</c>, which returns the update model of the class so that a conditional such as
    /// <c>flag ? new AddressUpdateModel { ... } : x.MailingAddress.NoUpdate()</c> has one type. The translator skips the member.
    /// </summary>
    private static void GenerateNoUpdateMethod(StringBuilder sb, EntityModel entity)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Skips this nested map in an update expression: no operation is generated for it and the stored map is left unchanged.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <returns>Never returns - this method throws if called directly.</returns>");
        sb.AppendLine("        /// <exception cref=\"global::System.InvalidOperationException\">Always thrown - this method is only for use in update expressions.</exception>");
        sb.AppendLine("        /// <remarks>");
        sb.AppendLine("        /// Use it as the other branch of a conditional, for example <c>MailingAddress = flag ? new AddressUpdateModel { ... } : x.MailingAddress.NoUpdate()</c>.");
        sb.AppendLine("        /// This is different from assigning <c>null</c>, which sets the attribute to the DynamoDB NULL type.");
        sb.AppendLine("        /// </remarks>");
        sb.AppendLine("        [global::Oproto.FluentDynamoDb.Expressions.ExpressionOnly]");
        sb.AppendLine($"        public {entity.ClassName}UpdateModel NoUpdate()");
        sb.AppendLine("            => throw new global::System.InvalidOperationException(");
        sb.AppendLine("                \"This method is only for use in update expressions and should not be called directly. \" +");
        sb.AppendLine("                \"Use it within a Set() lambda to skip updating a nested map conditionally.\");");
    }

    /// <summary>
    /// Generates the UpdateModel class for an entity.
    /// </summary>
    /// <param name="entity">The entity model to generate the UpdateModel class for.</param>
    /// <param name="diagnostics">Optional list to collect diagnostics encountered during generation.</param>
    /// <returns>The generated C# source code.</returns>
    public static string GenerateUpdateModelClass(EntityModel entity, List<Diagnostic>? diagnostics = null)
    {
        var sb = new StringBuilder();

        // File header
        FileHeaderGenerator.GenerateFileHeader(sb);

        // Using statements (add System for nullable types)
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        
        // Add Entities namespace for DynamicFieldCollection if dynamic fields are enabled
        if (entity.EnableDynamicFields)
        {
            sb.AppendLine("using Oproto.FluentDynamoDb.Entities;");
        }
        
        sb.AppendLine();

        // Namespace
        NamespaceBlock.Open(sb, entity.Namespace);

        // Class XML documentation
        sb.AppendLine("    /// <summary>");
        sb.AppendLine($"    /// Return type for {entity.ClassName} update expressions.");
        sb.AppendLine("    /// Properties are nullable to indicate which attributes to update.");
        sb.AppendLine("    /// </summary>");
        sb.AppendLine("    /// <remarks>");
        sb.AppendLine("    /// <para>");
        sb.AppendLine("    /// This class is used as the return type in update expression lambdas. Properties can be");
        sb.AppendLine("    /// set to constant values, variables, or the result of operations like Add(), Remove(), etc.");
        sb.AppendLine("    /// Only properties that are assigned in the expression will be included in the update.");
        sb.AppendLine("    /// </para>");
        sb.AppendLine("    /// <para><strong>Usage:</strong></para>");
        sb.AppendLine("    /// <code>");
        sb.AppendLine($"    /// table.{entity.ClassName}.Update(key)");
        sb.AppendLine($"    ///     .Set(x => new {entity.ClassName}UpdateModel");
        sb.AppendLine("    ///     {");
        sb.AppendLine("    ///         // Assign values to properties you want to update");
        sb.AppendLine("    ///     })");
        sb.AppendLine("    ///     .UpdateAsync();");
        sb.AppendLine("    /// </code>");
        sb.AppendLine("    /// </remarks>");

        // Class declaration
        sb.AppendLine($"    public partial class {entity.ClassName}UpdateModel");
        sb.AppendLine("    {");

        // Generate properties with exclusion/inclusion filtering
        var alreadyGenerated = new HashSet<string>();

        foreach (var property in entity.Properties.Where(p => p.HasAttributeMapping && !p.IsEmittedBlindIndex))
        {
            // EXCLUSION: Skip blind index properties: the library writes them from their source
            // EXCLUSION: Skip key properties (Req 1)
            if (property.IsPartitionKey || property.IsSortKey)
                continue;

            // EXCLUSION: Skip constant key properties — value cannot change (Req 8.1, 8.2, 8.3)
            // Independent of existing key exclusion logic (belt-and-suspenders)
            if (property.IsConstantKey)
                continue;

            // EXCLUSION: Skip extracted properties whose source is a key (Req 2)
            if (property.IsExtracted)
            {
                // Handle [Extracted] referencing non-existent property (Req 2.4)
                var sourceExists = entity.Properties.Any(p => p.PropertyName == property.ExtractedKey!.SourceProperty);
                if (!sourceExists)
                {
                    // Emit diagnostic and skip this property
                    if (diagnostics != null)
                    {
                        var location = property.PropertyDeclaration?.Identifier.GetLocation()
                            ?? entity.ClassDeclaration?.Identifier.GetLocation()
                            ?? Location.None;
                        diagnostics.Add(Diagnostic.Create(
                            DiagnosticDescriptors.InvalidExtractedKeySource,
                            location,
                            property.PropertyName,
                            property.ExtractedKey!.SourceProperty));
                    }
                    continue;
                }

                if (IsExtractedFromKeyProperty(property, entity))
                    continue;
            }

            // EXCLUSION: Skip source properties of key-based computed fields (Req 3.5)
            if (IsSourcePropertyOfKeyComputed(property, entity))
                continue;

            // EXCLUSION: Skip extracted properties of key-based computed fields (Req 3.5)
            if (IsExtractedPropertyOfKeyComputed(property, entity))
                continue;

            GenerateUpdateModelProperty(sb, property, entity);
            alreadyGenerated.Add(property.PropertyName);
        }

        // INCLUSION: Add source properties of non-key computed fields (Req 3.2)
        // These may not have HasAttributeMapping (they're virtual properties)
        foreach (var computedProp in GetNonKeyComputedProperties(entity))
        {
            foreach (var sourcePropName in computedProp.ComputedKey!.SourceProperties)
            {
                if (alreadyGenerated.Contains(sourcePropName))
                    continue;

                var sourceProp = entity.Properties.FirstOrDefault(p => p.PropertyName == sourcePropName);
                if (sourceProp != null)
                {
                    GenerateUpdateModelProperty(sb, sourceProp, entity);
                    alreadyGenerated.Add(sourcePropName);
                }
            }
        }

        // Generate DynamicFields property if enabled
        if (entity.EnableDynamicFields)
        {
            GenerateDynamicFieldsUpdateModelProperty(sb);
        }

        // Close class
        sb.AppendLine("    }");

        // Close namespace
        NamespaceBlock.Close(sb, entity.Namespace);

        return sb.ToString();
    }

    /// <summary>
    /// Generates the DynamicFields property for the UpdateModel class.
    /// </summary>
    private static void GenerateDynamicFieldsUpdateModelProperty(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine("        /// Gets or sets the dynamic fields to update.");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        /// <remarks>");
        sb.AppendLine("        /// <para>");
        sb.AppendLine("        /// Set to a <see cref=\"DynamicFieldCollection\"/> to update specific dynamic fields.");
        sb.AppendLine("        /// Leave null to not modify any dynamic fields.");
        sb.AppendLine("        /// </para>");
        sb.AppendLine("        /// <para><strong>Usage patterns:</strong></para>");
        sb.AppendLine("        /// <list type=\"bullet\">");
        sb.AppendLine("        /// <item><description>Use <c>entity.DynamicFields.ChangesOnly()</c> to update only changed fields after loading an entity</description></item>");
        sb.AppendLine("        /// <item><description>Create a new <see cref=\"DynamicFieldCollection\"/> and set fields directly for targeted updates</description></item>");
        sb.AppendLine("        /// <item><description>Use <c>collection.Remove(fieldName)</c> to mark fields for removal</description></item>");
        sb.AppendLine("        /// </list>");
        sb.AppendLine("        /// <para><strong>Example:</strong></para>");
        sb.AppendLine("        /// <code>");
        sb.AppendLine("        /// // Update only changed dynamic fields");
        sb.AppendLine("        /// var entity = await table.GetAsync(pk, sk);");
        sb.AppendLine("        /// entity.DynamicFields.SetString(\"color\", \"Red\");");
        sb.AppendLine("        /// await table.Update(pk, sk)");
        sb.AppendLine("        ///     .Set(x => new EntityUpdateModel { DynamicFields = entity.DynamicFields.ChangesOnly() })");
        sb.AppendLine("        ///     .UpdateAsync();");
        sb.AppendLine("        /// </code>");
        sb.AppendLine("        /// </remarks>");
        sb.AppendLine("        public DynamicFieldCollection? DynamicFields { get; set; }");
    }

    /// <summary>
    /// Generates a single UpdateExpressionProperty property.
    /// </summary>
    private static void GenerateUpdateExpressionProperty(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var propertyName = property.PropertyName;
        var propertyType = property.PropertyType;
        var isKeyProperty = property.IsPartitionKey || property.IsSortKey;

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine($"        /// Gets the {propertyName} property for use in update expressions.");
        sb.AppendLine("        /// </summary>");

        // Add additional documentation for key properties
        if (isKeyProperty)
        {
            sb.AppendLine("        /// <remarks>");
            sb.AppendLine("        /// <para><strong>Warning:</strong></para>");
            sb.AppendLine("        /// <para>");
            if (property.IsPartitionKey && property.IsSortKey)
            {
                sb.AppendLine("        /// This property is both a partition key and sort key and cannot be updated.");
            }
            else if (property.IsPartitionKey)
            {
                sb.AppendLine("        /// This property is a partition key and cannot be updated.");
            }
            else
            {
                sb.AppendLine("        /// This property is a sort key and cannot be updated.");
            }
            sb.AppendLine("        /// Attempting to update this property will result in an InvalidUpdateOperationException.");
            sb.AppendLine("        /// </para>");
            sb.AppendLine("        /// </remarks>");
        }

        var isNestedMap = TryGetNestedUpdateMapType(property, entity, out var nestedMapType);
        if (isNestedMap)
        {
            sb.AppendLine("        /// <remarks>");
            sb.AppendLine("        /// <para>");
            sb.AppendLine("        /// The members of this map can be read in an update lambda, for example <c>x." + propertyName + ".Member + 1</c>,");
            sb.AppendLine("        /// <c>x." + propertyName + ".Member.Add(1)</c> or <c>x." + propertyName + ".Member.Append(item)</c>.");
            sb.AppendLine("        /// </para>");
            sb.AppendLine("        /// </remarks>");
        }
        // Add documentation about available operations based on type
        if (!isKeyProperty && !isNestedMap)
        {
            var operations = GetAvailableOperations(propertyType);
            if (operations.Count > 0)
            {
                if (!isKeyProperty)
                {
                    sb.AppendLine("        /// <remarks>");
                }
                sb.AppendLine("        /// <para><strong>Available Operations:</strong></para>");
                sb.AppendLine("        /// <list type=\"bullet\">");
                foreach (var operation in operations)
                {
                    sb.AppendLine($"        /// <item><description>{operation}</description></item>");
                }
                sb.AppendLine("        /// </list>");
                sb.AppendLine("        /// </remarks>");
            }
        }

        // A map whose update model is nested (a [DynamoDbMap] of a [DynamoDbEntity] class): the members of the map type can be read
        // in an update lambda (x.Meta.Counter + 1), so the property is the update expressions class of the map type.
        // It is created on first use, because a map type can refer to itself.
        if (isNestedMap)
        {
            var nestedExpressionsType = GetNestedUpdateExpressionsTypeName(nestedMapType);
            var fieldName = $"__nested_{propertyName}";
            sb.AppendLine($"        private {nestedExpressionsType}? {fieldName};");
            AppendEncryptedMarker(sb, property);
            sb.AppendLine($"        public {nestedExpressionsType} {PropertyMappingEmitter.EscapePropertyName(propertyName, includeDynamoDbReservedWords: false)} => {fieldName} ??= new();");
            return;
        }
        // Property declaration
        AppendEncryptedMarker(sb, property);
        sb.AppendLine($"        public UpdateExpressionProperty<{propertyType}> {PropertyMappingEmitter.EscapePropertyName(propertyName, includeDynamoDbReservedWords: false)} {{ get; }} = new();");
    }
    /// <summary>
    /// Marks the generated property of an <c>[Encrypted]</c> source property with <c>[Encrypted]</c>. The translator reads it to reject
    /// an arithmetic, Add, Delete or list operation on an encrypted member of a nested map, whose value it cannot encrypt.
    /// </summary>
    private static void AppendEncryptedMarker(StringBuilder sb, PropertyModel property)
    {
        if (property.Security?.IsEncrypted == true)
        {
            sb.AppendLine("        [global::Oproto.FluentDynamoDb.Attributes.Encrypted]");
        }
    }
    /// <summary>
    /// Finds the map type of a property whose update model is a nested update model: a <c>[DynamoDbMap]</c> property
    /// that is not a dictionary and whose type has <c>[DynamoDbEntity]</c> or <c>[DynamoDbTable]</c>.
    /// </summary>
    private static bool TryGetNestedUpdateMapType(PropertyModel property, EntityModel entity, out INamedTypeSymbol nestedType)
    {
        nestedType = null!;
        if (property.ComplexType?.IsMap == true &&
            !property.PropertyType.Contains("Dictionary<") &&
            entity.SemanticModel != null &&
            property.PropertyDeclaration != null)
        {
            var propertySymbol = entity.SemanticModel.GetDeclaredSymbol(property.PropertyDeclaration) as IPropertySymbol;
            if (propertySymbol?.Type is INamedTypeSymbol nestedTypeSymbol && HasDynamoDbEntityAttribute(nestedTypeSymbol))
            {
                nestedType = nestedTypeSymbol;
                return true;
            }
        }
        return false;
    }
    /// <summary>
    /// The fully qualified name of the update expressions class that is generated for a map type.
    /// </summary>
    private static string GetNestedUpdateExpressionsTypeName(INamedTypeSymbol nestedType)
    {
        var ns = nestedType.ContainingNamespace;
        return ns == null || ns.IsGlobalNamespace
            ? $"global::{nestedType.Name}UpdateExpressions"
            : $"global::{ns.ToDisplayString()}.{nestedType.Name}UpdateExpressions";
    }

    /// <summary>
    /// Generates a single UpdateModel property.
    /// </summary>
    private static void GenerateUpdateModelProperty(StringBuilder sb, PropertyModel property, EntityModel entity)
    {
        var propertyName = property.PropertyName;
        var propertyType = property.PropertyType;
        var isKeyProperty = property.IsPartitionKey || property.IsSortKey;

        // Check if this is a nested map property that should use a nested UpdateModel type
        var useNestedUpdateModel = false;
        string? nestedUpdateModelType = null;
        if (TryGetNestedUpdateMapType(property, entity, out var nestedTypeSymbol))
        {
            useNestedUpdateModel = true;
            nestedUpdateModelType = $"{nestedTypeSymbol.Name}UpdateModel";
        }
        string nullableType;
        if (useNestedUpdateModel && nestedUpdateModelType != null)
        {
            nullableType = $"{nestedUpdateModelType}?";
        }
        else
        {
            nullableType = MakeNullable(propertyType, property.IsNullable);
        }

        sb.AppendLine();
        sb.AppendLine("        /// <summary>");
        sb.AppendLine($"        /// Gets or sets the {propertyName} value to update.");
        sb.AppendLine("        /// </summary>");

        // Add documentation about setting values
        sb.AppendLine("        /// <remarks>");
        sb.AppendLine("        /// <para>");
        if (useNestedUpdateModel)
        {
            sb.AppendLine($"        /// Use {nestedUpdateModelType} to partially update nested properties.");
        }
        else
        {
            sb.AppendLine("        /// Can be set to a constant value, variable, or the result of an operation like Add(), Remove(), etc.");
        }
        sb.AppendLine("        /// </para>");

        // Add warning for key properties
        if (isKeyProperty)
        {
            sb.AppendLine("        /// <para><strong>Warning:</strong></para>");
            sb.AppendLine("        /// <para>");
            if (property.IsPartitionKey && property.IsSortKey)
            {
                sb.AppendLine("        /// This property is both a partition key and sort key and cannot be updated.");
            }
            else if (property.IsPartitionKey)
            {
                sb.AppendLine("        /// This property is a partition key and cannot be updated.");
            }
            else
            {
                sb.AppendLine("        /// This property is a sort key and cannot be updated.");
            }
            sb.AppendLine("        /// Attempting to update this property will result in an InvalidUpdateOperationException.");
            sb.AppendLine("        /// </para>");
        }

        sb.AppendLine("        /// </remarks>");

        // Property declaration
        sb.AppendLine($"        public {nullableType} {PropertyMappingEmitter.EscapePropertyName(propertyName, includeDynamoDbReservedWords: false)} {{ get; set; }}");
    }

    /// <summary>
    /// Gets a list of available operations for a property type.
    /// </summary>
    private static List<string> GetAvailableOperations(string propertyType)
    {
        var operations = new List<string>();

        // Check for numeric types (support Add)
        if (IsNumericType(propertyType))
        {
            operations.Add("Add() - Atomic increment/decrement");
            operations.Add("Arithmetic (+, -) - Arithmetic operations in SET");
        }

        // Check for HashSet types (support Add and Delete)
        if (propertyType.StartsWith("HashSet<") || propertyType.StartsWith("System.Collections.Generic.HashSet<"))
        {
            operations.Add("Add() - Add elements to set");
            operations.Add("Delete() - Remove elements from set");
        }

        // Check for List types (support ListAppend and ListPrepend)
        if (propertyType.StartsWith("List<") || propertyType.StartsWith("System.Collections.Generic.List<"))
        {
            operations.Add("ListAppend() - Append elements to list");
            operations.Add("ListPrepend() - Prepend elements to list");
        }

        // All types support Remove and IfNotExists
        operations.Add("Remove() - Remove attribute");
        operations.Add("IfNotExists() - Set value if attribute doesn't exist");

        return operations;
    }

    /// <summary>
    /// Checks if a type is numeric.
    /// </summary>
    private static bool IsNumericType(string propertyType)
    {
        var numericTypes = new[]
        {
            "int", "System.Int32",
            "long", "System.Int64",
            "decimal", "System.Decimal",
            "double", "System.Double",
            "float", "System.Single",
            "short", "System.Int16",
            "byte", "System.Byte",
            "int?", "System.Int32?",
            "long?", "System.Int64?",
            "decimal?", "System.Decimal?",
            "double?", "System.Double?",
            "float?", "System.Single?",
            "short?", "System.Int16?",
            "byte?", "System.Byte?"
        };

        return numericTypes.Contains(propertyType);
    }

    /// <summary>
    /// Makes a type nullable if it isn't already.
    /// </summary>
    private static string MakeNullable(string propertyType, bool isAlreadyNullable)
    {
        // If already nullable, return as-is
        if (isAlreadyNullable || propertyType.EndsWith("?"))
        {
            return propertyType;
        }

        // Reference types are already nullable in nullable context
        if (IsReferenceType(propertyType))
        {
            return propertyType + "?";
        }

        // Value types need ? suffix
        return propertyType + "?";
    }

    /// <summary>
    /// Checks if a type is a reference type.
    /// </summary>
    private static bool IsReferenceType(string propertyType)
    {
        // Common reference types
        var referenceTypes = new[]
        {
            "string", "System.String",
            "object", "System.Object"
        };

        if (referenceTypes.Contains(propertyType))
        {
            return true;
        }

        // Collections are reference types
        if (propertyType.StartsWith("List<") || propertyType.StartsWith("System.Collections.Generic.List<") ||
            propertyType.StartsWith("HashSet<") || propertyType.StartsWith("System.Collections.Generic.HashSet<") ||
            propertyType.StartsWith("Dictionary<") || propertyType.StartsWith("System.Collections.Generic.Dictionary<") ||
            propertyType.EndsWith("[]"))
        {
            return true;
        }

        // Value types
        var valueTypes = new[]
        {
            "int", "System.Int32",
            "long", "System.Int64",
            "decimal", "System.Decimal",
            "double", "System.Double",
            "float", "System.Single",
            "short", "System.Int16",
            "byte", "System.Byte",
            "bool", "System.Boolean",
            "DateTime", "System.DateTime",
            "DateTimeOffset", "System.DateTimeOffset",
            "TimeSpan", "System.TimeSpan",
            "Guid", "System.Guid"
        };

        return !valueTypes.Contains(propertyType);
    }

    /// <summary>
    /// Generates UpdateModel classes for nested types that have [DynamoDbMap] attribute
    /// and whose property type has [DynamoDbEntity] attribute.
    /// </summary>
    /// <remarks>
    /// This method returns an empty list because:
    /// - Types with [DynamoDbEntity] or [DynamoDbTable] attributes are already handled by the main generator
    /// - Types without these attributes should not have UpdateModel generated
    /// 
    /// The main generator already generates UpdateModel classes for all entities with [DynamoDbEntity]
    /// or [DynamoDbTable] attributes, so no additional generation is needed here.
    /// </remarks>
    /// <param name="entity">The entity model containing properties to analyze.</param>
    /// <param name="semanticModel">The semantic model for type resolution.</param>
    /// <returns>An empty list since all UpdateModel generation is handled by the main generator.</returns>
    public static List<(string TypeName, string Namespace, string Code)> GenerateNestedUpdateModelClasses(
        EntityModel entity,
        SemanticModel? semanticModel)
    {
        // All UpdateModel generation is handled by the main generator:
        // - Types with [DynamoDbEntity] attribute have their UpdateModel generated automatically
        // - Types with [DynamoDbTable] attribute have their UpdateModel generated automatically
        // - Types without these attributes should not have UpdateModel generated
        return new List<(string TypeName, string Namespace, string Code)>();
    }

    /// <summary>
    /// Checks if a type symbol has the [DynamoDbEntity] or [DynamoDbTable] attribute.
    /// </summary>
    private static bool HasDynamoDbEntityAttribute(INamedTypeSymbol typeSymbol)
    {
        return typeSymbol.GetAttributes().Any(attr =>
        {
            var attrName = attr.AttributeClass?.Name;
            return attrName == "DynamoDbEntityAttribute" ||
                   attrName == "DynamoDbEntity" ||
                   attrName == "DynamoDbTableAttribute" ||
                   attrName == "DynamoDbTable";
        });
    }

    /// <summary>
    /// Checks if an extracted property's source is a key property (partition key or sort key).
    /// </summary>
    /// <param name="property">The property to check.</param>
    /// <param name="entity">The entity containing all properties.</param>
    /// <returns>True if the property is extracted from a key property; otherwise, false.</returns>
    private static bool IsExtractedFromKeyProperty(PropertyModel property, EntityModel entity)
    {
        if (property.ExtractedKey == null) return false;
        var sourceProperty = entity.Properties
            .FirstOrDefault(p => p.PropertyName == property.ExtractedKey.SourceProperty);
        return sourceProperty != null && (sourceProperty.IsPartitionKey || sourceProperty.IsSortKey);
    }

    /// <summary>
    /// Checks if a property is a source property of a key-based computed field.
    /// A property is a source of a key-based computed field if there exists a computed property
    /// that is a key (PK or SK) and that computed property lists this property's name in its SourceProperties.
    /// </summary>
    /// <param name="property">The property to check.</param>
    /// <param name="entity">The entity containing all properties.</param>
    /// <returns>True if the property is a source of a key-based computed field; otherwise, false.</returns>
    private static bool IsSourcePropertyOfKeyComputed(PropertyModel property, EntityModel entity)
    {
        return entity.Properties.Any(p =>
            p.IsComputed &&
            (p.IsPartitionKey || p.IsSortKey) &&
            p.ComputedKey!.SourceProperties.Contains(property.PropertyName));
    }

    /// <summary>
    /// Checks if a property is an extracted property of a key-based computed field.
    /// </summary>
    /// <param name="property">The property to check.</param>
    /// <param name="entity">The entity containing all properties.</param>
    /// <returns>True if the property is extracted from a key-based computed field; otherwise, false.</returns>
    private static bool IsExtractedPropertyOfKeyComputed(PropertyModel property, EntityModel entity)
    {
        if (property.ExtractedKey == null) return false;
        var sourceProp = entity.Properties
            .FirstOrDefault(p => p.PropertyName == property.ExtractedKey.SourceProperty);
        return sourceProp != null && sourceProp.IsComputed &&
               (sourceProp.IsPartitionKey || sourceProp.IsSortKey);
    }

    /// <summary>
    /// Gets computed properties that are not key properties (not partition key and not sort key).
    /// </summary>
    /// <param name="entity">The entity containing all properties.</param>
    /// <returns>An enumerable of computed properties that are not keys.</returns>
    private static IEnumerable<PropertyModel> GetNonKeyComputedProperties(EntityModel entity)
    {
        return entity.Properties.Where(p =>
            p.IsComputed && !p.IsPartitionKey && !p.IsSortKey);
    }
}
