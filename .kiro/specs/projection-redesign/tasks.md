# Staged Plan: Projection Redesign

Status: proposed, scope trimmed and approved by the maintainer. Companion to `design.md` in this directory. Stage names, order and decision numbers follow design.md section 11 (stages) and section 13 (decisions). What was cut is in design.md section 14.
Base: `develop` at `ca43bd8` (PR #275 merged). Library and generator sources are unchanged since `5b65ccd`, and line numbers were re-checked at `ca43bd8`. A number marked "approximate" was not re-checked, so find the code by name.
Tracking issue: #264. Issues in scope: #246, #258, #259, #265, #267, #268, #269. Paths are relative to the repo root. Files marked (new) do not exist yet.

## 1. Overview

Eight pull requests into `develop` in six stages (stage 2 and stage 6 are two PRs each), released together in one release (decision 9). The order puts the no-behavior-change refactor first, then the generator work that closes the type and `DateTime` issues, then the runtime changes, then the documentation. Every PR leaves the build, the unit tests, the e2e suite and the docs validator green. The one stopgap is that between stage 2 and stage 3a a projection with an `[Encrypted]` or `[BlobStorage]` property compiles and throws `NotSupportedException` at runtime (design 5.1). No release happens in that window.

| # | Old | Stage | Closes | Effort | Depends on | Parallel with | Breaking |
|---|---|---|---|---|---|---|---|
| 1 | 1 | Shared emitters: `PropertyMappingEmitter` behind `MappingTarget`, shared `EmitUsings`. No output change | none | M | none | none | no |
| 2 | 2 | Projection mapper on the shared emitters (sync), new `ProjectionModel`, analyzer rules, `PROJ007` Error and `PROJ008` Warning, delete `{X}Metadata`, type-matrix tests. PRs 2a (model, analyzer, diagnostics) and 2b (mapper) | #246, #269 (#268 compiles, loud sync stub) | L (2a M, 2b L) | 1 | none | behavior only |
| 3a | 3a | Async path: `IReadOnlyEntity.FromDynamoDbAsync`, `IProjectionModel<T> : IReadOnlyEntity`, one shared executor behind the Query overloads, I/O override, e2e fakes and S3 reference, minimal KeysOnly edit, manual `PublishAot` check | #267, #268 | L | 2b | 5 | yes (interfaces) |
| 4 | 4 | Names-only projection: `ProjectedAttributeNames`, lazy aliasing in `QueryRequestBuilder`, typed index classes pass no projection, string `DynamoDbIndex` constructors removed, minimal KeysOnly edit, steering snippet | #265, #258 | M | 3a | 5 | yes |
| 5 | 5 | Queryable metadata: shared metadata emitter, operations, flags, source indexes, KeysOnly record metadata | #259 (KeysOnly record included) | M | 2b | 3a, 4 | no |
| 6 | 7 | Documentation and steering rewrite, allowlist shrink, changelogs, delete `ProjectionValidationException`. PRs 6a (projection pages, diagnostics pages) and 6b (other pages, steering, sweep) | #264 | L (6a M, 6b M) | 3a, 4, 5 | none | no |

Effort: S under a day, M a few days, L about a week or more for one developer including review rounds. Total: 2 L (2b, 3a), 5 M. A second developer saves time on stage 5.

## 2. Order, dependencies and parallel work

```
1 -> 2a -> 2b -+-> 3a -> 4 -+
               |            +-> 6a, 6b
               +-> 5 -------+
```

- **1, 2a, 2b is strict.** Stage 2 calls `PropertyMappingEmitter`. 2a is inert on its own and can be reviewed while 2b is written.
- **3a needs 2b** (it edits the generated projection class that 2b writes). **4 needs 3a** (it builds on the executor that 3a writes, so a stage 4 executor written first would call the sync mapper and be rewritten).
- **5 needs only 2b** and runs next to 3a and 4. It touches the metadata emitter, `ProjectionExpressionGenerator.GenerateInlineEntityMetadata` (`:372`) and `KeysOnlyProjectionGenerator.GenerateGetEntityMetadataMethod` (`:311`), so expect a small textual merge with 3a and 4. The e2e counts in section 5 assume the merge order 1, 2a, 2b, 3a, 4, 5, 6.
- **6 needs 3a, 4 and 5**, because the rewritten pages describe the final shape. The reserved-word sweep and the diagnostics pages that no stage touches may start earlier.

## 3. Checklist for every pull request

1. `dotnet build-server shutdown`, then `dotnet build` and `dotnet test` for the solution. CI (PR #275) runs every non-integration unit-test project: all `*Tests.csproj` of the solution except `IntegrationTests`, `Examples.Tests` (needs DynamoDB Local) and `AotTests`. `SourceGenerator.UnitTests` runs in full on Linux only and with `--filter Category=Unit` on Windows and macOS, so a SourceGenerator test that must run on every OS needs `[Trait("Category", "Unit")]`. Other new tests need no trait. The whole `IntegrationTests` project runs against DynamoDB Local in CI (`test.yml`, integration job), so the e2e suite runs there. Locally: `scripts/run-integration-tests.sh`, or `dotnet test Oproto.FluentDynamoDb.IntegrationTests --filter "Feature=ProjectionE2e"` with DynamoDB Local on port 8000.
2. **Generated output diff** (4.1): run `scripts/generated-output-diff.sh` and compare with the base. Only the files the stage names may change. Entity and table mapper files stay identical in every stage.
3. `dotnet run --project tools/docs-validate -c Release -- all` (about 40 seconds) when the stage touches `docs/**`, `README.md`, `.kiro/steering/**`, or the public API or generator output the docs show. Allowlists never grow: a failing snippet is fixed in the same PR. Do not run `--update-allowlist` before stage 6.
4. `CHANGELOG.md` entry under `[Unreleased]` with the issue numbers. Breaking entries use the `**BREAKING:**` prefix under Changed or Removed.
5. `docs/DOCUMENTATION_CHANGELOG.md` entry when the stage removes, renames or corrects a documented method, type or behavior (concepts per stage, numbered as in design 10.5).
6. `ApiConsistencyTests` mirror every pattern shown in `.kiro/steering/fluentdynamodb.md` that the stage changes.
7. `.ConfigureAwait(false)` on every `await` in library code (`Oproto.FluentDynamoDb/`). Not in tests, examples or the generator.
8. A hand-written entity or projection in a test file that fails to compile after an interface change is migrated in the same PR.
9. New diagnostics are registered in `Oproto.FluentDynamoDb.SourceGenerator/AnalyzerReleases.Unshipped.md` (RS2008 fails the build otherwise).
10. **Before and after proof, defects only.** Every new test that covers a defect or a new API fails on the base commit of its PR (or does not compile) and passes after it. The PR description shows both runs. **Guards** (tests that pin existing behavior, marked in section 5) pass on both commits and are exempt. A guard that protects new code also has a unit test with a mutation check (4.4).
11. The PR description lists the decisions the stage applies (section 8).

## 4. Stages

### 4.1 Stage 1: shared emitters (no output change)

**Goal.** The property-level emit functions become reusable without an `EntityModel`. Nothing the generator produces changes.

**Scope** (design 3.2).
- (new) `Generators/PropertyMappingEmitter.cs` and `Generators/MappingTarget.cs` in `Oproto.FluentDynamoDb.SourceGenerator`: `MappingTarget(TypeName, HasGeospatialPackage, Properties, Indexes)` with computed `PartitionKeyProperty` and `SortKeyProperty` and `From(EntityModel)`. `PropertyMappingEmitter` holds the moved functions with `MappingTarget target` in place of `EntityModel entity`: `EmitRead`, `EmitReadAsync`, `RequiresAsync`, `EmitExtractedKeys`, `EmitPropertyMetadata`, `EmitIndexMetadata` and every helper in the design 3.2 list. `From(ProjectionModel)` and `ReadAttributeNames` arrive in 2b, `MetadataMode` in stage 5.
- `Generators/KeysOnlyProjectionGenerator.cs`: `GetKeyAttributeNames` (`:508`) and `CollectKeyProperties` (`:87`) gain `MappingTarget` overloads. The `EntityModel` overloads become one-line wrappers. This is the only change to that file in stage 1.
- `Generators/MapperGenerator.cs`: remove the moved functions, build `MappingTarget.From(entity)` once in `GenerateEntityImplementation` and pass it down. Extract the 18 `using` lines (`:53-77`) into a shared `EmitUsings(sb, hasGeospatial)`. **Stay in `MapperGenerator`**: `GenerateEntityImplementation`, `ComputeFormatString` (`EntityAnalyzer` uses it), `EscapeString` (`KeysGenerator` uses it), `GetToAttributeValueExpression` (`TableGenerator` uses it), every write-side function, and the discriminator emitters, including `GenerateComplexPatternCheck` and `GenerateComplexExclusionCheck`. Those two are private and eight test files reflect on them (14 `typeof(MapperGenerator).GetMethod(...)` calls at `ca43bd8`: 13 in seven files of `SourceGenerator.UnitTests`, one in `UnitTests/SourceGenerator/ComplexPatternExclusionFixTests.cs`). Leaving them in place is the smaller change, so **no test file is edited in stage 1**. Before the move run `grep -rn "GetMethod(" Oproto.FluentDynamoDb.SourceGenerator.UnitTests Oproto.FluentDynamoDb.UnitTests` and `grep -rn "typeof(MapperGenerator)"` and confirm every reflected name still resolves. The only other direct test calls into `MapperGenerator` (`GenerateEntityImplementation`, `ComputeFormatString`, `ConvertWildcardPatternToRegex`, `MatchesWildcardPattern`, `InferDelimiterFromPattern`, `GenerateStreamConversion`, `EscapeString`) are not moved either.
- (new) `scripts/generated-output-diff.sh` and a paragraph in `scripts/README.md`. Usage: `scripts/generated-output-diff.sh <output-dir>`. For each project in a fixed list it runs `dotnet build-server shutdown`, then `dotnet build <project> -c Release --no-incremental -p:EmitCompilerGeneratedFiles=true -p:CompilerGeneratedFilesOutputPath=<output-dir>/<project-name>` (explicit properties, because some csproj files set their own output path). Projects (the entity sample set: encrypted, blob, JSON blob, geospatial, computed-key, related-entity, discriminated, multi-entity, formatted, dynamic fields, every existing projection and typed index): `Oproto.FluentDynamoDb.IntegrationTests`, `Oproto.FluentDynamoDb.ApiConsistencyTests`, and `examples/DynamicFieldsDemo`, `InvoiceManager`, `EncryptionDemo`, `OperationSamples`, `S3BlobDemo`, `TodoList`, `StoreLocator`, `JsonBlobDemo`. Comparison: `scripts/generated-output-diff.sh --compare <base-dir> <after-dir>`, which normalizes two generation-time lines and nothing else: the `// Generated: ...` file header (`FileHeaderGenerator.cs:26` writes `UtcNow`) and the `/// <para>Generated on: ...</para>` line that `FieldsGenerator.cs:28` writes into Fields classes. `diff -r -I '^// Generated: '` alone fails on a rerun of the unchanged base because of the second line. Proof that the control works: run the script twice on the unchanged base into two directories and show an empty diff in the PR description. Build the base in a throwaway detached worktree into `/tmp/gen-base`, the branch into `/tmp/gen-after`, require an empty diff, record the command and file count, then delete the worktree and `/tmp` directories.

**Not in scope.** Any projection change. Any fix inside the moved functions, including culture-sensitive parses (design 14): a behavior fix defeats the identical-output check.

**Expected generated-output diff.** None, for the whole sample set.

**Tests.** The regeneration diff is the acceptance check. The existing `SourceGenerator.UnitTests` suite passes unchanged (a second guard). No new e2e tests, the 13 existing `Feature=ProjectionE2e` tests keep their results (10 pass, 3 skipped).

**Docs and changelog.** None for users. Optional `CHANGELOG.md` line under Changed ("internal refactor, no output change").

**Risks.** A signature change in about 30 methods can hide a behavior change when a call site passes a different `EntityModel` than before. The diff sees only entities in the sample set. Before the move, check each emitter branch against the sample set (`Format` on `DateOnly` and `TimeOnly`, `DateTime` with `DateTimeKind`, `List<[DynamoDbMap]>`, TTL, geospatial with and without coordinate storage, `[Extracted]`, GSI with computed key prefix, KeysOnly index). A branch with no sample entry gets an entity in `IntegrationTests/TestEntities` in this PR.

**Rollback.** Revert the PR. **Effort.** M. Two commits: one that only moves code (`git diff --color-moved` readable), one that changes the parameter type.

### 4.2 Stage 2: projection mapper on the shared emitters (sync)

**Goal.** A projection reads attributes with the entity's emitted code. Closes #246 and #269. For #268, `[BlobStorage]` projections stop failing with CS0029 and fail loudly at runtime until stage 3a.

**Scope** (design 3.3 to 3.7, 5.1, 9.2). **2a** model, analyzer and diagnostics with no change to emitted mapper code. **2b** the mapper rewrite.

2a:
- `Models/ProjectionModel.cs`: add `SourceEntity`, `SourceHasGeospatialPackage`, `MappedProperties`, `StoredProperties`, `ExtractedProperties`, `RequiresAsync`, `ProjectedAttributeNames`, `ReferencedNamespaces`. Delete the never-assigned `GsiDiscriminator` (`:56`). Keep `ProjectionExpression` (string) and `InheritedMetadata` for now. `Models/ProjectionPropertyModel.cs`: `SourceProperty` required, add `ToMappingProperty()` (type text and nullability as in `EntityAnalyzer.AnalyzeProperty`, never `FullyQualifiedFormat`).
- `Analysis/ProjectionModelAnalyzer.cs`: symbol-based property discovery (replaces `classDecl.Members.OfType<PropertyDeclarationSyntax>()`, `:157`), `ToDisplayString()` type strings, `ReferencedNamespaces` from the symbols, rules P0 to P6, record projections reported (today skipped silently in `DynamoDbSourceGenerator.Execute`).
- `Diagnostics/DiagnosticDescriptors.cs`: `PROJ007` (Error) and `PROJ008` (Warning) next to `PROJ006`, registered in `AnalyzerReleases.Unshipped.md`. (new) `docs/diagnostics/PROJ/PROJ007.md` and `PROJ008.md` and the `docs/diagnostics/README.md` table, because the descriptors link to them. Write the snippets valid or `skip` (deliberately wrong examples).

2b:
- `PropertyMappingEmitter.ReadAttributeNames` (attribute name, plus latitude and longitude names for coordinate-storage `GeoLocation`) and `MappingTarget.From(ProjectionModel)`.
- `Generators/ProjectionExpressionGenerator.cs`: the file uses `FileHeaderGenerator`, `EmitUsings` and the extra namespaces. `GenerateFromDynamoDbMethod` (`:160`) emits the options-aware `FromDynamoDb<TSelf>(item, options)` and the public non-generic convenience, loops `StoredProperties` calling `EmitRead`, then `EmitExtractedKeys`, with the narrowed required-attribute guard of design 9.2 (decision 7). Discriminated projections keep the `GenerateDiscriminatorValidation` text (`:250`). The async override is **not** emitted yet: an I/O projection's sync mapper is the `NotSupportedException` stub. Delete `GenerateProjectionMetadata` (`:61`), `GenerateProjectionPropertyMapping` (`:506`), `GenerateAttributeValueConversion` (`:556-596`), `GetBaseType`, `GetTypeForConversion`. `GenerateProjectionExpression` (`:22`) now joins `ProjectedAttributeNames` (the discriminator attribute included, `GsiDiscriminator` gone), still unaliased until stage 4. `DynamoDbSourceGenerator.cs` (`:410-417`): stop adding `{Projection}Metadata.g.cs`.
- **Runtime unchanged.** The generated class still implements `ProjectionExpression` and `IProjectionModel<T>.FromDynamoDb(item)` (an explicit implementation forwarding to the options-aware method, the shape `KeysOnlyProjectionGenerator.cs:261-264` uses). `GenerateInlineEntityMetadata` (`:372`) and `GetPartitionKey` emission are untouched (stage 5).

**Expected generated-output diff.** Projection files change, `{X}Metadata.g.cs` disappear. No entity, table or KeysOnly file changes.

**Tests.**
- `SourceGenerator.UnitTests`: (new) `Generators/ProjectionSharedEmitterTests.cs`: compile the generated source in memory (`TestHelpers/DynamicCompilationHelper.cs`) for the differential type matrix (design 3.7) and compare the projection mapper with the entity mapper on one item. A compile test for `[BlobStorage] BlobData<byte[]>`, `[JsonBlob]` and `[Encrypted]` source properties (the sync call throws `NotSupportedException`; replaced in stage 3a). The in-memory compile of a `[BlobStorage]` source needs `CreateMockAssembly("Oproto.FluentDynamoDb.BlobStorage.S3")` (see `ComplexTypeGenerationTests.cs`), otherwise `DYNDB103` aborts generation. Analyzer tests for P0 to P6: property in another partial declaration, inherited property (public setter works, `private set` gives `PROJ007`), projection in another namespace **with a nested map type in a third**, `init` and get-only (`PROJ007`), related entity property (`PROJ007`), `[Extracted]` with and without its source, a record projection (`PROJ007`), `[Encrypted]` and a conflicting `[DynamoDbAttribute]` on a projection property (`PROJ008`), `int?` against `int` (P2). Invariant I1 (names equal the keys the mapper reads, including a coordinate-storage `GeoLocation`). The required-attribute rule: a non-nullable `int` absent from the item throws `RequiredAttributeMissing`, a non-nullable `List<string> Tags = new()` and `string Name = string.Empty` default without an exception, and `[Extracted]`, constant-key and TTL properties are not checked. Updated: `ProjectionInterfaceImplementationPropertyTests.cs`, `ProjectionExpressionGeneratorDiscriminatorTests.cs` (metadata-class assertions only), `Analysis/ProjectionErrorHandlingPropertyTests.cs` (`PROJ001` to `PROJ008`), `Analysis/ProjectionTypePropertyTests.cs`. #245 guard: `GeneratedCodeWithoutAmbientUsingsCompilationTests.cs` and `ConsumerCompilationTests/GeneratedCodeWithoutUsingsTests.cs` gain a projection with encrypted, blob and map properties.
- `ApiConsistencyTests`: the compile-only type-matrix projection that #246 asks for (`Entities/ProjectionTable.cs`, `Projections/ProjectionInterfaceApiSurface.cs`).
- e2e: `Projection_TypeMatrix_MatchesEntityRead` and `Projection_DateTime_KindAndValueMatchEntity`. New entities live in their own table class (new `TestEntities/ProjectionE2eTypeEntities.cs`), with a small generalization of `Infrastructure/ProjectionE2eTestBase.cs` so a second table can be created from its generated `CreateTableAsync`. The existing entity and its three seed items stay untouched. **Attribute-name rule**: new e2e entities use names that are not DynamoDB reserved words and have no hyphens until stage 4 (the unaliased default projection is replaced there). Natural matrix names are reserved words, so each matrix attribute carries an `m_` prefix, and the PR description confirms each name against the reserved-word list. The DateTime test asserts `Kind` and value and fails on the base even on a UTC host (the old code returns `Kind.Local`). As a manual pre-merge check run it with `TZ=UTC` and `TZ=America/Los_Angeles`.

**Docs and changelog.** Documentation changelog concept 3. `CHANGELOG.md` Fixed (#246, #269), Changed (#268 now fails loudly, required-attribute rule narrowed, record projections reported). The two projection pages stay. A new `PROJ007` or `PROJ008` on a validator-compiled snippet is fixed in this PR, never allowlisted.

**Risks.** Behavior change for existing projections (`DateTime` no longer shifts, strings and collections default instead of throwing), called out in the CHANGELOG. `PROJ007` turns projections that compiled before into errors. Analysis is not incremental and gets heavier: record the `dotnet build` wall time of `IntegrationTests` before and after (one run each after `dotnet build-server shutdown`), a regression above 10% is reported to the maintainer. Culture-dependent numeric parsing is inherited by design.

**Rollback.** Revert 2b. 2a is inert alone. After 3a lands, stage 2 cannot be reverted alone. **Effort.** L (2a M, 2b L).

### 4.3 Stage 3a: async path

**Goal.** Projections with `[Encrypted]`, `[BlobStorage]` and `[JsonBlob]` properties map through `FromDynamoDbAsync` with `FluentDynamoDbOptions`. Closes #267 and #268. Five commits that can be read one at a time: (1) the ambient-context unit test for the projection terminals, (2) interfaces, executor and migration of hand-written test implementers, (3) generator I/O override and the minimal KeysOnly edit, (4) e2e infrastructure and tests, (5) the AOT check.

**Scope** (design 4, 5).
- `Oproto.FluentDynamoDb/Entities/IReadOnlyEntity.cs`: add `static virtual Task<TSelf> FromDynamoDbAsync<TSelf>(item, options, cancellationToken)` with the default over the sync mapper. `IDynamoDbEntity.cs` unchanged. `Entities/IProjectionModel.cs`: `IProjectionModel<TSelf> : IReadOnlyEntity` and **remove** `FromDynamoDb(item)`. `ProjectionExpression` stays until stage 4. `IDiscriminatedProjection.cs` is unchanged.
- `Requests/Extensions/ProjectionExtensions.cs`: one private executor shared by `ToListAsync<T>` (`:34`), `ToListAsync<TEntity,TResult>` (`:103`) and `ToDiscriminatedListAsync` (`:137`), as in design 4.3. Step 1 keeps `ApplyProjectionIfNeeded` (`:165`) with the `ProjectionExpression` string until stage 4. It calls `builder.ToDynamoDbResponseAsync(ct)`, **captures `DynamoDbOperationContext.EncryptionContextId` before replacing `Current` and copies it into the new `OperationContextData`**, fills `builder.Response` and the context on every overload (`ToListAsync<TEntity,TResult>` does not today), and maps sequentially with `await TResult.FromDynamoDbAsync<TResult>(item, options, ct).ConfigureAwait(false)`. `ToDiscriminatedListAsync` keeps the exact-value filter of `HydrateDiscriminatedResults` (`:222`), made async. The `catch` filter `ex is not ProjectionValidationException` (`:120`, `:154`) is dropped, nothing throws that type. The constraint of `ToListAsync<T>` becomes `IProjectionModel<T>` plus `IReadOnlyEntity`.
- **Entity terminals are not touched.** `EntityExecuteAsyncExtensions.cs` replaces `DynamoDbOperationContext.Current` the same way and may have the same defect. That is tested and filed separately (design 14).
- `Generators/ProjectionExpressionGenerator.cs`: emit the async override for `RequiresAsync` projections (`EmitReadAsync`, `options ??= new FluentDynamoDbOptions()`, no `blobProvider` null guard) and stop emitting the removed explicit `FromDynamoDb(item)` member. Blob laziness follows the source property (decision 12). Discriminated projections keep the stage 2 validation text.
- `Generators/KeysOnlyProjectionGenerator.cs`: a **minimal** edit. Delete the explicit `static X IProjectionModel<X>.FromDynamoDb(item) => FromDynamoDb(item, null);` (`:261-264`), which fails with CS0539 once the interface member is gone. The record has no I/O properties and inherits the default `FromDynamoDbAsync`.
- Hand-written test implementers: `UnitTests/Storage/BackwardCompatibilityPropertyTests.cs` (`LegacyProjectionModel`, `DualInterfaceProjection`), `UnitTests/Requests/Extensions/ProjectionQueryPropertyTests.cs` (`TestProjection`), `ConsumerCompilationTests/Samples.cs` and `GeneratedCodeWithoutUsingsTests.cs` (`T.FromDynamoDb`).
- AOT (decision 8): `Oproto.FluentDynamoDb.AotTests` sets `PublishAot=true` but references only the library and `AWSSDK.DynamoDBv2`, and no workflow runs it. Add the analyzer reference (`OutputItemType="Analyzer" ReferenceOutputAssembly="false"`, as `IntegrationTests.csproj` does), the S3 reference (without it `[BlobStorage]` reports `DYNDB103`) and the KMS reference (without it `SEC001` is a warning), a source entity with one encrypted and one blob property, a projection of it, and code that maps one item through `FromDynamoDbAsync` with fakes. Run `dotnet publish -c Release -r <rid>` and execute the binary before merge. Put the result in the PR description. There is no CI job.

**Expected generated-output diff.** Projection files with I/O properties gain the async override, every projection file loses the explicit `FromDynamoDb(item)` member, KeysOnly records lose the explicit implementation. No entity or table file changes. The `IntegrationTests` project gains the S3 reference, which can change `DYNDB103` results for its own entities, so build the base of the diff script with the reference already added (a preparatory commit if needed).

**Tests.**
- `UnitTests`: (new) `Requests/Extensions/ProjectionAsyncExecutionTests.cs`: one `FromDynamoDbAsync` call per item in response order, `OperationCanceledException` not wrapped, other failures become `DynamoDbMappingException` with the original as inner, `builder.Response` and `DynamoDbOperationContext` filled on every overload, `ToDiscriminatedListAsync` skips non-matching items (exact value), and **the ambient `EncryptionContextId` set before the terminal reaches a recording `IFieldEncryptor` as `FieldEncryptionContext.ContextId`** (this confirms or refutes the code read of design 4.3 and gates the merge). Update `ProjectionQueryPropertyTests.cs` and `Storage/BackwardCompatibility*Tests.cs`.
- `SourceGenerator.UnitTests`: the generated async override for encrypted, blob and JSON-blob properties (decrypt field name equals the property name, no `EntityId`), the sync stub text, mixed projections, a plain projection has no override. Replaces the stage 2 compile test for I/O projections. Update `ProjectionInterfaceImplementationPropertyTests.cs` and `KeysOnlyProjectionPropertyTests.cs`. `ApiConsistencyTests`: `Projections/ProjectionInterfaceApiSurface.cs`.
- e2e (section 5). `IntegrationTests.csproj` references `Oproto.FluentDynamoDb.BlobStorage.S3` (it references only Geospatial and the two JSON packages today). No AWS call is made. Extend `Infrastructure/MockFieldEncryptor.cs` (`internal`, binds ciphertext to field name and `ContextId` like KMS, has `EncryptCalls` only) with an additive `DecryptCalls` list. Add `Infrastructure/InMemoryBlobProvider.cs` (new, implements `IBlobStorageProvider`). Encryption tests **set a non-null ambient `EncryptionContextId`** and assert that it reaches `DecryptAsync`. New entities use non-reserved attribute names (the `m_` rule of 4.2).

**Docs and changelog.** `CHANGELOG.md` Added (async mapper, #267, #268) and `**BREAKING:**` (interface). Documentation changelog concept 4 (the page is written in stage 6). Snippets the validator flags on `.kiro/steering/fluentdynamodb.md` are fixed in this PR, because steering hits cannot be allowlisted.

**Risks.** The static virtual default plus generic method is verified only in a JIT console project, so the manual publish is the control. Sequential decrypt is documented in stage 6. Sync callers of `T.FromDynamoDb<T>` on an I/O projection now get `NotSupportedException`, as entities do.

**Rollback.** Revert the PR. Stage 4 is written on top of it. If the AOT publish fails and cannot be fixed in the PR, hold the merge. **Effort.** L.

### 4.4 Stage 4: names-only projection and aliasing

**Goal.** Generated projections request aliased attribute names, the default projection is applied lazily, and typed index classes stop sending a projection. Closes #265 and #258.

**Scope** (design 6, 7).
- `Entities/IProjectionModel.cs`: replace `ProjectionExpression` by `static abstract IReadOnlyList<string> ProjectedAttributeNames`. (new) `Requests/ProjectionAliasing.cs` (`internal static class`).
- `Requests/QueryRequestBuilder.cs` (`WithRequest` `:206`, `WithProjection` `:302`, `ToQueryRequest` `:398`): `_defaultProjectionNames`, `_manualProjection`, `_defaultApplied`, `_resolvedAliases`, internal `WithDefaultProjection` (last terminal wins), `UndoDefaultProjection()`, `ApplyDefaultProjection()`. **`WithRequest` sets `_manualProjection = !string.IsNullOrEmpty(request.ProjectionExpression)` and clears `_resolvedAliases`**, so a raw SDK request's projection is kept. `Select` is set only when a default is applied. Scan and Get builders are not changed.
- `Requests/Extensions/ProjectionExtensions.cs`: step 1 of the executor calls `builder.WithDefaultProjection(TResult.ProjectedAttributeNames)`. `ApplyProjectionIfNeeded` (the old string path) is deleted.
- `Storage/DynamoDbIndex.cs`: **remove** `DynamoDbIndex(table, name, string projectionExpression)` (`:69`), the `_projectionExpression` field, the `WithProjection(_projectionExpression)` call in `Query<TEntity>()` (`:103-106`), and the optional `string? projectionExpression = null` parameter of `DynamoDbIndex<TDefault>` (`:237-242`). The two-argument constructors stay. Update the XML documentation examples (`:15`, `:29`, `:56-69`, `:192`, `:222-233`). Migrate the string-form usages: `UnitTests/Storage/BackwardCompatibilityTests.cs` (7), `DynamoDbIndexGenericTests.cs` (3), `DynamoDbIndexTests.cs` (2) and `IntegrationTests/RealWorld/MethodBasedApiIntegrationTests.cs:739` (delete the cases that only test the string, keep the others on the two-argument form).
- `Generators/ProjectionExpressionGenerator.cs`: emit `ProjectedAttributeNames` (`static IReadOnlyList<string>`), stop emitting `ProjectionExpression`, delete `GenerateProjectionExpression` (`:22`) and the assignment at `DynamoDbSourceGenerator.cs:410`.
- `Generators/KeysOnlyProjectionGenerator.cs`: a **minimal** edit. Replace the `ProjectionExpression =>` line (`:57-62`) by a `ProjectedAttributeNames` property built from the same `keyProperties`. Every KeysOnly index must keep compiling.
- `Generators/TableGenerator.cs`: `GenerateTypedIndexClassFromAggregated` (`:4417`) passes no projection for **every** case: remove the `BuildProjectionExpression` use (`:4436-4441`), the constructor emission (`:4519-4521`) and `BuildProjectionExpression` (`:4923`). Two intended behavior changes follow (design 7.1): `Query<Order>()` on a `[UseProjection]` index returns whole entities, and the typed class of a multi-entity table (today keys only, `GetSingleEntityDefaultProjectionType` returns null for `entities.Count != 1`, `:4364-4372`) returns whole index items (decision 5). Check which unit tests **compile** the output of the test-only copy (`GenerateTypedIndexClass`, `:4645`, three-argument constructors at `:4727` and `:4731`). If any does, remove the third argument there too, otherwise leave the copy and say so in the PR (decision 19). `[UseProjection]` stays syntax-detected (`DetectUseProjectionAttribute`).
- Documented snippets that use removed members and cannot be allowlisted: `.kiro/steering/fluentdynamodb.md:822` becomes `new DynamoDbIndex<OrderSummary>(this, "status-index")` (with its `ApiConsistencyTests` mirror and the comment at `:160`), `docs/advanced-topics/GlobalSecondaryIndexes.md` (sketch of generated output near `:487`) and `docs/diagnostics/FDDB/FDDB070.md` if the validator reports them, and the hand-written three-argument index snippets on the two projection pages (about 16) that compile today and break here: drop the third argument or move the projection to `.WithProjection(...)` on the query. A snippet that is allowlisted as failing stays unedited. The rest of the rewrite is stage 6.

**Expected generated-output diff.** Projection files (`ProjectedAttributeNames` replaces `ProjectionExpression`), table files (typed index constructors lose the projection argument in `[UseProjection]`, KeysOnly and multi-entity classes), KeysOnly records. No entity file changes.

**Tests.**
- `UnitTests`: (new) `Requests/ProjectionAliasingTests.cs`, request-capture tests for the design 6.2 invariants: idempotent `ToQueryRequest()`, manual `WithProjection` after any number of builds removes every `#proj` key and leaves no empty map, **a raw SDK request with its own projection and names goes out unchanged after a default projection was requested**, a builder from a raw request keeps its own names, reuse for two result types and for an entity terminal, names with `.`, `-` or a reserved word only in `ExpressionAttributeNames`, a placeholder collision with `#attr{n}` or a user alias skips the number. **Mutation check for the guards:** the PR description shows the manual-override and raw-request tests failing with the `_manualProjection` condition inverted. Update `QueryRequestBuilderTests.cs`, `Storage/DynamoDbIndexTests.cs`, `DynamoDbIndexGenericTests.cs`, `KeysOnlyProjectionQueryTests.cs`.
- `SourceGenerator.UnitTests`: update `IndexProjectionQueryMethodsPropertyTests.cs`, `SingleEntityIndexProjectionPropertyTests.cs`, `MultiEntityIndexProjectionPropertyTests.cs` (also asserts the multi-entity keys-only argument), `IndexClassStructurePropertyTests.cs`, `Integration/UseProjectionIndexCompilationTests.cs`, `KeysOnlyProjectionQueryCompilationTests.cs`, `SingleEntityTypedIndexCompilationTests.cs`, `GeneratedCodeWithoutAmbientUsingsCompilationTests.cs`, `KeysOnlyProjectionPropertyTests.cs`, and the files among the about 30 that call `GenerateTableClass(...)` and assert the constructor argument (search for `ProjectionExpression` and `base(table, "`). Do not edit files that only call the overload.
- Verify, no change expected: `IntegrationTests/RealWorld/ProjectionQueryIntegrationTests.cs`, `TestEntities/InventoryProjection.cs`, `OrderProjection.cs`, `UserProjection.cs`. `ApiConsistencyTests`: `Indexes/IndexProjectionApiSurface.cs`, `SingleEntityTypedIndexApiSurface.cs`, `KeysOnlyIndexApiSurface.cs`, `Entities/ProjectionTable.cs`.
- e2e (section 5): un-skip the #258 and #265 tests and add the stage 4 tests. Entity additions: an encrypted property on the `[UseProjection]` source (or a second entity), a KeysOnly GSI on the reserved-word attribute `status` of `ProjectionE2eItem` (`[GsiPartitionKey("...", ProjectionType = ProjectionType.KeysOnly)]` on the existing `Status`), a small discriminated entity whose discriminator attribute is `type`, and a multi-entity table class (also used by stage 5). Seed items stay unchanged. `Get_ManualProjectionWithoutAliases_IsRejectedByDynamoDb` (`ProjectionReservedWordE2eTests.cs`) stays green: a manual projection is verbatim. Run the reserved-word tests against AWS once before release.

**Docs and changelog.** `CHANGELOG.md`: Fixed (#265, #258), Removed (`ProjectionExpression`, the string constructors), `**BREAKING:**` naming both typed-index behavior changes. Documentation changelog concepts 1, 2 and 5. Fix only what the validator flags.

**Risks.** `Query<Order>()` on a `[UseProjection]` index and on a multi-entity typed index returns more data (intended, e2e `EntityQueryOnUseProjectionIndex_ReturnsWholeEntities` and `MultiEntityTypedIndex_ReturnsFullIndexItems`). `MatchesEntity` on a non-key discriminator starts working. `ToQueryRequest()` is called several times, so undo-then-apply is the control and the first unit test group. Source-compat break for `X.ProjectionExpression` and the string constructors.

**Rollback.** Revert the PR. **Effort.** M.

### 4.5 Stage 5: queryable metadata

**Goal.** Lambda key conditions and filters work on projection types, the KeysOnly record included. Closes #259.

**Scope** (design 7.4, 8).
- (new in `PropertyMappingEmitter.cs`) `MetadataMode { Entity, Projection }`. `Projection` omits `ComputedField`, `ExtractedField` and `ComputedFieldTargets` and skips `[Extracted]` properties in attribute lists.
- `Generators/ProjectionExpressionGenerator.cs`: replace `GenerateInlineEntityMetadata` (`:372`) by `EmitPropertyMetadata` for every mapped property and `EmitIndexMetadata` for every index of the source entity, plus `TtlAttributeName`, `EntityDiscriminator` and key attribute types from the source. **`GetPartitionKey` always delegates to `{SourceEntity}.GetPartitionKey(item)`**: the `InheritedMetadata` branch in `GenerateReadOnlyEntityMethods` (`:296`) goes away.
- `Generators/KeysOnlyProjectionGenerator.cs`: `GenerateGetEntityMetadataMethod` (`:311`) calls `EmitPropertyMetadata` (mode `Projection`) for the key properties (found by name in `entity.Properties`) and `EmitIndexMetadata` for the owning index. A local change. The record keeps its own mapper and `GetPartitionKey`.
- Delete `Models/ProjectionMetadata.cs`, `Analysis/MetadataInheritanceStrategy.cs`, `ProjectionModel.InheritedMetadata` and its use at `ProjectionModelAnalyzer.cs:110`. `FDDB061` is reported by the analyzer's own source checks (P0), keep the descriptor and its trigger conditions.
- No runtime change. `ExpressionTranslator` stays unchanged: a translator change would signal wrong metadata.

**Expected generated-output diff.** Projection files (`GetEntityMetadata`, `GetPartitionKey`) and KeysOnly records (`GetEntityMetadata`).

**Tests.** `SourceGenerator.UnitTests`: `GetEntityMetadata()` assertions: `SupportedOperations` per key flag, `IsPartitionKey` and `IsSortKey` from the source, `Indexes` for GSI and LSI, `IsEncrypted` and `IsSensitive`, `DateTimeKind` and `Format`, prefixed and computed key properties, `GetPartitionKey` delegation, and the KeysOnly record (properties are its keys, `Indexes` holds the owning index). Port or delete `Analysis/MetadataInheritancePropertyTests.cs`. Update `KeysOnlyProjectionPropertyTests.cs`. `UnitTests/Expressions`: (new) `ExpressionTranslatorProjectionMetadataTests.cs` builds a `KeyConditionExpression` for a lambda on a generated projection, with and without `IndexName`, and a `StartsWith` filter. e2e: un-skip the #259 test and add the stage 5 tests. If stage 5 merges before stage 4, it adds the multi-entity table class and its own KeysOnly index on a non-reserved attribute (`title`), because a reserved-word key fails until stage 4. Whichever merges second rebases.

**Docs and changelog.** `CHANGELOG.md` Fixed (#259). Release note: `x.Ssn == "..."` on an encrypted projection property now compiles and sends plaintext like an entity (#251).

**Risks.** Metadata size grows per projection. All source indexes are emitted even when the projection lacks their key properties (harmless). The GSI-overloading limitation is inherited. `GetPartitionKey` changes from reading the attribute to calling the source entity (same value for plain keys, correct for computed keys).

**Rollback.** Revert the PR. **Effort.** M.

### 4.6 Stage 6 (old stage 7): documentation and steering

**Goal.** The documentation describes the final design, the 21 projection allowlist entries are gone, #264 closes when the e2e suite has no skips. **6a** the two projection pages and the diagnostics pages, **6b** the other pages, the steering files and the reserved-word sweep.

**Scope** (design 10.4, 10.5).
- Rewrite `docs/core-features/ProjectionModels.md` and `docs/examples/ProjectionModelsExamples.md`. Lambda style first, then format string, then manual. Content: mapping rules P1 to P5, the async path and options, encryption and blob semantics (design 5.2, the ambient `EncryptionContextId` requirement, that `WithEncryptionContext` builders do not feed mapping, the sequential-decrypt cost), aliasing and the precedence list (design 6.3), `[UseProjection]` and KeysOnly, lambda queries on projections, discriminated projections (exact-value only), the narrowed required-attribute rule, and how to write a manual projection now that the string constructors are gone. Remove the wrong content listed in design 10.4.
- Update the pages listed in design 10.4, `.kiro/steering/fluentdynamodb.md` and `entity-patterns.md` (the steering file stays aligned with `ApiConsistencyTests`; its line count is already above 500 and that check is not applied here). Add the one-line "superseded by projection-redesign" note to `.kiro/specs/projection-models/design.md`.
- Reserved-word sweep (design 10.4): change unaliased manual `WithProjection("name, email")` examples to aliased ones (`#n` with `WithAttribute`). Needs no code and may ship earlier.
- `ProjectionValidationException` (decision 16): delete `Mapping/ProjectionValidationException.cs`, the switch arm in `FluentResults/DynamoDbErrors.cs:57`, the two cases in `FluentResults.UnitTests/DynamoDbErrorsPropertyTests.cs` (`:111`, `:161`) and the documentation claims (`ProjectionModels.md:244`). The public `ProjectionValidationError` class stays and is named in the PR for the maintainer. `**BREAKING:**` entry and documentation changelog concept 6.
- `tools/docs-validate/Fixtures/projection-models/Entities.cs`: domain entities with an encrypted and a blob property for the new sections.
- Regenerate the allowlists with `dotnet run --project tools/docs-validate -c Release -- snippets --update-allowlist` (and `banned`) and review the diff: only the 21 projection entries (14 in `snippets.json`, 7 in `banned.json`) disappear and nothing is added. If another entry changes, find out why before committing.
- Changelogs: `docs/DOCUMENTATION_CHANGELOG.md` entries 1 to 6 of design 10.5, grouped by concept, dated, with affected pages (entries written in earlier stages are not repeated).

**Tests.** The full docs validator run, `dotnet test` for `ApiConsistencyTests` and `FluentResults.UnitTests`, and the e2e suite with zero skips.

**Risks.** Large review. The validator compiles every snippet against the real generator, which is why the pages are rewritten once, at the end. Keep each page's allowlist removal in the same commit as its rewrite. **Rollback.** Revert the PR, the allowlists return with it. **Effort.** L (6a M, 6b M).

## 5. Acceptance suite by stage

Suite: `Oproto.FluentDynamoDb.IntegrationTests`, `[Trait("Feature", "ProjectionE2e")]` (merged in PR #266): `ProjectionBaselineE2eTests` (6 tests), `ProjectionIndexE2eTests` (3), `ProjectionReservedWordE2eTests` (4) in `RealWorld/`, base class `Infrastructure/ProjectionE2eTestBase.cs` (creates the table from the generated `ProjectionE2eTable.CreateTableAsync` and seeds three items), entities in `TestEntities/ProjectionE2eEntities.cs`. At the base commit: 13 tests, 10 pass, 3 skipped. `RealWorld/ProjectionQueryIntegrationTests.cs` carries another trait and is not part of this suite.

The three skips and the stage that removes each: `UseProjectionIndex_FormatStringKeyCondition_PopulatesNonKeyProjectionProperty` (`ProjectionIndexE2eTests.cs:33`, #258) in stage 4, `UseProjectionIndex_LambdaKeyCondition_ReturnsMatchingItems` (`:43`, #259) in stage 5, `Query_HandWrittenProjectionWithReservedWords_PopulatesProjectedAttributes` (`ProjectionReservedWordE2eTests.cs:51`, #265, skip text names #264) in stage 4.

New tests per stage (names are the plan's, the implementer may refine them but keeps the intent). "Guard" marks a test that pins existing behavior and is exempt from the before and after proof. Counts assume the merge order of section 2 and one test per name, and are the plan's estimate.

| PR | New e2e tests | Un-skips | Suite after merge |
|---|---|---|---|
| 1 | none | none | 13: 10 pass, 3 skipped |
| 2b | `Projection_TypeMatrix_MatchesEntityRead`, `Projection_DateTime_KindAndValueMatchEntity` | none | 15: 12 pass, 3 skipped |
| 3a | `Projection_EncryptedString_IsDecrypted`, `Projection_EncryptedInt_IsDecrypted`, `Projection_EncryptedWithoutPartitionKey_IsDecrypted`, `Projection_EncryptedWithoutEncryptor_Throws`, `Projection_Encrypted_AmbientContextIdReachesDecrypt`, `Projection_Blob_LoadedEagerly`, `Projection_Blob_LazyLoad`, `Projection_JsonBlob_Deserialized` | none | 23: 20 pass, 3 skipped |
| 4 | `UseProjectionIndex_EncryptedProperty_IsDecrypted` (here, because until the typed class stops sending `category, pk, sk` the encrypted attribute is never requested), `UseProjectionIndex_ReservedWordProjection`, `KeysOnlyIndex_ReservedWordKey`, `DiscriminatedProjection_ReservedDiscriminator_type`, `Projection_HyphenatedAttribute`, `EntityQueryOnUseProjectionIndex_ReturnsWholeEntities`, `MultiEntityTypedIndex_ReturnsFullIndexItems`. Guards: `SingleEntityTypedIndex_ReturnsWholeEntities` (behavior since PR #262), `ManualProjection_OverridesDefault_NoUnusedNames`, `RawRequestProjection_IsKept` | #258 test, #265 test | 33: 32 pass, 1 skipped |
| 5 | `UseProjectionIndex_LambdaFilter`, `KeysOnlyIndex_LambdaKeyCondition`, `Projection_LambdaOnBaseTableKeys`, `Projection_LambdaSortKeyRange_OnLsi` (adds an LSI sort property to `ProjectionE2eItem`), `MultiEntityTable_ProjectionLambda` | #259 test | 38: 38 pass, 0 skipped |
| 6a, 6b | none | none | 38 pass, 0 skipped. Done check, with the validator passing and the 21 allowlist entries removed |

Rules that make "fails before, passes after" hold: stages 2 and 3a use non-reserved attribute names without hyphens in new entities (the `m_` rule), because the unaliased default projection is replaced in stage 4. A test that needs a fix from stage 4 or 5 is placed there. The three guards of stage 4 are not shown failing on the base, and their unit-level counterparts carry the mutation check. Entity and index additions to `ProjectionE2eItem` are added by the first stage that needs them and never change the three seed items. The 13 original tests are edited only to remove `Skip`. Between stages the skipped count only falls, and a stage that leaves a skip it was meant to remove is not done.

## 6. Issue to stage map

| Issue | PR that closes it | Acceptance (e2e) |
|---|---|---|
| #246 type matrix | 2b | `Projection_TypeMatrix_MatchesEntityRead`, `ApiConsistencyTests` type-matrix projection |
| #269 `DateTime` | 2b | `Projection_DateTime_KindAndValueMatchEntity` |
| #268 blob and JSON blob | 3a (2b: compiles, loud sync stub) | `Projection_Blob_LoadedEagerly`, `Projection_Blob_LazyLoad`, `Projection_JsonBlob_Deserialized` |
| #267 encrypted returns `null` | 3a | `Projection_EncryptedString_IsDecrypted`, `Projection_EncryptedInt_IsDecrypted`, `Projection_EncryptedWithoutEncryptor_Throws`, `Projection_Encrypted_AmbientContextIdReachesDecrypt`. Stage 4 adds `UseProjectionIndex_EncryptedProperty_IsDecrypted` |
| #265 reserved words | 4 | un-skip `Query_HandWrittenProjectionWithReservedWords_PopulatesProjectedAttributes`, plus the hyphen, reserved-word index, KeysOnly and discriminator tests |
| #258 `[UseProjection]` index | 4 | un-skip `UseProjectionIndex_FormatStringKeyCondition_PopulatesNonKeyProjectionProperty`, `EntityQueryOnUseProjectionIndex_ReturnsWholeEntities`, `MultiEntityTypedIndex_ReturnsFullIndexItems` |
| #259 lambdas on projection types, KeysOnly record included | 5 | un-skip `UseProjectionIndex_LambdaKeyCondition_ReturnsMatchingItems`, add `KeysOnlyIndex_LambdaKeyCondition` |
| #264 tracking | 6b | suite with zero skips, validator passes with the 21 allowlist entries removed |

Every issue in scope has a PR. Each closing PR names its acceptance test in its description.

## 7. Where each part of design.md lands

Section 11 of design.md lists the stages and section 15 maps issues to sections. In short: design 3.2 and the regeneration diff land in stage 1. Design 3.3 to 3.5, 3.7 and the analyzer rules land in 2a (model, analyzer) and 2b (generated code). Design 4 and 5 land in 3a, with `ProjectedAttributeNames` (design 6, 7.1, 7.2) in stage 4, and design 8 in stage 5. KeysOnly record edits (design 7.4) are in 3a, 4 and 5. Design 10.4 and 10.5 land in stage 6, except the validator-forced fixes of stages 2 to 5, the steering snippet in stage 4 and the `PROJ007` and `PROJ008` pages in 2a. Invariants: I1 and I3 in 2b, I4 in 4, I6 in 5. The ambient context test and the AOT check are in 3a.

## 8. Decisions applied by stage

The numbers are design.md section 13, which holds the chosen option, who decided and the reason. All 21 are answered, so none blocks a stage.

| Decision | Applied in |
|---|---|
| 1 interface shape, 12 blob laziness | 3a |
| 2 full support for encrypted and blob | 2b (loud sync stub), 3a |
| 3 names only, 4 string constructors removed, 5 multi-entity index sends nothing | 4 |
| 7 narrowed required-attribute rule, 18 `PROJ007` and `PROJ008` | 2a, 2b |
| 9 one release | section 1 |
| 13 KeysOnly accessors `{ get; set; }` | not applied: it takes effect when the record is rebuilt on the shared emitters (cut). The record keeps `init`, its object-initializer mapper needs no setter |
| 14 `ToListAsync` strict, `ToDiscriminatedListAsync` filters | 3a (unchanged behavior) |
| 16 delete `ProjectionValidationException` | 6 |
| 6, 8, 10, 11, 15, 17, 19, 20, 21 | cut, see design 14. 8: manual `PublishAot` check in 3a. 19: the test-only emitter is checked and mirrored only if a test compiles it, in 4 |

## 9. Verification notes

Checked against the repository at `ca43bd8` (`git fetch`, then `origin/develop`). The changes since `5b65ccd` touch only CI, `CONTRIBUTING.md`, one changelog line and test files, no library or generator source.
- E2e suite: 13 tests (6, 3, 4) with the three skips at the lines in section 5. `ProjectionE2eItem` has `category-index` with `[UseProjection(typeof(ProjectionE2eCategorySummary))]`, reserved-word attributes `status` and `name`, and non-reserved `category`, `price`, `title`. `MockFieldEncryptor` is `internal` with `EncryptCalls` only. `IntegrationTests.csproj` has no S3 reference.
- `test.yml` runs every solution test project except `IntegrationTests`, `AotTests` and `Examples.Tests`, `SourceGenerator.UnitTests` fully on Linux only, and the whole integration project against DynamoDB Local.
- Eight test files hold 14 reflection calls on the two complex-pattern helpers. No test calls a moved function by name.
- `AnalyzerReleases.Shipped.md` holds `PROJ001` to `PROJ006`, and `PROJ007` and `PROJ008` are registered nowhere yet. `AotTests.csproj` references only the library and `AWSSDK.DynamoDBv2`.
- `ProjectionValidationException` is referenced by `ProjectionExtensions.cs` (two catch filters), `FluentResults/DynamoDbErrors.cs:57`, two `FluentResults.UnitTests` cases and `ProjectionModels.md:244`. Three-argument index constructors appear in the test files named in 4.4, `MethodBasedApiIntegrationTests.cs:739` and `fluentdynamodb.md:822`.
- Test names in section 5 that do not exist yet are proposals. No tracked file was changed to produce this plan.
