using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using System.Collections.Immutable;

namespace Oproto.FluentDynamoDb.SourceGenerator;

/// <summary>
/// High-performance DynamoDB source generator with advanced optimizations and features.
/// Uses incremental generation, caching, and performance optimizations for fast builds.
/// </summary>
[Generator]
public class DynamoDbSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Register syntax receiver for classes with DynamoDbTable attribute
        var entityClasses = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (s, _) => IsDynamoDbEntity(s),
                transform: static (ctx, _) => GetEntityModel(ctx));
        // Note: We don't filter out null models here because we still need to report diagnostics

        // Register syntax receiver for classes with DynamoDbProjection attribute
        var projectionClasses = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (s, _) => IsDynamoDbProjection(s),
                transform: static (ctx, _) => ctx);

        // Access the compilation provider for schema version detection
        var compilationProvider = context.CompilationProvider;

        // Combine entity and projection classes with the compilation for processing
        var combined = entityClasses.Collect()
            .Combine(projectionClasses.Collect())
            .Combine(compilationProvider);

        // Register code generation
        context.RegisterSourceOutput(combined, Execute);
    }

    private static bool IsDynamoDbEntity(SyntaxNode node)
    {
        // Support both class and record declarations
        // Records are reference types in C# and can be used as DynamoDB entities
        TypeDeclarationSyntax? typeDecl = node switch
        {
            ClassDeclarationSyntax classDecl => classDecl,
            RecordDeclarationSyntax recordDecl => recordDecl,
            _ => null
        };

        if (typeDecl == null)
            return false;

        return typeDecl.AttributeLists.Any(al =>
            al.Attributes.Any(a =>
            {
                var attributeName = a.Name.ToString();
                return attributeName.Contains("DynamoDbTable") ||
                       attributeName.Contains("DynamoDbTableAttribute") ||
                       attributeName.Contains("DynamoDbEntity") ||
                       attributeName.Contains("DynamoDbEntityAttribute");
            }));
    }

    private static bool IsDynamoDbProjection(SyntaxNode node)
    {
        // Support both class and record declarations for projections
        TypeDeclarationSyntax? typeDecl = node switch
        {
            ClassDeclarationSyntax classDecl => classDecl,
            RecordDeclarationSyntax recordDecl => recordDecl,
            _ => null
        };

        if (typeDecl == null)
            return false;

        return typeDecl.AttributeLists.Any(al =>
            al.Attributes.Any(a =>
            {
                var attributeName = a.Name.ToString();
                return attributeName.Contains("DynamoDbProjection") ||
                       attributeName.Contains("DynamoDbProjectionAttribute");
            }));
    }

    /// <summary>
    /// The name of an entity type and the names of the entity types that its generated code calls into.
    /// </summary>
    private sealed class EntityReferences
    {
        public EntityReferences(string typeName, string[] references)
        {
            TypeName = typeName;
            References = references;
        }

        public string TypeName { get; }

        public string[] References { get; }
    }

    private static (EntityModel? Model, IReadOnlyList<Diagnostic> Diagnostics, EntityReferences? References) GetEntityModel(GeneratorSyntaxContext context)
    {
        // Support both class and record declarations
        TypeDeclarationSyntax? typeDecl = context.Node switch
        {
            ClassDeclarationSyntax classDecl => classDecl,
            RecordDeclarationSyntax recordDecl => recordDecl,
            _ => null
        };

        if (typeDecl == null)
            return (null, Array.Empty<Diagnostic>(), null);

        try
        {
            var analyzer = new EntityAnalyzer();
            var entityModel = analyzer.AnalyzeEntity(typeDecl, context.SemanticModel);

            EntityReferences? references = null;
            if (context.SemanticModel.GetDeclaredSymbol(typeDecl) is INamedTypeSymbol typeSymbol)
            {
                references = new EntityReferences(
                    typeSymbol.ToDisplayString(),
                    PropertyTypeShapes.CollectReferencedEntityTypes(typeSymbol));
            }
            return (entityModel, analyzer.Diagnostics, references);
        }
        catch (Exception ex)
        {
            // Create a diagnostic for the exception to help with debugging
            var diagnostic = Diagnostic.Create(
                new DiagnosticDescriptor(
                    "DYNDB999",
                    "Source generator error",
                    "Source generator failed to analyze entity '{0}': {1}",
                    "DynamoDb",
                    DiagnosticSeverity.Error,
                    isEnabledByDefault: true),
                typeDecl.Identifier.GetLocation(),
                typeDecl.Identifier.ValueText,
                ex.Message);

            return (null, new[] { diagnostic }, null);
        }
    }

    private static void Execute(
        SourceProductionContext context,
        ((ImmutableArray<(EntityModel? Model, IReadOnlyList<Diagnostic> Diagnostics, EntityReferences? References)> Entities,
         ImmutableArray<GeneratorSyntaxContext> ProjectionContexts) Left,
         Compilation Compilation) input)
    {
        var (entities, projectionContexts) = input.Left;
        var compilation = input.Compilation;

        // No entities or projections in this compilation — nothing to generate, skip entirely.
        // This prevents spurious diagnostics (e.g., FDDB110) in projects that only transitively
        // reference FluentDynamoDb without defining any DynamoDB types.
        if (entities.IsEmpty && projectionContexts.IsEmpty)
            return;

        // Schema version gate: detect and validate schema version before any code generation
        var versionResult = SchemaVersionProvider.Detect(compilation);
        if (versionResult.ShouldHaltGeneration)
        {
            foreach (var diagnostic in versionResult.Diagnostics)
                context.ReportDiagnostic(diagnostic);
            return; // No code generation
        }

        // Report non-fatal diagnostics (FDDB110, FDDB113, FDDB116)
        foreach (var diagnostic in versionResult.Diagnostics)
            context.ReportDiagnostic(diagnostic);

        // Store the resolved schema version for future version-aware generation
        var schemaVersion = versionResult.Version;

        // First pass: collect all valid entity models and report diagnostics
        var validEntityModels = new List<EntityModel>();
        var entityReferences = new Dictionary<EntityModel, EntityReferences>();
        // The entity types that get no generated code: the generated code of an entity that uses one of them calls
        // methods that do not exist
        var rejectedTypes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (entity, diagnostics, references) in entities)
        {
            // Report diagnostics
            foreach (var diagnostic in diagnostics)
            {
                context.ReportDiagnostic(diagnostic);
            }

            if (entity == null)
            {
                if (references != null)
                    rejectedTypes.Add(references.TypeName);
                continue;
            }
            validEntityModels.Add(entity);
            if (references != null)
                entityReferences[entity] = references;
        }

        ExcludeEntitiesThatUseRejectedEntities(validEntityModels, entityReferences, rejectedTypes, context);

        // Pre-pass: count entities per table for MatchesEntity tier determination
        var entityCountByTable = validEntityModels
            .Where(e => !string.IsNullOrEmpty(e.TableName) && !e.TableName.StartsWith("_entity_"))
            .GroupBy(e => e.TableName)
            .ToDictionary(g => g.Key!, g => g.Count());

        foreach (var entity in validEntityModels)
        {
            if (!string.IsNullOrEmpty(entity.TableName) && entityCountByTable.TryGetValue(entity.TableName, out var count))
            {
                entity.TableEntityCount = count;
            }
        }

        // Group entities by table name for table class generation
        var entitiesByTable = GroupEntitiesByTableName(validEntityModels);

        // Validate default entity and namespace configuration for each table
        foreach (var tableGroup in entitiesByTable)
        {
            ValidateDefaultEntity(tableGroup.Value, context);
            ValidateTableNamespaceConsistency(tableGroup.Value, context);
        }

        // Pattern Resolution Pass: resolve bare [RelatedEntity] patterns by looking up
        // child entity metadata within each table group. Must run AFTER all entities are
        // analyzed and grouped, but BEFORE overlap analysis and code generation.
        var patternResolutionDiagnostics = PatternResolutionPass.Resolve(entitiesByTable);
        foreach (var diagnostic in patternResolutionDiagnostics)
        {
            context.ReportDiagnostic(diagnostic);
        }

        // Exclude failed relationships: remove relationships where SortKeyPattern is still
        // null after resolution. This prevents MapperGenerator from generating code for
        // unresolvable bare [RelatedEntity] relationships (Requirement 5.4).
        ExcludeFailedRelationships(entitiesByTable);
        // Related child sort keys: the mapper of a parent reads the sort key of its children, so a key that a child hides
        // (issue #349) is hidden in the parent's logs and exception items too.
        RelatedKeySensitivityPass.Resolve(entitiesByTable);

        // Re-validate resolved relationships: for entities that had bare [RelatedEntity]
        // patterns resolved, run validation to catch ambiguous or conflicting patterns
        // introduced by the inferred values (Requirements 8.1, 8.2, 8.3).
        RevalidateResolvedRelationships(entitiesByTable, context);

        // Overlap analysis pass: detect discriminator pattern overlaps within each table group
        // IMPORTANT: This must run BEFORE entity code generation so that OverlappingPatterns
        // is populated when GenerateDiscriminatorCheck emits exclusion guards.
        foreach (var tableGroup in entitiesByTable)
        {
            var tableEntities = tableGroup.Value;

            var overlapDiagnostics = PatternOverlapAnalyzer.Analyze(tableEntities);

            // Compound promotion pass — resolves same-score overlaps via cross-key disambiguation
            var compoundResult = CompoundPromotionPass.Analyze(tableEntities, overlapDiagnostics);

            // Filter out diagnostics for resolved pairs (Requirement 3.1, 3.2, 3.4)
            foreach (var diagnostic in overlapDiagnostics)
            {
                if (IsResolvedByCompoundPromotion(diagnostic, compoundResult.ResolvedPairs))
                    continue; // Suppressed — compound promotion resolved this pair
                context.ReportDiagnostic(diagnostic);
            }

            // Emit FDDB104 info diagnostics for resolved pairs (Requirement 3.3)
            foreach (var diagnostic in compoundResult.Diagnostics)
            {
                context.ReportDiagnostic(diagnostic);
            }
        }

        // Second pass: generate entity implementations and other source code
        // Discover extension methods marked with [GenerateWrapper] once for all entities
        Dictionary<string, List<ExtensionMethodInfo>>? extensionMethods = null;

        // Track generated nested UpdateModel types to avoid duplicates across entities
        var generatedNestedUpdateModels = new HashSet<string>();

        foreach (var entity in validEntityModels)
        {
            // Generate optimized entity implementation with mapping methods, Keys, and Fields
            var sourceCode = GenerateOptimizedEntityImplementation(entity);
            context.AddSource($"{entity.ClassName.TrimStart('@')}.g.cs", sourceCode);

            // Generate security metadata if entity has sensitive fields
            var securityMetadata = SecurityMetadataGenerator.GenerateSecurityMetadata(entity);
            if (!string.IsNullOrEmpty(securityMetadata))
            {
                context.AddSource($"{entity.ClassName.TrimStart('@')}SecurityMetadata.g.cs", securityMetadata);
            }

            // Generate stream conversion methods if requested
            if (entity.GenerateStreamConversion)
            {
                var streamDiagnostics = new List<Diagnostic>();
                var streamCode = StreamMapperGenerator.GenerateStreamConversion(entity, streamDiagnostics);
                if (!string.IsNullOrEmpty(streamCode))
                {
                    context.AddSource($"{entity.ClassName.TrimStart('@')}StreamMapper.g.cs", streamCode);
                }

                // DYNDB131: a property that the stream mapper does not read
                foreach (var diagnostic in streamDiagnostics)
                {
                    context.ReportDiagnostic(diagnostic);
                }
            }

            // Generate UpdateExpressions and UpdateModel classes for type-safe update operations
            var updateExpressionsCode = UpdateExpressionsGenerator.GenerateUpdateExpressionsClass(entity);
            context.AddSource($"{entity.ClassName.TrimStart('@')}UpdateExpressions.g.cs", updateExpressionsCode);

            var updateModelDiagnostics = new List<Diagnostic>();
            var updateModelCode = UpdateExpressionsGenerator.GenerateUpdateModelClass(entity, updateModelDiagnostics);
            context.AddSource($"{entity.ClassName.TrimStart('@')}UpdateModel.g.cs", updateModelCode);
            foreach (var diagnostic in updateModelDiagnostics)
            {
                context.ReportDiagnostic(diagnostic);
            }

            // Generate nested UpdateModel classes for properties with [DynamoDbMap] attribute
            // where the property type has [DynamoDbEntity] attribute
            var nestedUpdateModels = UpdateExpressionsGenerator.GenerateNestedUpdateModelClasses(entity, entity.SemanticModel);
            foreach (var (typeName, typeNamespace, code) in nestedUpdateModels)
            {
                // Use fully qualified name to track duplicates
                var fullTypeName = $"{typeNamespace}.{typeName}";
                if (!generatedNestedUpdateModels.Contains(fullTypeName))
                {
                    generatedNestedUpdateModels.Add(fullTypeName);
                    context.AddSource($"{typeName}.g.cs", code);
                }
            }

            // Discover extension methods for wrapper generation (do this once to avoid redundant work)
            if (extensionMethods == null && entity.SemanticModel != null)
            {
                var entityCompilation = entity.SemanticModel.Compilation;
                var discovery = new ExtensionMethodDiscovery(entityCompilation);
                extensionMethods = discovery.DiscoverExtensionMethods();
                
                // Report any diagnostics from extension method discovery
                foreach (var discoveryDiagnostic in discovery.Diagnostics)
                {
                    context.ReportDiagnostic(discoveryDiagnostic);
                }
            }

            // Generate entity-specific update builder with extension method wrappers
            var updateBuilderCode = EntitySpecificUpdateBuilderGenerator.GenerateUpdateBuilder(entity, extensionMethods);
            context.AddSource($"{entity.ClassName.TrimStart('@')}UpdateBuilder.g.cs", updateBuilderCode);

            // Generate IAsyncEntityHydrator implementation for entities with blob references
            if (HydratorGenerator.RequiresHydrator(entity))
            {
                var hydratorCode = HydratorGenerator.GenerateHydrator(entity);
                if (hydratorCode != null)
                {
                    context.AddSource($"{entity.ClassName.TrimStart('@')}Hydrator.g.cs", hydratorCode);
                }
            }
        }

        // Analyze the projections before the table classes are generated: the index of a table class that has
        // [UseProjection(typeof(T))] names T, so a projection that has errors (and gets no code) must be known first
        // (GitHub issue #366). The diagnostics are reported, and the code is generated, in the loop further down.
        var projectionResults = AnalyzeProjections(projectionContexts, validEntityModels, rejectedTypes);
        var rejectedIndexProjectionDiagnostics = MarkRejectedIndexProjections(validEntityModels, projectionResults);

        // Group entities by table name for table class generation (already done in pre-pass)
        // entitiesByTable was populated before entity generation

        // Generate table classes for each table group
        foreach (var tableGroup in entitiesByTable)
        {
            var tableName = tableGroup.Key;
            var tableEntities = tableGroup.Value;
            
            // Check if any entity uses a type-based table reference
            var entityWithTableType = tableEntities.FirstOrDefault(e => e.IsTableTypeReference && !string.IsNullOrEmpty(e.TableTypeName));
            var tableClassName = entityWithTableType?.TableTypeName ?? GetTableClassName(tableName);
            
            var tableCode = TableGenerator.GenerateTableClassWithDiagnostics(tableName, tableEntities);
            if (!string.IsNullOrEmpty(tableCode.Code))
            {
                // Use the determined table class name for the file name
                context.AddSource($"{tableClassName.TrimStart('@')}.g.cs", tableCode.Code);
            }

            // Report any diagnostics from index aggregation and from the member names of the table class
            foreach (var diagnostic in tableCode.Diagnostics)
            {
                context.ReportDiagnostic(diagnostic);
            }

            // A table class that was rejected (DYNDB146) is not extended either
            if (tableCode.IsRejected)
            {
                continue;
            }

            // Generate OnStream method and registry if any entities have stream conversion enabled
            var streamCode = StreamRegistryGenerator.GenerateOnStreamMethod(
                tableName,
                tableEntities,
                tableClassName,
                tableEntities[0].Namespace);
            
            if (!string.IsNullOrEmpty(streamCode))
            {
                context.AddSource($"{tableClassName.TrimStart('@')}StreamProcessor.g.cs", streamCode);
                
                // Validate consistent discriminator properties
                if (!StreamRegistryGenerator.ValidateConsistentDiscriminatorProperty(tableEntities))
                {
                    var distinctProperties = StreamRegistryGenerator.GetDistinctDiscriminatorProperties(tableEntities);
                    var location = tableEntities[0].ClassDeclaration?.Identifier.GetLocation() ?? Location.None;
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.InconsistentDiscriminatorProperties,
                        location,
                        tableName,
                        string.Join(", ", distinctProperties)));
                }
            }
        }

        // Now process projection models and collect them
        var validProjectionModels = new List<ProjectionModel>();

        foreach (var result in projectionResults)
        {
            foreach (var diagnostic in result.Diagnostics)
            {
                context.ReportDiagnostic(diagnostic);
            }

            if (result.Model == null)
                continue;

            // Generate FromDynamoDb method for projection model
            var fromDynamoDbCode = ProjectionExpressionGenerator.GenerateFromDynamoDbMethod(result.Model);
            context.AddSource($"{result.Model.ClassName.TrimStart('@')}.g.cs", fromDynamoDbCode);

            validProjectionModels.Add(result.Model);
        }

        // The error of the projection is reported first, then the index that is generated without it
        foreach (var diagnostic in rejectedIndexProjectionDiagnostics)
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    /// <summary>The analysis of one projection class: its model (null when it is rejected) and its diagnostics.</summary>
    private sealed class ProjectionAnalysisResult
    {
        public ProjectionAnalysisResult(string? typeName, ProjectionModel? model, IReadOnlyList<Diagnostic> diagnostics)
        {
            TypeName = typeName;
            Model = model;
            Diagnostics = diagnostics;
        }

        /// <summary>The full name of the projection class.</summary>
        public string? TypeName { get; }

        /// <summary>The model, or null when the projection has an error and gets no generated code.</summary>
        public ProjectionModel? Model { get; }

        public IReadOnlyList<Diagnostic> Diagnostics { get; }
    }

    private static List<ProjectionAnalysisResult> AnalyzeProjections(
        ImmutableArray<GeneratorSyntaxContext> projectionContexts,
        List<EntityModel> validEntityModels,
        HashSet<string> rejectedEntityTypes)
    {
        var results = new List<ProjectionAnalysisResult>();
        foreach (var projectionContext in projectionContexts)
        {
            // A record is analyzed too, so that it is reported (PROJ007) and not skipped silently
            if (projectionContext.Node is not TypeDeclarationSyntax classDecl)
                continue;

            var typeName = (projectionContext.SemanticModel.GetDeclaredSymbol(classDecl) as INamedTypeSymbol)?.ToDisplayString();
            try
            {
                var analyzer = new ProjectionModelAnalyzer();
                var projectionModel = analyzer.AnalyzeProjection(
                    classDecl,
                    projectionContext.SemanticModel,
                    validEntityModels,
                    rejectedEntityTypes);

                results.Add(new ProjectionAnalysisResult(typeName, projectionModel, analyzer.Diagnostics.ToArray()));
            }
            catch (Exception ex)
            {
                // Create a diagnostic for the exception to help with debugging
                var diagnostic = Diagnostic.Create(
                    new DiagnosticDescriptor(
                        "DYNDB999",
                        "Source generator error",
                        "Source generator failed to analyze projection '{0}': {1}",
                        "DynamoDb",
                        DiagnosticSeverity.Error,
                        isEnabledByDefault: true),
                    classDecl.Identifier.GetLocation(),
                    classDecl.Identifier.ValueText,
                    ex.Message);

                results.Add(new ProjectionAnalysisResult(typeName, null, new[] { diagnostic }));
            }
        }
        return results;
    }

    /// <summary>
    /// Marks the <c>[UseProjection(typeof(T))]</c> of an index whose projection <c>T</c> has errors, so that the table
    /// class is generated without it, and reports each of them once (DYNDB161). The query methods of the index name
    /// <c>T</c>, which has no generated code, so the table class would report errors of its own.
    /// </summary>
    private static List<Diagnostic> MarkRejectedIndexProjections(
        List<EntityModel> validEntityModels,
        List<ProjectionAnalysisResult> projectionResults)
    {
        var diagnostics = new List<Diagnostic>();
        var rejectedProjections = new HashSet<string>(
            projectionResults.Where(r => r.Model == null && r.TypeName != null).Select(r => r.TypeName!),
            StringComparer.Ordinal);
        if (rejectedProjections.Count == 0)
            return diagnostics;

        foreach (var entity in validEntityModels)
        {
            if (entity.SemanticModel == null)
                continue;
            foreach (var property in entity.Properties)
            {
                if (property.PropertyDeclaration == null)
                    continue;
                foreach (var attribute in property.PropertyDeclaration.AttributeLists.SelectMany(l => l.Attributes))
                {
                    if (!attribute.Name.ToString().Contains("UseProjection")
                        || attribute.ArgumentList?.Arguments.FirstOrDefault()?.Expression is not TypeOfExpressionSyntax typeOf)
                    {
                        continue;
                    }
                    var projectionType = entity.SemanticModel.GetTypeInfo(typeOf.Type).Type;
                    if (projectionType == null || !rejectedProjections.Contains(projectionType.ToDisplayString()))
                        continue;

                    property.UseProjectionIsRejected = true;
                    diagnostics.Add(Diagnostic.Create(
                        DiagnosticDescriptors.IndexUsesRejectedProjection,
                        attribute.GetLocation(),
                        property.GsiPartitionKeys.FirstOrDefault()?.IndexName ?? property.PropertyName,
                        entity.ClassName,
                        projectionType.Name));
                }
            }
        }
        return diagnostics;
    }

    /// <summary>
    /// Generates optimized entity implementation using MapperGenerator.
    /// </summary>
    private static string GenerateOptimizedEntityImplementation(EntityModel entity)
    {
        // Use MapperGenerator as the single source of truth for entity implementation
        return MapperGenerator.GenerateEntityImplementation(entity);
    }

    /// <summary>
    /// Groups entities by their table name.
    /// Entities with the same TableName are grouped together for consolidated table generation.
    /// Nested entities (with TableName starting with "_entity_") are excluded.
    /// </summary>
    /// <param name="entities">List of all entity models.</param>
    /// <returns>Dictionary mapping table names to lists of entities.</returns>
    private static Dictionary<string, List<EntityModel>> GroupEntitiesByTableName(List<EntityModel> entities)
    {
        return entities
            .Where(e => !string.IsNullOrEmpty(e.TableName) && !e.TableName.StartsWith("_entity_"))
            .GroupBy(e => e.TableName)
            .ToDictionary(g => g.Key!, g => g.ToList());
    }

    /// <summary>
    /// Validates default entity configuration for a table.
    /// Ensures that:
    /// - Single-entity tables work without explicit IsDefault
    /// - Multi-entity tables have exactly one default entity
    /// </summary>
    /// <param name="entities">List of entities in the table.</param>
    /// <param name="context">Source production context for reporting diagnostics.</param>
    private static void ValidateDefaultEntity(List<EntityModel> entities, SourceProductionContext context)
    {
        if (entities.Count == 0)
            return;

        var tableName = entities[0].TableName;
        var defaultEntities = entities.Where(e => e.IsDefault).ToList();

        // Single entity table - no validation needed, it's implicitly the default
        if (entities.Count == 1)
            return;

        // Multiple entities - must have exactly one default
        if (defaultEntities.Count == 0)
        {
            // Error: Multiple entities but no default specified
            var location = entities[0].ClassDeclaration?.Identifier.GetLocation() ?? Location.None;
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.NoDefaultEntitySpecified,
                location,
                tableName));
        }
        else if (defaultEntities.Count > 1)
        {
            // Error: Multiple defaults specified
            // Report on the second default entity (first one is valid)
            var location = defaultEntities[1].ClassDeclaration?.Identifier.GetLocation() ?? Location.None;
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.MultipleDefaultEntities,
                location,
                tableName));
        }
    }

    /// <summary>
    /// Validates that multi-entity tables have consistent namespace configuration.
    /// All entities must either not specify a custom namespace, or all specify the same namespace.
    /// </summary>
    /// <param name="entities">List of entities in the table.</param>
    /// <param name="context">Source production context for reporting diagnostics.</param>
    private static void ValidateTableNamespaceConsistency(List<EntityModel> entities, SourceProductionContext context)
    {
        if (entities.Count <= 1)
            return;

        var tableName = entities[0].TableName;
        
        // Get all distinct custom namespaces (excluding null)
        var customNamespaces = entities
            .Where(e => e.TableNamespace != null)
            .Select(e => e.TableNamespace!)
            .Distinct()
            .ToList();

        // If more than one distinct custom namespace is specified, report an error
        if (customNamespaces.Count > 1)
        {
            // Find the second entity with a different namespace to report the error on
            var firstNamespace = customNamespaces[0];
            var conflictingEntity = entities.First(e => e.TableNamespace != null && e.TableNamespace != firstNamespace);
            var location = conflictingEntity.ClassDeclaration?.Identifier.GetLocation() ?? Location.None;
            
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.ConflictingTableNamespaces,
                location,
                tableName,
                string.Join(", ", customNamespaces)));
        }
    }

    /// <summary>
    /// Gets the table class name from a table name.
    /// Converts table name to PascalCase and appends "Table".
    /// </summary>
    /// <param name="tableName">The DynamoDB table name.</param>
    /// <returns>The generated table class name.</returns>
    private static string GetTableClassName(string tableName)
    {
        // Split by hyphens and underscores, capitalize each part
        var parts = tableName.Split(new[] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        var cleanName = string.Join("", parts.Select(part => 
        {
            if (string.IsNullOrEmpty(part))
                return part;
            return char.ToUpperInvariant(part[0]) + part.Substring(1);
        }));
        
        return $"{cleanName}Table";
    }

    /// <summary>
    /// Determines whether a diagnostic represents a resolved compound promotion pair
    /// and should be suppressed. Only filters FDDB102 and DISC004 diagnostics.
    /// Fail-open: if entity names cannot be parsed, the diagnostic passes through unchanged.
    /// </summary>
    private static bool IsResolvedByCompoundPromotion(
        Diagnostic diagnostic,
        HashSet<(string, string)> resolvedPairs)
    {
        // Only filter FDDB102 and DISC004
        if (diagnostic.Id != "FDDB102" && diagnostic.Id != "DISC004")
            return false;

        // Extract entity names from diagnostic message
        var entityNames = ExtractEntityNamesFromDiagnostic(diagnostic);
        if (entityNames == null)
            return false;

        var orderedPair = OrderPairForFiltering(entityNames.Value.Item1, entityNames.Value.Item2);
        return resolvedPairs.Contains(orderedPair);
    }

    /// <summary>
    /// Extracts entity class names from FDDB102 or DISC004 diagnostic messages.
    /// Returns null if entity names cannot be parsed (fail-open behavior).
    /// 
    /// FDDB102 message format: "Entities '{entityA}' and '{entityB}' have overlapping..."
    /// DISC004 message format: "Ambiguous overlapping discriminator patterns: '{patternA}' on {entityA} and '{patternB}' on {entityB} have the same..."
    /// </summary>
    private static (string, string)? ExtractEntityNamesFromDiagnostic(Diagnostic diagnostic)
    {
        var message = diagnostic.GetMessage();

        if (diagnostic.Id == "FDDB102")
        {
            // Format: "Entities '{0}' and '{1}' have overlapping auto-derived patterns..."
            // Extract names between first pair of single quotes and second pair of single quotes
            var firstQuoteStart = message.IndexOf('\'');
            if (firstQuoteStart < 0) return null;

            var firstQuoteEnd = message.IndexOf('\'', firstQuoteStart + 1);
            if (firstQuoteEnd < 0) return null;

            var secondQuoteStart = message.IndexOf('\'', firstQuoteEnd + 1);
            if (secondQuoteStart < 0) return null;

            var secondQuoteEnd = message.IndexOf('\'', secondQuoteStart + 1);
            if (secondQuoteEnd < 0) return null;

            var entityA = message.Substring(firstQuoteStart + 1, firstQuoteEnd - firstQuoteStart - 1);
            var entityB = message.Substring(secondQuoteStart + 1, secondQuoteEnd - secondQuoteStart - 1);

            if (string.IsNullOrEmpty(entityA) || string.IsNullOrEmpty(entityB))
                return null;

            return (entityA, entityB);
        }
        else if (diagnostic.Id == "DISC004")
        {
            // Format: "Ambiguous overlapping discriminator patterns: '{patternA}' on {entityA} and '{patternB}' on {entityB} have the same specificity score on property '{prop}'"
            // Entity names are unquoted, positioned after " on " following each quoted pattern

            // Find first "' on " to locate entityA start
            const string onMarker = "' on ";
            var firstOnIndex = message.IndexOf(onMarker, StringComparison.Ordinal);
            if (firstOnIndex < 0) return null;

            var entityAStart = firstOnIndex + onMarker.Length;

            // entityA ends at " and '"
            const string andMarker = " and '";
            var entityAEnd = message.IndexOf(andMarker, entityAStart, StringComparison.Ordinal);
            if (entityAEnd < 0) return null;

            var entityA = message.Substring(entityAStart, entityAEnd - entityAStart);

            // Find second "' on " after the "and '" section
            var secondOnIndex = message.IndexOf(onMarker, entityAEnd + andMarker.Length, StringComparison.Ordinal);
            if (secondOnIndex < 0) return null;

            var entityBStart = secondOnIndex + onMarker.Length;

            // entityB ends at " have the same"
            const string haveMarker = " have the same";
            var entityBEnd = message.IndexOf(haveMarker, entityBStart, StringComparison.Ordinal);
            if (entityBEnd < 0) return null;

            var entityB = message.Substring(entityBStart, entityBEnd - entityBStart);

            if (string.IsNullOrEmpty(entityA) || string.IsNullOrEmpty(entityB))
                return null;

            return (entityA, entityB);
        }

        return null;
    }

    /// <summary>
    /// Orders an entity pair alphabetically for stable lookup in the resolved pairs set.
    /// </summary>
    private static (string, string) OrderPairForFiltering(string nameA, string nameB)
    {
        return string.Compare(nameA, nameB, StringComparison.Ordinal) <= 0
            ? (nameA, nameB)
            : (nameB, nameA);
    }

    /// <summary>
    /// Removes the entities whose generated code calls an entity that is not generated (it has an error), and reports
    /// each of them once (DYNDB139). The removal repeats until no remaining entity uses a removed one.
    /// </summary>
    private static void ExcludeEntitiesThatUseRejectedEntities(
        List<EntityModel> validEntityModels,
        Dictionary<EntityModel, EntityReferences> entityReferences,
        HashSet<string> rejectedTypes,
        SourceProductionContext context)
    {
        if (rejectedTypes.Count == 0)
            return;

        bool removed;
        do
        {
            removed = false;
            foreach (var entity in validEntityModels.ToArray())
            {
                if (!entityReferences.TryGetValue(entity, out var references))
                    continue;
                var used = references.References.FirstOrDefault(r => r != references.TypeName && rejectedTypes.Contains(r));
                if (used == null)
                    continue;

                validEntityModels.Remove(entity);
                rejectedTypes.Add(references.TypeName);
                var location = entity.TypeDeclaration?.Identifier.GetLocation();
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.EntityUsesRejectedEntity,
                    location,
                    entity.ClassName,
                    used.Substring(used.LastIndexOf('.') + 1)));
                removed = true;
            }
        } while (removed);
    }

    /// <summary>
    /// Removes relationships from entity models where <see cref="RelationshipModel.SortKeyPattern"/>
    /// is still null after the Pattern Resolution Pass. This prevents MapperGenerator from
    /// attempting to generate code for unresolvable bare [RelatedEntity] relationships.
    /// </summary>
    private static void ExcludeFailedRelationships(Dictionary<string, List<EntityModel>> entitiesByTable)
    {
        foreach (var tableGroup in entitiesByTable)
        {
            foreach (var entity in tableGroup.Value)
            {
                if (entity.Relationships.Length == 0)
                    continue;

                var validRelationships = entity.Relationships
                    .Where(r => !string.IsNullOrEmpty(r.SortKeyPattern))
                    .ToArray();

                if (validRelationships.Length != entity.Relationships.Length)
                {
                    entity.Relationships = validRelationships;
                }
            }
        }
    }

    /// <summary>
    /// Re-validates relationships on entities that had bare [RelatedEntity] patterns resolved
    /// by the Pattern Resolution Pass. This catches ambiguous or conflicting patterns
    /// introduced by the inferred values (Requirements 8.1, 8.2, 8.3).
    /// </summary>
    private static void RevalidateResolvedRelationships(
        Dictionary<string, List<EntityModel>> entitiesByTable,
        SourceProductionContext context)
    {
        foreach (var tableGroup in entitiesByTable)
        {
            foreach (var entity in tableGroup.Value)
            {
                // Only re-validate entities that had at least one bare pattern resolved
                if (entity.Relationships.Length == 0 ||
                    !entity.Relationships.Any(r => r.IsPatternInferred))
                    continue;

                // Check for ambiguous patterns (Requirement 8.2)
                foreach (var relationship in entity.Relationships)
                {
                    if (relationship.SortKeyPattern == "*" ||
                        string.IsNullOrWhiteSpace(relationship.SortKeyPattern))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.AmbiguousRelatedEntityPattern,
                            entity.ClassDeclaration?.Identifier.GetLocation() ?? Location.None,
                            relationship.SortKeyPattern ?? "(null)",
                            relationship.PropertyName));
                    }
                }

                // Check for conflicting patterns between all relationship pairs (Requirement 8.3)
                var patterns = entity.Relationships
                    .Select(r => r.SortKeyPattern)
                    .ToArray();

                for (int i = 0; i < patterns.Length; i++)
                {
                    for (int j = i + 1; j < patterns.Length; j++)
                    {
                        if (patterns[i] != null && patterns[j] != null &&
                            PatternsConflict(patterns[i]!, patterns[j]!))
                        {
                            context.ReportDiagnostic(Diagnostic.Create(
                                DiagnosticDescriptors.ConflictingRelatedEntityPatterns,
                                entity.ClassDeclaration?.Identifier.GetLocation() ?? Location.None,
                                patterns[i],
                                patterns[j],
                                entity.ClassName));
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Determines whether two sort key patterns conflict.
    /// Patterns conflict if one is a prefix of another (after removing wildcards).
    /// </summary>
    private static bool PatternsConflict(string pattern1, string pattern2)
    {
        if (pattern1 == pattern2)
            return true;

        var prefix1 = pattern1.Replace("*", "");
        var prefix2 = pattern2.Replace("*", "");

        return prefix1.StartsWith(prefix2, StringComparison.Ordinal) || prefix2.StartsWith(prefix1, StringComparison.Ordinal);
    }

}