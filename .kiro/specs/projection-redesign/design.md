# Design: Projection Redesign (shared entity mapping)

Status: proposed, scope trimmed and approved by the maintainer.
Base: `develop` at `ca43bd8` (PR #275 merged). Library and generator sources are unchanged since `5b65ccd`. Line numbers were re-checked at `ca43bd8`. A number marked "approximate" was not re-checked, so find the code by name.
Tracking issue: #264. Issues in scope: #246, #258, #259, #265, #267, #268, #269.
The stage plan (scope, files, tests, risks, rollback and effort per stage) is in the staged plan ([tasks.md](tasks.md)), which expands the stage table in section 11. What was deliberately left out is in section 14. All stages ship in one release.

## 1. Overview

Projection support is a second, thinner implementation of the entity mapper. `ProjectionExpressionGenerator` converts attribute values with a fixed scalar switch, builds a stripped-down `EntityMetadata`, has no async path and ignores `FluentDynamoDbOptions`. `KeysOnlyProjectionGenerator` repeats that with an even smaller switch. `TableGenerator` passes a hand-built projection string to the typed index classes. Each of the seven issues is a symptom of one of those copies drifting away from the entity code.

The redesign removes the copies. A projection is generated from the same `PropertyModel`s as its source entity, through the same property-level emitter functions the entity mapper uses, with the projection's own property selection. A projection therefore supports exactly what an entity supports (types, formats, `DateTimeKind`, enums, collections, maps, encryption, blobs, JSON blobs), and a future entity fix reaches projections without a second change.

At runtime, mapping moves onto one surface. `IReadOnlyEntity` gains a single-item async mapper with a default implementation. `IProjectionModel<T>` becomes a thin interface on top of it that only adds the projected attribute names. The library asks the result type for names, never for a pre-built string, and aliases them (`#proj0`, `#proj1`) lazily when the Query request is built. Reserved words and hyphenated names then work, and a manual `.WithProjection(...)` still wins without leaving unused aliases. Generated index classes stop passing a projection, so the result type decides what is requested. Queryable metadata for projections comes from the same metadata emitter as for entities.

A throwaway proof of concept (2.3) generated the full type matrix, encrypted, blob and JSON-blob properties and the `DateTime` cases through the shared emitters with under 60 lines of glue code. It changed the emitter functions only by making them `internal`.

### 1.1 Technology stack (locked on approval)

| Area | Choice |
|---|---|
| Library | `Oproto.FluentDynamoDb`, net8.0, C# 12, nullable enabled, AOT and trimmer safe (no reflection) |
| Generator | `Oproto.FluentDynamoDb.SourceGenerator`, netstandard2.0, Roslyn `IIncrementalGenerator`, existing `StringBuilder` emitters (no templating library) |
| Interface style | C# 11 static abstract and static virtual interface members, as `IDynamoDbEntity` already uses |
| SDK | AWSSDK.DynamoDBv2 4.x, `Amazon.DynamoDBv2.Model.AttributeValue` |
| Tests | xunit, AwesomeAssertions, NSubstitute, FsCheck where a file already uses it. End-to-end tests in `Oproto.FluentDynamoDb.IntegrationTests` against DynamoDB Local (trait `Feature=ProjectionE2e`) |
| Docs | repository documentation rules: lambda style first, `tools/docs-validate` must pass, allowlists only shrink, concept-level `docs/DOCUMENTATION_CHANGELOG.md` entries |

### 1.2 Terms

**Source entity**: the type named in `[DynamoDbProjection(typeof(X))]`. **Shared emitters**: the property-level generator functions that move from `MapperGenerator` to `PropertyMappingEmitter` in stage 1 (3.2). **I/O property**: `[Encrypted]` or `[BlobStorage]` (including with `[JsonBlob]`), which needs `await` to read. **Decision N** is row N of section 13, **fact N** is item N of 2.2.

## 2. Problem verification

### 2.1 Verified causes

The root-cause hypothesis in #264 holds for #246, #259, #265, #267, #268 and #269. It is incomplete for #258: `DynamoDbIndex.Query<TEntity>()` applies the index constructor's projection string for any `TEntity` (`Storage/DynamoDbIndex.cs:103-106`), so the index decides the projection instead of the result type. Fixing the string alone would leave `Query<Order>()` on a `[UseProjection]` index returning a partial entity. The design removes the cause (section 7).

| Symptom | Verified cause | Evidence |
|---|---|---|
| #246 type matrix | `GenerateAttributeValueConversion` is a scalar switch with `_ => attr.S` (`Generators/ProjectionExpressionGenerator.cs:556-596`) | read. The proof of concept reproduces CS0029 on `BlobData<byte[]>` with the original generator |
| #269 DateTime | the same switch emits `DateTime.Parse(attr.S)`. The entity emitter `GenerateDateTimeFromAttributeValue` (`Generators/MapperGenerator.cs:4033`) uses `DateTime.SpecifyKind(DateTime.Parse(s, InvariantCulture, RoundtripKind), ...)` | proof of concept: identical `Kind` and value under `TZ=UTC` and `TZ=America/Los_Angeles` |
| #267, #268 | no async mapper, `options` dropped, and `ProjectionModelAnalyzer.ExtractProjectionProperties` (`Analysis/ProjectionModelAnalyzer.cs:149`) never reads `Security` or `ComplexType` | read, and the #267/#268 reproductions |
| #259 | `GenerateInlineEntityMetadata` (`ProjectionExpressionGenerator.cs:372`) writes properties without `SupportedOperations` and with no indexes. The translator rejects a property with an empty operation list (`Expressions/ExpressionTranslator.cs:782-789`) and, for index queries, finds key properties only through `EntityMetadata.Indexes` (`:851-870`). Both gaps need fixing | read |
| #265 | names joined with `", "` in three generators (`ProjectionExpressionGenerator`, `KeysOnlyProjectionGenerator`, `TableGenerator.BuildProjectionExpression`) and applied with `WithProjection(string)` | read, #265 reproduction |
| #258 | `TableGenerator.GenerateTypedIndexClassFromAggregated` (`:4417`) passes `BuildProjectionExpression(entity, index)` (`:4436-4441`, `:4519-4521`, `:4923`) into the constructor | read, e2e skip reason |

### 2.2 Facts that shape the design

1. **The production table generator is the aggregated path.** `DynamoDbSourceGenerator` calls `TableGenerator.GenerateTableClassWithDiagnostics` (`DynamoDbSourceGenerator.cs:346`), including for single-entity tables. The overload `GenerateTableClass(EntityModel, ...)` (`TableGenerator.cs:237`) and its index emitters are reachable only from unit tests (about 30 test files). See 7.3.
2. **`ProjectionModelAnalyzer` sees only the properties declared in the one class declaration it is given** (`classDecl.Members.OfType<PropertyDeclarationSyntax>()`, `:157`), so properties in another partial declaration are ignored. Records pass the syntax predicate (`DynamoDbSourceGenerator.cs:70-85`) and are then skipped silently in `Execute`.
3. **Decrypt needs no partition key.** The generated read path builds `FieldEncryptionContext { ContextId = DynamoDbOperationContext.EncryptionContextId, CacheTtlSeconds, KeyAlias }` and passes the property name as field name (`MapperGenerator.cs:6198-6272`). The shipped KMS encryptor binds ciphertext to the field name and `ContextId` (`Encryption.Kms/AwsEncryptionSdkFieldEncryptor.cs:174`, `:257`).
4. **The blob emitter resolves providers per property** through `options.GetBlobProvider(name)` (`MapperGenerator.cs:3514-3535`), so the projection async mapper takes `options` only.
5. **The generated `{Projection}Metadata` class is dead.** Nothing references it except its own generator tests. Stage 2 stops generating it.
6. **Hand-written implementers of the projection interfaces exist only in tests** (`LegacyProjectionModel`, `DualInterfaceProjection`, `TestProjection`), but about 30 test files declare entities that implement `IDynamoDbEntity` or `IReadOnlyEntity` by hand. A static abstract member added to `IReadOnlyEntity` would break all of them, so the async member is static virtual (4.2).

### 2.3 Proof of concept (throwaway, evidence only)

A detached worktree at `5b65ccd` made the private mapper functions `internal` and replaced the projection property loop with calls of the entity emitters on a clone of each source `PropertyModel` that takes type and nullability from the projection property. The patch is not part of this spec. Run in-process against fakes, it showed: the full type matrix of #246 (plus `Guid`, `decimal`, sets, `Dictionary<string,string>`, nested maps and lists of maps) compiles and reads back the values written, where the original generator fails with CS0029 on `BlobData<byte[]>`. `DateTime` equals the entity under `TZ=UTC` and `TZ=America/Los_Angeles` (`Unspecified` by default, `Utc` from the source property's `DateTimeKind`, no shift). `[Encrypted] string?` and `int?` decrypt through `FromDynamoDbAsync(item, options, ct)` without a projected partition key, blobs load eagerly, `[JsonBlob]` uses `options.JsonSerializer`, and the errors without an encryptor or on the sync mapper are the entity's. A 6-property scalar projection grows from 316 to 379 lines when both mappers are emitted (production emits the async one only for I/O projections).

Not verified: AWS (DynamoDB Local only), KMS and S3 implementations (fakes only), a projection that requests attributes a GSI does not project, generator compile time. The metadata emitters (section 8) were not part of the proof of concept. Their reuse is argued from reading the code and is proven by the stage 1 regeneration diff and the stage 5 tests.

## 3. Projection mapping on the entity emitters

### 3.1 Principle

The source of truth for how an attribute is read is `PropertyModel` (`Models/PropertyModel.cs`) plus the emitter function that consumes it. A projection supplies three things the entity cannot: the C# type and nullability of the target property, the target class name, and which source properties to read. Everything else is the source property's.

| Concern | Taken from | Why |
|---|---|---|
| attribute name, `Format`, `DateTimeKind`, `IsEnum`, `IsCollection`, `ComplexType` (map, list of maps, TTL, JSON blob, blob storage and provider name, lazy load), `Security` (encrypted, key alias, cache TTL, sensitive), geospatial settings, constant-key flags | source `PropertyModel` | one definition of the stored representation. The projection property name must equal the source property name (rule P1), because ciphertext is bound to the field name |
| property name and C# type string | projection property | what the generated code assigns to |
| nullability (`IsNullable`) | projection property | a projection may be looser than the source (sparse index) |
| projection-level `[Encrypted]`, `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]`, `[Sensitive]`, `[Computed]`, `[Extracted]` and a conflicting `[DynamoDbAttribute("x")]` | ignored, with warning `PROJ008` | the source is authoritative. Today they are silently ignored |

### 3.2 `MappingTarget` and `PropertyMappingEmitter`

The functions that read an attribute into `entity.X` take `(StringBuilder sb, PropertyModel property, EntityModel entity)`. They read only a few `EntityModel` members: `ClassName` (for `typeof(...)` in exception text), `HasGeospatialPackage`, `Properties` (extracted-key and index lookups) and `Indexes` (computed GSI key prefix in `GeneratePropertyMetadata`, index metadata). They also hard-code the local names `item`, `entity`, `options`, `fieldEncryptor`, `cancellationToken`.

The shared surface is a new class `PropertyMappingEmitter` whose functions take a `MappingTarget` in place of `EntityModel`. This is a mechanical signature change in about 30 methods with no output change. The rejected alternatives: build a synthetic `EntityModel` and call the private functions (hides the dependency), run the whole entity generator on a synthetic entity (the projection would implement `IDynamoDbEntity` and could be passed to `Put`, which overwrites a full item with a partial one), and keep a projection-specific switch (repeats the defect).

```csharp
// Oproto.FluentDynamoDb.SourceGenerator/Generators/PropertyMappingEmitter.cs  (new, internal)
internal sealed record MappingTarget(
    string TypeName,                            // used in typeof(...) in exceptions and log messages
    bool HasGeospatialPackage,
    IReadOnlyList<PropertyModel> Properties,    // ALL properties of the entity (for projections: of the SOURCE entity)
    IReadOnlyList<IndexModel> Indexes)          // all indexes of the entity (for projections: of the SOURCE entity)
{
    public PropertyModel? PartitionKeyProperty => Properties.FirstOrDefault(p => p.IsPartitionKey);   // same definition as EntityModel
    public PropertyModel? SortKeyProperty => Properties.FirstOrDefault(p => p.IsSortKey);
    public static MappingTarget From(EntityModel entity) => new(entity.ClassName, entity.HasGeospatialPackage, entity.Properties, entity.Indexes);
    public static MappingTarget From(ProjectionModel projection) => new(projection.ClassName, projection.SourceHasGeospatialPackage, projection.SourceEntity.Properties, projection.SourceEntity.Indexes);   // stage 2
}

internal static partial class PropertyMappingEmitter
{
    internal static void EmitRead(StringBuilder sb, PropertyModel property, MappingTarget target);        // was GeneratePropertyFromAttributeValue
    internal static void EmitReadAsync(StringBuilder sb, PropertyModel property, MappingTarget target);   // was GeneratePropertyFromAttributeValueAsync
    internal static bool RequiresAsync(PropertyModel property);                                           // Security.IsEncrypted || ComplexType.IsBlobStorage
    internal static void EmitExtractedKeys(StringBuilder sb, IEnumerable<PropertyModel> extracted, MappingTarget target);   // was GenerateExtractedKeyLogic and its loop
    internal static void EmitPropertyMetadata(StringBuilder sb, PropertyModel property, MappingTarget target, MetadataMode mode);   // was GeneratePropertyMetadata. MetadataMode arrives in stage 5
    internal static void EmitIndexMetadata(StringBuilder sb, IndexModel index, MappingTarget target);    // was GenerateIndexMetadata
    internal static IReadOnlyList<string> ReadAttributeNames(PropertyModel property);                     // NEW in stage 2: every stored attribute the read emitter touches (3.5)
}
```

Functions that move from `MapperGenerator.cs` (current line numbers): the read dispatch (`GeneratePropertyFromAttributeValue` 2891, `GeneratePropertyDeserializationShared` 2907, `GeneratePropertyFromAttributeValueAsync` 3491), scalars, formats and `DateTime` (3236, 3301, 3983, 4033, 4073), collections (3825, 3875, 3928, 3953), maps, JSON blob, TTL and geo (`GenerateMapPropertyDeserializationShared` 3078, `GenerateListOfMapsPropertyDeserializationShared` 3166, `GenerateJsonBlobPropertyDeserializationShared` 3030, `GenerateTtlPropertyFromAttributeValue` 1247, `GenerateGeoLocationPropertyFromAttributeValue` 6642), the I/O emitters (`GenerateEncryptedPropertyFromAttributeValue` 6198, `GenerateBlobStoragePropertyFromAttributeValue` 3514, `ConvertStringToPropertyType` 6308), extracted keys (`GenerateExtractedKeyLogic` 6050, `GetExtractedPropertyConversionExpression` 6090) and the metadata emitters (`GeneratePropertyMetadata` 5141, `GenerateIndexMetadata` 5277, `GetDynamoDbAttributeType` 5388, `GetTypeForMetadata` 5432).

**Stay in `MapperGenerator`** (stage 1 does not touch them): `GenerateEntityImplementation`, `ComputeFormatString`, `EscapeString`, `GetToAttributeValueExpression`, every write-side function, and the discriminator emitters (`GenerateDiscriminatorCheck*`, `GenerateComplexPatternCheck`, `GenerateComplexExclusionCheck`). The discriminator emitters are not moved because no approved stage reuses them (section 14). That keeps the reflected names resolvable: at `ca43bd8`, 14 `typeof(MapperGenerator).GetMethod(...)` calls in 8 test files look up the two private helpers `GenerateComplexPatternCheck` and `GenerateComplexExclusionCheck` (7 files in `SourceGenerator.UnitTests` with 13 calls, and `UnitTests/SourceGenerator/ComplexPatternExclusionFixTests.cs` with one). Leaving them in place is a smaller change than editing 8 test files, so no test file changes for this.

`KeysOnlyProjectionGenerator.GetKeyAttributeNames(EntityModel, IndexModel)` (`:508`) and its private `CollectKeyProperties` (`:87`) gain `MappingTarget` overloads, because `EmitIndexMetadata` calls them. The `EntityModel` overloads stay as one-line wrappers (`TableGenerator` and tests call them). Stage 1 also extracts the 18 `using` lines of `GenerateEntityImplementation` (`MapperGenerator.cs:53-77`) into a shared `EmitUsings(sb, hasGeospatial)` so the projection file stays in step.

Acceptance check for stage 1 is a regeneration diff: generate every entity of the test and example sample set at the base commit and after the move, and require identical output once the generation-time lines are ignored. Every generated file starts with `// Generated: {DateTimeOffset.UtcNow}` (`Generators/FileHeaderGenerator.cs:26`), and `FieldsGenerator` writes a second `UtcNow` line, `/// <para>Generated on: ...</para>`, into every Fields class (`Generators/FieldsGenerator.cs:28`). The comparison therefore normalizes those two generation-time lines and nothing else (`scripts/generated-output-diff.sh`). `diff -r -I '^// Generated: '` alone fails on a rerun of the unchanged base. The plan requires proof that two runs on an unchanged commit give an empty diff.

### 3.3 Projection model

`ProjectionPropertyModel.SourceProperty` becomes required for every mapped property, and a new `ToMappingProperty()` returns the clone described below. `ProjectionModel` gains:

```csharp
internal class ProjectionModel
{
    public EntityModel SourceEntity { get; set; }                       // today only the type string is kept
    public bool SourceHasGeospatialPackage => SourceEntity.HasGeospatialPackage;
    public IReadOnlyList<PropertyModel> MappedProperties { get; }       // ToMappingProperty() of every mapped property, declaration order
    public IEnumerable<PropertyModel> StoredProperties => MappedProperties.Where(p => p.HasAttributeMapping);   // read by the loop, requested, listed in metadata
    public IEnumerable<PropertyModel> ExtractedProperties => MappedProperties.Where(p => p.IsExtracted);        // filled after the loop, never requested
    public bool RequiresAsync => MappedProperties.Any(PropertyMappingEmitter.RequiresAsync);
    public IReadOnlyList<string> ProjectedAttributeNames { get; }       // 3.5
    public IReadOnlyList<string> ReferencedNamespaces { get; }          // 3.4
}
```

`ToMappingProperty()` copies every setting of the source property, then takes `PropertyType` and `IsNullable` from the projection property in the representation `EntityAnalyzer.AnalyzeProperty` uses: `PropertyType = propertySymbol.Type.ToDisplayString()` (`"int?"`, `"string?"`) and `IsNullable = Type.CanBeReferencedByName && NullableAnnotation == Annotated`. `ProjectionModelAnalyzer` already builds the projection type this way. The shared emitters match type text in keyword and `ToDisplayString()` form (`"int" or "System.Int32"`, `Dictionary<string, string>`), so `SymbolDisplayFormat.FullyQualifiedFormat` (`global::System.Int32`) must not be used. Rule P2 guarantees the two type strings are equal apart from the trailing `?`.

`ProjectionMetadata`, `ProjectionPropertyMetadata`, `ProjectionIndexMetadata`, `MetadataInheritanceStrategy` and `ProjectionModel.InheritedMetadata` are deleted in stage 5. They duplicate `PropertyModel` and `IndexModel` and fed only the code that never emitted `SupportedOperations`. `ProjectionModel.GsiDiscriminator` (`ProjectionModel.cs:56`) is never assigned by the analyzer and is deleted in stage 2, so its dead branch in `GenerateProjectionExpression` is not carried into `ProjectedAttributeNames`.

### 3.4 Matching rules and diagnostics

Rules applied in `ProjectionModelAnalyzer`:

| Rule | Description | Diagnostic |
|---|---|---|
| P0 | the class is a `partial class` with `[DynamoDbProjection(typeof(Source))]`, and `Source` resolves to an entity of the same compilation | PROJ004 (not partial), PROJ003 (type not resolvable), FDDB060 (source not an entity), FDDB061 (source has no table or partition key). All exist today |
| P1 | each mapped property matches a source property **by C# name, case-sensitive**. The source property is stored (`HasAttributeMapping`) or `[Extracted]`, and is not a `[RelatedEntity]` | PROJ001 (not found), **PROJ007** (found, not mappable) |
| P2 | the property type equals the source type after normalization (`NormalizeTypeName` strips the trailing `?`). Nullability may differ | PROJ002 |
| P3 | the property has a `set` accessor the generated partial class can call: declared on the projection class with any accessibility, or inherited and accessible from it (a `private set` on a base property is not). `init` and get-only are rejected, except get-only for constant-key source properties | **PROJ007** |
| P4 | an `[Extracted]` source property is projected only together with the stored property it is extracted from (`ExtractedKey.SourceProperty`). It is not requested. `EmitExtractedKeys` fills it after the loop, as the entity mapper does | **PROJ007** |
| P5 | `[Encrypted]`, `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]`, `[Sensitive]`, `[Computed]`, `[Extracted]` or a conflicting `[DynamoDbAttribute]` on a projection property is ignored | **PROJ008** |
| P6 | all properties projected, more than 20 properties | PROJ101, PROJ102 (unchanged) |

New diagnostics (decision 18):

- `PROJ007` (Error): "Property '{0}' on projection '{1}' cannot be mapped: {2}." It catches projections that cannot be generated correctly: the property is not a stored attribute of the source (related entity, no attribute mapping), has no setter the generated code can call, is extracted from a property that is not projected, or the projection is a record. Today these compile, produce a wrong or empty value, or are skipped without a message.
- `PROJ008` (Warning): "Attribute '{0}' on projection property '{1}' is ignored. Mapping settings come from source property '{2}'." It catches settings written on a projection property that have no effect (for example `[Encrypted]` there does not encrypt anything), so a reader is not misled about what the projection does.

Both descriptors are added to `DiagnosticDescriptors.cs` (next to `PROJ006`) and registered in `AnalyzerReleases.Unshipped.md` (RS2008 fails the build for an unregistered rule), with pages `docs/diagnostics/PROJ/PROJ007.md` and `PROJ008.md` because the descriptors link to them.

Name matching uses the C# name and not the attribute name because ciphertext is bound to `PropertyName` as field name and the emitters use one `PropertyName` for the assignment and the field name. Property discovery changes from `classDecl.Members.OfType<PropertyDeclarationSyntax>()` to `classSymbol.GetMembers().OfType<IPropertySymbol>()` (instance, non-indexer), so properties in other partial declarations and in base classes are seen.

Namespaces. The shared emitters refer to the source entity, nested `[DynamoDbMap]` types, related types and enums by simple name (for example `{simpleTypeName}.FromDynamoDb<{simpleTypeName}>(...)`). Entity files rely on those types sharing the entity's namespace. A projection is generated into its own namespace, so the generated file starts with a `using` for the source entity's namespace and for the namespace of every type its mapped properties reference (nested map types, list-of-map element types, enums). They are resolved from symbols in the analyzer into `ProjectionModel.ReferencedNamespaces` (de-duplicated, ordinal order, the projection's own namespace excluded). Emitting fully qualified names would change entity output and is not done. A generator test with a projection and its source in different namespaces and a nested type in a third is required.

Constant-key properties (`public string Sk => "PROFILE";`): the shared emitter validates the incoming value and does not assign. A projection declares the property get-only with the same expression, or leaves it out.

### 3.5 Generated code for a projection

The file uses `FileHeaderGenerator.GenerateFileHeader`, the shared `EmitUsings` and the extra namespaces of 3.4. The shared emitters emit unqualified names (`DynamoDbMappingException`, `FieldEncryptionContext`, `DynamoDbOperationContext`, `BlobDataOperations`, LINQ), so the file must not rely on ambient or global usings. The #245 tests `GeneratedCodeWithoutAmbientUsingsCompilationTests` and `GeneratedCodeWithoutUsingsTests` gain a projection with encrypted, blob and map properties.

A non-I/O projection, final shape after stage 4 (stages 2 to 3a emit `ProjectionExpression` instead of `ProjectedAttributeNames`):

```csharp
public partial class OrderSummary : global::Oproto.FluentDynamoDb.Entities.IProjectionModel<OrderSummary>
{
    private static readonly string[] s_projectedAttributeNames = { "pk", "status", "created_at" };
    public static IReadOnlyList<string> ProjectedAttributeNames => s_projectedAttributeNames;

    // Convenience, not an interface member (keeps today's non-generic call working)
    public static OrderSummary FromDynamoDb(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
        => FromDynamoDb<OrderSummary>(item, options);

    public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
        where TSelf : IReadOnlyEntity
    {
        if (typeof(TSelf) != typeof(OrderSummary)) throw new ArgumentException($"Expected OrderSummary, got {typeof(TSelf).Name}");
        ArgumentNullException.ThrowIfNull(item);
        // required-attribute guard (9.2): only non-nullable value-type scalars and enums
        if (!item.ContainsKey("quantity")) throw DynamoDbMappingException.RequiredAttributeMissing(typeof(OrderSummary), "quantity", "Quantity");
        // discriminated projections: the existing GenerateDiscriminatorValidation text is emitted here, unchanged
        try
        {
            var entity = new OrderSummary();
            /* entity emitter output per stored property, then EmitExtractedKeys */
            return (TSelf)(object)entity;
        }
        catch (Exception ex) when (ex is not DynamoDbMappingException)
        {
            throw DynamoDbMappingException.ProjectionMappingFailed(typeof(OrderSummary), "Order", ex);
        }
    }
    // No FromDynamoDbAsync override: the interface default (Task.FromResult over the sync mapper) applies.

    public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => Order.GetPartitionKey(item);   // delegates to the source entity (stage 5)
    public static EntityMetadata GetEntityMetadata() { /* section 8 */ }
}
```

An I/O projection (`RequiresAsync`) emits the sync `FromDynamoDb<TSelf>` as `throw new NotSupportedException("... requires FromDynamoDbAsync with a configured IFieldEncryptor and IBlobStorageProvider.")` and a real async mapper (stage 3a):

```csharp
public static async Task<TSelf> FromDynamoDbAsync<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options, CancellationToken cancellationToken)
    where TSelf : IReadOnlyEntity
{
    options ??= new FluentDynamoDbOptions();
    var fieldEncryptor = options.FieldEncryptor;
    var blobProvider = options.BlobStorageProvider;      // named providers are resolved per property via options.GetBlobProvider(name)
    /* type guard, required-attribute checks */
    var entity = new PocSecure();
    /* EmitReadAsync output per property: decrypt, blob, JSON blob, others */
    return (TSelf)(object)entity;
}
```

`ProjectedAttributeNames` is built from `StoredProperties` in declaration order, de-duplicated, using `PropertyMappingEmitter.ReadAttributeNames(property)`: every stored attribute the read emitter touches for the property. That is the attribute name and, for a `GeoLocation` with coordinate storage, also its latitude and longitude attribute names (read first by `GenerateGeoLocationPropertyFromAttributeValue`; without them the location is rebuilt from the spatial index value and loses its exact coordinates). A nested `[DynamoDbMap]` type projects the whole map attribute. A discriminated projection also lists the discriminator attribute, as it does today. `[Extracted]` properties contribute nothing. The names are stored attribute names, never C# names, and are never quoted or joined here.

`GetPartitionKey(item)` always delegates to `{SourceEntity}.GetPartitionKey(item)`, which keeps computed-key handling in one place. The branch in `GenerateReadOnlyEntityMethods` (`:296`) that reads `InheritedMetadata.PartitionKeyAttributeName` is deleted with the metadata model.

### 3.6 Discriminated projections

The discriminator contract is unchanged in this effort. `IDiscriminatedProjection<T>` keeps `DiscriminatorProperty` and `DiscriminatorValue`. The generated mapper keeps the text from `DiscriminatorCodeGenerator.GenerateDiscriminatorValidation` (exact value, `DiscriminatorMismatchException` on a mismatch), and `ToDiscriminatedListAsync` keeps its exact-value filter, now mapping through `FromDynamoDbAsync` (4.3). Pattern and compound discriminators on projections behave as today: `DiscriminatorValue` is `null`, the filter is skipped and `FromDynamoDb` throws on the first non-matching item (section 14).

### 3.7 Types

Type coverage is defined by the entity: whatever the entity read emitter and `EntityAnalyzer` accept (and `DYNDB009` does not reject) is accepted for projections, because P2 forces the same type. The stage 2 type-matrix tests are differential. They declare an entity and a projection with each candidate type (the #246 list plus `T[]`, `byte[]`, `Ulid`, `Dictionary<string,string>` and `Dictionary<string,object>`), map one item through both and compare. A type the entity cannot map is recorded as an entity limitation, not worked around. The compile-only `ApiConsistencyTests` projection that #246 asks for is added in stage 2. A nested `[DynamoDbEntity]` type with I/O properties of its own fails at runtime exactly as for entities.

## 4. Runtime interfaces and the async path

### 4.1 Before

`IReadOnlyEntity` has a sync `FromDynamoDb<TSelf>(item, options)` and no async mapper. `IDynamoDbEntity` has a multi-item `FromDynamoDbAsync`, and single-item async mappers are generated statics reached through `IAsyncEntityHydrator<T>` in `options.HydratorRegistry`. `IProjectionModel<T>` has `ProjectionExpression` (string) and `FromDynamoDb(item)` with no `options` and no async path. `IDiscriminatedProjection<T>` adds `DiscriminatorProperty` and `DiscriminatorValue`.

### 4.2 Interface shape (decision 1)

```csharp
namespace Oproto.FluentDynamoDb.Entities;

public interface IReadOnlyEntity : IEntityMetadataProvider
{
    static abstract TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
        where TSelf : IReadOnlyEntity;

    /// NEW. Single-item async mapping. Resolves IFieldEncryptor, IBlobStorageProvider and the JSON serializer from options.
    /// Types without I/O properties keep this default. Types with I/O properties override it.
    static virtual Task<TSelf> FromDynamoDbAsync<TSelf>(
        Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options, CancellationToken cancellationToken)
        where TSelf : IReadOnlyEntity
        => Task.FromResult(TSelf.FromDynamoDb<TSelf>(item, options));

    static abstract string GetPartitionKey(Dictionary<string, AttributeValue> item);
}

public interface IProjectionModel<TSelf> : IReadOnlyEntity
    where TSelf : IProjectionModel<TSelf>
{
    /// Stage 2 to 3a: the existing `static abstract string ProjectionExpression { get; }` stays. Stage 4 replaces it by:
    static abstract IReadOnlyList<string> ProjectedAttributeNames { get; }   // stored attribute names, unaliased, in order, without duplicates
}

public interface IDiscriminatedProjection<TSelf> : IProjectionModel<TSelf> { /* unchanged: DiscriminatorProperty, DiscriminatorValue */ }
```

Removed from `IProjectionModel<T>`: `FromDynamoDb(item)` (stage 3a) and `ProjectionExpression` (stage 4). The generated class keeps a public non-generic `FromDynamoDb(item, options = null)` convenience that is not an interface member. `IDynamoDbEntity` is unchanged and inherits the new virtual member. Entities with I/O properties keep throwing from the default (that is #270, section 14). `DynamicEntity` needs no change.

A new required (static abstract) member would break every hand-written entity (fact 6), so the member is static virtual, which gives the same call site. A separate `IAsyncProjectionModel<T>` would need two sets of terminals and would silently change overload binding when a projection gains an encrypted property. Reusing `IAsyncEntityHydrator<T>` would add registration side effects and a lookup per call. `Task<TSelf>` matches `IDynamoDbEntity.FromDynamoDbAsync`, so `ValueTask` is not used. The static virtual default and override pattern was verified in a scratch console project on net8.0 and C# 12.

### 4.3 The Query terminals

```csharp
// Oproto.FluentDynamoDb/Requests/Extensions/ProjectionExtensions.cs  (executor rewritten, public overload set unchanged)
public static class ProjectionExtensions
{
    // Builder typed on the projection: a typed index Query<OrderSummary>() or Query()
    public static Task<List<T>> ToListAsync<T>(this QueryRequestBuilder<T> builder, CancellationToken cancellationToken = default)
        where T : class, IReadOnlyEntity, IProjectionModel<T>;                        // line 34

    // Builder typed on the entity, result type chosen at the call
    public static Task<List<TResult>> ToListAsync<TEntity, TResult>(this QueryRequestBuilder<TEntity> builder, CancellationToken cancellationToken = default)
        where TEntity : class, IReadOnlyEntity where TResult : class, IProjectionModel<TResult>;   // line 103

    public static Task<List<TResult>> ToDiscriminatedListAsync<TEntity, TResult>(this QueryRequestBuilder<TEntity> builder, CancellationToken cancellationToken = default)
        where TEntity : class, IReadOnlyEntity where TResult : class, IDiscriminatedProjection<TResult>;   // line 137
}
```

All three share one private executor (today they differ: only `ToListAsync<T>` fills `builder.Response` and `DynamoDbOperationContext`, which is a defect the sharing fixes):

1. `builder.ApplyProjectionIfNeeded(...)`. Stages 2 to 3a keep the string path. From stage 4 it is `builder.WithDefaultProjection(TResult.ProjectedAttributeNames)` (section 6).
2. `var response = await builder.ToDynamoDbResponseAsync(ct).ConfigureAwait(false)`: the builder's own execution path, which builds the request and writes the `ExecutingQuery` and `OperationComplete` log entries.
3. `var encryptionContextId = DynamoDbOperationContext.EncryptionContextId;` **captured before `Current` is replaced.**
4. Fill `builder.Response` and `DynamoDbOperationContext.Current = new OperationContextData { ..., EncryptionContextId = encryptionContextId }`.
5. For each item, sequentially and in order: `results.Add(await TResult.FromDynamoDbAsync<TResult>(item, options, ct).ConfigureAwait(false))`. `ToDiscriminatedListAsync` first skips items whose discriminator attribute does not equal `DiscriminatorValue`, as `HydrateDiscriminatedResults` does today (`:222`), and becomes async. `ToListAsync` stays strict (decision 14).

- **The ambient encryption context must survive step 4.** `DynamoDbOperationContext.EncryptionContextId` is stored inside the `OperationContextData` held by `Current` (`Context/DynamoDbOperationContext.cs:68-77`, `OperationContextData.cs:97`). The terminals today assign a new `OperationContextData` without copying the id (`ProjectionExtensions.cs` about `:56-80`), and hydration runs after that assignment, so the generated decrypt (`ContextId = DynamoDbOperationContext.EncryptionContextId`) would read `null`. The KMS encryptor binds ciphertext to `ContextId` (fact 3), so tenant-bound data would fail to decrypt. The projection executor therefore captures the value first and carries it into the new context data. This is a code read, confirmed by the stage 3a unit test (9.4) before that stage merges. The entity terminals (`EntityExecuteAsyncExtensions.cs`, same assignment pattern) may have the same defect. This effort does not touch them. That is to be tested and filed separately (section 14).
- Sequential mapping is deliberate: it matches the entity path and keeps response order. One `DecryptAsync` per encrypted field per row; the encryptor owns key caching.
- The `catch` wrappers stay: `DynamoDbMappingException("Failed to execute Query operation and map to X. Error: ...")` with the original as inner exception, `OperationCanceledException` not wrapped. The filter clause `ex is not ProjectionValidationException` is dropped in the rewrite because nothing throws that type (decision 16).
- `DynamoDbIndex.Query<T>()` for a projection `T` applies no projection of its own (section 7). The projection comes from `T` at the terminal.
- Scan and Get builders and their terminals are unchanged (section 14).

## 5. Encryption and blob semantics for projections (#267, #268)

### 5.1 Full support, no stopgap diagnostic (decision 2)

The stopgap proposed in #267 (reject `[Encrypted]` and `[BlobStorage]` on projections) is not needed. The only compile-time diagnostics are those that exist for entities (`SEC001` warning, `DYNDB103` and `DYNDB009` errors). Between stage 2 and stage 3a, a projection with an I/O property compiles and throws `NotSupportedException` from the sync stub at runtime. That is loud and names the fix, which is better than today's silent `null` and CS0029. The release contains all stages, so users never see that window.

### 5.2 Semantics

- **Decrypt**: the field name passed to `IFieldEncryptor.DecryptAsync` is the source property's `PropertyName` (equal to the projection's by P1). `FieldEncryptionContext` carries `ContextId = DynamoDbOperationContext.EncryptionContextId` and the `CacheTtlSeconds` and `KeyAlias` of the source `[Encrypted]`. `EntityId` is not set on read, so a projection that omits `pk` still decrypts.
- **Failures**: no encryptor gives the entity's `InvalidOperationException`, wrapped by the terminal into `DynamoDbMappingException`, never `null`. A decrypt failure is wrapped in `DynamoDbMappingException.PropertyConversionFailed`. The whole call fails, there is no partial list. An absent attribute leaves the property at its default, as for entities.
- **Blobs**: `options.GetBlobProvider(namedProvider)` resolves the default or the named provider from `[BlobStorage(Provider = "...")]`. A missing provider throws `InvalidOperationException`. The load follows the source property: eager unless `[BlobStorage(LazyLoad = true)]` on the source (decision 12). A load failure throws `BlobStorageException` with the reference key.
- **JSON blob** needs `options.JsonSerializer` (missing: `InvalidOperationException` naming `WithSystemTextJson()` or `WithNewtonsoftJson()`). `[BlobStorage]` with `[Encrypted]` decrypts inside the blob deserializer delegate, as for entities.

A projection without I/O properties never touches the provider or encryptor. A mixed projection is async as a whole.

### 5.3 Security considerations

1. **Fail closed.** No encryptor means an exception, never a silent `null`. P2 forces the projection type to equal the source type, so an encrypted property cannot be declared as `byte[]` to read the raw value.
2. **Binding.** The KMS encryptor binds ciphertext to field name and `ContextId`, not to the item key. A projection decrypts a value copied from another row exactly as an entity does. That is existing behavior.
3. **Ambient context.** `ContextId` comes from the ambient `DynamoDbOperationContext.EncryptionContextId`. For multi-tenant keys callers set it before the terminal call, and the projection executor carries it across the replacement of `Current` (4.3). A unit test (recording `IFieldEncryptor`, fake client) and an e2e test with a non-null id prove it. The existing `MockFieldEncryptor` uses the same (null) context on both sides and would hide the defect. `QueryRequestBuilder.WithEncryptionContext(...)` has no effect on mapping today (section 14), so the documentation names the ambient value as the mechanism.
4. **Metadata carries the flags.** `IsEncrypted` and `IsSensitive` are emitted for projections (today dropped). Until #251 is fixed, #259 newly lets `x.Ssn == "..."` compile on a projection with the same plaintext-comparison behavior as an entity. The release notes say so.
5. **Exceptions and cost.** `PropertyConversionFailed(...)` receives the `AttributeValue`, which for an encrypted property is ciphertext, as on the entity path. Decrypt and blob load are sequential per row and field (1,000 rows with 3 encrypted fields make 3,000 `DecryptAsync` calls), so the documentation recommends `LazyLoad = true` on the source for list views.

## 6. Projection application and aliasing (#265)

### 6.1 Requirements and choice

Every generated attribute name is aliased (`#proj0`, `#proj1`, ...), all names and not only reserved words: there is no list to maintain, and hyphenated or dotted names work. Aliases are created when the request is built, and only when no manual projection was set, so `.WithProjection("id")` never leaves unused `ExpressionAttributeNames` (DynamoDB rejects them). User-written strings are never rewritten, and placeholders cannot collide with the translator's `#attr{n}` or user aliases.

Rejected: emit `"#proj0, #proj1"` plus a names map at the application point (eager, so a later manual `WithProjection` leaves unused names), alias only reserved words (list maintenance, DynamoDB Local and AWS disagree on at least `size`, hyphens still fail), parse and alias inside `WithProjection(string)` (user strings may contain `#aliases`, document paths or functions). Chosen: names on the interface, aliased lazily by the builder.

### 6.2 Builder changes (`QueryRequestBuilder<T>` only)

Only the Query builder has a caller (section 14). The changes are in `Requests/QueryRequestBuilder.cs` (`WithRequest` `:206`, `WithProjection` `:302`, `ToQueryRequest` `:398`):

```csharp
private IReadOnlyList<string>? _defaultProjectionNames;     // set by WithDefaultProjection
private bool _manualProjection;                              // set by WithProjection(string), and by WithRequest(request) when the request has a ProjectionExpression
private bool _defaultApplied;                                // the last build set ProjectionExpression and Select from the default
private Dictionary<string, string>? _resolvedAliases;        // aliases the last build added to the request

internal QueryRequestBuilder<TEntity> WithDefaultProjection(IReadOnlyList<string> attributeNames)
{ _defaultProjectionNames = attributeNames; return this; }   // last terminal wins, so one builder can serve two result types

// WithRequest(request): existing body plus
//     _manualProjection = !string.IsNullOrEmpty(request.ProjectionExpression); _resolvedAliases = null; _defaultApplied = false;
// WithProjection(string): existing body plus
//     _manualProjection = true; _defaultApplied = false;

public QueryRequest ToQueryRequest()
{
    UndoDefaultProjection();         // new
    /* existing code: ExpressionAttributeNames / ExpressionAttributeValues */
    ApplyDefaultProjection();        // new
    return _req;
}
```

`UndoDefaultProjection()` runs first. It removes the keys in `_resolvedAliases` from `_req.ExpressionAttributeNames` and sets that property to `null` if the dictionary is then empty (DynamoDB rejects an empty map). If `_defaultApplied` is still true it also clears the `ProjectionExpression` and `Select` it set, so a builder that served a projection terminal can be reused for an entity terminal. Then it clears both fields.

`ApplyDefaultProjection()` runs last. If `_manualProjection` is true, or `_defaultProjectionNames` is null or empty, it does nothing and the request is exactly what it is today. Otherwise it builds `#projN` placeholders (a placeholder already present in `_req.ExpressionAttributeNames` is skipped and the counter moves on), sets `_req.ProjectionExpression = "#proj0, #proj1, ..."`, `_req.Select = SPECIFIC_ATTRIBUTES` and `_defaultApplied`, copies `_req.ExpressionAttributeNames` into a **new** dictionary, adds the placeholders, assigns it and remembers the added keys in `_resolvedAliases`. The builder's own `AttributeNameInternal` is never mutated, because `ToQueryRequest()` is called several times (`DynamoDbIndex`, paging, `ToDynamoDbResponseAsync`) and the existing code shares that dictionary with the request.

The shared helper is `internal static class ProjectionAliasing` in `Oproto.FluentDynamoDb/Requests/`. `Build(attributeNames, existingNames, aliasesOut)` returns `"#proj0, #proj1"`, throws `ArgumentException` for a null or empty name and skips duplicates (DynamoDB rejects overlapping paths). It does not depend on the Query builder.

Invariants, each with a unit test: `ToQueryRequest()` is idempotent. A raw SDK request that carries its own `ProjectionExpression` and `ExpressionAttributeNames` goes out unchanged after a default projection was requested. A manual `WithProjection` after any number of builds removes every `#proj` key and leaves no empty `ExpressionAttributeNames`. Reusing one builder for two result types gives the second type's projection, and for an entity terminal gives none. Names with `.`, `-` or a reserved word appear only in `ExpressionAttributeNames`, never in the expression text. The manual-override and raw-request invariants also hold on the base commit (`ApplyProjectionIfNeeded` already skips a request with a projection), so they are guards. Their unit versions protect new code, and each carries a mutation check in the stage 4 PR: with the `_manualProjection` condition inverted, the test fails.

### 6.3 Precedence

1. A manual `.WithProjection(string)`, or a projection in a raw SDK request: verbatim, not aliased.
2. `TResult.ProjectedAttributeNames` through `WithDefaultProjection` in the projection terminals: aliased.
3. Nothing: all attributes.

The index-level layer that `docs/core-features/ProjectionModels.md` describes (a projection string passed to the index constructor) is gone (decision 4).

## 7. Typed index classes and the KeysOnly record (#258)

### 7.1 Which projection applies (decisions 4 and 5)

The result type decides. `DynamoDbIndex.Query<T>()` creates a builder with the index name and nothing else. The generated typed index class (`{Name}Index : DynamoDbIndex`) calls `base(table, "index-name")` and never passes a projection. The `BuildProjectionExpression` use (`TableGenerator.cs:4436-4441`), the constructor emission (`:4519-4521`) and `BuildProjectionExpression` itself (`:4923`) are deleted.

| Query | Projection requested |
|---|---|
| `Index.Query<Summary>()` or non-generic `Query()` with `[UseProjection(typeof(Summary))]` | `Summary.ProjectedAttributeNames` (aliased) |
| `Index.Query<Order>()` (the entity) | none: whatever the index returns, hydrated as `Order` |
| KeysOnly index, `Query()` | the record's names |
| single-entity table, no `[UseProjection]` | none. Already so since PR #262 |
| multi-entity table, no `[UseProjection]` | none. **Today** the typed class sends the index keys plus the table keys |

The last row is an intended behavior change. `GetSingleEntityDefaultProjectionType` returns null for a multi-entity table (`TableGenerator.cs:4364-4372`), so `BuildProjectionExpression` (index keys plus table keys) is written into the constructor, and `table.StatusIndex.Query<Order>()` returns items that carry only key attributes, hydrated as `Order` with every other property at its default. That is the same defect class as #258, and it breaks `MatchesEntity` for entities that discriminate on a non-key attribute. After the change nothing is sent. Callers who relied on keys-only results can use a KeysOnly index, a `[UseProjection]` record or `WithProjection(...)`.

Effect on #258: the typed class no longer sends `status, pk, sk` for `Summary`, and `Query<Order>()` no longer returns a half-empty entity. The skipped e2e test `UseProjectionIndex_FormatStringKeyCondition_PopulatesNonKeyProjectionProperty` passes with only the `Skip` removed.

### 7.2 `DynamoDbIndex` (`Storage/DynamoDbIndex.cs`)

```csharp
public class DynamoDbIndex
{
    public DynamoDbIndex(IDynamoDbTable table, string indexName);                                  // unchanged
    // REMOVED: public DynamoDbIndex(IDynamoDbTable table, string indexName, string projectionExpression);
    public QueryRequestBuilder<TEntity> Query<TEntity>() where TEntity : class, IReadOnlyEntity;   // no longer applies a projection string
}
public class DynamoDbIndex<TDefault> where TDefault : class, IReadOnlyEntity, new()
{
    public DynamoDbIndex(IDynamoDbTable table, string indexName);                                  // the optional `string? projectionExpression = null` parameter is REMOVED
}
```

The private `_projectionExpression` field and the `WithProjection(_projectionExpression)` call in `Query<TEntity>()` go with the constructor. The two-argument constructor stays. Users who wrote `new DynamoDbIndex(this, "StatusIndex", "id, amount")` choose a projection type (`Query<Summary>()` or `[UseProjection]`) or call `.WithProjection(...)` on the query (verbatim, with `WithAttribute` for reserved words). Code that passed `X.ProjectionExpression` stops compiling for the same reason, and the fix is to drop the argument. The XML documentation of both classes (`:15`, `:29`, `:56-69`, `:192`, `:222-233`) is updated. The string-form usages in tests (`BackwardCompatibilityTests.cs`, `DynamoDbIndexGenericTests.cs`, `DynamoDbIndexTests.cs`, `IntegrationTests/RealWorld/MethodBasedApiIntegrationTests.cs:739`) are migrated in stage 4.

### 7.3 Test-only table emitter (decision 19)

The overload `GenerateTableClass(EntityModel, ...)` and its index emitters (`:237`, `:4182`, `:4645`) emit three-argument constructors, including `{KeysProjection}.ProjectionExpression` (`:4727`). They are not used in production (fact 1). Stage 4 checks whether any unit test compiles (not only string-matches) their output. If one does, the constructor change is mirrored in that copy (no third argument). Otherwise the copy is left alone and the PR description says so. Deleting the copy is not part of this effort.

### 7.4 KeysOnly record: minimal edits only

The record keeps its own generator (`KeysOnlyProjectionGenerator`), its own mapper (an object initializer, `init` accessors) and its own `GetPartitionKey`. Three small edits keep it compiling and working with the new interface:

- stage 3a: delete the explicit `static X IProjectionModel<X>.FromDynamoDb(item) => FromDynamoDb(item, null);` (`:261-264`). Without this the compiler reports CS0539 on every KeysOnly index once the interface member is gone.
- stage 4: replace `public static string ProjectionExpression => "..."` (`:57-62`) with `ProjectedAttributeNames`, built from the same `keyProperties` list.
- stage 5: `GenerateGetEntityMetadataMethod` (`:311`) calls `PropertyMappingEmitter.EmitPropertyMetadata` (mode `Projection`) for the key properties, found by name in `entity.Properties`, and `EmitIndexMetadata` for the owning index, so lambdas work on the record (#259).

It still implements `IProjectionModel<T>` and not `IDiscriminatedProjection<T>`, as the comment at `:46-47` explains. Its key mapper still converts only `string`, `int`, `long`, `double`, `decimal` and `bool`, so a `Guid`, `DateTime` or enum key does not compile, and `GetPartitionKey` still reads the table key attribute directly. Both are existing limitations, listed in section 14 with decision 13 (accessors).

## 8. Queryable metadata for projection types (#259)

For a lambda such as `Query<Summary>(x => x.Category == v && x.Created.StartsWith(p))` the translator uses `T.GetEntityMetadata()` and needs: the C# property name in `Properties` (`UnmappedPropertyException` otherwise), a `SupportedOperations` that is not empty (`ExpressionTranslator.cs:782-789`; entities derive it from the key flags: partition key `{Equals}`, sort key `{Equals, BeginsWith, Between, GreaterThan, LessThan}`, other properties `{Equals, GreaterThan, LessThan, Contains, In}`), for an index query the index with its `PartitionKeyProperty` and `SortKeyProperty` in `Indexes` (`:851-870`), and `Format`, `DateTimeKind`, `IsEncrypted`, `IsSensitive` and `KeyFormat` per property for value conversion and redaction. `GetEntityMetadata()` for a projection is therefore emitted by the entity emitters:

```csharp
public static EntityMetadata GetEntityMetadata() => new EntityMetadata
{
    TableName = "orders", EntityDiscriminator = "ORDER",   // from the source
    PartitionKeyAttributeName = "pk", PartitionKeyAttributeType = "S", SortKeyAttributeName = "sk", SortKeyAttributeType = "S",
    TtlAttributeName = null, IsMultiItemEntity = false, RequiresWriteTransaction = false,
    Properties = new PropertyMetadata[]
    {
        // EmitPropertyMetadata(property, target, MetadataMode.Projection): one entry per mapped property with the entity's
        // SupportedOperations, KeyFormat, Format, IsEncrypted, IsSensitive and DateTimeKind. Projection mode omits
        // ComputedField, ExtractedField and ComputedFieldTargets (projections are read-only).
    },
    Indexes = new IndexMetadata[] { /* EmitIndexMetadata for every index of the source entity */ },
    Relationships = Array.Empty<RelationshipMetadata>(),
};
```

- **Key flags are the table's.** `IsPartitionKey` and `IsSortKey` come from the source property, so a projection that includes the table keys supports `x.Pk == v` on a base-table query.
- **All source indexes are emitted**, not only those whose keys are projected. A lambda on a property the projection lacks fails earlier with `UnmappedPropertyException`, and an index entry whose key properties are missing from `Properties` is harmless. A GSI declared only by another entity of a multi-entity table (GSI overloading) has the same limitation as for entities.
- **Prefixed and computed keys.** The translator does not apply `KeyFormat` to lambda operands, for entities or projections. Users pass `Order.Keys.Pk(id)` from the source entity. Projections get no `Keys` class, and the documentation says so.
- **KeysOnly record**: `Properties` are its key properties and `Indexes` holds the owning index only (7.4).
- `GetEntityMetadata()` builds a new object per call, as entities do.

## 9. Cross-cutting: errors, validation, invariants, testability

### 9.1 Error handling

| Operation | Failure | Recoverable | Caller receives | Logged |
|---|---|---|---|---|
| Query call | `AmazonDynamoDBException`, network | caller's retry policy | `DynamoDbMappingException("Failed to execute Query operation and map to {T}. Error: ...")`, inner = SDK exception. `OperationCanceledException` propagates unwrapped | `Information` (`ExecutingQuery`, `OperationComplete`) and `Error` (`DynamoDbOperationError`) from `ToDynamoDbResponseAsync`, as today |
| Alias resolution | `ProjectedAttributeNames` has a null or empty element (hand-written implementer) | no, programmer error | `ArgumentException` naming the type, raised from `ToQueryRequest()` and wrapped by the terminal | none |
| Alias resolution | empty `ProjectedAttributeNames` | n/a | no projection requested, the full item is returned | none |
| Property conversion | bad data, wrong attribute type | no | `DynamoDbMappingException.PropertyConversionFailed(...)`. Whole call fails | `Error` by the emitter's logging when a logger is configured |
| Required attribute missing | non-nullable value-type scalar or enum projection property absent from the item (9.2) | no | `DynamoDbMappingException.RequiredAttributeMissing(...)`, wrapped by the terminal | none |
| Encryption, blob, JSON blob | no encryptor, provider or serializer; decrypt or blob load fails | encryptor or provider dependent | the exceptions of 5.2, inside `DynamoDbMappingException` where the terminal wraps them | `Error` for decrypt and blob failures |
| Sync mapper on an I/O projection | direct call to `FromDynamoDb<T>` | no | `NotSupportedException` naming `FromDynamoDbAsync` | none |
| Discriminator | mismatch | n/a | `ToListAsync`: `DiscriminatorMismatchException`, wrapped by the terminal. `ToDiscriminatedListAsync`: item skipped | none |

### 9.2 Validation of external inputs

| Input | Rules | On failure |
|---|---|---|
| `[DynamoDbProjection(typeof(X))]` (required, one) | `X` resolves to a source entity of the same compilation with a table name and a partition key | PROJ003, FDDB060, FDDB061 (errors, no file for this projection) |
| projection class and properties | `partial class` (records are reported, not skipped), rules P1 to P5 (3.4) | PROJ004, PROJ001, PROJ002, PROJ007 errors. PROJ008 warning |
| `IProjectionModel<T>.ProjectedAttributeNames` (runtime) | non-null list, non-empty elements, order kept, duplicates removed | `ArgumentException` |
| `WithProjection(string)` | any string, verbatim | DynamoDB validates |
| required-attribute rule | each non-nullable **value-type scalar or enum** stored projection property absent from the item fails the mapping | exception above. Everything else stays at its default, as on the entity path |

The required-attribute rule narrows the current projection mapper (decision 7). Today it throws for every non-nullable property, while the entity mapper never throws and leaves the property at its default. The guard applies only where a missing attribute would be indistinguishable from data: `int`, `long`, `decimal`, `bool`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `Guid` and non-nullable enums. It does not apply to strings, collections, maps, blobs, TTL, constant-key, read-only or `[Extracted]` properties, or any nullable property. The check is one emitted line per qualifying property before the shared emitter code, so the emitters stay unchanged. A generator test with a non-nullable `List<string> Tags = new()` absent from the item asserts that no exception is thrown and `Tags` stays empty.

### 9.3 Invariants and owners

- **I1. The attributes requested equal the attributes the mapper reads** (plus the discriminator attribute). Owner: the generator. `StoredProperties` is the one list behind both `ProjectedAttributeNames` and the emitters, and `ReadAttributeNames` is the one function naming what a property reads (including the coordinate attributes of a `GeoLocation`), so the two cannot disagree. Generator tests compare requested names with the `item.TryGetValue("...")` keys of the generated mapper over the type matrix.
- **I2. The stored representation of a property is defined once.** Owner: `PropertyMappingEmitter`, so an entity fix reaches projections.
- **I3. The encryption field name equals the source property name.** Owner: analyzer rule P1 plus the emitter using `PropertyModel.PropertyName`.
- **I4. No unused `ExpressionAttributeNames`.** Owner: `QueryRequestBuilder.ApplyDefaultProjection`, because only the builder knows whether a manual projection overrode the default.
- **I5. A projection can never be written.** Owner: the type system. `Put`, `Update` and `Delete` builders require `IDynamoDbEntity`, which projections do not implement.
- **I6. The metadata of a projection is a subset of its source's.** Owner: the generator (same emitters, restricted to mapped properties).

### 9.4 Testability

Per-stage test lists are in the staged plan. Generator logic is unit tested by compiling the generated source in memory (the existing `...CompilationTests` pattern), running it on hand-built items and comparing with the entity mapper. Analyzer rules have `ProjectionModelAnalyzer` tests. Request building has request-capture tests on `QueryRequestBuilder` (names, expression text, idempotence, manual override, raw-request names kept). Metadata has `GetEntityMetadata()` assertions and a translator test that builds a `KeyConditionExpression` for a lambda on a projection. The ambient context has a unit test that sets `DynamoDbOperationContext.EncryptionContextId`, runs a projection terminal against a fake `IAmazonDynamoDB` and a recording `IFieldEncryptor`, and asserts the `ContextId` received. `ApiConsistencyTests` compile checks (`Projections/ProjectionInterfaceApiSurface.cs`) cover the interface changes. Integration tests run the e2e suite against DynamoDB Local with the fake encryptor and blob provider (no KMS or S3). AOT has no CI job (decision 8): stage 3a runs a manual `PublishAot` of a sample before merge. `Oproto.FluentDynamoDb.AotTests` has no generator reference, no generated entities and no workflow today, so stage 3a adds the analyzer, KMS and S3 references and a projection with an encrypted and a blob property to it.

CI facts (PR #275): the `unit-tests` job runs every `*Tests.csproj` of the solution except `IntegrationTests`, `Examples.Tests` (needs DynamoDB Local) and `AotTests`, so a new test in a unit-test project runs without a `Category` trait. `SourceGenerator.UnitTests` runs in full on Linux only and with `--filter Category=Unit` on Windows and macOS, so a SourceGenerator test that must run on every OS needs `[Trait("Category", "Unit")]`. The integration job runs the whole `IntegrationTests` project, so the e2e suite runs in CI.

### 9.5 Edge cases

| Case | Behavior |
|---|---|
| Projection omits the table keys, or maps no properties | works, mapping never needs the keys. With no mapped properties no projection is requested and the item maps to a default instance |
| Multi-entity table, source entity without a discriminator | `ToListAsync<TEntity,TResult>` maps every returned item, including other entity types. A missing non-nullable value-type property throws `RequiredAttributeMissing`, other properties default. Scope the key condition, or give the entity a discriminator and use `ToDiscriminatedListAsync`. Documented |
| Discriminator attribute not returned (manual `WithProjection`) | `FromDynamoDb` throws `DiscriminatorMismatchException`, `ToDiscriminatedListAsync` returns an empty list |
| `[Extracted]` or constant-key source property | extracted: projected only with its source property (P4), not requested, not in the required-attribute guard. Constant key: validated by the emitter, never assigned |
| Attribute name with `.`, `-`, `#` or a reserved word, or the same attribute mapped twice | aliased, always read as a literal name. The name list is de-duplicated |
| Raw SDK request (`table.Query<T>(new QueryRequest {...})`, `WithRequest(request)`) | a projection in the request counts as manual and wins. Its `ExpressionAttributeNames` are kept |
| `Take`, pagination, `ConsistentRead` | unchanged. `Select` becomes `SPECIFIC_ATTRIBUTES` only when a default projection is applied |
| Query on an `Include` or `KeysOnly` index with a projection that asks for non-projected attributes | not verified against DynamoDB (section 12) |
| `char` and other types the entity rejects | rejected on the entity (`DYNDB009`). A projection cannot reach them |

## 10. Migration

### 10.1 Public API and behavior changes (breaking, accepted)

| Change | Who is affected |
|---|---|
| `IProjectionModel<T>`: remove `ProjectionExpression` and `FromDynamoDb(item)`, add `ProjectedAttributeNames`, now extends `IReadOnlyEntity` | hand-written implementers only |
| `IReadOnlyEntity`: add static virtual `FromDynamoDbAsync(item, options, ct)` | none (default provided) |
| generated projection classes: no `ProjectionExpression` property, no `{X}Metadata` class | code that read `X.ProjectionExpression` or passed it to `DynamoDbIndex<T>` |
| `DynamoDbIndex(table, name, string)` and the optional third parameter of `DynamoDbIndex<T>` removed (decision 4) | hand-written index declarations that passed a projection string (fix: choose a projection type, or `.WithProjection(...)` on the query) |
| generated typed index classes call `base(table, "name")` | behavior in two cases (7.1): `Query<Order>()` on a `[UseProjection]` index returns whole entities instead of a keys-only entity, and `Query<T>()` on a multi-entity table's typed index returns whole index items instead of keys only |
| KeysOnly record: `ProjectedAttributeNames` replaces `ProjectionExpression`, explicit `FromDynamoDb(item)` removed | code that read `Record.ProjectionExpression` |
| `ProjectionValidationException` deleted with its `DynamoDbErrors` mapping (decision 16) | code that catches it (a catch block that can never run today) |
| behavior: projection `DateTime`, `bool`, enum and collections map like entities | projections that relied on the old conversions (the old `DateTime` shifted values) |
| behavior: required-attribute guard narrowed to non-nullable value-type scalars and enums | projections that relied on `RequiredAttributeMissing` for absent string, collection or map attributes now get defaults, as on entities |
| behavior: record projections reported with `PROJ007`, `PROJ008` warns about ignored attributes | projections that were silently skipped or carried ignored attributes |
| `.kiro/specs/projection-models/` (old spec, describes the removed interface and `[GlobalSecondaryIndex]`) | superseded. Stage 6 adds a one-line "superseded by projection-redesign" note at the top of its `design.md` |

### 10.2 Generated output changes

`{Projection}.g.cs` is rewritten (3.5) and `{Projection}Metadata.g.cs` is no longer generated. `{Table}.g.cs` typed index constructors lose the projection argument, and KeysOnly records change as in 7.4. Entity files are unchanged (guarded by the stage 1 regeneration diff).

### 10.3 Tests that assert the old shapes

Each is updated in the stage named in the plan. `SourceGenerator.UnitTests`: `Generators/ProjectionInterfaceImplementationPropertyTests.cs`, `ProjectionExpressionGeneratorDiscriminatorTests.cs` (the metadata-class assertions are deleted, the discriminator text assertions stay), `KeysOnlyProjectionPropertyTests.cs` (asserts `ProjectionExpression =>` and `FromDynamoDb(`, changed in stages 3a, 4 and 5), `IndexProjectionQueryMethodsPropertyTests.cs`, `SingleEntityIndexProjectionPropertyTests.cs`, `MultiEntityIndexProjectionPropertyTests.cs` (also asserts the multi-entity keys-only constructor argument), `IndexClassStructurePropertyTests.cs`, `Integration/UseProjectionIndexCompilationTests.cs`, `KeysOnlyProjectionQueryCompilationTests.cs`, `SingleEntityTypedIndexCompilationTests.cs`, `GeneratedCodeWithoutAmbientUsingsCompilationTests.cs`, `Analysis/ProjectionErrorHandlingPropertyTests.cs`, `ProjectionTypePropertyTests.cs`, and `Analysis/MetadataInheritancePropertyTests.cs` (tests the deleted `ProjectionMetadata` model, delete or port in stage 5). `UnitTests`: `Requests/Extensions/ProjectionQueryPropertyTests.cs` (hand-written `TestProjection`), `Storage/BackwardCompatibilityPropertyTests.cs`, `BackwardCompatibilityTests.cs`, `DynamoDbIndexTests.cs`, `DynamoDbIndexGenericTests.cs` (delete the legacy-interface and string-constructor cases), `KeysOnlyProjectionQueryTests.cs` (asserts the raw expression). `ConsumerCompilationTests/GeneratedCodeWithoutUsingsTests.cs` and `Samples.cs` (`T.FromDynamoDb`). `ApiConsistencyTests`: `Projections/ProjectionInterfaceApiSurface.cs`, `Indexes/IndexProjectionApiSurface.cs`, `KeysOnlyIndexApiSurface.cs`, `SingleEntityTypedIndexApiSurface.cs`, `Entities/ProjectionTable.cs`, `UseProjectionIndexTable.cs`. `FluentResults.UnitTests/DynamoDbErrorsPropertyTests.cs` (two `ProjectionValidationException` cases at `:111` and `:161`, deleted in stage 6). `IntegrationTests`: `RealWorld/ProjectionQueryIntegrationTests.cs` (verify only: it calls the kept non-generic `InventoryProjection.FromDynamoDb(item)` and builds a two-argument `DynamoDbIndex<InventoryProjection>` on a multi-entity table), `MethodBasedApiIntegrationTests.cs:739` (three-argument index) and the three `ProjectionE2e` classes with `TestEntities/ProjectionE2eEntities.cs` (new tests, three skips removed).

### 10.4 Documentation

- **Rewrite** `docs/core-features/ProjectionModels.md` (1,020 lines) and `docs/examples/ProjectionModelsExamples.md` (1,019 lines). Both contain removed or wrong API: `[GlobalSecondaryIndex]` (banned), `DynamoDbTableBase`, `Query` used as a property, `ProjectionValidationException` and `MappingErrorHandler` behavior that does not exist, and index-level projection text.
- **Update** `docs/advanced-topics/GlobalSecondaryIndexes.md`, `InternalArchitecture.md`, `Discriminators.md`, `FieldLevelSecurity.md`, `docs/core-features/encryption-guide.md`, `NamedBlobProviders.md`, `QueryingData.md`, `FluentResults.md` (the `ProjectionValidationError` row), `docs/reference/ApiReference.md`, `docs/QUICK_REFERENCE.md`, `docs/DeveloperGuide.md`, `docs/getting-started/FirstEntity.md`, `docs/TroubleshootingGuide.md`, `docs/reference/Troubleshooting.md`, and the diagnostics pages `PROJ001` to `PROJ004`, `PROJ101`, `PROJ102`, `FDDB060`, `FDDB061`, `FDDB070`, `FDDB072`, `DYNDB021` and `docs/diagnostics/README.md`. The new `PROJ007.md` and `PROJ008.md` are written in stage 2a because the descriptors link to them.
- **Steering**: `.kiro/steering/fluentdynamodb.md` (Projection Definition, Automatic Index Projections, Projection Queries, Projection Error Handling) and `entity-patterns.md` (KeysOnly line), mirrored in `ApiConsistencyTests`. **The snippet at `fluentdynamodb.md:822` (`new DynamoDbIndex<OrderSummary>(this, "status-index", OrderSummary.ProjectionExpression)`) stops compiling in stage 4.** Steering snippets cannot be allowlisted, so stage 4 edits that snippet and its `ApiConsistencyTests` mirror. The rest of the steering rewrite is stage 6.
- **Reserved-word sweep** for unaliased manual `WithProjection("name, email")` examples (wrong for the same reason, no code change needed): `BatchOperations.md`, `Transactions.md`, `FluentResults.md`, `BasicOperations.md`, `docs/advanced-topics/InternalArchitecture.md`, `docs/reference/LoggingTroubleshooting.md`, `README.md` and two places in `fluentdynamodb.md`.
- **Fixture**: `tools/docs-validate/Fixtures/projection-models/Entities.cs` may gain domain entities with encrypted and blob properties, never members added to make a missing API compile.
- **`ProjectionValidationException`** (decision 16), stage 6: delete `Mapping/ProjectionValidationException.cs`, the switch arm at `FluentResults/DynamoDbErrors.cs:57`, the two test cases and the documentation claims (`ProjectionModels.md:244`). The public `ProjectionValidationError` class in `FluentResults/Errors/MappingErrors.cs` is not part of decision 16 and stays. The PR names it for the maintainer.

Allowlist effect: 21 entries tie to the two projection pages (14 in `allowlist/snippets.json`: FDDB060 x2, DYNDB007 x6, FDDB001 x3, CS0119 x2, CS0246 x1; 7 in `allowlist/banned.json`: `global-secondary-index-attribute`). The rewrite makes those snippets valid, so the entries go stale and are removed with `--update-allowlist` in stage 6. No key is added. An edited snippet gets a new hash, so a snippet that is allowlisted as failing is left unedited before stage 6, and a snippet that compiles today and breaks in an earlier stage (for example the hand-written three-argument index constructor, about 16 snippets on the two projection pages) is edited minimally in that stage and never allowlisted.

### 10.5 Changelogs

`CHANGELOG.md` (Keep a Changelog, section `[Unreleased]`): per stage an entry under Added, Changed, Removed or Fixed with the issue numbers. Breaking entries use the repository's `**BREAKING:**` prefix under Changed or Removed (stages 3a, 4 and 6; stage 4 names both typed-index behavior changes of 7.1).

`docs/DOCUMENTATION_CHANGELOG.md` concept-level entries (dated, grouped by concept, with affected pages): (1) Removed or Renamed: `X.ProjectionExpression` and `IProjectionModel<T>.ProjectionExpression` become `ProjectedAttributeNames`, `new DynamoDbIndex<T>(this, "idx", T.ProjectionExpression)` becomes `new DynamoDbIndex<T>(this, "idx")`, and the string constructors are removed (choose a projection type or call `WithProjection(...)` on the query). (2) Corrected Behavior: generated projections alias attribute names, a manual `WithProjection(string)` is verbatim. (3) Corrected Behavior: projections map every property type and `DateTime` exactly like entities. (4) Newly documented: encrypted, blob and JSON-blob projections, the async path and the ambient `EncryptionContextId` requirement. (5) Corrected Behavior: typed index classes of a `[UseProjection]` index and of a multi-entity table no longer request key attributes only, plus the precedence of projection application. (6) Removed: documented `ProjectionValidationException` and `MappingErrorHandler` behavior that never existed.

### 10.6 Acceptance suite and per-stage e2e changes

The suite is `Oproto.FluentDynamoDb.IntegrationTests`, trait `Feature=ProjectionE2e` (merged in PR #266). It has 13 tests: 10 pass, 3 are skipped (`ProjectionIndexE2eTests.cs:33` for #258, `:43` for #259, `ProjectionReservedWordE2eTests.cs:51` for #265, whose skip text names #264). Infrastructure added by stage 3a: decrypt-call recording on the existing `MockFieldEncryptor` (field name and `ContextId`, no second fake), a new `InMemoryBlobProvider` (no real KMS or S3 in CI), and a reference from `IntegrationTests.csproj` to `Oproto.FluentDynamoDb.BlobStorage.S3` (without it `[BlobStorage]` entities report `DYNDB103`). Encryption tests set a non-null ambient `EncryptionContextId` and assert that it reaches `DecryptAsync`. New e2e entities in stages 2 and 3a use attribute names that are not DynamoDB reserved words and have no hyphens, because the unaliased default projection is only replaced in stage 4. Natural matrix names are reserved words (`date`, `time`, `list`, `map`, `set`, `decimal`, `boolean`), so matrix attributes carry an `m_` prefix and each PR checks its names against the reserved-word list.

| Stage | Adds | Un-skips |
|---|---|---|
| 1 | none (regeneration diff) | none |
| 2 | `Projection_TypeMatrix_MatchesEntityRead`, `Projection_DateTime_KindAndValueMatchEntity` (#269; fails before the change even on a UTC host, because the old code returns `Kind.Local` and the entity returns `Unspecified`). Plus the compile-only `ApiConsistencyTests` type-matrix projection | none |
| 3a | `Projection_EncryptedString_IsDecrypted`, `Projection_EncryptedInt_IsDecrypted`, `Projection_EncryptedWithoutPartitionKey_IsDecrypted`, `Projection_EncryptedWithoutEncryptor_Throws`, `Projection_Encrypted_AmbientContextIdReachesDecrypt`, `Projection_Blob_LoadedEagerly`, `Projection_Blob_LazyLoad`, `Projection_JsonBlob_Deserialized` | none |
| 4 | `UseProjectionIndex_EncryptedProperty_IsDecrypted` (here and not in 3a: until the typed index class stops sending `category, pk, sk`, the encrypted attribute is never requested), `UseProjectionIndex_ReservedWordProjection`, `KeysOnlyIndex_ReservedWordKey`, `DiscriminatedProjection_ReservedDiscriminator_type`, `Projection_HyphenatedAttribute`, `EntityQueryOnUseProjectionIndex_ReturnsWholeEntities`, `MultiEntityTypedIndex_ReturnsFullIndexItems`. Guards (pass on the base commit): `SingleEntityTypedIndex_ReturnsWholeEntities`, `ManualProjection_OverridesDefault_NoUnusedNames`, `RawRequestProjection_IsKept` | #258 test, #265 test |
| 5 | `UseProjectionIndex_LambdaFilter`, `KeysOnlyIndex_LambdaKeyCondition`, `Projection_LambdaOnBaseTableKeys`, `Projection_LambdaSortKeyRange_OnLsi`, `MultiEntityTable_ProjectionLambda` | #259 test |
| 6 | none | none. The suite runs without skips |

Done check for the whole effort: the e2e suite passes with zero skips, and `dotnet run --project tools/docs-validate -c Release -- all` passes with the 21 projection allowlist entries removed. Each new test that covers a defect or a new API fails on the base commit of its stage (or does not compile) and passes after the stage. Guards are exempt from that proof.

## 11. Stages

One release contains all stages (decision 9). The staged plan expands each row. "Old" is the number in the earlier, wider plan.

| # | Old | Stage | Closes | Depends on | Parallel with |
|---|---|---|---|---|---|
| 1 | 1 | Shared emitters: move the property-level functions to `PropertyMappingEmitter` behind `MappingTarget`, shared `EmitUsings`. No entity output change (regeneration diff ignoring the timestamp header) | none | none | none |
| 2 | 2 | Projection mapper on the shared emitters (sync), options threaded, new `ProjectionModel`, analyzer rules, `PROJ007` (Error) and `PROJ008` (Warning), delete `{X}Metadata`, type-matrix tests | #246, #269 (#268 compiles, loud sync stub) | 1 | none |
| 3a | 3a | Async path: `IReadOnlyEntity.FromDynamoDbAsync`, `IProjectionModel<T> : IReadOnlyEntity`, one shared executor behind the existing Query overloads (ambient `EncryptionContextId` captured), I/O override in the generator, e2e fakes and S3 reference, minimal KeysOnly edit, manual `PublishAot` check | #267, #268 | 2 | 5 |
| 4 | 4 | Names-only projection: `ProjectedAttributeNames` replaces the string, lazy aliasing in `QueryRequestBuilder`, typed index classes pass no projection, the string `DynamoDbIndex` constructors are removed, minimal KeysOnly edit, steering snippet | #265, #258 | 3a | 5 |
| 5 | 5 | Queryable metadata: shared metadata emitter, operations, flags, source indexes, KeysOnly record metadata | #259 (including the KeysOnly record) | 2 | 3a, 4 |
| 6 | 7 | Documentation and steering rewrite, allowlist shrink, changelogs, delete `ProjectionValidationException` | #264 (tracking, when the e2e skips are gone) | 3a, 4, 5 | none |

Stage 2 keeps the old interface members in the generated code (`ProjectionExpression`, `FromDynamoDb(item)`) next to the new options-aware mapper, so the runtime library does not change in stage 2. Stage 3a removes `FromDynamoDb(item)`, and stage 4 removes `ProjectionExpression`. Stages 3b, 3c, 6 (KeysOnly rebuild) and 8 of the earlier plan are cut (section 14). Stage 5 is independent in logic and touches the metadata emitter, `ProjectionExpressionGenerator.GenerateInlineEntityMetadata` and `KeysOnlyProjectionGenerator.GenerateGetEntityMetadataMethod`, so it expects a small textual merge with stages 3a and 4.

## 12. Risks

| Risk | Impact | Mitigation |
|---|---|---|
| **AOT and trimming** | reflection would break Native AOT | no reflection is added. The static virtual default plus generic method was verified only in a JIT console project, so stage 3a does a manual `PublishAot` of a sample and runs the binary before merge. No CI job (decision 8) |
| **Per-field decrypt cost, eager blob loads** | one `DecryptAsync` per field and row, N plus 1 provider calls in list queries | same as entities. Source `LazyLoad` is honored. Documented. Key caching stays in the encryptor |
| **Generated code size and compile time** | more code per projection, and projections are analyzed in `Execute`, not incrementally | production emits the async mapper only for I/O projections (+20% for a 6-property projection when both were emitted). Stage 2 records the `dotnet build` wall time of `IntegrationTests` before and after. A regression above 10% is reported to the maintainer |
| **Breaking changes** | hand-written implementers, `X.ProjectionExpression`, the string `DynamoDbIndex` constructors | accepted by the maintainer, one release. Each removal is listed with its replacement in both changelogs |
| **Behavior change for `Query<Order>()` on a `[UseProjection]` index and for multi-entity typed index classes** | whole entities and whole index items instead of keys only, larger payloads | intended, covered by e2e, documented, `**BREAKING:**` note |
| **Lambdas on encrypted projection properties** | #259 makes `x.Ssn == "..."` compile with the plaintext problem of #251 | same as entities. Flags are propagated so a #251 fix covers both. Release note |
| **Required-attribute rule differs from entities** | surprise for users who relied on the old exception for strings | narrowed to value-type scalars and enums (9.2), documented, generator test |
| **Ambient encryption context** | `ContextId` lost when a terminal replaces `Current` (4.3) | the projection executor captures it first. Unit test with a recording encryptor plus e2e with a non-null id. Entity terminals are outside this effort |
| **GSI projection mismatch, DynamoDB Local versus AWS** | a projection that requests attributes its index does not project may fail in DynamoDB. Aliasing was observed on DynamoDB Local only | not verified here (a compile-time check needs a populated `ProjectedProperties`, which no attribute sets). Placeholders in `ProjectionExpression` are standard DynamoDB behavior. A run against AWS is a release check |
| **Dead surface after the cut** | `WithDefaultProjection` exists on `QueryRequestBuilder` only, and Scan and Get have no projection terminals | `ProjectionAliasing` does not depend on the builder, so adding the other builders later is a copy of the two methods |

## 13. Decisions

"Maintainer approved" means the maintainer chose or changed the option. "Default accepted" means the maintainer accepted the recommended option. A decision marked "cut" was removed from this effort when the maintainer trimmed the scope (section 14).

| # | Decision | Chosen | Decided by | Reason |
|---|---|---|---|---|
| 1 | Interface shape | One async mapper on `IReadOnlyEntity` (static virtual, default wraps the sync mapper). `IProjectionModel<T> : IReadOnlyEntity` | default accepted | no entity class changes, no duplicate terminals |
| 2 | Encrypted and blob properties | Full support through the shared emitters, no stopgap diagnostic | default accepted | a diagnostic would be removed one stage later |
| 3 | `ProjectionExpression` string on the interface | Removed. Names only (`ProjectedAttributeNames`) | default accepted | an eager string breaks the manual-override rule |
| 4 | Index-level projection | Option B. The string `DynamoDbIndex` constructors are removed, the generator passes no projection, the result type decides what is requested, the two-argument constructor stays | maintainer approved | a constructor-level string cannot work with the result-type model, and the manual form is `WithProjection(...)` on the query |
| 5 | Default projection of multi-entity typed index classes | Option A. They send nothing | maintainer approved | `Query<Order>()` returns whole items and `MatchesEntity` on non-key attributes works |
| 6 | Ambient `EncryptionContextId` on entity terminals | Cut. The projection executor captures the id itself. Entity terminals are not changed here | maintainer approved (scope cut) | not needed for the seven issues. Suspected defect, to be tested and filed separately |
| 7 | Required-attribute rule | Narrowed. Throw only for non-nullable value-type scalars and enums, entities' behavior otherwise | default accepted | a missing `int` must not look like `0`, strings and collections default as on entities |
| 8 | AOT coverage in CI | Cut. A manual `PublishAot` check of the stage 3a sample, no CI job | maintainer approved (scope cut) | a workflow change is not part of the projection work |
| 9 | Release packaging | One release containing all stages | maintainer approved | stages 3a, 4 and 6 change the projection surface in steps |
| 10 | Include #270 (entity batch, transaction and PartiQL reads) | Cut. #270 stays a separate issue | maintainer approved (scope cut) | entity read paths are not a projection problem |
| 11 | Additive API (Scan overload, `GetItemAsync<TEntity,TResult>`, public `WithProjection<T>()`) | Cut | maintainer approved (scope cut) | no issue asks for it |
| 12 | Blob laziness for projections | Follows the source property (eager unless `LazyLoad = true`) | default accepted | same behavior as entities |
| 13 | KeysOnly record accessors | `{ get; set; }`. Takes effect when the record is rebuilt on the shared emitters, which is not part of this effort, so the record keeps `init` for now | default accepted | the emitters assign from a static method and `init` cannot be called there (CS8852). The current record mapper uses an object initializer and does not need `set` |
| 14 | `ToListAsync` versus `ToDiscriminatedListAsync` | Keep both. `ToListAsync` is strict, `ToDiscriminatedListAsync` filters (exact value, as today) | default accepted | silent drops where callers expect an exception would be a new surprise |
| 15 | `WithEncryptionContext(...)` builder methods | Cut. The documentation names the ambient id as the mechanism | maintainer approved (scope cut) | outside the seven issues |
| 16 | `ProjectionValidationException` | Option B. Delete the type and its mapping in the documentation stage | maintainer approved | nothing throws it |
| 17 | Manual projection helper | Cut. None | maintainer approved (scope cut) | a method that overlaps `WithProjection(string)` |
| 18 | New diagnostics | `PROJ007` Error, `PROJ008` Warning (3.4 says what each catches) | default accepted | an unmappable projection must fail the build, an ignored attribute only misleads |
| 19 | Test-only single-entity table emitter | Cut. Mirror the constructor change in that copy only if a test compiles its output (7.3), otherwise leave it | maintainer approved (scope cut) | deleting it is a large test migration unrelated to this work |
| 20 | Entity numeric culture bug | Cut. A separate issue. Projections read exactly as entities do | maintainer approved (scope cut) | fixing it would change entity output inside a projection stage |
| 21 | Banned pattern for `ProjectionExpression` in docs | Cut. None | maintainer approved (scope cut) | a pattern would also match the SDK property. The validator's compile step catches stale snippets |

## 14. Not in this effort

Each item was part of the wider earlier plan and was cut by the maintainer. None is needed to close the seven issues.

| Item | Reason | Issue to file later |
|---|---|---|
| Discriminator reuse (earlier stage 3b): `MatchesDiscriminator`, shared discriminator emitters, removal of `DiscriminatorProperty`, `DiscriminatorValue` and `GenerateDiscriminatorValidation` | the existing exact-value behavior keeps working with the new interface. Pattern and compound discriminators on projections still throw on the first non-matching item | "Projection discriminators ignore pattern and compound discriminators" |
| Scan and Get projection terminals (earlier stage 3c, decision 11): `ToListAsync` on Scan builders, `GetItemAsync<TEntity,TResult>`, public `WithProjection<T>()`. Lazy aliasing in the Scan and Get builders follows them | additive API with no reported issue. The Scan and Get builders are unchanged | "Projections on Scan and Get builders" if wanted |
| KeysOnly record rebuilt on the full pipeline (earlier stage 6), `[UseProjection]` semantic resolution, wiring `PROJ005` and `PROJ006`, removal of the `"HasProjection"` sentinel | only the minimal edits of 7.4 are made. A `Guid`, `DateTime` or enum key in a KeysOnly record still does not compile, its `GetPartitionKey` reads the key attribute directly, and `[UseProjection]` is still read as syntax text (a projection in another namespace is a plain compiler error) | "KeysOnly records support only string and numeric keys" and "PROJ005 and PROJ006 are never reported" |
| Entity batch, transaction and PartiQL reads of encrypted or blob entities (earlier stage 8) | **#270**, already filed. The static virtual `FromDynamoDbAsync` added here is what that fix can build on | #270 |
| Entity-terminal ambient `EncryptionContextId` and the `WithEncryptionContext(...)` builder methods (decisions 6 and 15) | the projection executor captures the id itself. The entity terminals (`EntityExecuteAsyncExtensions.cs`) replace `DynamoDbOperationContext.Current` before hydrating and may have the same defect, to be tested first. `EncryptionExtensions.GetOperationContext()` has no caller, so the builder methods do not feed mapping | to file: "Entity terminals may drop the ambient `EncryptionContextId` before decrypting" (suspected, needs a test first) |
| Entity numeric culture bug (decision 20) | a proof of concept saw `ToDynamoDb` write `N:"3,5"` under `de_DE`. Projections read exactly as entities do, so they are no better or worse | to file: "Generated entity numeric serialization uses the current culture" (reported by a proof of concept, verify first) |
| Test-only single-entity table emitter (decision 19) | left as is, see 7.3 | none |
| AOT CI job (decision 8) | manual check only | none |
| Manual projection helper (17), banned pattern for `ProjectionExpression` (21) | none wanted | none |

Other findings, not scheduled and not drafted: `DynamoDbProjectionAttribute.IncludeProperties` and `IndexModel.ProjectedProperties` are never populated, so `ProjectionType.Include` is unreachable from attributes. The entity async mapper throws `ArgumentNullException("blobProvider")` for blob entities when only named providers are configured (`MapperGenerator.cs` about `:2178`, code-read only).

## 15. Issue-to-section map

| Issue | Cause | Sections | Stage | E2E |
|---|---|---|---|---|
| #246 type matrix | scalar switch | 2.1, 3 | 2 | `Projection_TypeMatrix_MatchesEntityRead` |
| #258 `[UseProjection]` index requests keys only | index-level projection string, applied for any `T` | 2.1, 7.1, 7.2 | 4 | un-skip `UseProjectionIndex_FormatStringKeyCondition_PopulatesNonKeyProjectionProperty` |
| #259 lambdas on projection types, KeysOnly record included | metadata without operations and indexes | 2.1, 7.4, 8 | 5 | un-skip `UseProjectionIndex_LambdaKeyCondition_ReturnsMatchingItems`, add `KeysOnlyIndex_LambdaKeyCondition` |
| #265 reserved words | unaliased names | 6 | 4 | un-skip `Query_HandWrittenProjectionWithReservedWords_PopulatesProjectedAttributes` |
| #267 encrypted property returns `null` | no async path | 4, 5 | 3a | `Projection_EncryptedString_IsDecrypted` and others |
| #268 blob and JSON blob do not compile | default branch of the switch, no async | 3.1, 5 | 2 (compiles, loud sync stub), 3a (works) | `Projection_Blob_LoadedEagerly`, `Projection_JsonBlob_Deserialized` |
| #269 `DateTime` shifted | `DateTime.Parse` without options | 2.1, 3 | 2 | `Projection_DateTime_KindAndValueMatchEntity` |
| #264 tracking | all of the above | 1, 11 | closed by stage 6 | suite with zero skips |
