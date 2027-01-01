# Documentation Changelog

This changelog tracks corrections and updates to the Oproto.FluentDynamoDb documentation.

## Purpose

This file is maintained **separately from the repository `CHANGELOG.md`** to facilitate synchronization with derived documentation maintained by other teams (e.g., website documentation at [fluentdynamodb.dev](https://fluentdynamodb.dev)).

The repository `CHANGELOG.md` tracks code changes, new features, and bug fixes. This file specifically tracks:
- Methods, attributes, types and patterns that were removed or renamed in the documentation
- Documented behavior that was wrong and is now corrected (including XML documentation comments that corrected a behavior or contract)
- Functionality that is documented for the first time

It does not record every example that was edited.

## How to Use This Changelog

### For Documentation Maintainers

When syncing derived documentation:
1. Note the date of your last sync
2. Review all entries since that date
3. Apply the same corrections to your derived documentation
4. Update your sync date

### Entry Format

Entries describe concept-level changes, not each example that changed. Derived documentation uses its own sample entities and page layout, so a per-example before/after is not useful. Add an entry when a method, attribute, type or pattern was removed or renamed, when a documented behavior was wrong and is corrected, or when functionality is newly documented. Do not add entries for sample entity renames, self-contained examples, `skip` fences, harness fixtures, link fixes or prose polish. See `.kiro/steering/documentation.md` for the full rule.

Each entry follows this structure:

````markdown
## [YYYY-MM-DD]

### Removed or Renamed: concept name

**Affected pages:** `docs/path/to/page.md`, `docs/path/to/other.md`

- `OldMethod(...)` is now `NewMethod(...)`. One sentence on why or what differs.
````

### Categories

Entries may carry an optional `**Category:**` line (older entries use it; the structure above does not require it):
- **API Correction**: Fixing incorrect method names or signatures
- **Pattern Update**: Updating code patterns to match current best practices
- **Clarification**: Adding notes or explanations for clarity
- **Example Fix**: Correcting code examples that wouldn't compile or work correctly

---

## Changelog Entries

<!-- Add new entries below this line, with most recent at the top -->
## [2026-12-31]

### Corrected Behavior: a failed condition of `PutAsync()`, `UpdateAsync()` and `DeleteAsync()` is a `DynamoDbMappingException`

**Affected pages:** `docs/core-features/BasicOperations.md` ("A Failed Condition", "Common Exceptions", "Retry Strategy"), `docs/core-features/Transactions.md`, `docs/core-features/FluentResults.md`, `docs/reference/ErrorHandling.md`, `docs/TroubleshootingGuide.md`, `docs/QUICK_REFERENCE.md`, `.kiro/steering/fluentdynamodb.md`

- The pages showed `catch (ConditionalCheckFailedException)` around these calls. The typed terminals wrap the failure of the DynamoDB call in a `DynamoDbMappingException` and keep the AWS exception as `InnerException`, so that catch never runs. The correct form is `catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)`. The same holds for throttling and a missing table.
- `DynamoDbTransactions.Write ... ExecuteAsync()` is not wrapped: it throws `TransactionCanceledException`. The `...AsyncResult` methods return `OptimisticLockingError` and `TransactionCancelledError`, and `TransactionCancelledError.CancellationReasons` is a list of text.
- Issue #472 tracks a design in which a failed condition does not arrive as a mapping exception.

## [2026-12-31]
### Newly Documented: a composite read takes the collection properties from the primary item
**Affected pages:** `docs/advanced-topics/CompositeEntities.md` ("Related Entities with [RelatedEntity] Attribute"), `docs/reference/AttributeReference.md` ("[RelatedEntity]"), `README.md`, `.kiro/steering/fluentdynamodb.md`
- A composite read (`ToCompositeEntityAsync`, `ToCompositeEntityListAsync`, `FromDynamoDb` of several items) reads every attribute-mapped property of the parent, a list, set or map included, from the primary item, as a read of that item alone does. Only the `[RelatedEntity]` properties are built from the other items. A collection property with `[DynamoDbAttribute]` is one `L`, `SS`, `NS` or `M` attribute of the primary item and is never spread over the related items.
- Before the fix, a `List<string>` of such an entity read as `[null]` (one element per item) and other collection kinds threw or read wrong values. See the `CHANGELOG.md` entry for #477.
## [2026-12-29]
### Corrected Behavior: an empty dictionary or list is stored as an empty map or list
**Affected pages:** `docs/advanced-topics/AdvancedTypes.md` ("Empty Collection Handling"), `docs/reference/AdvancedTypesQuickReference.md`, `docs/core-features/MapsAndLists.md` ("Assign a Whole Dictionary"), `docs/core-features/datetime-kind-guide.md`, `docs/reference/DataMigration.md` (group 10), `docs/core-features/LogLevelsAndEventIds.md`, `docs/reference/LoggingTroubleshooting.md`, `.kiro/steering/fluentdynamodb.md`
- The pages said that DynamoDB does not support empty maps and lists and that the library omits them. DynamoDB accepts `M: {}` and `L: []`. An empty (not null) `Dictionary<string, T>` or list is written as `M: {}` or `L: []` by `Put` and by an update that assigns the whole value, and it reads back as an empty collection. `null` is not written by `Put` and is `NULL` in an update. An empty set is still not written by `Put`, because DynamoDB rejects an empty string, number or binary set; a whole-value update that assigns an empty set still stores `NULL`.
- A condition that used `attribute_not_exists` on such an attribute to mean "empty" is false for an item written with an empty collection: use `attribute_not_exists(#attr) OR #attr = :empty`.
- The debug log line `Skipping empty collection Tags` is not a message of the library. The skip message is `Skipping property Tags: null value`.

## [2026-12-23]
### Corrected Behavior: a nested update model must be built inline in `Set(x => new Model { ... })`
**Affected pages:** `docs/core-features/MapsAndLists.md` ("Build the Nested Model Inline", "Nested Updates vs Full Replacement", Troubleshooting)
- A nested update model (`ShippingAddress = new AddressUpdateModel { City = "Portland" }`) becomes nested paths only when it is written inline in the lambda. A generated `*UpdateModel` instance from a variable, a field or property of another object, a method result, a subclass of the model or `new AddressUpdateModel()` without an object initializer now throws `UnsupportedExpressionException` from `Set()`. It used to be written as the type name of the model in a string attribute.
- The "replace the entire nested object" example assigned a captured `AddressUpdateModel`. It did not replace the map: it wrote the type name. An inline model with every member updates one path per member and keeps other members of the stored map. `Put` replaces the whole map.
### Newly Documented: `NoUpdate()` on a nested map member
**Affected pages:** `docs/core-features/MapsAndLists.md` ("Build the Nested Model Inline"), `docs/core-features/ExpressionBasedUpdates.md`, `.kiro/steering/fluentdynamodb.md`
- `x.ShippingAddress.NoUpdate()` skips a nested map in an update lambda, as `x.Name.NoUpdate()` skips a scalar. Use it as the other branch of a conditional: `ShippingAddress = flag ? new AddressUpdateModel { City = "Portland" } : x.ShippingAddress.NoUpdate()` writes nested paths when `flag` is true and nothing when it is false. A captured `null` stays `SET attr = NULL`.

### Corrected Behavior: samples that show `using` lines show every namespace they need

**Affected pages:** 50 pages under `docs/`, `.kiro/steering/documentation.md` and `.kiro/steering/fluentdynamodb.md`; the most changed are `docs/examples/ProjectionModelsExamples.md`, `docs/advanced-topics/ManualPatterns.md`, `docs/reference/ErrorHandling.md`, `docs/advanced-topics/ClientConfiguration.md` and `docs/core-features/QueryingData.md`

- The builder terminals and expression methods that a sample calls on a request builder (`GetItemAsync`, `PutAsync`, `ToListAsync`, `WithFilter`, `WithAttribute`, `WithValue`, ...) are extension methods in `Oproto.FluentDynamoDb.Requests.Extensions`. A complete sample that calls them has `using Oproto.FluentDynamoDb.Requests.Extensions;`, next to `using Oproto.FluentDynamoDb;` (the table, options and `DynamoDbBatch` types), `using Oproto.FluentDynamoDb.Attributes;` (entity attributes) and `using Amazon.DynamoDBv2;` or `using Amazon.DynamoDBv2.Model;` when it names an SDK type.
- A sample that lists only some of these lines does not compile in a project that has none of them as global usings. Before, such samples listed the unusual namespaces (`Amazon.DynamoDBv2.Model`, `Oproto.FluentDynamoDb.Expressions`) and left out the one every builder call needs. Every sample with `using` lines now lists all of the namespaces it uses. Samples without `using` lines (fragments and entity-only samples) stay as they were.

### Newly Documented: `HasValue` and `.Value` of a nullable property in a lambda condition

**Affected pages:** `docs/core-features/LinqExpressions.md` ("HasValue and Value of a Nullable Property", "Values Compared With a Property"), `.kiro/steering/fluentdynamodb.md` ("Lambda Expression Functions", "Values Compared With a Property")

- `x.P.HasValue` of a nullable property (also `== true`, `== false`, `!=`, `!`, joined with `&&` and `||`, also a nested map member) is translated to `attribute_exists(#p)`, and its negation to `attribute_not_exists(#p)`, in filters and in Put, Update, Delete and transaction conditions. `x.P.Value` is the property itself, with the value conversion, `Format`, `DateTimeKind` and TTL conversion of `x.P`. Before, both were built as the path to a child attribute and matched nothing.
- `HasValue` means "the attribute exists". An attribute that holds an explicit DynamoDB `NULL` exists, so `HasValue` is true for it; the mapper leaves a `null` property out of the item, and `Remove()` deletes the attribute. `x.P == null` matches only an explicit `NULL`.
- `GetValueOrDefault()` (also of a converted property), `HasValue` compared with another property or condition, a member read below `Value`, `Value` of a property with a `Format` under a conversion (`x.Count.Value == 7L`), `Value` under a narrowing, checked or rounding conversion (`(byte)x.Count.Value == 1`), `Value` or `HasValue` inside an array, list initializer or lambda, `HasValue` or `Value` of a list element and `x.Status.Value == Status.Shipped` of a nullable enum throw `UnsupportedExpressionException` that names the property. `HasValue` in a key condition throws `InvalidKeyExpressionException`.

### Corrected Behavior: `HasValue` and `Value` of a nullable `short`, `byte`, `sbyte` or `ushort` property with a `Format` are translated (supersedes the 2026-12-16 entry on those members)

**Affected pages:** `docs/core-features/LinqExpressions.md` ("Values Compared With a Property"), `.kiro/steering/fluentdynamodb.md` ("Values Compared With a Property")

- The pages said that `x.ShortN.Value` and `x.ShortN.HasValue` throw. They are translated like those of every other nullable property: `HasValue` is `attribute_exists`, and `Value` is the property with its `Format` (`x.ShortN.Value == 7` compares with `00007`). A narrowing cast, `CompareTo` and `GetValueOrDefault()` still throw.

### Corrected Behavior: key prefixes are applied to the key values of `Get`, `Put`, `Update` and `Delete`

**Affected pages:** `.kiro/steering/fluentdynamodb.md`

- The steering reference said that the generated methods "do NOT automatically apply prefixes" and that `Get`, `Update` and `Delete` "take RAW values". With the default `KeyInputMode.Auto` a key value without the prefix gets the prefix (`Get("12345")` sends `ORDER#12345`), and a value that already starts with the prefix and separator is not prefixed twice (`Get(Order.Keys.Pk("12345"))` and `Put` of an entity whose `Pk` is already `ORDER#12345`). `KeyInputMode.Raw` sends the value as given, and `KeyInputMode.Value` always prepends.
- A value in a lambda, format-string or manual condition (`Query`, `Where`, `WithFilter`, `Update(...).Where`) is never prefixed in any mode: build it with `Keys.Pk()` and `Keys.Sk()`. The guide that covers the modes is `docs/core-features/KeyInputMode.md`.

### Removed or Renamed: install lines and package APIs that do not exist

**Affected pages:** `Oproto.FluentDynamoDb/README.md`, `docs/getting-started/Installation.md`, `Oproto.FluentDynamoDb.Streams/README.md`, `Oproto.FluentDynamoDb.BlobStorage.S3/README.md`, `Oproto.FluentDynamoDb.Geospatial/README.md`, `Oproto.FluentDynamoDb.FluentResults/README.md`

- `dotnet add package Oproto.FluentDynamoDb.SourceGenerator` does not exist. The source generator and the analyzer ship inside `Oproto.FluentDynamoDb`.
- Stream processing is installed with `Oproto.FluentDynamoDb.Streams` (it brings `Amazon.Lambda.DynamoDBEvents`), not with `Amazon.Lambda.DynamoDBEvents` alone.
- `new StreamProcessor<T>()` and `MultiEntityStreamProcessor` do not exist. A record is processed with `record.Process<T>()` (`OnInsert`, `OnUpdate`, `OnDelete`, `ProcessAsync`) and, in a single-table design, with `record.Process().WithDiscriminator(...).For<T>(...)`.
- `FluentDynamoDbOptions.BlobStorageProvider` and `S3BlobStorageProvider` do not exist. Use `WithBlobStorage(new S3BlobProvider(...))` and `BlobData<T>` properties.
- `GetItemAsyncResult(blobProvider)` and `PutAsyncResult(blobProvider)` do not exist: the blob provider comes from the options of the table.
- Geospatial: `storeTable.Query.Where<Store>(...).ExecuteAsync()` and `SpatialQueryAsync` without a type argument are the pre-1.0 forms. Use `table.Stores.Query(x => ...)...ToListAsync()` and `table.SpatialQueryAsync<Store>(locationSelector, spatialIndexType, precision, ...)`. `GeoLocation.FromGeoHash` is `GeoHashExtensions.FromGeoHash`, and a decoded location has no `SpatialIndex`. A proximity query needs the location property as the sort key (or the sort key of a GSI).
- FluentResults: `ProjectionValidationError` and `DecryptionError` exist as classes, but `DynamoDbErrors.FromException` never returns them. They are no longer listed in the error tables of the package README.

### Corrected Behavior: Native AOT support is bounded

**Affected pages:** `docs/getting-started/Installation.md`, `docs/README.md`, `Oproto.FluentDynamoDb/README.md` and the package READMEs

- The pages said that the library is "fully compatible with AOT compilation" and has "zero runtime reflection". The generated mappers use no reflection, and the AOT test application of the repository (`Oproto.FluentDynamoDb.AotTests`) publishes as Native AOT and passes (run by hand, no CI job). Known exceptions: the `[BlobStorage]` helper (IL2075, IL2091, IL3050), `DynamoDbMappingException.ToString()` (IL2026, IL3050) and `Oproto.FluentDynamoDb.NewtonsoftJson` use reflection, and a lambda update shows IL2026 at the call site.
### Newly Documented: which error a failed AWS call returns from a Result method
**Affected pages:** `docs/core-features/FluentResults.md` ("Which Error a Failed AWS Call Returns"), `Oproto.FluentDynamoDb.FluentResults/README.md`
- A failed condition (`Where`, `IfExists`, `IfNotExists`) in `UpdateAsyncResult`, `PutAsyncResult` and `DeleteAsyncResult` is an `OptimisticLockingError`, a missing table is a `ResourceNotFoundError`, and an AWS exception without an error type of its own is an `UnexpectedError`. The pages already showed the `OptimisticLockingError` handling; the library returned a `MappingError` for it until this fix (#460).
- A `MappingError` is the error of a failure that is not an AWS failure (a value that does not convert, a failed encryption, blob or blind index operation, an item that does not match the entity). The `DynamoDbMappingException` that the typed terminals throw stays in `error.Reasons`.
### Corrected Behavior: the typed `Get`/`Delete`/`Update` overloads of a computed key take a bare non-string key in its own type
**Affected pages:** `docs/core-features/ComputedKeyOverloads.md` ("When Typed Overloads Are Generated", "A Bare Non-String Key")
- The page said that the non-computed key of a typed overload is a `string`. It is a `string` for a string key or a key with a `Prefix`. A bare `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `int`, `long`, `Guid`, `decimal`, enum, `TimeSpan` or `char` key keeps its type: `Get(int tenantId, DateOnly day, DateTimeOffset sK)`. The same holds for a bare non-string partition key with a computed sort key: `Get(DateTime pK, string region, int seq)`.
- The value is written like `Put` writes the key (see `docs/reference/StoredFormats.md`). The overload did not compile for such an entity before.
- A computed key with one source is not excluded from typed overloads. It gets one when the full typed signature differs from the standard overload: one `int` source gives `Get(int tenantNo)`, and with a bare non-string other key `Get(int tenantNo, DateTime sK)`. One `string` source gives the standard signature, so no typed overload is generated.
## [2026-12-17]
### Newly Documented: the packages target .NET 8 and .NET 10, and building the library needs the .NET 10 SDK
**Affected pages:** `README.md`, `docs/getting-started/Installation.md`, `docs/getting-started/QuickStart.md`, `docs/TroubleshootingGuide.md`, `.kiro/steering/tech.md`, `CONTRIBUTING.md`
- Every package has a `net8.0` and a `net10.0` build with the same API. The pages used to say "Built for .NET 8+" or "target framework `net8.0`" without naming .NET 10. An application on .NET 8 or later uses the packages, and a project file that references them needs no change.
- Contributors need the .NET 10 SDK to build the solution. The .NET 8 SDK fails with NETSDK1045. The .NET 8 runtime is still needed to run the net8.0 tests.

## [2026-12-17]
### Corrected Behavior: a `[TimeToLive]` `DateTime` after 2038-01-19 is written like a `DateTimeOffset`
**Affected pages:** `docs/advanced-topics/AdvancedTypes.md` ("TTL" notes and "Conditions and Updates on a TTL Property"), `docs/reference/AttributeReference.md` ("[TimeToLive]"), `docs/reference/StoredFormats.md`, `.kiro/steering/fluentdynamodb.md` ("Values Compared With a Property"), the XML documentation of `TimeToLiveAttribute` and `TimeToLiveValue`

- A `DateTime` and a `DateTime?` `[TimeToLive]` property accept every value from 1970-01-01 on, as a `DateTimeOffset` does. The mapper no longer rejects a `DateTime` after 2038-01-19 03:14:07 (the earlier text of the documentation and of the exception named a 2038 limit that DynamoDB does not have). A value before 1970-01-01 is rejected for both types.
- A `DateTime` is truncated to whole seconds, so `DateTime.MaxValue` is stored as `253402300799`.
## [2026-12-16]

### Corrected Behavior: a lambda condition on a `short`, `byte`, `sbyte` or `ushort` property with a `Format` finds the item (supersedes the next entry on the small number types)

**Affected pages:** `docs/core-features/LinqExpressions.md` ("Values Compared With a Property"), `.kiro/steering/fluentdynamodb.md` ("Values Compared With a Property")

- The pages said that a `byte`, `sbyte`, `short` or `ushort` property is not covered when the value is nullable and that the value of a non-nullable comparison is formatted. Both were wrong: C# widens the property to `int` in every comparison and the translator sent the number in `N` where a Put stores the formatted text in `S`. The `Format` is now applied in every shape (`T`, `T?`, an `int` constant or variable, a wider value).
- A value that does not fit the property type (`x.Short == 70000`) throws `ExpressionTranslationException` when `Where` or `WithFilter` is called.
- A narrowing cast on the property (`(byte)x.Short`), `CompareTo` on the property and the `Value` member, the `HasValue` member and `GetValueOrDefault()` of a nullable property (`x.ShortN.Value`, `x.ShortN.HasValue`) throw `UnsupportedExpressionException` that names the property and its `Format`.
- Other number properties (`int`, `uint`, `long`, `ulong`, `float`, `double`, `decimal`) are unchanged: a value of the property's own type is formatted, and a value that C# widens the property to (an `int` property compared with a `long`) is sent as the number.

### Newly Documented: the 1.2 per-PR log moved to a detail page, and `CHANGELOG.md` holds curated release notes
**Affected pages:** `CHANGELOG.md`, `docs/reference/Changelog-1.2-Detail.md` (new page).
- The `[Unreleased]` section of `CHANGELOG.md` is no longer the per-pull-request log of the 1.2 work. It holds curated notes: Keep a Changelog headings (Added, Changed, Removed, Fixed, Security) plus a "Before you upgrade" block (build errors, source and binary compatibility, startup, stored data, run-time behavior) and a "Known limitations" block. Each item names the issue or pull request numbers.
- `docs/reference/Changelog-1.2-Detail.md` is the new home of the full per-pull-request log, with the entries as they were written (same headings, same order), apart from the corrections listed below, the links (rebased from the repository root to the page location) and a `skip` flag on three code fences that show two alternatives of one member. `tools/changelog-detail-corrections.tsv` lists every changed line with its category (`factual`, `link-rebase`, `fence-skip`), and `tools/check-changelog-detail.sh` checks it. A derived page that links to a `CHANGELOG.md` anchor of a 1.2 entry should link to the detail page instead.
- Statements that PRs #424 to #435 made untrue were corrected on the detail page and in the curated notes; they are listed in the two entries below.
### Corrected Behavior: no 1.1.1 data exists for an encrypted `char` or `TimeSpan`
**Affected pages:** `docs/reference/DataMigration.md` ("What Needs Nothing"), `docs/core-features/encryption-guide.md` ("Items Written by an Older Version").
- `[Encrypted] char` and `[Encrypted] TimeSpan` did not compile on 1.1.1 (DYNDB009), so no older encrypted item of these types exists. Both pages no longer list them among the types whose old text reads unchanged. `DataMigration.md` already said that `char` and `TimeSpan` properties are new in this release.
- The detail page entry on encrypted values in `Update(...).Set(...)` no longer lists `TimeSpan` as plaintext on 1.1.1 or `char` and enums as already encrypted. `DataMigration.md` group 3 says a later `Put` is fine only when it carried the correct value: a `Put` of an entity that was read from the plaintext item encrypts the default value and loses the original. `CHANGELOG.md` says the plaintext stays in existing backups and stream records after a rewrite, and that the beta comparison covers beta.2 only.
### Corrected Behavior: an `[Encrypted]` property that declares a `Format` reads an old text that matches the `Format`
**Affected pages:** `docs/reference/Changelog-1.2-Detail.md` (entries #277/#305 on culture-independent text and on encrypted text that no longer reads, #340 `Format` on a `string`, #378 `DateTimeKind` in lambda conditions, #346 old encrypted `DateOnly`, #128 enums), `docs/reference/DataMigration.md` (introduction, "What Needs Nothing", group 1, group 3), `docs/core-features/encryption-guide.md`, `docs/core-features/datetime-kind-guide.md`, `docs/advanced-topics/StreamConversion.md`, `CHANGELOG.md`.
- "There is no fallback to the old text" and "the reader accepts only the invariant text" hold for an `[Encrypted]` property without a `Format` and for an old culture text that matches nothing. An `[Encrypted]` property that declares a `Format` reads the text of its `Format` first and then the invariant text of earlier 1.2 builds, so an old text that matches the `Format` reads (a `DateOnly` with `Format = "dd.MM.yyyy"` that 1.1.1 wrote under de-DE as `04.03.2025`), and an old culture text that matches neither still throws (#425, #428).
- `DataMigration.md` says "two exceptions" in its introduction (the `DateTimeOffset` of a `Separator` or prefixed key, group 2, and an `[Encrypted]` property with a `Format`) where it said one. Group 1 states that its list is for a property without a `Format`, and "What Needs Nothing" says that an encrypted number with a `Format` is written as the text of its `Format` and still reads the old invariant text.
- An update expression wrote the `"O"` text, or the text of the `Format` when the property declares one. The earlier "it already wrote `"O"`" is true only for a property without a `Format`.
- An `[Encrypted]` enum is its name, or the text of `Format = "D"`, `G` or `F`; the earlier "always its name" is corrected. A `Format` on an `[Encrypted]` property is applied for a number, `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` and ignored for a `string`, `Guid`, `bool` and `byte[]`; the earlier "not applied" is corrected.
- `StreamConversion.md`: the stream mapper reads an encrypted value as the entity mapper does, the text of the `Format` first for a property that declares one.
### Corrected Behavior: the name of the typed index class, and a lambda comparison with a `Format` on a small number type
**Affected pages:** `docs/advanced-topics/GlobalSecondaryIndexes.md`, `docs/reference/AttributeReference.md`, `docs/core-features/ProjectionModels.md`, `docs/reference/ApiReference.md`, `docs/core-features/LinqExpressions.md`, `docs/reference/Changelog-1.2-Detail.md` (entries #238 and #431), `CHANGELOG.md`, `.kiro/steering/fluentdynamodb.md`.
- Newly documented: the nested class of a typed index is named `{PropertyName}Index`, where the property name is the `Name` of the index attribute or the index name in PascalCase. A property named `StatusIndex` has the class `StatusIndexIndex`, and `Name = "OwnerIndex"` gives `OwnerIndexIndex`. The rule is the one of 1.1.1, where an index with `[UseProjection]` already generated `StatusIndexIndex`; what is new in 1.2 is that a plain index of a single-entity table also gets a typed class. The property name is not affected. Tracked in #432 and listed under known limitations.
- The abridged generated listing of a typed index in `ProjectionModels.md` shows `new` on the two `Query<T>` members (#427).
- A lambda condition, filter or key condition that compares a `short`, `byte`, `sbyte` or `ushort` property that declares a `Format` does not apply the `Format`, whether the value is nullable or not. The earlier advice to compare with a value that is not nullable does not work. `uint`, `ulong` and their nullable forms are compared with the formatted text. Tracked in #436.
### Corrected Behavior: a `Put` and an update write different text for an `[Encrypted]` `DateTime` that declares a `DateTimeKind` and a `Format`
**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/core-features/datetime-kind-guide.md`, `docs/reference/StoredFormats.md`, `docs/reference/DataMigration.md` ("Encrypted Values With a Format"), `.kiro/steering/fluentdynamodb.md`, `CHANGELOG.md`.
- The pages said that a `Put` and an update encrypt the same text, with the declared `DateTimeKind` applied first. That holds for a `Put`. An update expression does not convert the value of an `[Encrypted]` `DateTime` and applies the `Format` to the value as it is, so the two write different text when the `Kind` of the value differs from the declared kind. Pass a value that has the declared kind. The pages state the exception, and `CHANGELOG.md` lists it under known limitations.
## [2026-12-15]
### Corrected Behavior: a `Format` on an `[Encrypted]` property is applied before encryption
**Affected pages:** `docs/core-features/encryption-guide.md` ("The Text of an Encrypted Value", new section "A `Format` on an Encrypted Property"), `docs/reference/StoredFormats.md`, `docs/reference/DataMigration.md` (section "Encrypted Values With a Format"), `docs/core-features/datetime-kind-guide.md`, `docs/core-features/EntityDefinition.md` (encrypted enums), `docs/core-features/ExpressionBasedUpdates.md`, `docs/diagnostics/DYNDB/DYNDB145.md`, `DYNDB152.md`, `DYNDB153.md`, `DYNDB154.md`, `.kiro/steering/fluentdynamodb.md`.
- The pages said that a `Format` on an `[Encrypted]` property is not applied, that a `Put` and an update encrypt the same invariant text, and that the reader accepts only that text. Both halves were wrong in 1.1.1 and 1.2 (`Put` ignored the `Format`, an update applied it), and the first half is no longer true: the `Format` is applied before the value is encrypted, in a `Put` and in an update, for `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, the number types and an enum with `D`, `G` or `F`. A `string`, `Guid`, `bool`, `byte[]` and an enum with another format ignore it. A `Format` on a `char` or `TimeSpan` is DYNDB128 also when the property is encrypted.
- The reader parses the text of the `Format` first and falls back to the invariant text of earlier 1.2 builds. This replaces "the reader accepts only that text" for a property that declares a `Format`; a property without a `Format` is unchanged.
- Newly documented: which items of an older version read (a `Put` of an earlier 1.2 build: all; a `Put` of 1.1.1: only when its culture text matches the `Format` or the invariant form, otherwise group 1; an older update: when the text matches the `Format`, 16 of 17 tested formats), which do not (hexadecimal with a letter, a changed `Format`), what changes silently (a `Format` with the field order of the ISO text), the rolling-deploy consequence for a node of 1.1.1 or 1.2, and the job that rewrites such items.
### Corrected Behavior: the XML documentation of the `DateTimeEnforcement` properties said that the setting is not acted on
**Affected pages:** the XML documentation of `DynamoDbAttributeAttribute.DateTimeEnforcement`, `DynamoDbTableAttribute.DateTimeEnforcement` and `DynamoDbEntityAttribute.DateTimeEnforcement` (IntelliSense); `docs/core-features/datetime-kind-guide.md` is unchanged.
- The `[2026-12-12]` entry corrected the XML documentation of the `DateTimeEnforcement` enum only. The comments of the three properties still said that this version accepts and validates the setting and does not act on it. `Lenient` and `Declared` generate the same code and store the same text, and `Strict` checks the `Kind` of the `DateTime` values that the mapper writes, the typed bare-key parameters, the `DateTime` components of a computed key and the values of lambda conditions, filters, key conditions and updates, with the exceptions listed on the `DateTimeEnforcement` enum (an assignment into a nested map in an update, and one element of a list in a condition, are not checked).
### Corrected Behavior: a `DateOnly` or `TimeOnly` written by a format string or a PartiQL parameter is ISO text
**Affected pages:** `docs/reference/DataMigration.md` ("What Needs Nothing", group 8), `docs/core-features/format-strings-guide.md` ("Best Practices").
- "What Needs Nothing" said that the stored text of a `DateOnly` and a `TimeOnly` in an `S` attribute did not change. That holds for the entity mapper only. A format string and a PartiQL parameter wrote the text of the current culture in 1.1.1 and write `yyyy-MM-dd` and `HH:mm:ss.fffffff` in every culture now. Group 8 of the migration page describes how to find and rewrite the old text.
- A format specifier (`{0:dd.MM.yyyy}`) requests another text and is applied with the invariant culture. A string that was formatted before it is passed in is stored as it is. An entity property that is read through the mapper needs the same text as its declared `Format`.
### Newly Documented: stored-data changes of the migration page without a group
**Affected pages:** `docs/reference/DataMigration.md`.
- Group 9: a `List<DateTime>` that declares a `Format` (1.1.1 ignored it, the read throws for such items now), with a detect and rewrite job. A `Dictionary<string, DateTime>` did not compile in 1.1.1, so the group does not cover it.
- Group 10: constants and `nameof(...)` in attribute arguments, the stray attributes of nested-map updates, a `Format` with a backslash, tables that `CreateTableAsync` created with the old key attribute type, and an explicit `DateTimeKind.Unspecified`. Each says who is affected and what to do.
- The culture lists (sv-SE, fi-FI, fa-IR; "decimal-comma culture") of groups 1 and 2 and of "What Needs Nothing" are replaced by the rule: a negative sign that is not the hyphen-minus (U+2212 or a direction mark) and a decimal separator that is not the period (a comma or U+066B), which includes the Arabic cultures.
- The symptom of group 3 is corrected: a plain `N` or `BOOL` attribute under an `[Encrypted]` property reads as the default value of the property with no error, and does not fail the read.
### Newly Documented: `Utility.ConvenienceTaskFault`
**Affected pages:** none in `docs/` (the type is for generated code and hidden from IntelliSense; see the `CHANGELOG.md` entry on the generated convenience methods).
- The generated convenience methods call the public static class `Oproto.FluentDynamoDb.Utility.ConvenienceTaskFault` to report a failure while a builder is configured through the returned task. The earlier statement that no public signature changes held for the existing members only.

## [2026-12-14]

### Corrected Behavior: `DynamoDbOperationContext.Current` is readable by the caller after the `await`

**Affected pages:** `docs/core-features/BasicOperations.md` (new section "Operation Context", the notes of the Put, Update and Delete "with Return Values" sections), `docs/reference/Troubleshooting.md` ("`DynamoDbOperationContext.Current` is null or not the context of my call"), `docs/core-features/encryption-guide.md`, `docs/reference/BlindIndexSpecification.md`, `.kiro/steering/fluentdynamodb.md` (new section "Operation Context"), XML documentation of `DynamoDbOperationContext`

- The pages said that a builder terminal populates `Current` and that a caller reads it after the operation. That was not true: a caller read `null` or the previous call's data. A terminal now installs a holder in the caller's async flow and fills it when the call completes, so the code that awaits the terminal reads it.
- `Current` is the last completed operation. A running call and a failed call (also one that failed at the mapping of the response to entities) leave it unchanged.
- Cases that do not leave `Current` for the caller are documented: an async method between the caller and the terminal (a helper `async Task`, the generated convenience methods such as `table.Users.GetAsync(id)`), and parallel calls started from one flow, where `Current` points at the call that started last and must not be relied on. Use the builder terminal, `builder.Response` or `Task.Run` per call.
- The Troubleshooting entry that blamed the unit test framework ("xUnit restores the execution context") is replaced: the cause is the `AsyncLocal` semantics of async methods. The `ContextAssigned` diagnostics event stays documented for observing each of several parallel calls.
- The "Warning" of the Put, Update and Delete sections that `AsyncLocal` "may not be suitable for unit testing" is replaced by a pointer to the new section.
### Corrected Behavior: `DynamoDbOperationContext.Current` is readable after the generated convenience methods

**Affected pages:** `docs/core-features/BasicOperations.md` ("Operation Context"), `docs/reference/Troubleshooting.md` ("`DynamoDbOperationContext.Current` is null or not the context of my call"), `docs/core-features/encryption-guide.md`, `docs/reference/BlindIndexSpecification.md`, `.kiro/steering/fluentdynamodb.md` ("Operation Context"), XML documentation of `DynamoDbOperationContext`

- The pages said that the generated convenience methods (`table.Users.GetAsync(id)`, `PutAsync`, `DeleteAsync`, `UpdateAsync` and their typed, constant-key and `KeyCondition` variants) do not leave `Current` for the caller and that the builder terminal must be used instead. That limit is gone: the convenience methods return the task of the terminal, so `Current` is readable after their `await`, as after the terminal.
- What remains: an `async` method of your own between the caller and the terminal keeps the context inside its own flow, and parallel calls started from one flow leave `Current` at the call that started last.
- The pages said that the batch get, batch write, transaction get and transaction write builders (`DynamoDbBatch.Get`, `DynamoDbBatch.Write`, `DynamoDbTransactions.Get`, `DynamoDbTransactions.Write`) do not set `Current`. They now do, after `ExecuteAsync()` (and the FluentResults `ExecuteAsyncResult()`), and after `ExecuteAndMapAsync()` (and `ExecuteAndMapAsyncResult()`) of the batch get and transaction get builders, which are the only two with mapping overloads, with the fields of the request-based `DynamoDbBatch.GetAsync(client, request)` family: `OperationType`, `EncryptionContextId`, the first `ConsumedCapacity` and `ResponseMetadata`. `RawItem`, `RawItems`, `ItemCount` and `TableName` stay unset: read the items from the response. `ToDynamoDbResponseAsync()` still does not set it.

## [2026-12-13]
### Newly Documented: the blind index guide, the backfill recipe and the key rotation recipe
**Affected pages:** `docs/core-features/searchable-encryption.md` (new), `docs/core-features/encryption-guide.md`, `docs/QUICK_REFERENCE.md` (new section "Searchable Encryption (Blind Index)"), `docs/core-features/QueryingData.md` ("Querying a GSI on a Blind Index"), `docs/advanced-topics/GlobalSecondaryIndexes.md` ("Pattern 6: A GSI on a Blind Index"), `docs/README.md`, `docs/core-features/README.md`, `docs/INDEX.md`, `.kiro/steering/fluentdynamodb.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`
- New task-oriented guide for searching an `[Encrypted]` `string` property by equality: when to use it, the declaration and its rules, the two hashers (local and KMS) and named providers, the tenant (the ambient `EncryptionContextId` read when the operation runs), writes and the update forms, the search forms and the terminals that answer it, short pages that are never refilled, the `Bits` trade-off with the cost table, what a failed call exposes, what the index reveals, a checklist for a search that finds nothing, and the diagnostics `BIDX001` to `BIDX012`.
- New recipe for items that have no index yet: the filter `attribute_type(#src, :B) AND attribute_not_exists(#idx)`, the tenant rules (one tenant at a time, a trusted id, an immutable locator), a put-back loop, and an index-only write under the condition `#src = :src AND attribute_not_exists(#idx)` that skips an item another writer changed.
- New rotation recipe: a second declared index with its own `KeyVersion`, attribute and GSI, the eight steps, the rule that a search names one index property (`x.Ssn == value` throws while two exist), the explicit merge of two searches during the backfill window, the cost table of a rotation window, and the switch between KMS and local as a rotation whose new index uses another provider.
- The guide does not describe a library maintenance helper, a search across key versions, or an index without a source: they are not part of this release.
### Corrected Behavior: finding items by an encrypted value has a supported route
**Affected pages:** `docs/core-features/LinqExpressions.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `docs/core-features/encryption-guide.md`
- The pages said that the library has no searchable encryption and that it is an open decision (#251). That is corrected: a `[BlindIndex]` makes `x.Ssn == value` searchable, and the pages say that equality on the source of a `[BlindIndex]` is the one comparison of an `[Encrypted]` property that is not rejected. Every other comparison (`!=`, ranges, `StartsWith`, `Contains`, `Between`) stays rejected. The manual lookup attribute stays documented for a property that has no blind index.
### Newly Documented: `DateTimeEnforcement.Strict` for the `DateTime` components of a computed key
**Affected pages:** `docs/core-features/datetime-kind-guide.md` (new section "Strict for key components"; the sections "What Strict reports at build time", "What Strict checks at run time", "What Strict does not check" and "Adopting Strict" changed), `docs/diagnostics/DYNDB/DYNDB151.md` (new), `docs/diagnostics/DYNDB/DYNDB149.md`, `docs/diagnostics/DYNDB/DYNDB150.md`, `docs/diagnostics/README.md`, `docs/reference/AttributeReference.md`, `docs/core-features/EntityDefinition.md`, `.kiro/steering/fluentdynamodb.md`, `.kiro/steering/entity-patterns.md`
- A `DateTime` key component declares its kind and mode on `[Extracted(DateTimeKind = ..., DateTimeEnforcement = ...)]`. The declaration is an assertion and never a conversion. A key text without a format specifier ends in a literal `Z`, so only `Utc` is sound for it: a `Local` or `Unspecified` component without a specifier is the warning DYNDB150 in `Declared` and the new error DYNDB151 in `Strict`. A missing declaration of an `[Extracted]` `DateTime` is DYNDB148 (`Declared`) and DYNDB149 (`Strict`).
- Under `Strict`, `Keys.Pk`, `Keys.Sk`, the key builders of an index, the typed `Get`, `Update` and `Delete` overloads and `Put` require the declared `Kind` of each component (`ArgumentException` with the parameter name, and `DynamoDbMappingException` in `Put`). A value that passes gives the key text of `Lenient`.
- The pages said that the components of a key are not checked and that the check and the findings for them come later. That is corrected: they are checked. The pages still list what is not checked: an update that assigns into a nested map, a condition on one element of a list, and the key-text helpers `GetPartitionKey` and `GetSortKey`.
- New adoption guidance: switching an entity with `DateTime` key components to `Strict` can change the key text of the same moment (a `Local` clock gives `clock + Z` today, `Strict` requires the UTC value), so stored keys must be audited and re-keyed first. A date in a key is better as a `DateOnly`.

## [2026-12-13]
### Newly Documented: `DateTimeEnforcement.Strict` in conditions, filters, key conditions and updates
**Affected pages:** `docs/core-features/datetime-kind-guide.md` (new section "Strict in conditions and updates"; the section "What Strict Does Not Check" and the adoption steps changed), `docs/reference/AttributeReference.md`, `docs/core-features/EntityDefinition.md`, `.kiro/steering/fluentdynamodb.md`

- `Strict` requires an exact `Kind` match for a `DateTime` that a lambda compares with a property (`Where`, `WithFilter`, key conditions, both bounds of `Between`) or assigns to it (`Set`, `IfNotExists`, `Append`, `Prepend`, `AppendRange`, `PrependRange`, `SetAt`, a whole `List<DateTime>` or `Dictionary<string, DateTime>`, the recompute of a computed attribute). The check sees the raw value, before the conversion of the declared kind and the `Format`. A mismatch throws `ExpressionTranslationException` when `Where`, `WithFilter` or `Set` is called, before a request exists; the message holds no value.
- The pages said that lambda conditions, update values and a whole collection assigned in an update are not checked. That is corrected: they are. The pages now list what is still not checked: an update that assigns into a nested map, a condition on one element of a list (`x.Events[0] == value`) and the components of a key.
- `PropertyMetadata.DateTimeEnforcement` is `Strict` in the generated metadata of a `Strict` `DateTime` property (it is `null` for every other property).
### Newly Documented: `DateTimeEnforcement.Strict` for attribute values
**Affected pages:** `docs/core-features/datetime-kind-guide.md` (new section "Strict" with "What Strict Reports at Build Time", "What Strict Checks at Run Time", "What Strict Does Not Check Yet" and "Adopting Strict"), `docs/diagnostics/DYNDB/DYNDB149.md`, `DYNDB153.md`, `DYNDB158.md`, `docs/diagnostics/README.md`
- `Strict` requires an exact `Kind` match with the declared kind when an entity writes a `DateTime`, and throws `DynamoDbMappingException` (an `ArgumentException` for a typed key parameter) before any request exists. The pages list the writes it covers (scalar, nullable, `[Encrypted]`, list elements, map values, `[TimeToLive]`, nested types, typed bare-key parameters) and what each exception names.
- DYNDB149 and DYNDB153 are the error forms of DYNDB148 and DYNDB152 in `Strict`; DYNDB158 warns a `Strict` entity about a nested type with a weaker mode.
- The pages list the paths that `Strict` does not check yet (lambda conditions and update values, a whole collection assigned in an update, a nested-map update, key components, the key-text helpers, reads) and the paths that no version can check (hand-made items, pre-built requests, format strings, PartiQL, `WithValue`, dynamic fields, `[JsonBlob]`).
### Corrected Behavior: the pages said that `Strict` only reports DYNDB154 and DYNDB155
**Affected pages:** `docs/core-features/datetime-kind-guide.md` (status note of "Enforcement Modes"), `CHANGELOG.md` entry of `Declared`
- `Strict` now fails the build for DYNDB149 and DYNDB153 and checks attribute values at run time. The stored text of a value that passes is the text of `Lenient`.

### Corrected Behavior: which terminals a blind index search supports
**Affected pages:** `docs/reference/BlindIndexSpecification.md` ("Searching a blind index in .NET"), `docs/reference/AttributeReference.md` (`[BlindIndex]`), `docs/core-features/encryption-guide.md`, `docs/diagnostics/BIDX/BIDX010.md`, `docs/diagnostics/BIDX/BIDX011.md`, `.kiro/steering/fluentdynamodb.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`, `Oproto.FluentDynamoDb.Encryption.Kms/IMPLEMENTATION_STATUS.md`
- The pages said that the projection terminals throw for a search. They now answer it when the projection lists the source property (`ToListAsync<TEntity, TResult>()`, `ToDiscriminatedListAsync()`, a Query typed on the projection); a projection without the source throws before any request.
- The terminal table of the specification lists every terminal and option with its decision (works, or the rejection and its reason), including `UsingIndex` (the index must project the source), `ToQueryRequest()`, the FluentResults terminals, batch get, transaction get and PartiQL.
- `BIDX010` and `BIDX011` say what the rules mean for a search at run time.
### Corrected Behavior: a `[BlindIndex]` is searched by equality (`x.Ssn == value`)
**Affected pages:** `docs/reference/BlindIndexSpecification.md` (new section "Searching a blind index in .NET"), `docs/reference/AttributeReference.md` (`[BlindIndex]`), `docs/core-features/encryption-guide.md`, `docs/diagnostics/BIDX/BIDX001.md` to `BIDX011.md`, `docs/INDEX.md`, `.kiro/steering/fluentdynamodb.md`, XML documentation of `BlindIndexAttribute`
- The pages said that no query or filter uses the index. That is no longer true: `x.Ssn == value` and `x.SsnIndex == value` (the plain value on the right) are translated to an equality on the index attribute in a GSI key condition, a query filter and a scan filter, and `ToListAsync()` of an entity checks every returned item against its decrypted source. The comparison of an `[Encrypted]` property that has no blind index still throws.
- New diagnostic `BIDX012` (warning): a `[BlindIndex]` with `Bits` below 256 can reach an item of another tenant on a table that tenants share, because the re-check compares values only. Pages: `docs/diagnostics/BIDX/BIDX012.md`, `docs/diagnostics/README.md`, `docs/reference/AttributeReference.md`, `docs/reference/BlindIndexSpecification.md`.
- The pages now say why a cancellation of the DynamoDB call of a `Query`, `Scan` or write of an entity with a blind index is never replaced (an HTTP timeout is a `TaskCanceledException` with a `TimeoutException` inside, and callers tell it from their own cancellation by that shape), that the library logs it once without the search value, the stored text or the exception object, and that an exception created by a caller's token source or a custom transport with request content in its message is outside what the library can sanitize. The behavior of the write paths is unchanged.
- The descriptions of `BIDX003`, `BIDX004`, `BIDX007`, `BIDX009` and `BIDX010` (pages and IDE help texts), the KMS package README and `IMPLEMENTATION_STATUS.md` said that the search comes in a later release. They now state that an equality search through an entity-typed `Query` or `Scan` `ToListAsync()` works.
- The new section lists the rejected expression shapes (`!=`, ranges, `StartsWith`, `Contains`, `Between`, `Size()`, equality under `||` or `!`), the ambiguity error of a source with two bound indexes, the shorter page with DynamoDB's own continuation key, and the terminals that throw for a search in this version (`Count()`, a manual projection, the composite terminals, the projection terminals and the raw `ToDynamoDbResponseAsync()`).
## [2026-12-12]
### Newly Documented: `DateTimeEnforcement.Declared` and the zone behavior of `DateTime` patterns
**Affected pages:** `docs/core-features/datetime-kind-guide.md` (new sections "What Declared Reports" and "Adopting Declared"), `docs/core-features/format-strings-guide.md` (new section "Zone Behavior of DateTime Patterns"), `docs/reference/AttributeReference.md` (section "DateTimeEnforcement", new subsection "Declared"), `docs/core-features/EntityDefinition.md`, `docs/diagnostics/DYNDB/DYNDB148.md`, `DYNDB150.md`, `DYNDB152.md`, `DYNDB154.md`, `DYNDB155.md`, `docs/diagnostics/README.md`
- `DateTimeEnforcement.Declared` reports build warnings only: DYNDB148 (a `DateTime` without a declared kind), DYNDB150 (a key text that cannot carry `Local` or `Unspecified`), DYNDB152 (a `Format` or key specifier that writes a zone the value does not have), DYNDB154 (a `Local` pattern that drops the zone) and DYNDB155 (`DateTimeKind` on a type that has no kind). `Lenient` reports none of them, and no mode changes the generated code or the stored text.
- The pages state what the pattern check detects (the standard formats `o O u r R U`, the specifiers `K z zz zzz`, and a literal whole word `Z`, `GMT` or `UTC` in any case) and that another zone name such as `'CET'` is not detected.
- The adoption steps for `Declared` (decide the kind from what the code passes, audit stored columns, run the tests in a zone that is not UTC) are in the kind guide.
### Corrected Behavior: the pages and the XML documentation said that `DateTimeEnforcement` has no effect
**Affected pages:** `docs/reference/AttributeReference.md`, `docs/core-features/datetime-kind-guide.md`, `docs/core-features/EntityDefinition.md`, `docs/diagnostics/DYNDB/DYNDB156.md`, XML documentation of `DateTimeEnforcement`
- An entity that sets `Declared` no longer reports "the same build messages" as a `Lenient` entity: it gets the warnings above. `Strict` reports only DYNDB154 and DYNDB155 in this version. The generated code, the stored text and the run-time behavior are still the same in every mode.
### Corrected Behavior: an `Update` of a `[BlindIndex]` source keeps the index

**Affected pages:** `docs/reference/BlindIndexSpecification.md` (new section "Updating a blind index"), `docs/reference/AttributeReference.md` (`[BlindIndex]`), `docs/core-features/encryption-guide.md`, `docs/diagnostics/BIDX/BIDX001.md` to `BIDX011.md`, `docs/INDEX.md`, `.kiro/steering/fluentdynamodb.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`

- The pages said that an `Update` of the source does not maintain the index and leaves it stale. That is no longer true: `Update(...).Set(x => new M { Ssn = ... })` sets or removes the index attribute in the same request (a value sets both, `null` stores NULL in the source and removes only the index, `Remove()` removes both, `NoUpdate()` touches neither). The pages still say that no search uses the index.
- The new section lists the rejected forms (`IfNotExists`, arithmetic, collection helpers, assigning the index property, a typed dynamic field named like an index or source attribute, a write condition on a blind-indexed property) and says that a string `Set("SET ...")` expression is not maintained.

### Newly Documented: the `DateTimeEnforcement` setting (accepted and validated, no effect yet)
**Affected pages:** `docs/reference/AttributeReference.md` (new section "DateTimeEnforcement", new property rows), `docs/core-features/datetime-kind-guide.md` (new section "Enforcement Modes"), `docs/core-features/EntityDefinition.md`, `docs/diagnostics/DYNDB/DYNDB156.md`, `docs/diagnostics/DYNDB/DYNDB157.md`, `docs/diagnostics/README.md`
- `DateTimeEnforcement { Lenient, Declared, Strict }` is a named argument of `[DynamoDbAttribute]`, `[DynamoDbTable]`, `[DynamoDbEntity]` and `[Extracted]`. The mode of a property is the argument on the property, else the argument on its entity, else `Lenient`; the presence of the argument decides, and a nested `[DynamoDbEntity]` type uses its own setting.
- `[Extracted]` also takes `DateTimeKind`, the declared kind of a `DateTime` key component. It is an assertion and never converts the value.
- This version validates the setting and does not act on it: the generated code, the stored text and the other build messages are the same for every mode. The pages say so.
- `DYNDB156` (a value that is not a member of the enum) and `DYNDB157` (the argument on a property where it has no effect) are errors in every mode.
- `DateTimeKind` on `[DynamoDbAttribute]` is listed in the property table of the attribute reference, with the note that it has no effect on `DateTimeOffset`, `DateOnly` and `TimeOnly`.
## [2026-12-11]
### Corrected Behavior: `[BlindIndex]` is written by the generated mapper, and the write path is documented
**Affected pages:** `docs/reference/AttributeReference.md` (`[BlindIndex]`), `docs/reference/BlindIndexSpecification.md` (new section "Writing a blind index in .NET"), `docs/diagnostics/BIDX/BIDX001.md` to `BIDX011.md`, `docs/INDEX.md`, `.kiro/steering/fluentdynamodb.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`, `Oproto.FluentDynamoDb.Encryption.Kms/IMPLEMENTATION_STATUS.md`, and the XML documentation of `BlindIndexAttribute`, `BlindIndexMetadata` and `PropertyMetadata.BlindIndex` / `BoundBlindIndexes`
- The pages said that `[BlindIndex]` is validated and has no effect at run time, that the generator emits no code for it and that the metadata does not carry it. That is no longer true. For a valid declaration the generated `ToDynamoDbAsync` writes the index (lowercase hex, no prefix) after the source is encrypted, on `Put`, a put in a transaction and a put in a batch. The index property reads back `null`, is sensitive, and is not in the update model. `PropertyMetadata.BlindIndex` and `BoundBlindIndexes` are set. The entity (and a projection that lists the source) implements `IBlindIndexSource`.
- The pages now say what still does not work: an `Update` of the source does not maintain the index, no query or filter uses it, and a raw item, a prebuilt request, a raw batch or transaction request, PartiQL and `DynamicTable` do not maintain it.
- New section "Writing a blind index in .NET": which writes carry the index, the order (after the encryption, per index, in declaration order), the tenant at the time of the write (for a batch or a transaction, at execution), no attribute and no hasher call for a `null` or empty source, the configuration errors and the sanitized errors, and what happens to the exception and the log line when the DynamoDB call fails (item attributes removed in place, replacement only when a sent text remains, the cases that are not covered).

### Corrected Behavior: lambda conditions and update values on a `[TimeToLive]` property

**Affected pages:** `docs/advanced-topics/AdvancedTypes.md`, `docs/reference/DataMigration.md` (new group 7), `.kiro/steering/fluentdynamodb.md`

- A `[TimeToLive]` property is compared with and assigned as Unix epoch seconds in an `N` attribute, the form a Put writes. A `DateTime`, `DateTime?`, `DateTimeOffset` or `DateTimeOffset?` value is converted the way the mapper converts it, a `Format` or `DateTimeKind` on the property is ignored, and the conversion has no range check. The pages did not say how a TTL property is used in a lambda.
- `DataMigration.md` gains group 7: how to find (`attribute_type(#ttl, :string)`) and repair items whose TTL attribute an update of 1.1.1 wrote as ISO text.

### Corrected Behavior: a property compared with a nullable value of its own type is formatted

**Affected pages:** `docs/core-features/LinqExpressions.md`, `.kiro/steering/fluentdynamodb.md`

- The `Format` of a property applies to a nullable value of the property type (`x.Count == nullableCount`) as it does to a value that is not nullable, for a number, `DateTimeOffset`, `DateOnly` and `TimeOnly` property. A `byte`, `sbyte`, `short` or `ushort` property compared with a nullable value is the exception that the pages now state.
- An `enum?` property with a `Format` is formatted when it is compared with an `enum?` value, an enum local or an enum constant.
- An `enum` property (not nullable) compared with an enum local or constant does not apply the `Format`, and the pages now say so.

### Newly Documented: `Between` on a nullable value type property

**Affected pages:** `docs/core-features/LinqExpressions.md`, `.kiro/steering/fluentdynamodb.md`

- `x.SeenAt.Between(from, to)` works for `DateTime?`, `int?`, `decimal?` and other nullable value types; the bounds are not nullable. The overload for a property that is not nullable is unchanged.
### Corrected Behavior: one set of rules for a discriminator pattern in the entity, the stream mapper, the projection mapper and the router
**Affected pages:** `docs/reference/DiscriminatorPatternMatching.md` (new specification page), `docs/advanced-topics/Discriminators.md`, `docs/advanced-topics/StreamConversion.md`, `docs/core-features/EntityDefinition.md`, `docs/diagnostics/DISC/DISC003.md`, `.kiro/steering/fluentdynamodb.md`, XML documentation of `DiscriminatorStreamProcessorBuilder.For<T>(pattern)`
- The pages said that a wildcard in the stream mapper, the projection mapper and `table.OnStream(record).For<T>()` "may match no text" in every position, and that `MatchesEntity` follows another rule (or said nothing about it). All four places follow the same rules now, and the specification page defines them: the literal parts appear in the order of the pattern without overlap; a wildcard may match no text (`INVOICE##LINE#1` matches `INVOICE#*#LINE#*`), except next to a part that is also written inside the first part, where it needs at least one character (`EMPLOYEE#abc#` matches `EMPLOYEE#*#`, `EMPLOYEE##` does not; `A*A` does not match `AA`); a pattern that ends with a literal needs a key that ends with that literal (`USER#*#PROFILE` does not match `USER#42#PROFILE#BACKUP`).
- `DISC003.md` said the wildcard matches "zero or more characters". It matches any text, including no text, with the exception above.
- `Discriminators.md` (Generated Exclusion Guards): the guard of the less specific entity fires exactly when the item matches the more specific pattern under these rules, not when the item only contains a literal of it. `INVOICE#LINE#1` is claimed by `INVOICE#*`, not by `INVOICE#*#LINE#*`. Two entities of the same specificity (the same sort key pattern and cross-key patterns that both match an item) have no guard against each other, and both claim such an item.
## [2026-12-10]
### Newly Documented: the stored format of date and time values
**Affected pages:** `docs/reference/StoredFormats.md` (new), `docs/core-features/datetime-kind-guide.md`, `docs/core-features/EntityDefinition.md`, `docs/README.md`, `docs/reference/README.md`, `docs/reference/BlindIndexSpecification.md`
- New shared page `StoredFormats.md` lists the DynamoDB type and the text that a `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, a `[TimeToLive]` property, an `[Encrypted]` `DateTime` and a `DateTime` in a key are stored as, and what a read returns for each declared kind. It is written for clients that are not .NET and for anyone who needs to know what a `Kind` does.
- It documents, with the example values of each case, that a declared kind converts before a `Format` runs, that a format without a zone drops it (the stored date is the UTC date for a declared `Utc`), and that the formats `u`, `r`, `R`, a bare or quoted `Z` and a quoted `GMT` write a UTC designator for a `Local` or `Unspecified` clock without converting it, `U` converts to UTC and writes no zone, and `zzz` on an `Unspecified` value writes the offset of the machine.
- It documents that a `DateTime` component of a key is the clock of the value with a literal `Z` and no conversion (also with a format specifier), that the key-text helpers `GetPartitionKey()` and `GetSortKey()` of a bare `DateTime` key label the value that was read with a `Z` that is true only for a key declared `Utc`, that DynamoDB compares text by bytes so text with different zone designators does not sort by instant, and which values have no property and are written as they are (a format string, PartiQL parameters, one element of a list in an update, dynamic fields).
- It documents that a list element with no declared kind keeps the kind of its text (`Z` gives `Utc`, an offset gives the UTC instant), where a scalar property with no declared kind drops the offset, and that a `[TimeToLive]` value before 1970 is rejected with `DynamoDbMappingException`.
- The kind guide, `EntityDefinition.md` and `BlindIndexSpecification.md` link to it, and `docs/README.md` and `docs/reference/README.md` list it in the reference section.
### Corrected Behavior: adding a `DateTimeKind` to an existing property is not free of consequences
**Affected pages:** `docs/core-features/datetime-kind-guide.md`
- The migration steps said that no data migration is needed because the declared kind only affects new data and the `Kind` on read. A declared kind also converts the values that are written from then on and decides how every stored text is read: a text without a zone is taken as a UTC clock for a declared `Utc`, so stored local clocks read wrong by the offset of the zone, and a column that holds `Z` text and offset text does not sort by instant. The step now says to check the stored text first and links the stored-formats page.
### Newly Documented: the `[BlindIndex]` attribute and the BIDX diagnostics
**Affected pages:** `docs/reference/AttributeReference.md` (new section `[BlindIndex]`), `docs/diagnostics/BIDX/BIDX001.md` to `BIDX011.md` (new), `docs/diagnostics/README.md`, `docs/INDEX.md`
- New section for the attribute and its named properties (`Source`, `KeyVersion` default 1, `Provider`, `Normalization`, `Bits` default 256), with the validation rules and the diagnostics that report them. The section and every page say that the attribute is validated and has no effect at run time in this version: the generator emits no code for it, so the index is not written and no search uses it. The pages for searching and writing are not written yet.
- New diagnostic family `BIDX` (`BIDX001` to `BIDX011`) in the numbering table and the index of `docs/diagnostics/README.md`. `BIDX003` is an error: the source of a blind index must be `[Encrypted]`. `BIDX006` ("a `[BlindIndex]` needs a `Source` in this version") is reserved for a later form without a source and will be removed with it. `BIDX008` is reported by an analyzer. The diagnostics reference now has 163 codes.
- An argument of `[BlindIndex]` that cannot be read as a constant is `BIDX006` (`Source`) or `BIDX005` (`KeyVersion`, `Provider`, `Normalization`, `Bits`), never `DYNDB159`.
### Newly Documented: the KMS profile of the blind index
**Affected pages:** `docs/reference/BlindIndexSpecification.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md` (new section "Blind Index With KMS"), `Oproto.FluentDynamoDb.Encryption.Kms/IMPLEMENTATION_STATUS.md`
- Profile K of the specification now says how AWS KMS computes the MAC (`GenerateMac`, `HMAC_SHA_256`, key spec `HMAC_256`), that the mapping from (key version, tenant) to a KMS key must name a fixed key (a key id or key ARN, never an alias, because retargeting an alias makes the stored values unsearchable), that the mapping must not change to a key with different material for a key version, and what a non-.NET writer needs (the mapping, `kms:GenerateMac`, the message). The claim that KMS equals a local HMAC with the same key material rests on the KMS documentation and is stated as not verified by a test.
- The KMS package README describes `KmsBlindIndexHasher`, the two shipped resolvers, what KMS receives (the message with the normalized value), the one call per hash, that no latency, throughput or price was measured, the failure messages and the cancellation rule. `IMPLEMENTATION_STATUS.md` lists what is implemented and what is not verified.
### Newly Documented: the blind index algorithm and its stored format
**Affected pages:** `docs/reference/BlindIndexSpecification.md` (new), `docs/reference/README.md`, `docs/README.md`
- New page with the rules that a client in any language follows to write and search the same stored text as the library: the inputs (key version, tenant id, index attribute name, normalizer, `bits`, value), the canonical tenant id (null, empty and white space only are the same as no tenant), the five normalizers by code point, the HMAC message, the HKDF-SHA-256 key derivation of the local profile, truncation and the lowercase hexadecimal stored text (no version prefix), the order of the checks, the vector tables and the file `test-vectors.json`. It also shows `BlindIndexAlgorithm`, `LocalBlindIndexHasher` and `FluentDynamoDbOptions.WithBlindIndex` computing vectors V01, V02, V04, V08 and V18.
### Corrected Behavior: `GeoLocation.ToString()` and `GeoBoundingBox.ToString()` write the coordinates with the invariant culture
**Affected pages:** XML documentation of `GeoLocation.ToString()` (`Oproto.FluentDynamoDb.Geospatial/GeoLocation.cs`) and `GeoBoundingBox.ToString()` (`Oproto.FluentDynamoDb.Geospatial/GeoBoundingBox.cs`). No page under `docs/` or the README shows the text of a location.
- `GeoLocation.ToString()` returned the latitude and longitude in the culture of the current thread: in a decimal-comma culture (de-DE, fr-FR) `new GeoLocation(52.5, 13.4)` gave `52,5,13,4`, which cannot be split back into two numbers. It returns `52.5,13.4` in every culture, with `.` as the decimal point and the hyphen-minus for a negative number. The `<returns>` comment now says the coordinates are written with the invariant culture.
- `GeoBoundingBox.ToString()` (`SW: {Southwest}, NE: {Northeast}`) is built from `GeoLocation.ToString()` and has the same change: its two corners are invariant text in every culture. Its code and XML documentation did not change.
### Corrected Behavior: a value assigned to an `[Encrypted]` member of a nested map in an update
**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/core-features/MapsAndLists.md`, `docs/reference/DataMigration.md`, `.kiro/steering/fluentdynamodb.md`
- Newly documented: a nested type with an `[Encrypted]` member is not supported (`Put` and reads of the entity fail), and an update that assigns a value to such a member through a nested path throws `UnsupportedExpressionException` naming the path. Before, the update stored the value in clear text. `null`, `Remove()` and `NoUpdate()` work. The guide says to keep the sensitive value in an `[Encrypted]` property of the entity.
- Newly documented: an update that assigns, appends, prepends or sets a nested entity as a list element (`Lines = new List<Line> { ... }`, `Append`, `Prepend`, `AppendRange`, `PrependRange`, `ListAppend`, `SetAt`, or a value of a `Dictionary<string, object>`) throws `UnsupportedExpressionException` naming the element type, for every element type. Before, the element was stored as its `ToString()` text (the type name, or the text of an override). Write such items with `Put`.
- Newly documented: `DataMigration.md` section 5 finds items that an update of 1.1.1 stored with such a member in clear text and rewrites them: change the entity shape to a top-level `[Encrypted]` property, read the raw item, set the property and write the entity with `Put`.

### Newly Documented: decimal list elements, geospatial coordinates and blob content of a number
**Affected pages:** `docs/reference/DataMigration.md`
- The "What Needs Nothing" list names `decimal`, `double` and `float` list elements, the coordinates of `[StoreCoordinates]` and the geohash, S2 and H3 text: the stored text did not change from 1.1.1. It also says that a decimal-comma process on 1.1.1 read `10.5` as `105`, so values that it read and wrote back cannot be found from the stored text.
- New group 6 describes the S3 object of a `BlobData<T>` number that a process wrote without a JSON serializer: which types and cultures change (a decimal comma or U+066B, a minus sign other than the hyphen-minus, and positive and negative infinity in every culture including en-US and en-GB, and a localized NaN), how to detect text that is not in the invariant form, how to rewrite it with the numeric type of the property (`double.MaxValue`, `Int128`, `BigInteger`, infinity and NaN included), and what a JSON serializer can read afterwards (a `Complex` is not loadable in the old or the new text; `Infinity` and `NaN` load with Newtonsoft.Json only).
## [2026-12-09]

### Corrected Behavior: the attribute name of a nested update path is the `[DynamoDbAttribute]` name

**Affected pages:** `docs/core-features/MapsAndLists.md`, `.kiro/steering/fluentdynamodb.md`

- Corrected: the pages said that a nested update path (`Meta = new MetaUpdateModel { ViewCount = 1 }`, `x.Meta.Keywords.Append("a")`) addresses a nested member by the camel-case form of the C# member name, and told the reader to give the nested member a `[DynamoDbAttribute]` name of that form. The path uses the `[DynamoDbAttribute]` name of the nested property, the name a `Put` writes, and a `DateTime` assigned into a nested member gets its declared `DateTimeKind` and `Format`.

## [2026-12-09]

### Corrected Behavior: `DateTimeKind` and `Format` of `[DynamoDbAttribute]` are read as constants, and DYNDB159 covers them

**Affected pages:** `docs/diagnostics/DYNDB/DYNDB159.md`

- Corrected: the page said that `Format` and `DateTimeKind` of `[DynamoDbAttribute]` are not covered by DYNDB159 and need a literal or an `Enum.Member` expression. They are read as constants like the other arguments (a `const` field, `using static`, a cast, a parenthesized value, a concatenation or an interpolation of constants), and an argument that is not a readable constant is DYNDB159.

## [2026-12-09]

### Corrected Behavior: conditions, filters, key conditions and update values apply the declared `DateTimeKind`

**Affected pages:** `docs/core-features/datetime-kind-guide.md`

- Newly documented: a lambda condition, filter, key condition (including a GSI or LSI sort key) and update value converts a `DateTime` to the declared `DateTimeKind` and then applies the `Format`, the same order a Put uses. Before, the kind guide described only the Put and the read, and the lambda translators wrote the value as it was.
- The values of a format string (`Where("ts = {0}", value)`), of PartiQL parameters and of `WithValue` have no property and are written as they are.
- A `DateTime?` value compared with a `DateTime` property (`x.Ts >= since`) is converted like a `DateTime` value.
- Corrected: the page said that the elements of a `List<DateTime>` and the values of a `Dictionary<string, DateTime>` are not converted by a Put or by an update. Since #380 and #385 a Put and a whole-value `Set` convert them (declared kind, then `Format`), and a whole list or dictionary in a condition is converted the same way. An empty list or dictionary in a condition is the attribute that a Put and a whole-value `Set` write for it: `== empty` also matches an item without the attribute, `!= empty` needs an attribute that holds elements. A `[JsonBlob]` list or dictionary is stored as one JSON string and is not converted in a condition, on a builder typed on the entity or on a projection of it. One element of a list in a condition or an update (`x.Slots[0] == value`, `Append`, `SetAt`) and one value of a dictionary are not converted.
## [2026-12-09]
### Corrected Behavior: a projection of an entity with errors, and diagnostics DYNDB160 and DYNDB161
**Affected pages:** `docs/diagnostics/FDDB/FDDB060.md`, `docs/diagnostics/DYNDB/DYNDB139.md`, `docs/diagnostics/DYNDB/DYNDB160.md`, `docs/diagnostics/DYNDB/DYNDB161.md`, `docs/diagnostics/README.md`, `docs/TroubleshootingGuide.md`, `docs/core-features/ProjectionModels.md`, `.kiro/steering/fluentdynamodb.md`
- Corrected: `FDDB060` no longer covers a source entity that has an error of its own (for example DYNDB001 or DYNDB136). That case is `DYNDB160`. `FDDB060` is for a type that does not exist or is not an entity.
- Corrected: `DYNDB139` covers a bare `[RelatedEntity]` (no sort key pattern) too, not only `[DynamoDbMap]` and `[RelatedEntity]` with a pattern.
- Newly documented: `DYNDB160` (projection source entity has errors) and `DYNDB161` (an index with `[UseProjection]` of a projection that has errors is generated without it). The diagnostics reference lists 152 codes.
## [2026-12-09]
### Newly Documented: a backslash, a quote or a brace in a `Format` or key specifier
**Affected pages:** `docs/core-features/format-strings-guide.md`, `.kiro/steering/fluentdynamodb.md`
- Newly documented: the text of a `Format` or of a computed key specifier is the format string itself, in a regular or a verbatim string literal (`"yyyy-MM-ddTHH:mm:ss\\Z"` and `@"yyyy-MM-ddTHH:mm:ss\Z"` are one format). The new section "Literal Characters in a Format" shows it for `DateTime` and `TimeOnly`.
## [2026-12-09]
### Newly Documented: `DateTimeKind` and `Format` apply to the elements of a `List<DateTime>` and the values of a `Dictionary<string, DateTime>`
**Affected pages:** `docs/core-features/datetime-kind-guide.md`
- Newly documented: the declared `DateTimeKind` and `Format` of a list or dictionary property apply to every element or value, on write and on read, as they do for a scalar `DateTime` property. A list element with no declared kind keeps the kind of its text, and an offset in the text no longer depends on the machine's time zone.
- Newly documented: `HashSet<DateTime>` and a nullable element or value are not supported (`DYNDB106`, `DYNDB134`).
## [2026-12-09]
### Corrected Behavior: how a `DateTime` property reads a stored text, and `Format = "o"`
**Affected pages:** `docs/core-features/datetime-kind-guide.md`, `docs/core-features/format-strings-guide.md`
- Corrected: a property with no declared `DateTimeKind` returns the date and time that the stored text holds with `DateTimeKind.Unspecified`, in every time zone. The guide said that it parses with `DateTimeStyles.RoundtripKind`, which converts a text with an offset to the local time of the machine.
- Corrected: a property with `Format = "o"` reads any ISO 8601 round-trip text (any number of fraction digits, `Z`, an offset or no zone). The guide recommends `Format = "o"` and did not say that the reader needed exactly seven fraction digits.
- Newly documented: the table "What a stored text becomes" (declared kind by `Z`, offset and no zone).
## [2026-12-09]
### Newly Documented: assigning a whole dictionary in an update, and migrating the old list of strings
**Affected pages:** `docs/core-features/MapsAndLists.md`, `docs/reference/DataMigration.md`, `.kiro/steering/fluentdynamodb.md`
- Newly documented: an update that assigns a whole `Dictionary<string, T>` stores a map (`M`) with the values converted as a Put converts them, an empty dictionary stores `NULL`, and a value type that the mapper cannot store as a map throws `UnsupportedExpressionException`.
- Newly documented: `DataMigration.md` section 4 describes the `L` of `"[key, value]"` strings that an update wrote under 1.1.1 for a `Dictionary<string, string>` or `Dictionary<string, object>`, how to detect it and how to rewrite it.
## [2026-12-09]

### Corrected Behavior: PartiQL statements take `{0}`, not `?`

**Affected pages:** `docs/core-features/FluentResults.md`, `.kiro/steering/fluentdynamodb.md`, `docs/advanced-topics/PartiQL.md`, `Oproto.FluentDynamoDb.FluentResults/README.md`

- `ExecutePartiQL(statement, params object[])` and `WithStatement(statement, params object[])` replace the placeholders `{0}`, `{1}` and `{0:o}` in the statement with PartiQL `?` parameters. A statement that already contains `?` sends no parameter, and DynamoDB rejects it with "Number of parameters in request and statement don't match".
- Old: `table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = ?", userId)`. New: `table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", userId)`. The same holds for the INSERT, UPDATE, DELETE and batch PartiQL examples, and for the XML documentation comments of `ToListAsyncResult` and `ExecuteAsyncResult` on the PartiQL builder.
- `docs/advanced-topics/PartiQL.md` says that each `{n}` is sent as a statement parameter.

## [2026-12-09]
### Corrected Behavior: the stream mapper reads nested entities, dictionaries, JSON blobs, `GeoLocation` and dynamic fields
**Affected pages:** `docs/advanced-topics/StreamConversion.md`, `docs/diagnostics/DYNDB/DYNDB131.md`, `.kiro/steering/fluentdynamodb.md`, `docs/advanced-topics/README.md`, `Oproto.FluentDynamoDb.Streams/README.md`
- A nested `[DynamoDbMap]` entity, a list of nested entities, a `Dictionary<string, T>` of another `T` than `string`, a `[JsonBlob]`, a `GeoLocation` and `[EnableDynamicFields]` are read by the stream mapper. They were documented as not read (reported with `DYNDB131`). Only `[BlobStorage]`, a `GeoLocation` without the geospatial package and the unsupported element types and formats are still reported.
- Newly documented: the mapper overloads that take `FluentDynamoDbOptions` (`FromDynamoDbStream(image, options)`, `FromStreamImage(record, useNewImage, options)` and the async forms) and `WithOptions(FluentDynamoDbOptions)` on `Process<T>()`, `DiscriminatorStreamProcessorBuilder` and `For<T>()`. A `[JsonBlob]` needs the options; nested entities do not.
- The XML documentation comment of `GenerateStreamConversionAttribute` lists the shapes that are read and the one that is not read.


## [2026-12-08]

### Corrected Behavior: Kms package README and implementation status

**Affected pages:** `Oproto.FluentDynamoDb.Encryption.Kms/README.md` (the NuGet page), `Oproto.FluentDynamoDb.Encryption.Kms/IMPLEMENTATION_STATUS.md`

- Encryption and decryption latency and throughput have no figures. The KMS calls dominate; the added time depends on the region of the key, the network and KMS throttling. The keyring cache saves keyring objects, not KMS calls.
- The encryption context id set through `DynamoDbOperationContext.EncryptionContextId` is not cleared when a request completes. It lives in an `AsyncLocal`, is visible in the async flow that set it and in the flows started from it, and ends with that flow. `DynamoDbOperationContext.Clear()` resets it earlier.
- The links from the README to `docs/` pages and to `IMPLEMENTATION_STATUS.md` are absolute GitHub URLs on `main`, because relative links do not resolve on nuget.org.
- `IKmsKeyResolver` is not unchanged: `ResolveKeyId` became `ResolveKeyIdAsync(contextId, keyAlias = null, cancellationToken = default)`. `FieldEncryptionContext` and `FieldEncryptionException` gained `KeyAlias`. `IFieldEncryptor` keeps its members.
- Five property-based tests (round trip, ciphertext shape, context preservation and mismatch, tenant isolation of ciphertext) need AWS KMS access and are skipped. The statement that all property-based tests pass is corrected.

## [2026-12-08]

### New Feature Documentation: analyzer `DYNDB147` for the sync read of an `[Encrypted]` or `[BlobStorage]` entity

**Affected pages:** `docs/diagnostics/DYNDB/DYNDB147.md`, `docs/diagnostics/README.md`, `docs/core-features/encryption-guide.md`, `docs/core-features/BatchOperations.md`, `docs/core-features/Transactions.md`, `docs/advanced-topics/PartiQL.md`

- A call of a sync response accessor (`GetItem`, `GetItems`, `GetItemsRange`, `GetEntities`, `GetFirstEntity`, `DeserializeRawItem`, `DeserializeRawItems`, `DeserializePreOperationValue`, `DeserializePostOperationValue`) with an entity that has an `[Encrypted]` or `[BlobStorage]` property is a build warning, `DYNDB147`, that names the async twin. The diagnostics reference has a page for it, and the pages that describe the async twins mention it.
- The rule: the type argument is a `[DynamoDbTable]` class with such a property declared on it. A call whose type argument is a type parameter is not analyzed and still throws at run time. `.editorconfig` can raise the severity to error.

### Corrected Behavior: members of a nested map can be read in update lambdas
**Affected pages:** `docs/core-features/MapsAndLists.md`, `.kiro/steering/fluentdynamodb.md`
- Corrected: nested map properties are no longer assignment-only in update lambdas. `Set(x => x.Meta.Keywords.Append("a"))` (also `Prepend`, `AppendRange`, `PrependRange`, `SetAt`, `RemoveAt`, set `Add` and `Delete`) is valid, and the nested update model takes `Counter = x.Meta.Counter + 1` (`SET #meta.#counter = #meta.#counter + :v0`), `Counter = x.Meta.Counter.Add(1)` (`ADD #meta.#counter :v0`), `Note = x.Meta.Note.Remove()` and `Keywords = x.Meta.Keywords.Append("a")`. A nested update model reads the member that it assigns. A numeric `Add` on a nested member is also valid as the whole body of `Set` (`Set(x => x.Meta.Counter.Add(1))`); on a top-level property it still needs the object initializer. An arithmetic, `Add`, `Delete` or list operation on a nested member that is `[Encrypted]` throws `UnsupportedExpressionException`.
- Removed: the statements that `x.Meta.Keywords.Append("a")` and `x.Meta.Counter + 1` fail with CS1061, that list and set operations work on top-level properties only, and that a nested counter can only be set to a known value ("Counter in a Nested Object" now shows arithmetic, `Add` and `IfNotExists`).
- Newly documented: nested paths use the camel-case form of the C# member name as the attribute name, for assignment and for reads.
### Newly Documented: attribute arguments can be constants, and diagnostic DYNDB159
**Affected pages:** `docs/diagnostics/DYNDB/DYNDB159.md`, `docs/diagnostics/README.md`
- Newly documented: the generator reads the arguments of its attributes as compile-time constants (a literal, a `const` field, `nameof`, a concatenation, a static import, a cast), so `[GenerateEntityProperty(Name = Names.Plural)]` and `[PartitionKey(Prefix = Names.Order)]` work like the literal form. `Format` and `DateTimeKind` of `[DynamoDbAttribute]` are the exception until [#379](https://github.com/oproto/fluent-dynamodb/issues/379).
- Newly documented: `DYNDB159` (warning) names an argument that cannot be read as a constant (a `static readonly` field, an enum value that the enum does not define). The diagnostics reference lists 150 codes.
## [2026-12-07]
### Corrected Behavior: `[Encrypted] byte[]` is supported in update expressions and in the stream mapper
**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/core-features/ExpressionBasedUpdates.md`, `docs/core-features/LinqExpressions.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `docs/advanced-topics/StreamConversion.md`, `docs/diagnostics/DYNDB/DYNDB131.md`, `.kiro/steering/fluentdynamodb.md`
- The pages said that an update expression cannot assign an `[Encrypted]` `byte[]` and that the stream mapper does not read one. An update assigns the bytes and encrypts them like `Put` (ciphertext in `B`, an empty array encrypted as zero bytes, `null` sent as `NULL`), and `FromStreamImageAsync` and `FromDynamoDbStreamAsync` decrypt it to the original bytes. Only an `[Encrypted]` collection is still rejected in an update expression and still reported with `DYNDB131`.

## [2026-12-07]
### Corrected Behavior: `Process<T>()` decrypts with `WithFieldEncryptor`
**Affected pages:** `docs/advanced-topics/StreamConversion.md`, `docs/core-features/encryption-guide.md`, `.kiro/steering/fluentdynamodb.md`, `Oproto.FluentDynamoDb.Streams/README.md`, XML documentation of `GenerateStreamConversionAttribute`
- The pages said that the `Process<T>()` pipeline does not decrypt and that the handler must call `FromStreamImageAsync`. The pipeline decrypts an entity with `[Encrypted]` properties when the encryptor is given with `WithFieldEncryptor(IFieldEncryptor)` on `Process<T>()`, on the discriminator builder (`Process().WithDiscriminator(...)`, `table.OnStream(record)`) or on a `For<T>()` registration.
- Without an encryptor the pipeline throws a `StreamDeserializationException` whose message asks for `WithFieldEncryptor`.

## [2026-12-07]
### Corrected Behavior: batch get, transaction get, PartiQL and the operation context read `[Encrypted]` and `[BlobStorage]` entities
**Affected pages:** `docs/core-features/BatchOperations.md`, `docs/core-features/Transactions.md`, `docs/advanced-topics/PartiQL.md`, `docs/core-features/encryption-guide.md`
- The encryption guide said that batch get, transaction get and PartiQL cannot read an `[Encrypted]` entity. They can: `ExecuteAndMapAsync` and `ToListAsync()` read it with no change in user code, and the response types have async twins (`GetItemAsync<T>`, `GetItemsAsync<T>`, `GetItemsRangeAsync<T>`, `CompoundEntityResult.GetEntitiesAsync<T>`, `GetFirstEntityAsync<T>`, `OperationContextData.DeserializeRawItemAsync<T>(options)` and the other three `Deserialize*Async` methods).
- The sync methods stay for entities without `[Encrypted]` or `[BlobStorage]` properties. For an entity that needs the async twin, the sync method throws an exception whose message names the twin.
## [2026-12-07]

### Corrected Behavior: failures of `[Sensitive]` and `[Encrypted]` properties no longer carry the value

**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `docs/advanced-topics/AdvancedTypes.md`, `docs/advanced-topics/StreamConversion.md`, `docs/core-features/Transactions.md`, `.kiro/steering/fluentdynamodb.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`

- The statement that no diagnostic output of `IDynamoDbLogger` holds a sensitive value now also holds for a cancelled decrypt (an `OperationCanceledException` that names the property), a property setter that throws while a decrypted value is assigned (a `FormatException` that names the property and the type), a failed `IFieldEncryptor.EncryptAsync` (a `FieldEncryptionException` that names the property and the type of the cause, no inner exception) and the sort key of a related child item whose own sort key is sensitive.
- For a `[Sensitive]` or `[Encrypted]` blob, and a blob under a `[Sensitive]` partition or sort key, the upload, cleanup, delete and generated write paths log `[redacted]` in place of the reference key and the type name of the cause in place of its message. `BlobStorageException.ReferenceKey` is `null`.
- The stream mapper throws a `FormatException` (not a `DynamoDbMappingException`) for a `[Sensitive]` property whose stored value does not parse with its `Format`.
- A failed `IFieldEncryptor.EncryptAsync` on a write is an `Oproto.FluentDynamoDb.Mapping.FieldEncryptionException` with no inner exception (`PutAsync` wraps it in a `DynamoDbMappingException`), not the `Oproto.FluentDynamoDb.Encryption.Kms.FieldEncryptionException`. The error-handling sections of `Oproto.FluentDynamoDb.Encryption.Kms/README.md` and `docs/advanced-topics/FieldLevelSecurity.md` showed `catch (DynamoDbMappingException ex) when (ex.InnerException is Kms.FieldEncryptionException)` (README) and `catch (Kms.FieldEncryptionException)` around `Put(...).PutAsync()` (page). The Kms exception is now shown only where the encryptor is called directly.

### Corrected Behavior: existence and null checks on an `[Encrypted]` property

**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/core-features/LinqExpressions.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `docs/core-features/ProjectionModels.md`, `.kiro/steering/fluentdynamodb.md`

- `AttributeExists()`, `AttributeNotExists()` and a comparison with `null` are allowed only on the `[Encrypted]` property itself (`x.Ssn`, `x.Profile.TaxId`), not on a member or element of it (`x.Ssn.Length.AttributeNotExists()`, `x.Where.SpatialIndex == null`, `x.Tags[0] == null`). Those throw `UnsupportedExpressionException`, because the attribute is stored as one block of ciphertext and DynamoDB has no member inside it. The pages used to say that the three checks are allowed on an encrypted property without that limit.

### Newly Documented: names of accessor and index properties
**Affected pages:** `docs/advanced-topics/TableGenerationCustomization.md`, `docs/diagnostics/DYNDB/DYNDB146.md`
- The accessor property name (`[GenerateEntityProperty(Name = ...)]` or the class name with an `s`) and the index property name must differ from the fixed members of the generated table class and from each other. A clash is error DYNDB146.

### Corrected Behavior: interface collections and unmapped properties
**Affected pages:** `docs/core-features/MapsAndLists.md`, `docs/advanced-topics/StreamConversion.md`, `docs/diagnostics/DYNDB/DYNDB009.md`, `docs/TroubleshootingGuide.md`
- `IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>` (stored as a list) and `ISet<T>`, `IReadOnlySet<T>` (stored as a set) are supported entity property types, as `List<T>` and `HashSet<T>`. The pages said that they were rejected with DYNDB009 or did not compile in the entity mapper.
- A property without `[DynamoDbAttribute]` is not validated: no DYNDB009 (and no DYNDB106 for a set) is reported for it. A mapped property of an unsupported type still stops generation.

### Corrected Behavior: key attribute type of a number key with a `Format`
**Affected pages:** `docs/core-features/format-strings-guide.md` ("Integer Formats")
- A number with a `Format` is stored as a string (`S`), also as a table key or an index key: `CreateTableAsync` and the key metadata declare `S` for it, and `N` for a number without a `Format` (an `sbyte` is a number).

### Corrected Behavior: `Format` on a type that has no format string
**Affected pages:** `docs/core-features/format-strings-guide.md` (Troubleshooting), `docs/diagnostics/DYNDB/DYNDB145.md`
- The Troubleshooting entry "Type Mismatch" showed a runtime `FormatException` for `Format = "F2"` on a `string` and said that format strings work with `IFormattable` types. A `Format` on a `string`, `Guid`, `Ulid`, `bool` or `byte[]` is build error `DYNDB145` (as `char` and `TimeSpan` are `DYNDB128`); the types that take a format are numbers, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` and enums.

### Corrected Behavior: discriminator patterns with an inner wildcard

**Affected pages:** `docs/advanced-topics/StreamConversion.md`, `docs/advanced-topics/Discriminators.md`

- `StreamConversion.md` said that with an inner wildcard (`INVOICE#*#LINE#*`) every part "must be contained" and that the order of the inner parts is not checked. The stream mapper, the projection mapper and `table.OnStream(record).For<T>()` match such a pattern with the literal parts in the order of the pattern without overlap (`INVOICE#LINE#1` does not match `INVOICE#*#LINE#*`, `INVOICE##LINE#1` does). The rule for an empty wildcard and for the end of the key is the one of the entry of 2026-12-11 below, not a strict glob.
- `Discriminators.md` documents the same rule, and that every discriminator comparison is ordinal.
## [2026-12-07]
### Corrected Behavior: the `Oproto.FluentDynamoDb.Encryption.Kms` README
**Affected pages:** `Oproto.FluentDynamoDb.Encryption.Kms/README.md`, `Oproto.FluentDynamoDb.Encryption.Kms/IMPLEMENTATION_STATUS.md`
- The KMS key is chosen by the `IKmsKeyResolver` (`DefaultKmsKeyResolver(defaultKeyId, contextKeyMap, aliasKeyMap)`, alias first, then context, then default). `AwsEncryptionSdkOptions.DefaultKeyId` and `ContextKeyMap` are not read by the encryptor; only `EnableCaching` and `Algorithm` are.
- `IKmsKeyResolver` is `Task<string> ResolveKeyIdAsync(string? contextId, string? keyAlias = null, CancellationToken cancellationToken = default)`. The README showed `string ResolveKeyId(string? contextId)`.
- `[Encrypted(KeyAlias = "...")]` is the per-property key setting. `[Encrypted(CacheTtlSeconds = ...)]` is passed to the encryptor in `FieldEncryptionContext` and `AwsEncryptionSdkFieldEncryptor` ignores it, because the AWS Encryption SDK for .NET has no data key cache. `EnableCaching` caches keyring objects only and does not reduce KMS calls.
- The package uses `AWS.Cryptography.EncryptionSDK` v5.x, not v4.x, and needs no `Oproto.FluentDynamoDb.Attributes` package.
- Encryption context: `field` is the property name and `context` is the ambient context id when it is set. There is no `entity` key.
- Errors: `FieldEncryptionException` (`Oproto.FluentDynamoDb.Encryption.Kms`) is the inner exception of the `DynamoDbMappingException` of a write. A read keeps no encryptor exception. The warning for `[Encrypted]` without the package is `SEC001`.
- Usage: a table entity is `[DynamoDbTable]`, the encryptor is set with `FluentDynamoDbOptions.WithEncryption(...)` and passed to the table constructor, and operations are `table.Customers.PutAsync(...)` and `GetAsync(...)`.
## [2026-12-07]
### Corrected Behavior: an old encrypted `DateOnly` from an ISO short-date culture reads
**Affected pages:** `docs/core-features/encryption-guide.md` ("Items Written by an Older Version"), `docs/core-features/datetime-kind-guide.md`, `docs/reference/DataMigration.md`, `CHANGELOG.md`
- The pages said that every encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` that a Put of 1.1.1 wrote fails to read under any culture. That is true for `DateTime`, `DateTimeOffset` and `TimeOnly`. A `DateOnly` written under a culture whose short date is `yyyy-MM-dd` (sv-SE, en-CA, lt-LT, fr-CA) holds `1990-12-28`, which is the `"O"` text, and reads. A migration job skips such a value.
## [2026-12-07]
### Newly Documented: enum properties
**Affected pages:** `docs/core-features/EntityDefinition.md` (section "Enum Properties"), `docs/CodeExamples.md`, `.kiro/steering/fluentdynamodb.md`, `README.md`
- An enum is stored in an `S` attribute: the member name by default. `Format = "D"` stores the number as text in an `S` attribute, not as a number in an `N` attribute. `G` is the name and `F` the name or the flag names. Any other format on an enum or nullable enum property that is not `[Encrypted]` is DYNDB138.
- The same rule covers a nullable enum (`null` is not written), `List<enum>` and `Dictionary<string, enum>` (names, `Format` not applied), enums in a `[DynamoDbMap]` type, enum keys, and an `[Encrypted]` enum (its name is encrypted, or the text of `Format = "D"`, `G` or `F`: the `[2026-12-16]` entry on a `Format` on an `[Encrypted]` property corrects the earlier "`Format` not applied"). `HashSet<enum>` is DYNDB106.
- Reading: the name and the number text are both accepted for every enum property, names are case-sensitive, an unknown name throws `DynamoDbMappingException`, an `N` attribute is not read.
### Corrected Behavior: the entity mapper reads an enum `Format`
**Affected pages:** `docs/advanced-topics/StreamConversion.md`, `docs/core-features/ExpressionFormatting.md`
- The page said the entity mapper has no read for a `Format` on an enum. It reads `D`, `G` and `F`. The stream mapper reads none of them and reports the property (DYNDB131).
- An enum property with `Format = "D"` is stored as text, so a format-string filter compares it with `value.ToString("D")`. The `(int)` cast on the page is for a property of type `int`.
## [2026-12-07]
### Removed or Renamed: PROJ006 and FDDB062
**Affected pages:** `docs/diagnostics/PROJ/PROJ006.md`, `docs/diagnostics/FDDB/FDDB062.md`, `docs/diagnostics/README.md`, `.kiro/steering/fluentdynamodb.md`
- The pages for `PROJ006` (conflicting `[UseProjection]` attributes) and `FDDB062` (projection interface violation) are deleted: the generator never reported either ([#301](https://github.com/oproto/fluent-dynamodb/issues/301)). The index now lists 146 codes, and the README sentence that said they were never reported is removed. A projection passed to `Put`, `Update` or `Delete` is the compiler error `CS1503` or `CS0311`.
### Corrected Behavior: PROJ005 is reported, FDDB072 text
**Affected pages:** `docs/diagnostics/PROJ/PROJ005.md`, `docs/diagnostics/FDDB/FDDB072.md`, `docs/diagnostics/README.md`
- `PROJ005` is reported for `[UseProjection(typeof(T))]` when `T` is missing, is not a class, or is not a projection model. The page lists the three causes.
- `FDDB072`: the message and the description said that the Keys Only record is not generated or not used. The record `{IndexName}KeysProjection` is still generated and `Query<{IndexName}KeysProjection>()` works. Only the non-generic `Query()` returns the `[UseProjection]` type.
### Newly Documented: `ProjectedProperties` of an `Include` index, DYNDB142 to DYNDB144
**Affected pages:** `docs/diagnostics/FDDB/FDDB070.md`, `docs/diagnostics/DYNDB/DYNDB142.md`, `DYNDB143.md`, `DYNDB144.md`, `docs/diagnostics/README.md`, `docs/advanced-topics/GlobalSecondaryIndexes.md`, `docs/reference/AttributeReference.md`, `.kiro/steering/entity-patterns.md`, `.kiro/steering/fluentdynamodb.md`
- `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]` have a `ProjectedProperties` setting (`string[]`, C# property names, use `nameof`) that lists the non-key properties of an index with `ProjectionType.Include`. `CreateTableAsync` sends their attribute names as the `NonKeyAttributes` of the index. The `[GsiPartitionKey]` list wins over the `[GsiSortKey]` list, as for `Name` and `ProjectionType`.
- `FDDB070` can be cleared: list a non-key property. The page no longer says that no setting exists ([#300](https://github.com/oproto/fluent-dynamodb/issues/300)).
- `DYNDB142` (unknown property, error), `DYNDB143` (different lists on the partition key and sort key attributes, warning) and `DYNDB144` (a list on an index that is not `Include`, warning) have pages.
### Newly Documented: DYNDB141, `[RelatedEntity]` type is not an entity
**Affected pages:** `docs/diagnostics/DYNDB/DYNDB141.md`, `docs/diagnostics/README.md`, `docs/TroubleshootingGuide.md`
- The related type of a `[RelatedEntity]` with a sort key pattern (the `EntityType`, else the property type or the element type of the collection) must be an entity. A plain class is error DYNDB141 on the property and no code is generated for the entity. Before it was `CS0117` in a generated file. A bare `[RelatedEntity]` of such a type is FDDB130.
### Corrected Behavior: DYNDB133 does not say that data was stored or lost
**Affected pages:** `docs/diagnostics/DYNDB/DYNDB133.md`, `CHANGELOG.md`
- The page said that a write for an `[Encrypted]` collection stored the encryption of the type name and lost elements. The generated reader did not compile for such an entity, so no application ran and nothing was stored or lost. The generated writer would have used `ToString()`.
## [2026-12-06]
### Corrected Behavior: `[BlobStorage]` together with `[Encrypted]`
**Affected pages:** `docs/advanced-topics/AdvancedTypes.md` (section "[BlobStorage] + [Encrypted]"), `docs/advanced-topics/FieldLevelSecurity.md`, `docs/core-features/ProjectionModels.md`, `docs/core-features/NamedBlobProviders.md`, `docs/diagnostics/DYNDB/DYNDB140.md`, `docs/TroubleshootingGuide.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`, XML documentation of `[Encrypted]` and `[BlobStorage]`
- The pages said that the combination does not compile. It is the error DYNDB140 on the property, and no code is generated for the entity. `[Encrypted]` encrypts the value in the DynamoDB item and never encrypted the blob content; encrypting the content before the upload is not implemented.
- To protect blob content, let the blob provider encrypt it (for example S3 server-side encryption) and mark the property `[Sensitive]`. To encrypt a value with `IFieldEncryptor`, use `[Encrypted]` on an inline property (a `byte[]` is encrypted as its raw bytes).
## [2026-12-06]
### Corrected Behavior: single-valued `[RelatedEntity]`
**Affected pages:** `docs/advanced-topics/CompositeEntities.md` (sections "Single Related Entity", "Single vs Collection Relationships"), `Oproto.FluentDynamoDb/Attributes/RelatedEntityAttribute.cs` (XML documentation)
- A `[RelatedEntity]` property of an entity type (`Shipping? Ship`), not a list, is filled from the first item that matches the pattern and is `null` when none matches. The generator rejected the shape with DYNDB009 before, although the pages showed it; it is allowed now. The related type is an entity of the same table.
- The page said that a warning is logged when several items match. None is logged: the first item in the query result is used.
- An exact pattern (`"SUMMARY"`) matches the sort key `SUMMARY` and sort keys that start with `SUMMARY#`.

## [2026-12-06]

### Corrected Behavior: required properties and an entity that uses a rejected entity

**Affected pages:** `docs/core-features/EntityDefinition.md` (section "Requirements for Entities"), `docs/diagnostics/DYNDB/DYNDB136.md`, `docs/diagnostics/DYNDB/DYNDB139.md`, `docs/TroubleshootingGuide.md`

- A `required` `{ get; set; }` property is valid when the parameterless constructor is marked `[SetsRequiredMembers]`; without that attribute it is DYNDB136.
- An entity that uses (with `[DynamoDbMap]`, or `[RelatedEntity]` with a sort key pattern) an entity that has an error is not generated, and the error is DYNDB139.

## [2026-12-06]

### Corrected Behavior: records, init-only and required properties, positional records

**Affected pages:** `docs/core-features/EntityDefinition.md` (sections "Record Type Entities", "Requirements for Entities"), `docs/diagnostics/DYNDB/DYNDB136.md`, `docs/diagnostics/DYNDB/DYNDB137.md`, `Oproto.FluentDynamoDb.SourceGenerator/KNOWN_LIMITATIONS.md`

- The page said that records are fully supported, including positional records (`record Event(string EventId)`), `{ get; init; }` and `required` properties and `record struct`. The generated mapper creates the entity with `new T()` and assigns each mapped property, so none of these compiled. They are now the errors DYNDB136 and DYNDB137. A record with properties in its body and `{ get; set; }` is supported.
- `KNOWN_LIMITATIONS.md` lists init-only support under future enhancements: it is the error DYNDB136 until a constructor or object-initializer mapper exists.

### Corrected Behavior: map and list element types, nested entities, enum `Format`

**Affected pages:** `docs/advanced-topics/AdvancedTypes.md` (sections "Maps", "Lists"), `docs/core-features/EntityDefinition.md` (section "Enum Format"), `docs/reference/AttributeReference.md` (`[DynamoDbMap]`), `docs/diagnostics/DYNDB/DYNDB134.md` to `DYNDB138.md`, `docs/diagnostics/DYNDB/DYNDB009.md`, `docs/TroubleshootingGuide.md`

- `Dictionary<string, T>` is a map for a scalar `T` and for `AttributeValue`; before, only `string` and `object` values compiled. A `List<enum>` is a list of names. An enum `Format` of `D`, `G` or `F` is read back; any other format is DYNDB138.
- A map key that is not a string, a nested entity, list or dictionary as a map value, a nested list or dictionary as a list element and a nullable element are DYNDB134. A nested entity, or a list of them, needs `[DynamoDbMap]` (DYNDB135).
- A mapped property of an unknown type (arrays other than `byte[]`, `Uri`, `object`, interface collections) stops generation with DYNDB009; a property without `[DynamoDbAttribute]` does not.

## [2026-12-06]

### Corrected Behavior: which properties can be `[Encrypted]`

**Affected pages:** `docs/core-features/encryption-guide.md` (sections "Which Properties Can Be Encrypted", "The Text of an Encrypted Value"), `docs/diagnostics/DYNDB/DYNDB133.md`, `docs/TroubleshootingGuide.md`

- `[Encrypted]` applies to a single value: a scalar, an enum, a nullable of these, or a `byte[]`. On a collection, dictionary, nested entity, `GeoLocation` or `[JsonBlob]` property the generator reports error DYNDB133. The pages did not say this, and the build failed with errors in a generated file.
- An enum is encrypted as its member name.

## [2026-12-06]

### Newly Documented: `byte[]` properties

**Affected pages:** `docs/advanced-topics/AdvancedTypes.md` (section "Binary Data (byte[])"), `docs/core-features/encryption-guide.md` (section "Encrypted `byte[]`"), `docs/getting-started/FirstEntity.md` (supported property types)

- A `byte[]` property is a DynamoDB Binary (B) attribute, plain and with `[Encrypted]`. It is not a list, it cannot be a key (DYNDB013), and a `null` array is not written.
- An `[Encrypted]` `byte[]` is encrypted as its raw bytes (no text step), and the ciphertext is stored in B like every encrypted property. It cannot be assigned in an update expression.
## [2026-12-06]
### Corrected Behavior: the keys-only record of a table whose keys are not strings
**Affected pages:** `docs/core-features/ProjectionModels.md` (section "Keys-Only Records"), `docs/advanced-topics/GlobalSecondaryIndexes.md` (section "Keys-Only Projection"), `docs/examples/ProjectionModelsExamples.md`, `.kiro/steering/fluentdynamodb.md` (section "Automatic Index Projections")
- The pages said that a keys-only index does not compile when the base table partition key or sort key is not a `string` (#293), and advised to remove `ProjectionType.KeysOnly`. That limit is gone: the record compiles for a table key of every type, has the key as a property of the entity's type, and its `GetPartitionKey()` and `GetSortKey()` return the key text of the value (a `string` as it is, another type as the invariant text that `Keys.Pk` builds, a `DateTimeOffset` as its UTC instant). A new example in `ProjectionModels.md` shows a `Guid` and `DateOnly` key and `Get` with the typed properties of the record.
### Removed or Renamed: troubleshooting entry "Keys-Only Record Does Not Compile"
**Affected pages:** `docs/reference/Troubleshooting.md`
- The entry (error `CS0029` in the generated table file, from a non-string base table key or an index key of an unconverted type) is removed. Both causes are fixed (#319 and #293), and the record compiles for every key type.
### Corrected Behavior: the keys-only record reads an index key of any type

**Affected pages:** `docs/core-features/ProjectionModels.md` (section "Keys-Only Records"), `docs/advanced-topics/GlobalSecondaryIndexes.md` (section "Keys-Only Projection"), `docs/reference/Troubleshooting.md` ("Keys-Only Record Does Not Compile")

- The pages said that a keys-only record does not compile when a key of the index is of a type that the generator does not convert, and listed `string`, `int`, `long`, `double`, `decimal`, `bool`, `char` and `TimeSpan` as the converted types (`float`, `DateTime` and `Guid` failed). That limit is gone: the record reads a key of every type an entity property can have (`Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `char`, enums, `Ulid`, every number type, and their nullable forms) the way the entity mapper does. A `Format` on the key property is applied too: the record parses the stored text with that format in the invariant culture, as the entity does (`ProjectionModels.md`, section "Keys-Only Records").

### Corrected Behavior: a key part cannot be null (DYNDB132)

**Affected pages:** `docs/core-features/EntityDefinition.md` (sections "Non-String Key Types", "Nullable Parts of a Key" (new), "`char` and `TimeSpan` Properties"), `docs/diagnostics/DYNDB/DYNDB132.md` (new), `docs/diagnostics/README.md`, `.kiro/steering/fluentdynamodb.md`

- The page said that nullable key types are supported and that the generated code uses `.Value` before serialization, with `[PartitionKey] public int? Score` as the example. That code never compiled. A partition or sort key of a nullable value type, a nullable value type component of a computed key and a `string?` component of a computed partition or sort key are the build error `DYNDB132`. The page now documents the error, the shapes that are accepted (a `string?` partition or sort key, a `string?` component of a computed index key, a nullable value type as a bare index key) and the fix (a non-nullable type, with a default value where the item has none).
- The note "`char?` and `TimeSpan?` cannot be components of a computed key, the generated `Keys` builder does not compile for a nullable component of any type" now points to `DYNDB132`.

### Corrected Behavior: a `Prefix` is only valid on a string key (DYNDB129)

**Affected pages:** `docs/core-features/EntityDefinition.md` (sections "Non-String Key Types", "`char` and `TimeSpan` Properties", "Key Prefixes", "Key Text of a Computed Key Component"), `docs/diagnostics/DYNDB/DYNDB129.md`, `docs/diagnostics/README.md`, `docs/diagnostics/DYNDB/DYNDB130.md`, `.kiro/steering/fluentdynamodb.md`

- `[PartitionKey(Prefix = ...)]` and `[SortKey(Prefix = ...)]` on a key property that is not a `string` is the build error `DYNDB129`. The documentation said that a non-string key with a `Prefix` keeps a `string` parameter and that reading it back was a separate problem. Such a key could not be read back (`FromDynamoDb` threw, a `bool` read back `false`, `CreateTableAsync` declared an `N` key for a string value), and it is now rejected.
- `DYNDB129` was documented for `char` and `TimeSpan` only. Its page and title ("Prefix is only supported on a string key") now cover every non-string type. To prefix a typed value, use a `[Computed]` string key with the prefix in the format (`[Computed("CUSTOMER#{CustomerId}")]`) and an `[Extracted]` component.


### Corrected Behavior: the exception of a failed read of an `[Encrypted]` or `[Sensitive]` property holds no value

**Affected pages:** `docs/core-features/encryption-guide.md` (section "The Text of an Encrypted Value"), `docs/advanced-topics/FieldLevelSecurity.md` (section "What Gets Redacted"), `docs/reference/DataMigration.md` (the first code example)

- A read that fails because the decrypted text of an `[Encrypted]` property does not parse throws a `DynamoDbMappingException` whose inner exception is a `FormatException` that names the property and the expected type. The pages said that the inner exception is "the `FormatException`", which was the BCL exception and quoted the decrypted text. No string of the exception chain holds the decrypted or stored value of an `[Encrypted]` or `[Sensitive]` property.
- A failed decrypt (`IFieldEncryptor.DecryptAsync` throws) is no longer the innermost exception: it is a `FormatException` that names the property and the type of the encryptor's exception, and the pages (`encryption-guide.md`, the projection section and the troubleshooting entries) say to log the cause in the encryptor.
- An `[Encrypted]` enum is read with `Enum.TryParse`, and the stream mapper decrypts it: `docs/advanced-topics/StreamConversion.md` and `docs/diagnostics/DYNDB/DYNDB131.md` no longer list it as unsupported.
- For a `[Sensitive]` property that is not encrypted, `DynamoDbMappingException.Message` says `Attribute value: [redacted]` and `Context["AttributeValue"]` is `[redacted]`. A property that is neither sensitive nor encrypted keeps the message of the BCL.

### Newly Documented: the stream mapper of `[GenerateStreamConversion]`

**Affected pages:** `docs/advanced-topics/StreamConversion.md`, `docs/advanced-topics/README.md`, `docs/INDEX.md`, `docs/diagnostics/DYNDB/DYNDB131.md`, `docs/diagnostics/README.md`, `.kiro/steering/fluentdynamodb.md` (section "Stream Conversion")

- Newly documented: the property types that `FromDynamoDbStream` reads and the attribute member of each (`S`, `N`, `B`, `BOOL`, `L`, `SS`, `NS`, `BS`, `M`). It reads the stored form that the entity mapper writes, in the invariant culture. A `Format` string, `[TimeToLive]`, computed and extracted keys, lists, sets and `Dictionary<string, string>` are included.
- Newly documented: the properties that the stream mapper does not read (`[JsonBlob]`, `[BlobStorage]`, `GeoLocation`, nested entities, other maps, unsupported element types, dynamic fields). They keep their default value and the warning `DYNDB131` reports each one.
- Newly documented: `table.OnStream(record).For<T>()` and the stream mapper match a discriminator pattern with an inner wildcard (`INVOICE#*#LINE#*`) the same way, and an enum with a `Format` is reported with `DYNDB131`.
- Newly documented: an entity with an `[Encrypted]` property has `FromDynamoDbStreamAsync` and `FromStreamImageAsync`. The synchronous methods of that entity throw `NotSupportedException`, and the `Process<T>()` pipeline does not decrypt.

- Newly documented: `[RelatedEntity]` properties are an explicit skip of the stream mapper, with no `DYNDB131`, because a stream record is one item.

### Corrected Behavior: `[GenerateStreamConversion]` does not decrypt automatically in `Process<T>()`

**Affected pages:** XML documentation of `GenerateStreamConversionAttribute`

- The attribute comment said that encrypted fields are decrypted automatically when processing streams. They are decrypted by `FromDynamoDbStreamAsync` and `FromStreamImageAsync` only.


## [2026-12-05]

### Removed: documented settings that never existed

**Affected pages:** `docs/reference/AttributeReference.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`

- `[JsonBlob]` has no properties. `InlineThreshold` (a size above which the JSON would be stored externally) is deleted from the attribute and from the "Properties" table of `AttributeReference.md`. It was never read ([#309](https://github.com/oproto/fluent-dynamodb/issues/309)).
- `AwsEncryptionSdkOptions` has only `DefaultKeyId`, `ContextKeyMap`, `EnableCaching` and `Algorithm`. `AutoExternalBlobThreshold`, `ExternalBlobBucket` and `ExternalBlobKeyPrefix` and the "Automatic External Storage" section (large encrypted values stored externally without `[BlobStorage]`) are removed from `FieldLevelSecurity.md` and the KMS package README. They never existed.
- The KMS package README no longer lists "Blob Storage Support" as a feature, and its "External Blob Storage" section and the matching example under "Common Scenarios" are replaced by one sentence: `[Encrypted]` together with `[BlobStorage]` is not supported yet ([#280](https://github.com/oproto/fluent-dynamodb/issues/280)). The removed text passed a blob provider (`S3BlobStorage`) to the `AwsEncryptionSdkFieldEncryptor` constructor; that class and that constructor parameter do not exist.
- The XML documentation of `[BlobStorage]` no longer lists `[Encrypted]` among the attributes it can be combined with. The combination does not compile yet ([#280](https://github.com/oproto/fluent-dynamodb/issues/280)).
## [2026-12-05]
### Newly Documented: data migration after upgrading from 1.1.1
**Affected pages:** `docs/reference/DataMigration.md` (new; deliberately not linked from `docs/README.md`, `docs/INDEX.md` or the root `README.md`, only from the `CHANGELOG.md` BREAKING entries and release notes)
- Newly documented: the stored data that needs a one-time rewrite after the upgrade, how to detect it and how to migrate it. Encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly`, encrypted `decimal`, `double` and `float` under a decimal-comma culture and encrypted negative integers under sv-SE: decrypt, parse the old text with the writing culture, encrypt the invariant text, write it back with a condition on the old value. Computed key text of `DateTime` in a `Format` key, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `decimal`, `double`, `float` and negative integers under some cultures: re-key with the generated `Keys.Pk/Sk`, `Put` and `Delete` in one transaction, or update a GSI key attribute in place when the table key is unchanged. The text of a `Format` key with a specifier on another placeholder is parsed with the invariant culture, every other old key text with the culture that wrote it. Encrypted numbers and booleans that an older `Update().Set()` stored as plaintext `N` or `BOOL`: scan for a non-binary encrypted attribute and encrypt it.
- Newly documented: what needs nothing (plain attribute values, projections, the removed `[BlobReference]` attribute, `char` and `TimeSpan`, en-US and invariant-culture data for numbers) and which old values cannot be recovered exactly (a `DateTimeOffset` key at an offset other than 0, which this release reads as another instant without an error unless you know the offset that wrote it, a `TimeOnly` key and the old `TimeOnly` text of an encrypted value without seconds, the milliseconds of an old `DateTime`).
### Corrected Behavior: a list or set operation can be the whole body of `Set`, and nested map updates are assignment-only
**Affected pages:** `.kiro/steering/fluentdynamodb.md`, `docs/core-features/MapsAndLists.md`, `docs/core-features/ExpressionBasedUpdates.md`
- Newly documented: `Set(x => x.Tags.Append("a"))` (also `Prepend`, `AppendRange`, `PrependRange`, `ListAppend`, `ListPrepend`, `SetAt`, `RemoveAt`, set `Add` and `Delete`) is a valid single-operation form. It applies one operation to one property and generates the same expression as `Set(x => new ItemUpdateModel { Tags = x.Tags.Append("a") })`. Use the object initializer to update several properties in one call. Before, the single-operation form compiled and threw `UnsupportedExpressionException` ([#252](https://github.com/oproto/fluent-dynamodb/issues/252)).
- Removed: `Update(id).Add(x => x.Categories, value)` and `.Delete(x => x.Categories, value)` as shown in the steering reference. The update builders have no such overloads. Use `Set(x => x.Categories.Add(value))`, `Set(x => x.Categories.Delete(value))`, or `AddToSet(...)` and `DeleteFromSet(...)`.
- Corrected behavior: nested map properties are assignment-only in update lambdas. `Meta = new MetaUpdateModel { Counter = 5 }` works (`SET #meta.#counter = :v0`). Reading a nested member (`x.Meta.Counter + 1`, `x.Meta.Keywords.Append("a")`, `x.Meta.Keywords.SetAt(0, "v")`) does not compile (CS1061). The nested list examples and the XML comments that showed `Keywords = x.Metadata.Keywords.Append("sale")` were removed.
### Corrected Behavior: the key text of a computed key component is one invariant text per type
**Affected pages:** `docs/core-features/EntityDefinition.md`, `.kiro/steering/fluentdynamodb.md`
- The "Key Text of a `Format` Key: Which Forms Agree" section (a table of which types agree between the mapper and `Keys.*`, with `en-US`, `de-DE` and `en-GB` caveats) is replaced by "Key Text of a Computed Key Component", a table of the one text per type that the mapper, `Keys.Pk/Sk`, the typed `Get`/`Delete`/`Update`, `Keys.Extract*Components` and `[Extracted]` all use, in every culture, for `Separator`, `Format` and prefixed keys. The steering file has the compact form of the table.
- Corrected: the text of a number in a key string is the invariant text (`1234.5`), no longer the current culture's text. The statement that it "still uses the current culture" (`EntityDefinition.md`, "Non-String Key Types") is removed. Negative integers use `-` in every culture.
- Corrected: `DateOnly` is `yyyy-MM-dd` and `TimeOnly` is `HH:mm:ss.fffffff` in a key. They were culture text before (`12/25/2024`, `2:30 PM`), and `Keys.Extract*Components` could not read them. It reads them now.
- Corrected: `DateTimeOffset` in a key is the UTC instant (`yyyy-MM-ddTHH:mm:ss.fffZ` after `ToUniversalTime()`). It was the clock time with a literal `Z` (offset dropped) or culture text. The read returns the same instant at offset `+00:00`, with three fraction digits.
- Corrected: `DateTime` in a key keeps its clock time with a literal `Z` and is not converted. The text no longer depends on the calendar or the time separator of the culture. New guidance: pass UTC values for key components.
- Removed the workaround "put a specifier on `DateTimeOffset`, `DateOnly`, `TimeOnly`, `float` to get equal text". Every type agrees without a specifier. A placeholder with a specifier keeps its text. A `DateTime`, `DateTimeOffset`, `DateOnly` or `TimeOnly` component with a specifier is read back with `ParseExact` of the same specifier and the invariant culture, so a day-first specifier (`{Day:dd.MM.yyyy}`) reads back the day that was written.
- Newly documented: a `TimeSpan` placeholder with a specifier is a build error (`DYNDB130`, `docs/diagnostics/DYNDB/DYNDB130.md`). Before, the text was documented as unreadable.
- Corrected: a number specifier that writes a group separator or culture symbols (`N`, `C`, `P`, `X`, for example `{Amount:N2}` writes `1,234.50`) cannot be read by `Keys.Extract*Components` or `[Extracted]` (`FormatException`). The `:N0` entry of the numeric format list is marked write-only, and the "read back with the invariant culture" statement now has this exception.
- Corrected: `short`, `ushort`, `uint`, `ulong`, `byte` and `sbyte` components are listed with `int` and `long` in the key text table. `Keys.Extract*Components` could not read them before.
- Corrected: the `TimeSpan` bullet that said a specifier writes your text and `Extract*Components` throws now points to the build error DYNDB130.
- Newly documented: key text in the old culture form is not read (`FormatException` from `Keys.Extract*Components`, `DynamoDbMappingException` from `Get` and `Query`), and the re-key migration is in `CHANGELOG.md`.
## [2026-12-05]
### Corrected Behavior: key text of a `[Computed]` `Format` key is the same in the mapper and in `Keys.*`
**Affected pages:** `docs/core-features/EntityDefinition.md`, `.kiro/steering/fluentdynamodb.md`
- Newly documented: which component types write the same text in the mapper (`Put`) and in the generated `Keys.Pk`/`Keys.Sk` (and the typed `Get`, `Delete`, `Update` overloads) for a `Format` key. They agree for `string`, `int`, `long`, `bool`, `Guid`, enums, `char`, `TimeSpan` (tick count), `DateTime`, `decimal`, `double`, and for every component with a format specifier, checked in `en-US`, `de-DE` and `en-GB`. In a format that mixes specified and unspecified placeholders, a negative `int` or `long` can still differ in a culture with a non-ASCII minus sign such as `sv-SE`. A `Format` with at least one specifier is formatted with `InvariantCulture`, without any specifier with the current culture.
- Corrected behavior: a `DateTime` component without a specifier is stored as `yyyy-MM-ddTHH:mm:ss.fffZ`. Before, the mapper stored the culture's default `DateTime` text and the lookup text never matched ([#326](https://github.com/oproto/fluent-dynamodb/issues/326)).
- Still different between mapper and `Keys.*`: `DateTimeOffset` in every `Format` form, and `DateOnly`, `TimeOnly` and `float` without a specifier in a format that has a specifier on another placeholder. The documented workaround is a specifier on the component.
- A `TimeSpan` specifier (`{Duration:c}`) writes text that `Keys.Extract*Components` cannot read back; leave out the specifier to store the tick count.

## [2026-12-05]

### Corrected Behavior: scalar value text does not depend on the current culture, and an old encrypted text no longer reads

**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/core-features/datetime-kind-guide.md`, `docs/core-features/ExpressionBasedUpdates.md`, `docs/core-features/EntityDefinition.md`

- A number is written to `N` with `ToString(CultureInfo.InvariantCulture)` and read with the invariant culture, without a group separator. The earlier pages and XML comments that said the text of a number or an encrypted value depends on the current culture ("write and read under the same culture") were wrong for the intended behavior and are corrected. A stored `3,5` is rejected, not read as 35.
- An encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` is the `"O"` text, read with `ParseExact(text, "O", InvariantCulture, ...)`. A Put and an update expression write the same text. Before, a Put wrote the current-culture `ToString()` (a `TimeOnly` without its seconds, a `DateTime` without fractions or kind).
- Decision A2: there is no fallback to the old culture text (an `[Encrypted]` property that declares a `Format` reads the text of its `Format` first and then the invariant text, see the `[2026-12-15]` entry on a `Format` on an `[Encrypted]` property, #428). A newly documented section, "The Text of an Encrypted Value", lists the plaintext of each type, which old texts are identical to the new text (they still read), which are not (they throw a `DynamoDbMappingException` with an inner `FormatException`), and the migration steps. `datetime-kind-guide.md` describes the `ParseExact` read of an encrypted `DateTime`.
- Integers are written with `ToString(CultureInfo.InvariantCulture)` too. The text is the same in en-US, de-DE, en-GB and fr-FR. A culture with a non-ASCII negative sign (sv-SE, U+2212) wrote a negative integer that DynamoDB rejects in `N`; that is fixed, and an old encrypted negative integer from such a culture no longer reads.
- The text of a number inside a key string (prefixed and computed keys) is not part of this change and is documented as still using the current culture.

## [2026-12-04]

### Corrected Behavior: `AwsEncryptionSdkOptions.Algorithm` is honored and accepts two values

**Affected pages:** `docs/advanced-topics/FieldLevelSecurity.md`, `docs/SourceGeneratorGuide.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`, XML documentation of `AwsEncryptionSdkOptions.Algorithm`

- The documented option `Algorithm` was ignored: the encryptor always used the signed suite. It now selects the suite for encryption.
- The accepted values are `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384` (default, signed with ECDSA P-384) and `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY` (unsigned). These are the member names of the SDK's `ESDKAlgorithmSuiteId`, with the `ALG_` prefix. The same names without the prefix are rejected. Any other value throws `ArgumentException` when `AwsEncryptionSdkFieldEncryptor` is created.
- `AES_192_GCM_HKDF_SHA384_ECDSA_P384`, which an earlier version of the XML documentation listed, is not a valid choice: it has no key commitment and the default commitment policy refuses it.
- The README example `Algorithm = CryptoAlgorithm.AES_256_...` (a type that does not exist) is now the string `"ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384"`, and the default value of `Algorithm` is that string.
- Decryption does not depend on the setting: the suite is read from the message.
- The message digital signature is not "for key commitment": it is present only with the signed suite, and key commitment is a property of both accepted suites.
## [2026-12-04]

### Corrected Behavior: ambient `EncryptionContextId` isolation between concurrent flows

**Affected pages:** `docs/advanced-topics/FieldLevelSecurity.md`, `docs/core-features/encryption-guide.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`, XML documentation of `DynamoDbOperationContext`

- The "Thread Safety" text said the `AsyncLocal` "does NOT leak across threads or requests". That was not true when a parent flow had already set an id: the setter wrote into an object shared with child tasks ([#311](https://github.com/oproto/fluent-dynamodb/issues/311)). It is now true: each async flow keeps its own id, a child task starts with the parent's id, and setting the id in a child task or awaited async method does not change the parent or sibling flows.
- A value set inside an awaited async method is not visible to the caller. Set the id in the request-level code (middleware) that starts the work. Properties of the `OperationContextData` returned by `Current` are still plain mutable properties and are shared by reference.

## [2026-12-04]
### Removed or Renamed: `table.Encrypt()` and `table.EncryptValue()` guidance for encrypted queries
**Affected pages:** `docs/core-features/LinqExpressions.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `docs/core-features/encryption-guide.md`, `docs/core-features/ProjectionModels.md`, `docs/reference/Troubleshooting.md`, `.kiro/steering/fluentdynamodb.md`
- The sections "Manual Encryption in Queries" (LinqExpressions.md and FieldLevelSecurity.md) taught `x.Ssn == table.Encrypt(ssn, "Ssn")`, `table.EncryptValue(...)` and a pre-encrypted value in `WithFilter("ssn = {0}", ...)`. Both methods belonged to the removed `DynamoDbTableBase`. The guidance could not work even with them, because the shipped encryptor is not deterministic: the stored ciphertext differs on every write, so an equality match is impossible. The sections are replaced by "Encrypted Properties in Expressions".
- Correct behavior: a lambda that uses an `[Encrypted]` property for anything except `AttributeExists()`, `AttributeNotExists()` and a comparison with `null` (`==`, `!=`, ranges, `Between`, `StartsWith`, `Contains`, `CompareTo` and `Size()` even with a `null` argument, another property on the other side, a member or element of the property, a bare `bool`) throws `UnsupportedExpressionException` when the expression is built, in key conditions, filters and conditions, on entities, projections, KeysOnly records and nested map members. In update expressions, a collection or byte array assigned to an `[Encrypted]` property (`Set()` of a list or set, `Add`, `Delete`, `ListAppend`, `ListPrepend`) and `Append`, `Prepend`, `AppendRange`, `PrependRange` and `SetAt` throw, because only a single string value is encrypted; `Set()` of a whole list is not a replacement. A rejected lambda leaves nothing in the builder. Format-string and `WithValue()` expressions are not checked, so a value passed there is sent as given.
- To find items by an encrypted value, compare after the read or store a separate non-encrypted lookup attribute (an HMAC of the value, optionally a GSI key). Searchable encryption in the library is an open decision ([#251](https://github.com/oproto/fluent-dynamodb/issues/251)).
- `ProjectionModels.md` said a lambda on an `[Encrypted]` projection property sends the plaintext. It throws, as on the entity.
- The encryption guide said encryption gives "consistent security across all DynamoDB operations". It covers Put, Get, Query results and update expressions; a comparison on an encrypted property is rejected.
- `Troubleshooting.md` has a new entry "UnsupportedExpressionException - Encrypted Property".

### Corrected Behavior: `[GenerateAccessors]` accepts only `Public` and `Internal`

**Affected pages:** `docs/advanced-topics/TableGenerationCustomization.md`, `docs/advanced-topics/MultiEntityTables.md`, `docs/advanced-topics/InternalArchitecture.md`, `docs/CodeExamples.md`, `docs/diagnostics/FDDB/FDDB007.md`, `docs/diagnostics/README.md`; XML documentation of `GenerateAccessorsAttribute.Modifier` and `AccessModifier`

- `[GenerateAccessors(Modifier = AccessModifier.Private)]` and `Protected` never worked: the operation methods belong to an accessor class nested in the generated table class, and the table class cannot call private or protected members of a nested class. They are now error `FDDB007`. The pages and the attribute documentation recommended `Private` and listed all four values for operations; use `Internal`.
- To keep an accessor out of other code, set the visibility of the accessor property with `[GenerateEntityProperty(Modifier = AccessModifier.Private)]` (or `Protected`, `Internal`). That attribute accepts all four values, and the table's partial class still calls the accessor.
- `Internal` on `[GenerateAccessors]` does not hide the table-level shortcuts of the table's default entity (`table.DeleteAsync(pk)`, `table.PutAsync(...)`, `table.Put(...)`); they stay public. `Generate = false` on an operation removes both the accessor method and its shortcut. `docs/CodeExamples.md` no longer says that the repository example exposes no delete.
- `docs/diagnostics/FDDB/FDDB007.md` is new.

## [2026-12-04]

### Removed: `[BlobReference]`

**Affected pages:** `docs/reference/AttributeReference.md`, `docs/reference/AdvancedTypesQuickReference.md`, `docs/reference/AdvancedTypesMigration.md`, `docs/reference/LoggingTroubleshooting.md`, `docs/core-features/LogLevelsAndEventIds.md`, `docs/advanced-topics/AdvancedTypes.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `docs/examples/AdvancedTypesExamples.md`, `docs/INDEX.md`, `docs/core-features/NamedBlobProviders.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`, `examples/S3BlobDemo/README.md`, `examples/S3BlobDemo/Entities/MediaItem.cs`, XML documentation of `EncryptedAttribute` and `JsonBlobAttribute`

- The `[BlobReference]` attribute and the `BlobProvider` enum no longer exist. The attribute was never processed by the source generator (the property was stored inline). External blob storage is `[BlobStorage]` with `BlobData<T>`. The reference page has no `[BlobReference]` section and the index has no link to it; the old `[BlobReference(BlobProvider.S3, ...)]` examples on the field-level security page now use `[BlobStorage]`. `AdvancedTypes.md` keeps "Migration from [BlobReference]" as a migration page.
- The log event `ConvertingBlobReference` (2050) is no longer listed. The event id was never logged.
- DYNDB104 (incompatible attributes) names `[BlobStorage]`, not `[BlobReference]`, as the attribute that cannot be combined with `[TimeToLive]`.
- `[BlobStorage]` and `[Encrypted]` on the same property do not compile today ([#280](https://github.com/oproto/fluent-dynamodb/issues/280)). `AdvancedTypes.md` no longer has the "`[BlobStorage]` + `[Encrypted]`" and "All Three Combined" examples, the "How It Works" steps of the encryption pipeline are removed from `FieldLevelSecurity.md` and the KMS package README, and the XML documentation of `[Encrypted]` no longer recommends the combination. `[JsonBlob(InlineThreshold)]` is documented as not read by the generator or runtime ([#309](https://github.com/oproto/fluent-dynamodb/issues/309)).
## [2026-12-04]
### Corrected Behavior and Removed: the encryption context id of entity reads, and `WithEncryptionContext`
**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `docs/core-features/ProjectionModels.md`, `docs/examples/ProjectionModelsExamples.md`, `docs/core-features/LinqExpressions.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`
- The ambient `DynamoDbOperationContext.EncryptionContextId` reaches the encryptor as `FieldEncryptionContext.ContextId` on every write and on every entity read (`Get`, `Query`, `Scan`, composite entity terminals) and projection read. The pages said an entity read did not deliver it yet ([#276](https://github.com/oproto/fluent-dynamodb/issues/276)); that is fixed. Batch get, transaction get and PartiQL cannot read an `[Encrypted]` entity at all ([#270](https://github.com/oproto/fluent-dynamodb/issues/270)).
- `.WithEncryptionContext("tenant-123")` on a Put, Get, Query, Update, Delete or Scan builder never had an effect and the six overloads are removed: `builder.WithEncryptionContext("t")` is now `DynamoDbOperationContext.EncryptionContextId = "t"` before the operation. The pages recommended it as the "per-operation, most explicit" option and used `EncryptionContext.Current` for the ambient option. `EncryptionContext.Current` does not exist either: it is `DynamoDbOperationContext.EncryptionContextId`.

### Corrected Behavior: reading a `DateTime` property that declares a kind
**Affected pages:** `docs/core-features/datetime-kind-guide.md`
- The page showed the generated reader as `DateTime.TryParse(text)` followed by `SpecifyKind(parsed, Utc)` (and the same for `Local`). That pattern converts a stored `...Z` instant to local time and relabels it, so a `DateTimeKind.Utc` property with a `Format` such as `"o"` was read back shifted by the machine's UTC offset (GitHub issue #299). The reader now parses so the declared kind is the right label: `Utc` converts a stored instant to UTC (`DateTimeStyles.AdjustToUniversal`), `Local` converts it to local time (`DateTimeStyles.AssumeLocal`), `Unspecified` takes its UTC clock time and drops the kind. Text without a zone keeps its clock time. The stored text does not change.
- An `[Encrypted]` `DateTime` property is now read with the current culture and the declared kind. Before, the declared kind was ignored and a `Z` or offset text was converted to local time.
### Corrected Behavior: the encryption context id of entity reads, and `WithEncryptionContext`
**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/advanced-topics/FieldLevelSecurity.md`, `docs/core-features/ProjectionModels.md`, `docs/examples/ProjectionModelsExamples.md`, `docs/core-features/LinqExpressions.md`, `Oproto.FluentDynamoDb.Encryption.Kms/README.md`
- The ambient `DynamoDbOperationContext.EncryptionContextId` reaches the encryptor as `FieldEncryptionContext.ContextId` on every write and on every entity read (`Get`, `Query`, `Scan`, composite entity terminals) and projection read. The pages said an entity read did not deliver it yet ([#276](https://github.com/oproto/fluent-dynamodb/issues/276)); that is fixed. Batch get, transaction get and PartiQL cannot read an `[Encrypted]` entity at all ([#270](https://github.com/oproto/fluent-dynamodb/issues/270)).
- `.WithEncryptionContext("tenant-123")` on a Put, Get, Query, Update, Delete or Scan builder never had an effect and is obsolete: `builder.WithEncryptionContext("t")` is now `DynamoDbOperationContext.EncryptionContextId = "t"` before the operation. The pages recommended it as the "per-operation, most explicit" option and used `EncryptionContext.Current` for the ambient option. `EncryptionContext.Current` does not exist either: it is `DynamoDbOperationContext.EncryptionContextId`.

### Corrected Behavior: reserved words in a hand-written `WithProjection` string
**Affected pages:** `docs/core-features/BasicOperations.md`, `docs/core-features/BatchOperations.md`, `docs/core-features/Transactions.md`, `docs/core-features/FluentResults.md`, `docs/advanced-topics/InternalArchitecture.md`, `docs/reference/LoggingTroubleshooting.md`, `docs/TroubleshootingGuide.md`, `docs/reference/Troubleshooting.md`, `.kiro/steering/fluentdynamodb.md`
- Examples passed a reserved word such as `name` or `status` to `WithProjection("name, email")`. DynamoDB rejects that request ("Attribute name is a reserved keyword"), and the terminal reports it as `DynamoDbMappingException` with the `AmazonDynamoDBException` inside. The library aliases attribute names only in lambda expressions and in the generated projection of a projection type, never in a string you pass. The examples now alias the reserved word: `.WithProjection("#name, email").WithAttribute("#name", "name")`. Names that are not reserved (`email`, `balance`) stay plain. The batch and transaction Get builders carry the aliases to DynamoDB the same way.
### Removed: `WithProjection(lambda)` and `WithProjection<T>(Expression)`
**Affected pages:** `docs/reference/ApiReference.md`, `docs/advanced-topics/InternalArchitecture.md`
- Neither overload exists. `WithProjection(string)` is the only overload, on the Query, Scan and Get builders. To read a subset of attributes with compile-time checking, declare a `[DynamoDbProjection]` type and query with it.
### Corrected Behavior: a manual `WithProjection` is sent as written and can empty an entity query
**Affected pages:** `docs/advanced-topics/Discriminators.md`, `docs/core-features/QueryingData.md`, `docs/reference/ApiReference.md`, `docs/TroubleshootingGuide.md`, `docs/reference/Troubleshooting.md`
- `Discriminators.md` said discriminator properties are added to a projection expression automatically and showed `"name, email"` becoming `"name, email, sk"`. A manual `WithProjection` string is sent unchanged. Only the generated `ProjectedAttributeNames` of a projection type gets the discriminator attribute appended.
- A manual `WithProjection` wins over a projection result type: the request carries the string and the projection type only maps the result.
- An entity query with a manual projection that leaves out `pk`, `sk` or the discriminator attribute returns an empty list and no error, because the entity filter (`MatchesEntity`) needs those attributes. Include them in the string.
### Corrected Behavior: entity reads and projection reads of a missing or mismatched attribute
**Affected pages:** `docs/TroubleshootingGuide.md`, `docs/reference/Troubleshooting.md`
- The page said an entity read throws `DynamoDbMappingException` when a non-nullable property has no attribute in the item, and showed the text "Property 'Name' not found in item." An entity read leaves the property at its initial value and does not throw. Only a projection read throws, and only when the absent attribute belongs to a non-nullable value-type scalar or enum property (strings, collections, maps, blobs and nullable properties keep their initial value), with "Required attribute '...' is missing from DynamoDB item" (see the 2026-12-03 entry on required attributes of a projection).
- An attribute name that does not match is not an error either: the property keeps its initial value. A stored value of the wrong type throws "Failed to convert DynamoDB attribute '...'".
### Corrected Behavior: errors with encrypted and blob properties of a projection
**Affected pages:** `docs/core-features/encryption-guide.md`, `docs/core-features/NamedBlobProviders.md`
- A projection that includes an `[Encrypted]`, `[BlobStorage]` or `[JsonBlob]` source property is mapped by the query terminals with the table's encryptor, blob providers and JSON serializer. A missing encryptor or provider surfaces as `DynamoDbMappingException` with an `InvalidOperationException` inside. The page said these exceptions propagate unwrapped. The sync `FromDynamoDb` of such a projection throws `NotSupportedException`.
- A plain `[Encrypted]` property read without an encryptor reports "Property X is marked with [Encrypted] but no IFieldEncryptor is configured. ...". The text "Property 'X' has [Encrypted] attribute but no IFieldEncryptor is configured" is the message of a property that is both `[Encrypted]` and `[BlobStorage]`.
- A named blob provider is resolved for every blob property of the mapped type, for every item, lazy properties included. A lazy property with an unregistered provider fails the query, not `LoadAsync()`. A projection without blob properties needs no provider.
- The ambient `DynamoDbOperationContext.EncryptionContextId` reaches the encryptor on a put and when a query maps a projection. An entity read does not deliver it yet ([#276](https://github.com/oproto/fluent-dynamodb/issues/276)). The comment "this value reaches your encryptor as `FieldEncryptionContext.ContextId`" is true for the first two only.
### Corrected Behavior: index projection type and the typed index classes
**Affected pages:** `docs/advanced-topics/GlobalSecondaryIndexes.md`, `.kiro/steering/fluentdynamodb.md`
- `ProjectionType` is not "metadata only". A table that the library creates takes the index projection from it (`ALL`, `KEYS_ONLY`), and schema validation reports a live index that is not `ALL` unless the entity declares `ProjectionType.KeysOnly`. It does not change which attributes a query requests: the result type of the query decides that.
- The generator creates a typed `{Name}Index` class for a single-entity index without `[UseProjection]` (its `Query()` returns the entity and requests no attributes), and for a `[UseProjection(typeof(P))]` index in single-entity and multi-entity tables (its `Query()` returns `P`). A `KeysOnly` index stays a plain `DynamoDbIndex` next to the nested `{Index}KeysProjection` record. The steering reference said the non-generic `Query()` of an index "defaults to projection" and declared `new DynamoDbIndex<OrderSummary>(this, "status-index")` by hand. Neither is needed.
- A projection type or keys-only record used on a `KEYS_ONLY` or `INCLUDE` index must read only attributes the index projects. DynamoDB rejects the request otherwise, reported as `DynamoDbMappingException`. An entity query on such an index maps what the index returns and leaves the other properties at their defaults.
- The steering reference queried `table.gsi1` and `table.lsi1`. The generated properties are `Gsi1` and `Lsi1`.
### Corrected Behavior: writing a projection (FDDB062)
**Affected pages:** `.kiro/steering/fluentdynamodb.md`
- The Projection Error Handling table said FDDB062 reports a projection used in a write operation. Passing a projection to `Put`, `Update` or `Delete` is a compiler error (CS1503 or CS0311), because a projection implements `IReadOnlyEntity` and the write builders need `IDynamoDbEntity`. FDDB062 is defined but never reported ([#301](https://github.com/oproto/fluent-dynamodb/issues/301)). `Get<Projection>().GetItemAsync()` does not compile for the same reason: read a projection with a query.
### Corrected Behavior: `ProjectionValidationError` code
**Affected pages:** `docs/core-features/FluentResults.md`
- The error code is `PROJECTION_VALIDATION_FAILED`, not `PROJECTION_VALIDATION_ERROR`. The type stays in `Oproto.FluentDynamoDb.FluentResults`, but no built-in operation returns it (`ProjectionValidationException` is gone, see the 2026-12-03 entry). No FluentResults terminal accepts a projection type.
### Newly Documented: projections on the reference, troubleshooting and getting-started pages
**Affected pages:** `docs/reference/ApiReference.md`, `docs/QUICK_REFERENCE.md`, `docs/DeveloperGuide.md`, `docs/getting-started/FirstEntity.md`, `docs/TroubleshootingGuide.md`, `docs/reference/Troubleshooting.md`, `docs/core-features/QueryingData.md`, `docs/advanced-topics/GlobalSecondaryIndexes.md`, `docs/advanced-topics/InternalArchitecture.md`
- Projection operations (the interface hierarchy `IReadOnlyEntity`, `IProjectionModel<T>`, `IDiscriminatedProjection<T>`, `IDynamoDbEntity`, which builders accept which, the three query result paths, `[UseProjection]` and keys-only indexes) are described in `ApiReference.md` and `InternalArchitecture.md`, and `QUICK_REFERENCE.md`, `DeveloperGuide.md` and `FirstEntity.md` show how to declare and query a projection. `ProjectionModels.md` stays the main page.
- Projection troubleshooting is new in `Troubleshooting.md` and `TroubleshootingGuide.md`: reserved word in a manual projection, empty list, index does not project an attribute, keys-only compile failure ([#293](https://github.com/oproto/fluent-dynamodb/issues/293)), encrypted properties, compile errors when a projection is passed to a write or `Get`, and a table of the PROJ declaration diagnostics with their messages.
- `QueryingData.md` and `GlobalSecondaryIndexes.md` list which attributes each query shape requests, and `QueryingData.md` shows a projection with a lambda, format-string and manual key condition.
### Removed or Renamed: `[GlobalSecondaryIndex]` in the StoreLocator example README
**Affected pages:** `examples/StoreLocator/README.md`

- `[GlobalSecondaryIndex("geohash-index", IsPartitionKey = true)]` is `[GsiPartitionKey("geohash-index")]`. The README showed the removed attribute for the GeoHash, S2 and H3 entities, while the example code already used `[GsiPartitionKey]`.
## [2026-12-03]
### Removed: `ProjectionValidationException` and the `MappingErrorHandler` table setting
**Affected pages:** `docs/core-features/ProjectionModels.md`
- The "Runtime Validation" section said a query with a wrong projection type throws `ProjectionValidationException` ("GSI requires projection type ..."). Nothing threw it and the type is deleted. A projection terminal reports every failure as `DynamoDbMappingException` with the cause as inner exception. The section is gone.
- The page configured discriminator handling with `MappingErrorHandler = MappingErrorHandler.Skip` inside a table constructor. `DynamoDbTableBase` has no such member. `ToDiscriminatedListAsync` skips items of other entity types, and `ToListAsync` on a discriminated projection throws `DiscriminatorMismatchException` inside `DynamoDbMappingException`.
### Corrected Behavior: a projection does not reduce read capacity
**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/diagnostics/PROJ/PROJ101.md`, `docs/diagnostics/PROJ/PROJ102.md`
- Pages said that a projection lowers read capacity consumption and query cost. DynamoDB bills by the size of the items it reads, so a projection only reduces the data in the response. The pages now say so.
### Corrected Behavior: required attributes and nullable properties of a projection
**Affected pages:** `docs/core-features/ProjectionModels.md`
- A projection read throws `DynamoDbMappingException` (a missing required attribute) when the attribute of a non-nullable value-type scalar or enum property is absent from the item. This guard is specific to projections: the entity reads the same item without an error and leaves the property at its default. Nullable properties and collections stay `null` or empty, and a `string` keeps its initial value. The guard also applies when `WithProjection(...)` leaves the attribute out. The page said only that nullable properties "are handled correctly".
### Corrected Behavior: queries on a projection and on an index
**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/examples/ProjectionModelsExamples.md`
- `table.StatusIndex.Query.Where(...)` (a property) is `table.StatusIndex.Query<Summary>().Where(...)`, or the non-generic `Query()` of an index with `[UseProjection]`. `Query` is a method.
- `[GlobalSecondaryIndex("StatusIndex")]` on a projected entity is `[GsiPartitionKey("StatusIndex")]` and `[GsiSortKey("StatusIndex")]`, with `[UseProjection(typeof(Summary))]` for the default result type.
- A projection class needs no `[DynamoDbAttribute]` on its properties. The attribute names come from the source entity, and a projection property is matched to the source property by its C# name. A different `[DynamoDbAttribute]` name on a projection property is ignored (`PROJ008`).
### Corrected Behavior: projection diagnostics
**Affected pages:** `docs/diagnostics/PROJ/PROJ001.md`, `PROJ002.md`, `PROJ003.md`, `PROJ004.md`, `PROJ101.md`, `PROJ102.md`, `docs/diagnostics/FDDB/FDDB060.md`, `FDDB061.md`, `FDDB070.md`, `FDDB072.md`, `docs/diagnostics/DYNDB/DYNDB021.md`, `docs/diagnostics/README.md`
- `PROJ001` matches the C# property name, case-sensitive, and ignores the attribute name. `PROJ002` compares the displayed type names after it removes a trailing `?` and writes common `System.*` names as C# aliases, so `int?` over `int` is accepted. `PROJ003` is reported only when the argument of `[DynamoDbProjection]` is not a `typeof(...)` expression. A type that is missing or is not an entity is `FDDB060`. A `[DynamoDbTable]` entity without a partition key gets `DYNDB001` and `FDDB060`. `FDDB061` is for a source type that has no table and no partition key, such as a `[DynamoDbEntity]` nested map type. `PROJ004`: without `partial` the generator emits no code for the projection.
- `PROJ101` fires when the projection maps every source property, and `PROJ102` when it maps more than 20. The old `PROJ102` example had 9 properties and did not trigger it.
- `FDDB070`: `[GsiPartitionKey(ProjectedProperties = ...)]` does not exist and the old fix did not compile. No setting lists the projected properties of an `Include` index, so every `Include` index is reported ([#300](https://github.com/oproto/fluent-dynamodb/issues/300)). Use `ProjectionType.All` or `KeysOnly`, and read a subset with a projection type.
- `FDDB072`: `[UseProjection]` wins for the non-generic `Query()` of the typed index class. The `{IndexName}KeysProjection` record is still generated, contrary to the message text ([#301](https://github.com/oproto/fluent-dynamodb/issues/301)).
- `DYNDB021`: the library aliases reserved words in lambda expressions (`#attrN`) and in the generated projection (`#projN`). Only a hand-written expression string needs its own alias.
- `docs/diagnostics/README.md` says `PROJ005`, `PROJ006` and `FDDB062` are defined but never reported ([#301](https://github.com/oproto/fluent-dynamodb/issues/301)).
## [2026-12-03]

### Corrected Behavior: `[Encrypted]` values in expression-based updates

**Affected pages:** `docs/core-features/ExpressionBasedUpdates.md`

- Every `[Encrypted]` property assigned in `Update(...).Set(...)` is stored as ciphertext (`B`), whatever its type. The page said the builder encrypts "the string value", which left the impression that only strings are encrypted; a number, a boolean or a `TimeSpan` was sent as plaintext before this fix.
- A number, a boolean or a `TimeSpan` is encrypted as the text a Put encrypts (`ToString()`, ticks for a `TimeSpan`).

## [2026-12-03]

### Newly Documented: `char` and `TimeSpan` properties, stored forms, sorting and keys

**Affected pages:** `docs/core-features/EntityDefinition.md`, `docs/getting-started/FirstEntity.md`, `docs/reference/FormatSpecifiers.md`, `docs/core-features/datetime-kind-guide.md`, `docs/diagnostics/DYNDB/DYNDB009.md`, `docs/diagnostics/DYNDB/DYNDB128.md`, `docs/diagnostics/DYNDB/DYNDB129.md`, `.kiro/steering/fluentdynamodb.md`

- `char`, `char?`, `TimeSpan`, `TimeSpan?`, `List<char>` and `List<TimeSpan>` are supported property types. A `char` is stored as a one-character string (`S`) and a `TimeSpan` as its tick count (`N`, `TimeSpan.Ticks`). `HashSet<char>` and `HashSet<TimeSpan>` are not supported (`DYNDB106`).
- A `TimeSpan` sorts and compares in time order, including negative and multi-day values, because DynamoDB compares numbers numerically. A text form such as `"c"` does not. The stored number is not readable in the DynamoDB console. `datetime-kind-guide.md` no longer implies a text form.
- `Format` on these types is rejected (`DYNDB128`), and so is a `Prefix` on a key property of these types (`DYNDB129`). Both are documented as new diagnostics, and `DYNDB009` lists the types as supported.
- Keys: a bare `TimeSpan` or `char` key works and a `TimeSpan` key sorts in time order. In a computed key a `TimeSpan` component is its tick count as text, so the key sorts as text and negative values do not sort in time order. Do not use a format specifier on a `TimeSpan` component, because `Keys.Extract*Components` reads ticks.
- Filters, conditions, key conditions, update expressions, the format-string API and PartiQL convert both types to the stored form. A `char` in an expression is compared as a one-character string.


## [2026-12-03]

### Newly Documented: lambda conditions on projection types and KeysOnly records

**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/advanced-topics/GlobalSecondaryIndexes.md`

- Lambda key conditions and filters (`Query<Summary>(x => ...)`, the non-generic `Query(x => ...)` of a `[UseProjection]` index, `.Where(x => ...)`, `.WithFilter(x => ...)`) work on a projection type and on a generated KeysOnly record. They validate and build the same expression, names and values as on the source entity. Key values are built with the source entity's `Keys` class: the translator does not add key prefixes to lambda operands.
- A lambda on an `[Encrypted]` projection property compiles and sends the plaintext value, as on the entity.
## [2026-12-02]
### Removed or Renamed: `ProjectionExpression` on projections and the projection argument of `DynamoDbIndex`
**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/examples/ProjectionModelsExamples.md`, `docs/advanced-topics/GlobalSecondaryIndexes.md`, `.kiro/steering/fluentdynamodb.md`
- `X.ProjectionExpression` and `IProjectionModel<T>.ProjectionExpression` (a string) are now `X.ProjectedAttributeNames` and `IProjectionModel<T>.ProjectedAttributeNames` (`IReadOnlyList<string>` of plain stored attribute names). The generated KeysOnly record has the same member.
- `new DynamoDbIndex(this, "idx", "id, amount")`, `new DynamoDbIndex<T>(this, "idx", "id, amount")` and `new DynamoDbIndex<T>(this, "idx", T.ProjectionExpression)` are now `new DynamoDbIndex(this, "idx")` and `new DynamoDbIndex<T>(this, "idx")`. The string constructors and the optional third parameter are removed. A projection per query is chosen with a projection result type (`Query<Summary>()`) or `.WithProjection(...)`.
- The "index constructor projection" level of the precedence list is gone, and so are the examples with several hand-declared index properties over one index that differed only in the projection string. The precedence is now: a manual `WithProjection` or a raw request projection, then the result type's names, then nothing.
### Corrected Behavior: generated projections are aliased, a manual projection is verbatim
**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/examples/ProjectionModelsExamples.md`
- The attributes a projection type requests are sent as aliases (`#proj0`, `#proj1`, ...) with matching `ExpressionAttributeNames`, so reserved words (`status`, `name`, `type`) and names with hyphens or dots work. The aliases are created when the request is built.
- A string passed to `WithProjection(...)` is sent as written and is never rewritten or aliased. It wins over the generated names, so use `WithAttribute` for reserved words in it.
### Corrected Behavior: typed index classes no longer request key attributes only
**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/advanced-topics/GlobalSecondaryIndexes.md`
- The generated typed index class of a `[UseProjection]` index passes no projection. `Query<Summary>()` (and the non-generic `Query()`) requests `Summary`'s attributes, and `Query<Order>()` returns whole items. Before, the typed class sent the index and table keys, so non-key properties were empty.
- The typed index class of a multi-entity table (generated only when an index has `[UseProjection]`) returns whole index items. A KeysOnly index still returns the record's key attributes.
### Newly Documented: encrypted, blob and JSON blob projections and the async mapper
**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/core-features/encryption-guide.md`, `.kiro/steering/fluentdynamodb.md`
- A projection of an entity with `[Encrypted]`, `[BlobStorage]` or `[JsonBlob]` properties is read through `FromDynamoDbAsync`, which the query terminals call with the options of the table. The decrypt, the blob load and the JSON blob follow the source property. The pages themselves are rewritten in a later stage of this work.
- Multi-tenant encryption keys: the context id comes from the ambient `DynamoDbOperationContext.EncryptionContextId` that is set before the query call. The builder method `WithEncryptionContext(...)` never affected mapping and is now removed.
- Decrypt and blob loads run one item at a time, once per encrypted field and row. `[BlobStorage(LazyLoad = true)]` on the source property keeps list queries cheap.

### Removed or Renamed: `IProjectionModel<T>.FromDynamoDb(item)`
**Affected pages:** `docs/core-features/ProjectionModels.md`, `.kiro/steering/fluentdynamodb.md`
- `T.FromDynamoDb(item)` through the `IProjectionModel<T>` constraint is now `T.FromDynamoDb<T>(item, options)` (a member of `IReadOnlyEntity`, which `IProjectionModel<T>` now extends). On a concrete generated projection class, `X.FromDynamoDb(item)` still works.

## [2026-12-01]

### Corrected Behavior: projections map every property type and DateTime exactly like entities

**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/examples/ProjectionModelsExamples.md`

- A `[DynamoDbProjection]` class reads every property type the entity reads (`bool`, enums, `DateOnly`, `TimeOnly`, `Guid`, `DateTimeOffset`, collections, maps, nested `[DynamoDbMap]` types, TTL, geospatial) because its mapper is generated by the same code as the entity mapper.
- `DateTime` values read through a projection keep the `DateTimeKind` and `Format` of the entity and are not shifted to local time.
- A projection throws for an absent attribute only when the property is a non-nullable value-type scalar or enum. Other absent attributes take the default value.
- Projections of entities with `[Encrypted]` or `[BlobStorage]` properties compile. Their sync `FromDynamoDb` throws `NotSupportedException` until the async path exists.
- The `{X}Metadata` class is no longer generated for projections.
- A projection property that maps a constant-key entity property is validated against the stored value and not assigned, as on the entity. Declare it get-only with the same expression, or leave it out.
- `[Extracted]` properties on a projection are filled from the source key property, as on the entity.


## [2026-11-30]

### Newly Documented: diagnostics PROJ007 and PROJ008 for projection properties

**Affected pages:** `docs/diagnostics/PROJ/PROJ007.md`, `docs/diagnostics/PROJ/PROJ008.md`, `docs/diagnostics/README.md`

- `PROJ007` (error): a projection property that matches a source property by C# name but cannot be mapped. The reasons are a related entity or a source property with no `[DynamoDbAttribute]`, a property without a setter or with an `init` setter (a get-only property is allowed for a constant-key source property), an `[Extracted]` property projected without the property it is extracted from, and a record projection.
- `PROJ008` (warning): `[Encrypted]`, `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]`, `[Sensitive]`, `[Computed]`, `[Extracted]` or a `[DynamoDbAttribute]` with a different name on a projection property is ignored. Mapping settings come from the source property.

### Corrected Behavior: a projection maps only stored source properties

**Affected pages:** `docs/core-features/ProjectionModels.md`

- A projection property is mapped to a source property that has a `[DynamoDbAttribute]` (or that is `[Extracted]`). A source property without `[DynamoDbAttribute]` is not stored, so its projection property was never filled. The page claimed that such a property "maps to" an attribute of the same name, which is wrong. The example now gives `Product.Price` the attribute `price`, and the generator reports a projection of an unstored property with `PROJ007`.

## [2026-11-29]

### Corrected Behavior: type of a single-entity table index

**Affected pages:** `docs/advanced-topics/GlobalSecondaryIndexes.md`, `docs/reference/AttributeReference.md`

- The index property on a single-entity table is a generated nested class named `{PropertyName}Index` that derives from `DynamoDbIndex`, for example `public StatusIndexIndex StatusIndex`. It is not `DynamoDbIndex<TEntity>`; that generic type does not exist. Its non-generic `Query()`, `Query(keyCondition)` and `Query(keyCondition, filterCondition)` return the entity and request whole items. Multi-entity tables keep the plain `DynamoDbIndex` and `Query<T>()`.

### Corrected Behavior: `ChangesOnly(...)` inside a `Set` lambda

**Category:** API Correction

**Affected pages:** `docs/core-features/DynamicFields.md`

- `DynamicFieldCollection` now has a parameterless `ChangesOnly()` overload next to `ChangesOnly(bool resetTracking)`. `ChangesOnly()` resets change tracking, exactly as `ChangesOnly(true)`. Before, `ChangesOnly()` was `ChangesOnly(bool resetTracking = true)`, and the compiler rejected it inside `Set(x => new XUpdateModel { ... })` (CS0854).
- Inside a `Set` lambda, pass the retry argument by position: `ChangesOnly(resetTracking: false)` is now `ChangesOnly(false)`. A named argument cannot appear in an expression tree (CS0853). Outside a lambda both forms compile.

### Corrected Behavior: querying a generated KeysOnly projection record

**Category:** API Correction
**Affected pages:** `docs/advanced-topics/GlobalSecondaryIndexes.md`

- A KeysOnly index has no default projection type, so the non-generic `table.StatusIndex.Query(x => ...)` shown for it does not exist. Query the generated record with the record type as the type argument: `table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>("gsi1pk = {0}", value).ToListAsync()`. The record implements `IProjectionModel<TSelf>` (not `IDiscriminatedProjection<TSelf>`) and requests its `ProjectedAttributeNames`, aliased as `#proj0`, `#proj1`, ... in the request: the index keys followed by the base table keys.
- Lambda key conditions and filters work on the record (`Query<OrdersTable.StatusIndexKeysProjection>(x => x.Gsi1Pk == value)`), and so does the format string form. The page shows both.

---

### Removed or Renamed: one-time migration documents

**Category:** Clarification

**Affected pages:** `docs/reference/README.md`, `docs/core-features/LinqExpressions.md`, `RELEASE_NOTES.md`

- `docs/BREAKING_CHANGES_v1.0.md` was removed. It was a one-time guide for the v1.0.0 release. Remove it from derived documentation as well. `RELEASE_NOTES.md` links to the copy at the `v1.0.0` tag.
- `docs/reference/ApiImprovementsMigration.md` was removed. Its before/after pages for the `Format` property, `[Sensitive]` redaction in lambda expressions and manual query encryption are covered by `docs/reference/FormatSpecifiers.md` (Format Property on DynamoDbAttribute), `docs/reference/AttributeReference.md` (Format Property), `docs/advanced-topics/FieldLevelSecurity.md` (Logging Redaction, Manual Encryption in Queries) and `docs/core-features/LinqExpressions.md`.
- The `null`, `NoUpdate()` and `Remove()` semantics of update expressions stay documented in `docs/core-features/ExpressionBasedUpdates.md`.
- Newly documented in `docs/core-features/LinqExpressions.md` ("When Every Clause Is Skipped"): when every clause of a conditional filter or write condition is skipped, the library omits the expression and the request runs without it. DynamoDB no longer rejects an empty `FilterExpression`. Code that relied on that error must check its local conditions first.

---

### Removed or Renamed: geospatial query pattern

**Category:** API Correction

**Affected pages:** `docs/advanced-topics/Geospatial.md`

- `storeTable.Query.Where<Store>(x => x.Location.WithinDistanceKilometers(center, 5)).ExecuteAsync()` is now `table.Stores.Query(x => x.Region == "west" && x.Location.WithinDistanceKilometers(center, 5)).ToListAsync()`. The same applies to `WithinDistanceMeters`, `WithinDistanceMiles` and `WithinBoundingBox`.
- A GeoHash proximity query is a key condition: the partition key is matched exactly and the `GeoLocation` property is the sort key (or the sort key of a GSI). The entity examples now declare a `Region` partition key and the location as `[SortKey]`.
- `SpatialQueryAsync` takes `locationSelector`, `spatialIndexType`, `precision`, `center`, `radiusKilometers` and a `queryBuilder`: `table.SpatialQueryAsync<Store>(locationSelector: s => s.Location, spatialIndexType: SpatialIndexType.S2, precision: 16, center: center, radiusKilometers: 5, queryBuilder: ...)`. The old `spatialAttributeName:` parameter is gone, and `TEntity` is given explicitly.
- A GeoHash string is decoded with `GeoHashExtensions.FromGeoHash("9q8yy9r")` (namespace `Oproto.FluentDynamoDb.Geospatial.GeoHash`), not `GeoLocation.FromGeoHash`.
- A custom geospatial provider implements `IGeospatialProvider` (bounding box creation, GeoHash range, S2 and H3 cell coverings, coordinate extraction) and is registered with `AddGeospatial(provider)`.

---

### Corrected Behavior: raw SDK requests, PartiQL response metadata and DynamicTable expressions

**Category:** API Correction

**Affected pages:** `docs/advanced-topics/DirectSdkRequests.md`, `docs/advanced-topics/PartiQL.md`, `docs/advanced-topics/DynamicTable.md`

- Pre-built SDK requests are passed to the table, not to an entity accessor: `table.Get<User>(request)`, `table.Query<Order>(request)`, `table.Scan<User>(request)`, `table.Put<User>(request)`, `table.Update<User>(request)`, `table.Delete<User>(request)` return builders, and `table.GetAsync<User>(request)`, `QueryAsync<T>` and `ScanAsync<T>` execute directly. `WithRequest(...)` on an operation without a key is `table.Get<User>().WithRequest(request)` (likewise `Update<T>()` and `Delete<T>()`); `table.Users.Get()` takes the key. `Scan` is generated only for `[Scannable]` entities.
- Response metadata of a PartiQL statement is read from the builder: `builder.ResponseMetadata`, `builder.ConsumedCapacity` and `builder.NextToken`. `PartiQLRequestBuilder` has no `Response` property.
- Lambda expressions on `DynamicEntity` cover `==`, `!=`, the numeric comparisons, `DynamicFields.Exists(...)` and `DynamicFields.NotExists(...)`. `begins_with` and `contains` are written as format strings (`Where("pk = {0} AND begins_with(sk, {1})", ...)`, `WithFilter("contains(#name, {0})", ...).WithAttribute("#name", "name")`); the documented `x.DynamicFields["sk"].BeginsWith(...)` and `.Contains(...)` have no counterpart on `DynamicFieldValue`.
- Field names of a `DynamicFieldCollection` are `FieldNames` (not `Keys`). The `DynamicFields["name"]` indexer works only inside expression trees; copy a field with `SetRaw(name, GetRaw(name))`. A scan has no `ToAsyncEnumerable()`; page with `Take(n)`, `StartAt(lastKey)` and `scan.Response?.LastEvaluatedKey`.

---

### Corrected Behavior: source property `Format` on computed keys

**Category:** Example Fix

**Affected pages:** `docs/core-features/ComputedFieldFormatSpecifiers.md`

- A source property that supplies the fallback `Format` for a computed key placeholder (`[DynamoDbAttribute("date", Format = "yyyy-MM-dd")]`) is a standalone attribute-mapped property. It must not also be `[Extracted]`: the generator reports FDDB124 for a property that has both. The page showed the combination. The other source property (`Category`) can stay `[Extracted]`.

---

### Corrected Behavior: STS client reuse and caching

**Category:** Pattern Update

**Affected pages:** `docs/advanced-topics/ScopedSecurity.md`

- Caching the STS-assumed `AmazonDynamoDBClient` for every tenant was presented as the way to avoid repeated `AssumeRole` calls, with unconditional benefits. The page now recommends reusing the client within a request first (a scoped service that assumes the role once per request and disposes the client), treats a cross-request cache as optional and worthwhile only when the same tenants make repeated calls, and points to `AssumeRoleAWSCredentials` for long-lived clients.
- A cross-request cache must be bounded (`SizeLimit` with `Size` on every entry), expire entries before the credentials expire, and dispose evicted clients itself. `Microsoft.Extensions.Caching.Memory` 8.0.1 never disposes cached values on expiration, removal, replacement, compaction or when the cache is disposed, and a new entry is rejected when the cache is full. `GetOrCreateAsync` does not serialize concurrent factory calls.
- Clients with the same configuration share one HTTP client by default (`CacheHttpClient` is `true` in `AWSSDK.Core` 4.1.1.2), so cached clients do not each add a connection pool.
- `AssumeRoleAWSCredentials` starts a background refresh once the credentials are within `PreemptExpiryTime` (15 minutes by default) of expiring and keeps using the current credentials until the new ones arrive.

---

### Corrected Behavior: field encryption types and configuration

**Category:** API Correction

**Affected pages:** `docs/core-features/encryption-guide.md`

- `FieldEncryptionContext` has `ContextId`, `KeyAlias`, `CacheTtlSeconds`, `IsExternalBlob` and `EntityId`, not `EntityType`. A KMS encryptor that wants additional authenticated data reads `context.ContextId`.
- `AwsEncryptionSdkOptions` has `DefaultKeyId`, `ContextKeyMap`, `EnableCaching` and `Algorithm`, not `KmsKeyId`, `CacheCapacity` or `MaxCacheAge`. `AwsEncryptionSdkFieldEncryptor` takes an `IKmsKeyResolver` first (`new AwsEncryptionSdkFieldEncryptor(new DefaultKmsKeyResolver(keyId), options)`). `EnableCaching` caches keyrings; the AWS Encryption SDK for .NET has no data key caching.
- An encryptor is configured with `new FluentDynamoDbOptions().WithEncryption(encryptor)`, not through `new DynamoDbOperationContext { FieldEncryptor = ... }`. `DynamoDbOperationContext` is a static class; its `EncryptionContextId` sets the context id for the current async flow. `KmsFieldEncryptor` on the page is a sample implementation, not part of a package.

---

### Corrected Behavior: client configuration properties and STS namespaces

**Category:** API Correction

**Affected pages:** `docs/advanced-topics/ClientConfiguration.md`, `docs/advanced-topics/ScopedSecurity.md`

- `AmazonDynamoDBConfig` (AWSSDK v4) has no `ReadWriteTimeout`, `ConnectionTimeout` or `ProxyBypassOnLocal`. `Timeout` is the overall request timeout, `ConnectTimeout` replaces `ConnectionTimeout`, and a proxy bypass needs your own `HttpClient` through `HttpClientFactory` with `WebProxy.BypassProxyOnLocal`. `MaxConnectionsPerServer` is unset by default (it is not 50).
- The AWS STS types live in `Amazon.SecurityToken` and `Amazon.SecurityToken.Model`, not `Amazon.SecurityTokenService`. `Credentials.Expiration` is a `DateTime?`.

---

### Corrected Behavior: logger, `[JsonBlob]` and table constructors on the logging pages

**Category:** API Correction

**Affected pages:** `docs/reference/LoggingTroubleshooting.md`, `docs/core-features/LoggingConfiguration.md`

- The generated mapping methods take the options that carry the logger, not a logger: `Product.ToDynamoDb(entity, options)` and `Product.FromDynamoDb<Product>(item, options)` with `options = new FluentDynamoDbOptions().WithLogger(logger)`. Passing an `IDynamoDbLogger` directly (`ToDynamoDb(entity, logger)`) does not compile.
- `[JsonBlob]` takes no serializer argument (`[JsonBlob(JsonSerializerType.SystemTextJson)]` does not exist). The serializer is chosen on the options: `new FluentDynamoDbOptions().WithSystemTextJson(MyJsonContext.Default)` for AOT.
- The "Table Constructor Signature" section described a `DynamoDbTableBase` base class and hand-written table classes. The generated table class has the two constructors `(client, tableName)` and `(client, tableName, FluentDynamoDbOptions? options)`, and custom members go in a `partial` class.

---

### Removed or Renamed: projection query pattern

**Category:** API Correction

**Affected pages:** `docs/core-features/ProjectionModels.md`, `docs/examples/ProjectionModelsExamples.md`

- Projection models are read through the entity accessor or an index method, not through the table: `table.Query.Where(...).ToListAsync<TProjection>()` and `table.StatusIndex.Query.Where(...)` (a property) do not exist. Use `table.Transactions.Query(x => ...).ToListAsync<Transaction, TransactionSummary>()` and `table.StatusIndex.Query<Transaction>(x => ...).ToListAsync<Transaction, TransactionSummary>()`. `ToListAsync<TProjection>()` is only valid on a builder whose entity type is the projection (`Query<TransactionSummary>(...)`).
- A hand-written index is declared in a `partial` class of the generated table class (`new DynamoDbIndex<TProjection>(this, "StatusIndex")`), not in a `DynamoDbTableBase` subclass. The projection comes from the result type or a per-query `WithProjection`; the index constructor takes no projection string.
- A projection and its source entity must be in the same project (FDDB060 otherwise), and the key property of a source entity needs `[DynamoDbAttribute]` (DYNDB007).

---

### Corrected Behavior: `[GenerateAccessors]` shape and generated accessor operations

**Category:** API Correction

**Affected pages:** `docs/diagnostics/FDDB/FDDB003.md`, `docs/advanced-topics/TableGenerationCustomization.md`

- `[GenerateAccessors]` has no positional constructor argument and no `Name` property. Its settings are the named properties `Operations`, `Generate` and `Modifier` (`[GenerateAccessors(Operations = TableOperation.Get, Modifier = AccessModifier.Internal)]`). The FDDB003 page showed `[GenerateAccessors(TableOperation.Get, Name = "FetchOrder")]`, which does not compile.
- `Operations = TableOperation.All` already covers every operation, so adding a second `[GenerateAccessors]` for one of them (for example `All` plus `Query`) is FDDB003. List the operations of each modifier once.
- The `Scan` operation is generated only for entities marked `[Scannable]`.
- An entity with `[GenerateEntityProperty(Generate = false)]` has no accessor. Build its requests on the table's client, for example `new PutItemRequestBuilder<T>(DynamoDbClient, Options).ForTable(Name).WithItem(item).PutAsync()`; the `...Metadata.Instance` classes are not part of the API.

---

### Removed or Renamed: table classes and the pre-1.0 table API

**Category:** API Correction

**Affected pages:** `docs/CodeExamples.md`, `docs/SourceGeneratorGuide.md`, `docs/DeveloperGuide.md`, `docs/advanced-topics/MultiEntityTables.md`, `docs/advanced-topics/PerformanceOptimization.md`, `docs/advanced-topics/ManualPatterns.md`, `docs/advanced-topics/AdvancedTypes.md`, `docs/core-features/Configuration.md`, `docs/core-features/ExpressionFormatting.md`, `docs/reference/AdvancedTypesMigration.md`, `docs/reference/AttributeReference.md`, `docs/reference/AdoptionGuide.md`, `docs/reference/AdvancedTypesQuickReference.md`, `docs/reference/ApiImprovementsMigration.md`, `docs/advanced-topics/InternalArchitecture.md`

- **Table classes:** `DynamoDbTableBase` and hand-written table classes (`class MyTable : DynamoDbTableBase`) are gone. Table classes are generated from `[DynamoDbTable("name")]` (`<TableName>Table : IDynamoDbTable`) and extended with a `partial` class. Tables without entity classes use `DynamicTable` and `DynamicEntity` (see `docs/advanced-topics/DynamicTable.md`). `[DynamoDbEntity("name")]` takes no argument and is only for nested types.
- **Entity accessors:** `table.Query()`, `table.Get()`, `table.Put()` and `table.Update()` without an entity are no longer documented. Use the entity accessor (`table.Users.Query(...)`, `.Get(key)`, `.Put(entity).PutAsync()`, `.Update(key)...UpdateAsync()`). The accessor name is the class name plus `s` unless `[GenerateEntityProperty(Name = "...")]` renames it. `.ExecuteAsync()` on these builders does not exist (use `GetItemAsync()`, `PutAsync()`, `UpdateAsync()`, `DeleteAsync()`, `ToListAsync()`), and `ToListAsync()` and `GetItemAsync()` return mapped entities, not a response with `.Items`/`.Item`. `WithKey(name, value)` and `WithItem(...)` still exist on the typed builders.
- **Nested helper classes:** top-level `UserFields`, `UserKeys` and `UserIndexes` do not exist. The generator nests `Fields` and `Keys` in the entity (`User.Fields.Email`, `User.Keys.Pk(...)`, `Order.Keys.<Index>.Pk(...)`). `Keys.Pk()`/`Sk()` exist only for keys with a prefix, a constant value or a `[Computed]` format; a plain key takes the raw value.
- **Builder methods:** `WithExclusiveStartKey` is `StartAt`; `WithReturnConsumedCapacity` is `ReturnConsumedCapacity` (read it from `query.Response?.ConsumedCapacity`); `WithAttributeName` is `WithAttribute`; `WithProjectionExpression` is `WithProjection`; `WithConditionExpression` is `Where`; `Remove("REMOVE ...")` is `Set("REMOVE ...")`; `DynamoDbIndex.Scan<T>()` is `Scan().UsingIndex(name)`; `DynamoDbBatch.Write()` and `DynamoDbTransactions.Write()` are properties taking `.Add(table.Entity.Put(...))`. Update expressions use the generated `<Entity>UpdateModel`, not anonymous types.
- **Attributes and types:** `[Queryable]` and `[GlobalSecondaryIndex]` are removed (use `[GsiPartitionKey]`/`[GsiSortKey]`). `[BlobReference]` is ignored by the generator; use `[BlobStorage]` with `BlobData<T>`. `ReflectionMapper` and `UserMapper` do not exist; the generated mapper is the static `User.ToDynamoDb(user)`.
- **Computed keys:** a `[Computed]` key cannot name itself as a source (DYNDB033/DYNDB034). Put the key in its own property and use `[Extracted("Sk", n)]` source properties, or the named form `[Computed("TENANT#{TenantId}#TXN#{TransactionId}")]`.

---

### Corrected Behavior: query results, related entities and format values

**Category:** API Correction

**Affected pages:** `docs/advanced-topics/MultiEntityTables.md`, `docs/advanced-topics/CompositeEntities.md`, `docs/advanced-topics/GlobalSecondaryIndexes.md`, `docs/core-features/ExpressionFormatting.md`, `docs/advanced-topics/ManualPatterns.md`, `docs/reference/AdvancedTypesMigration.md`

- **`ToListAsync()` is entity-scoped.** On a multi-entity table it returns only the items that match the queried entity (generated `MatchesEntity`). It does not assemble `[RelatedEntity]` collections. `ToCompositeEntityAsync<T>()` assembles them; raw items come from `ToDynamoDbResponseAsync()`. A related type must be a `[DynamoDbTable]` entity on the same table.
- **`Where` is the key condition.** Conditions on non-key attributes go in `WithFilter`.
- **Format strings do not alias reserved words.** Lambda expressions alias attribute names automatically; format-string and manual expressions need `WithAttribute("#name", "name")` for reserved words such as `name` and `status`.
- **Numeric format specifiers produce numbers.** Numbers are sent as the DynamoDB Number type, so `D10` padding is trimmed and `N`, `C`, `P` output is not a valid number; format such values with `ToString(...)` and pass text. Booleans are sent as `BOOL`, not as the string `"true"`. Output uses the invariant culture.
- **Migration pattern.** An old and a new property cannot share one attribute name, so migration scenarios keep the old value under its own property (for example `CategoriesOld`) and store the new one under a new attribute name.

---

### Corrected Behavior: generator rules for accessors, keys and diagnostics

**Category:** API Correction

**Affected pages:** `docs/advanced-topics/MultiEntityTables.md`, `docs/advanced-topics/Discriminators.md`, `docs/CodeExamples.md`, `docs/core-features/ComputedKeyOverloads.md`, `docs/core-features/Configuration.md`, `docs/advanced-topics/PerformanceOptimization.md`, `docs/advanced-topics/AdvancedTypes.md`

- `[GenerateAccessors]` goes on the entity, and each operation can be configured by only one such attribute (FDDB003). `AccessModifier.Private` makes the generated table class fail to compile; use `Internal`.
- A `Prefix` on a `[Computed]` key is always error FDDB125, even when the format starts with the prefix. Remove the `Prefix` and put it in the `Format`.
- DYNDB102 is an error, not a warning.
- `[Scannable]` is required on at least one entity of the table, not on the table class.
- The `Result` overloads (`GetAsyncResult`, ...) exist only for entities with `[UseFluentResults]`. Table-level typed key overloads exist only on single-entity tables.
- The generated table class is named after the table (`documents` gives `DocumentsTable`).
- `IDynamoDbLogger` has eight members; a custom logger must implement all of them.

---

### Newly Documented: behavior that had no documentation

**Category:** New Documentation

- Cursor pagination with `Paginate(new PaginationRequest(pageSize, token))` and `query.Response?.GetEncodedPaginationToken()`: `docs/advanced-topics/PerformanceOptimization.md`.
- `ProjectionType` is ambiguous with `Amazon.DynamoDBv2.ProjectionType` (CS0104); qualify it as `Oproto.FluentDynamoDb.Metadata.ProjectionType`: `docs/advanced-topics/GlobalSecondaryIndexes.md`.
- Computed keys ignore the key attribute `Prefix` (FDDB125 note): `docs/advanced-topics/Discriminators.md`.
- `DynamicTable` as the replacement for `DynamoDbTableBase` in dynamic scenarios: `docs/advanced-topics/ManualPatterns.md`.

---

### Corrected Behavior: dynamic field removal and format specifier output

**Category:** API Correction

**Affected pages:** `docs/core-features/DynamicFields.md`, `docs/reference/FormatSpecifiers.md`

- **Dynamic field updates.** Update builders have no `Remove(...)` or `SetDynamicField(...)` method, and `WithValue` has no `AttributeValue` overload (it takes `string` and `decimal` values only, so pass a date as `DateTime.UtcNow.ToString("o")`). Pass a full expression to `Set(string)` (`Set("SET #f = :v")`, `Set("REMOVE #f")`), or assign a `DynamicFieldCollection` inside `Set(x => new ProductUpdateModel { DynamicFields = changes })`. Examples that call `ChangesOnly()` inside a `Set` lambda do not compile today (issue #235) and are unchanged.
- **`DynamicFieldCollection.Remove(...)` on a new collection does nothing.** It records a removal only while change tracking is on and only for a field that exists, so a removal needs a loaded entity or a manual `REMOVE` expression.
- **Format specifier output uses the invariant culture.** `d` gives `01/15/2024`, `D` gives `Monday, 15 January 2024`, `t` gives `10:30`, `P` gives `12.34 %` and `C` gives `¤123.45`.
- **Numbers are sent as the DynamoDB Number type.** `D10` padding is trimmed and `%`, `¤` or `,` output is not a valid number, so format such values with `ToString(...)` and pass text. Booleans are sent as `BOOL`.
- **No escape for literal braces.** Every `{...}` in a format string is a placeholder. An invalid specifier throws a `FormatException` when the expression is translated, not at compile time. `Format` on an attribute is applied at translation time and is not validated by the generator.
- **Format-string examples on non-key attributes use `WithFilter`.** `Where` is the key condition. `WithLogger` takes an `IDynamoDbLogger` (`new MicrosoftExtensionsLoggingAdapter(logger)`).

---

## [2026-11-28]

### API Correction: Per-Operation Consistent Read Override

**Category:** API Correction

**Summary:** Documentation showed `.UseConsistentRead(false)` on Query builders as a per-operation override. That method exists only on `FluentDynamoDbOptions`; builders had no way to turn consistent read off. Builders now have `UsingConsistentRead(bool)` ([#231](https://github.com/oproto/fluent-dynamodb/issues/231)), and the docs use it. Also corrected non-existent `.WithConsistentRead(...)` calls to `.UsingConsistentRead(...)`.

---

### File: docs/core-features/Configuration.md

**Before:**
```csharp
var users = await table.Users.Query()
    .Where(x => x.TenantId == tenantId)
    .UseConsistentRead(false)  // Explicit override
    .ToListAsync();
```

**After:**
```csharp
var users = await table.Users.Query()
    .Where(x => x.TenantId == tenantId)
    .UsingConsistentRead(false)  // Explicit override
    .ToListAsync();
```

**Reason:** `UseConsistentRead(bool)` is an options-level method and does not exist on request builders (CS1061). The builder method is `UsingConsistentRead(bool)`, added in #231. The `FluentDynamoDbOptions` method table in `Configuration.md` was updated to point to the new overload.

---

### File: docs/BREAKING_CHANGES_v0.9.md (removed)

**Change:** File deleted. It was superseded by `docs/BREAKING_CHANGES_v1.0.md`, and its only per-builder consistent read example used the nonexistent `.UseConsistentRead(false)`.

**Reason:** Obsolete migration guide for v0.9. Remove it from derived documentation as well.

---

### File: docs/reference/ApiReference.md

**Before:** Get, Query and Scan builder tables listed only `UsingConsistentRead()`.

**After:** Each table also lists `UsingConsistentRead(bool)`: "Explicitly enable or disable consistent reads (overrides an options-level default)".

**Reason:** Documents the new overload.

---

### File: docs/advanced-topics/InternalArchitecture.md, docs/reference/Troubleshooting.md, docs/reference/LoggingTroubleshooting.md

**Before:**
```csharp
.WithConsistentRead(true)
.WithConsistentRead(false)
```

**After:**
```csharp
.UsingConsistentRead(true)
.UsingConsistentRead(false)
```

**Reason:** `WithConsistentRead` does not exist on any builder. The method is `UsingConsistentRead`; the `bool` overload now exists. The surrounding examples in these files use older builder patterns and were not otherwise changed.

---

### Removed or Renamed: pre-1.0 builder, helper-class and attribute patterns

**Category:** API Correction

**Affected pages:** `README.md`, `docs/README.md`, `docs/QUICK_REFERENCE.md`, `docs/CodeExamples.md`, `docs/DeveloperGuide.md`, `docs/SourceGeneratorGuide.md`, `docs/getting-started/*`, `docs/core-features/` (BasicOperations, EntityDefinition, QueryingData, KeyInputMode, ExpressionBasedUpdates, MixingUpdateExpressionApproaches, LinqExpressions, BatchOperations, Transactions, MapsAndLists, FluentResults, ComputedKeyOverloads, LoggingConfiguration), `docs/reference/` (Troubleshooting, ErrorHandling, ApiReference), `docs/advanced-topics/TableGenerationCustomization.md`, `docs/examples/ProjectionModelsExamples.md`

- **Entry points.** `table.Put()`, `Get()`, `Update()` and `Query` without an entity or key, `Query.Where<T>(...)`, `WithFilter<T>(...)`, `WithCondition(...)`, `OnIndex(...)` and `.ExecuteAsync()` on Get and Query builders do not exist. Use the entity accessor: `table.Users.Get(key).GetItemAsync()`, `table.Users.PutAsync(user)`, `table.Users.Update(key).Set(...).UpdateAsync()`, `table.Users.Query(x => ...).ToListAsync()`. `Where(...)` is the condition method on Put, Update and Delete builders. `WithKey(name, value)` and `WithItem(...)` still exist on the typed builders. `ScannableDynamoDbTable` does not exist; `Scan()` is generated for `[Scannable]` entities.
- **Results.** `GetItemAsync()` returns the entity or `null` (not a response with `Item` or `IsSuccess`), and `ToListAsync()` returns `List<T>` (not a response with `Items`). `BatchGetResponse` and `TransactionGetResponse` have `GetItem<T>(index)`, `GetItems<T>(params int[])` and `HasUnprocessedKeys`, not a `Responses` property.
- **Indexes.** `UsingIndex(...)`, `Order.Indexes.X` and `OrderIndexes` do not exist. Query the generated index property of the table class: `table.StatusIndex.Query<Order>(x => x.Status == "pending")`. The property is a non-generic `DynamoDbIndex`, so the entity type goes on `Query<T>`. Index properties are PascalCase (`TenantIndex`, not `gsi1`). A GSI partition key accepts only an equality condition, and a query on a non-key property needs a GSI.
- **Generated helper classes.** Top-level `UserFields`, `UserKeys`, `UserIndexes` and `UserMapper` are never generated. Use the nested `User.Fields` and `User.Keys`, and `User.ToDynamoDb(user)` and `User.FromDynamoDb<User>(map)` on the entity. `Keys.Pk()` and `Keys.Sk()` exist only for keys with a prefix, a constant value or `[Computed]`; a plain key takes the raw value. GSI key builders (`Order.Keys.StatusIndex.Pk(...)`) exist only for computed or prefixed GSI keys. `Keys.BuildPk`/`BuildSk` are `Keys.Pk`/`Keys.Sk`.
- **Attributes.** `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` are `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]` (with `Name`). `[Queryable]` is removed; key roles define the supported operations, and the EntityDefinition section "Queryable Attributes" is now "Query Capabilities". `[BlobReference]` is deprecated (DYNDB104); use `[BlobStorage]` with `BlobData<T>` and register the provider with `FluentDynamoDbOptions.WithBlobStorage(...)`. `[DynamoDbEntity]` is for nested map types and table entities use `[DynamoDbTable]`. `DynamoDbTableBase` was removed in v1.0 (tables are generated).
- **Computed keys.** A `[Computed]` property cannot name itself as a source (DYNDB033/DYNDB034). Put the format on the key property (`[Computed("PRODUCT#{ProductId}")]`) and mark the source properties `[Extracted("Pk", 0)]`, where the index is the placeholder index; `[Extracted]` takes no format string or `Separator`. A `Prefix` on a computed key is error FDDB125, so the prefix goes in the format. Named placeholders resolve against mapped or `[Extracted]` properties (FDDB092). A constant sort key is a read-only property (`{ get; } = "METADATA"`), not `[Computed(Format = "METADATA")]`.
- **Update builders.** `Add(x => x.Set, value)` and `Delete(x => x.Set, value)` do not exist. Set operations are `Set(x => new ProductUpdateModel { Categories = x.Categories.Add("a") })` and `.Delete(...)`, for `HashSet<T>` properties only; lists use `Append`/`Prepend`/`ListAppend`/`ListPrepend`. Lambda `Set()` takes the generated `<Entity>UpdateModel`, not an anonymous type. String `Set()` takes a full expression that starts with its clause keyword (`SET`, `REMOVE`, ...); the builders have no `Remove(...)` method.
- **Encryption helpers.** `table.Encrypt()` and `table.EncryptValue()` belonged to the removed `DynamoDbTableBase` and have no equivalent on generated tables. `EncryptionContext.Current` is `DynamoDbOperationContext.EncryptionContextId` (`WithEncryptionContext()` was removed, see 2026-12-04). The LinqExpressions section "Manual Encryption in Queries" now says so and its examples are unchanged.
- **Exceptions and diagnostics.** `ValidationException` is not an AWS SDK type for DynamoDB; catch `AmazonDynamoDBException` with `ErrorCode == "ValidationException"`. The diagnostics are DYNDB001, DYNDB002 and DYNDB010 (there are no `DYNAMO00x` codes). Generated files are `User.g.cs`, `UserUpdateModel.g.cs`, `UserUpdateExpressions.g.cs` and `UsersTable.g.cs`; a missing generator shows up as CS0117 on `User.Keys`.
- **Removed page.** `docs/advanced-topics/STSIntegration.md` was split into `ClientConfiguration.md` (table-level client, DynamoDB Local, timeouts, regions, proxies) and `ScopedSecurity.md` (per-request `WithClient()`, STS-scoped credentials).

---

### Corrected Behavior: queries, updates, batches and generated code

**Category:** API Correction

**Affected pages:** `docs/core-features/` (BasicOperations, EntityDefinition, QueryingData, KeyInputMode, ExpressionBasedUpdates, MixingUpdateExpressionApproaches, LinqExpressions, BatchOperations, Transactions, MapsAndLists, FluentResults), `docs/reference/` (ErrorHandling, ApiReference, Troubleshooting), `docs/getting-started/*`, `README.md`, `docs/SourceGeneratorGuide.md`, `docs/DeveloperGuide.md`, `docs/advanced-topics/InternalArchitecture.md`, `docs/advanced-topics/TableGenerationCustomization.md`, `docs/examples/ProjectionModelsExamples.md`

- **Key conditions and keys.** Key conditions use only the partition and sort key; other attributes (a date range, a status) go in `WithFilter`. A lambda cannot compare strings with `<` or `>`; use `CompareTo(...)` or `Between(...)`. `Get`, `Update` and `Delete` on an entity with a partition and a sort key take both values, including the typed computed-key accessors (`table.Events.GetAsync(2024, 12, 25, "keynote")`). Two properties cannot map to the same attribute name.
- **Format strings.** Write the stored attribute names (`pk`, not the C# property name) and alias reserved words (`#status` plus `WithAttribute`). A format-string value is a value, so `Where("attribute_not_exists({0})", User.Fields.UserId)` is wrong; use `Where(x => x.UserId.AttributeNotExists())`. In an interpolated string (`$"..."`) C# evaluates `{0}` itself, so write `{{0}}` or use a plain string. The library already encodes pagination tokens (`Paginate`, `GetEncodedPaginationToken`); hand-written token helpers are not needed.
- **Expression-based updates.** Properties marked `[Encrypted]` are encrypted in `Set(x => new UserUpdateModel { ... })`, and a missing encryptor makes `UpdateAsync()` throw `InvalidOperationException` (the "implementation deferred" note and `EncryptionRequiredException` were wrong). Key and unmapped properties are not on the update model, so assigning them is a compile error, not a runtime exception. There is no operator between two properties (`x.BaseScore + x.BonusScore` fails with CS0019); only property and value. A builder cannot mix string-based and expression-based `Set()` (`InvalidOperationException`), and a second `Set()` of the same kind replaces the first, so combine clauses in one expression. DynamoDB update expressions have no string concatenation; use `list_append` on a list.
- **LINQ expressions.** A local function cannot be used in an expression tree (CS8110); call a static method or a method of a captured object that does not reference the entity parameter. OR between two entity conditions is supported in `WithFilter` and rejected only in key conditions; `.kiro/steering/fluentdynamodb.md` still states the old rule. Captured values are evaluated by compiling a small value-only expression, so the AOT note no longer says that no dynamic code is used.
- **Batch and transaction builders.** Exceeding the operation limit throws `InvalidOperationException` (`Batch contains 26 operations, but DynamoDB supports a maximum of 25 operations per batch...`). The `BatchGetResponse` constructor is internal, so retry logic works on the SDK response and its `UnprocessedKeys`. `PutItemRequestBuilder<T>` requires `T : class, IDynamoDbEntity`. A builder added to a transaction supplies the client, so `ExecuteAsync(null)` does not throw "missing client". The transaction builder throws `Oproto.FluentDynamoDb.Mapping.FieldEncryptionException` (the KMS package has a second type of the same name). `ItemCollectionMetrics` values are lists of SDK objects, read with `SizeEstimateRangeGB`. A batch put serializes the entity with the table's `IFieldEncryptor`.
- **Generated code.** The accessor name is the class name plus `s` unless `[GenerateEntityProperty(Name = "ReadOnlyEntities")]` renames it. Accessors emit `Get`, `Update`, `Delete` and `ConditionCheck` with key arguments only, `Put()` and `Put(entity)`, three `Query` overloads and `Scan` for `[Scannable]` entities; there is no `QueryAsync(pk)` or parameterless `Get()`. The generated table class is the PascalCased table name plus `Table` (`"test-table"` gives `TestTableTable`). Listings of `IDynamoDbEntity` members are generated code that users never write, with signatures `ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null)` and `FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null)`. `loggerFactory.ToDynamoDbLogger<UsersTable>()` creates the logging adapter.
- **Nested types and known limits.** A `List<NestedEntity>` property needs `[DynamoDbMap]` and a `[DynamoDbEntity]` element type. Nested list operations (`x.Metadata.Keywords.Append(...)`) and a nested counter do not compile with the current update expression types (`UpdateExpressionProperty<Metadata>` exposes no members); the MapsAndLists sections say so and show assigning the complete nested list through `MetadataUpdateModel`. A single-valued `[RelatedEntity]` property is reported as DYNDB009 and was removed from the QUICK_REFERENCE example. Record types, enum keys with `Format = "D"` and a key pair computed from one source property do not compile and stay as library candidates (#236).
- **Projection reads.** Reading a projection from an entity or index query uses `ToListAsync<TEntity, TProjection>()` (`table.DateIndex.Query<Transaction>(x => x.Date == dayKey).ToListAsync<Transaction, TransactionAnalytics>()`), not `ToListAsync<TProjection>()`.
- **Steering examples.** `.kiro/steering/documentation.md` showed `ExecuteAsync()` on a query, an interpolated format string and `Fields` classes that are not generated; `.kiro/steering/entity-patterns.md` mixed correct and incorrect key examples in one block.

---

### Newly Documented: behavior that had no documentation

**Category:** New Documentation

- Reading batch and transaction get results by position with `GetItem<T>(index)`, `GetItems<T>(...)` and `HasUnprocessedKeys`: `docs/core-features/BasicOperations.md`, `BatchOperations.md`, `Transactions.md`, `FluentResults.md`.
- Inspecting an update with `ToUpdateItemRequest()` and its `UpdateExpression`: `docs/core-features/ExpressionBasedUpdates.md` ("Test Update Expressions").
- GSI key builders for a computed GSI key (`[Computed("STATUS#{Status}")]` and `Order.Keys.StatusIndex.Pk("pending")`): `docs/core-features/BasicOperations.md`.
- Chunking batch writes with `Enumerable.Chunk(25)`: `docs/core-features/BatchOperations.md`.
- The query capabilities that key roles provide, replacing `[Queryable]`: `docs/core-features/EntityDefinition.md`.
- The surface the accessor generator emits: `docs/reference/ApiReference.md`.

---

## [2026-09-21]

### New Feature Documentation: Bare `[RelatedEntity]` Inference

**Category:** New Feature Documentation

**Summary:** The `[RelatedEntity]` attribute now supports a parameterless form that infers the sort key matching pattern from the child entity's `DerivedDiscriminatorPattern` metadata. The child entity type is automatically extracted from the property's generic type argument (`List<T>` → `T`). Three new compile-time diagnostics (FDDB130, FDDB131, FDDB132) provide actionable errors when inference fails. Existing explicit `[RelatedEntity("pattern")]` usage is fully backward compatible and unaffected.

---

### File: docs/advanced-topics/CompositeEntities.md

**Change:** Added "Bare RelatedEntity (Recommended)" subsection presenting the parameterless `[RelatedEntity]` as the recommended approach for composite entity relationships. Added "Fallback: Explicit Pattern" subsection with the existing explicit pattern example. Added comparison table listing three tiers (bare, explicit pattern, named placeholder) with description and when-to-use guidance.

**Before:**
```csharp
// Only explicit pattern syntax documented
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**After:**
```csharp
// Bare RelatedEntity (recommended) — pattern inferred from child entity
[RelatedEntity]
public List<InvoiceLine> Lines { get; set; } = new();

// Explicit pattern (fallback) — still supported
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**Reason:** New bare `[RelatedEntity]` inference feature eliminates manual pattern duplication by deriving the sort key matching pattern from the child entity's key definition. Documentation added to show the recommended bare syntax alongside the existing explicit pattern as a fallback.

---

### File: docs/reference/AttributeReference.md

**Change:** Updated the `[RelatedEntity]` section to document the parameterless constructor `RelatedEntityAttribute()`, the nullable `SortKeyPattern` property (type `string?`, default `null`), inference behavior (child entity type from property generic type argument, sort key pattern from child entity's `DerivedDiscriminatorPattern`), and compile-time diagnostic codes FDDB130, FDDB131, FDDB132 with their trigger conditions.

**Before:**
```csharp
// Only explicit constructor documented
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**After:**
```csharp
// Parameterless constructor (recommended) — pattern inferred automatically
[RelatedEntity]
public List<InvoiceLine> Lines { get; set; } = new();

// Explicit pattern constructor (still supported)
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();

// Diagnostics: FDDB130 (unresolved entity type), FDDB131 (trivial sort key),
// FDDB132 (table mismatch)
```

**Reason:** Reference documentation updated to reflect the full bare `[RelatedEntity]` API surface including parameterless constructor, nullable `SortKeyPattern`, inference behavior, and new compile-time diagnostics.

---

### File: .kiro/steering/fluentdynamodb.md

**Change:** Updated "Composite Entity Definition" section to show bare `[RelatedEntity]` syntax first with a comment indicating it is recommended, retained the existing explicit-pattern example as fallback. Updated the `RelatedEntity Attribute` properties table to mark `Pattern (positional)` as optional with default `null` (inferred from child entity metadata).

**Before:**
```csharp
// Only explicit pattern shown
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**After:**
```csharp
// Bare inference (recommended) — pattern inferred from child entity's DerivedDiscriminatorPattern
[RelatedEntity]
public List<InvoiceLine> Lines { get; set; } = new();

// Explicit pattern (fallback — still supported)
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**Reason:** Steering file updated so AI assistants in consuming projects see the recommended bare `[RelatedEntity]` syntax first. The bare form eliminates manual pattern duplication while producing identical generated code to the explicit form.

---

## [2026-09-19]

### New Feature Documentation: Named Property Placeholders

**Category:** New Feature Documentation

**Summary:** Named property placeholders allow developers to write `{PropertyName}` and `{PropertyName:format}` tokens directly in `[Computed]` format strings and `[RelatedEntity]` sort key patterns, replacing the positional `{0}`, `{1}` syntax that requires separately listed source property names. The source generator normalizes named placeholders to positional form at compile time, preserving full backward compatibility. Six new diagnostics (FDDB091–FDDB096) provide compile-time feedback for common mistakes.

---

### File: docs/core-features/EntityDefinition.md

**Change:** Added "Named Property Placeholders" section under the Computed Keys documentation. Includes a complete entity class example using named placeholder syntax, a side-by-side comparison of named vs positional producing the same key output, and a note that existing positional syntax remains supported and is not deprecated.

**Before:**
```csharp
// Only positional syntax documented
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;
```

**After:**
```csharp
// Named placeholders (preferred) — self-documenting
[Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
public string Sk { get; set; } = string.Empty;

// Positional (also supported) — equivalent output
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;
```

**Reason:** New named property placeholder feature implemented. Documentation added to show the preferred `{PropertyName}` syntax alongside the existing positional syntax, with a note on backward compatibility.

---

### File: docs/core-features/ComputedFieldFormatSpecifiers.md

**Change:** Updated to present named placeholder syntax as the recommended approach throughout. Added `{Date:yyyy-MM-dd}` and `{Sequence:D4}` examples using named syntax paired with their positional equivalents. Added "Named Placeholders (Recommended)" subsections in Basic Usage and each format specifier example. Updated the Quick Reference table to include named placeholder column.

**Before:**
```csharp
// Only positional syntax shown
[Computed("EventDate", "Category", Format = "{0:yyyy-MM-dd}#{1}")]
public string Sk { get; set; } = string.Empty;
```

**After:**
```csharp
// Named placeholders (recommended)
[Computed("{EventDate:yyyy-MM-dd}#{Category}")]
public string Sk { get; set; } = string.Empty;

// Positional (also supported)
[Computed("EventDate", "Category", Format = "{0:yyyy-MM-dd}#{1}")]
public string Sk { get; set; } = string.Empty;
```

**Reason:** Named placeholders support .NET format specifiers using `{PropertyName:format}` syntax. Documentation updated to show named syntax first (recommended) with positional equivalents for each example, demonstrating feature parity.

---

### File: docs/advanced-topics/CompositeEntities.md

**Change:** Added "Named Placeholder Patterns" subsection alongside existing wildcard-only pattern documentation. Shows `[RelatedEntity("{OrderId}#LINE#*")]` example and a multi-property example with `{InvoiceNumber}`. Added note that existing wildcard-only patterns continue to work unchanged.

**Before:**
```csharp
// Only wildcard patterns documented
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**After:**
```csharp
// Named placeholder — references the OrderId property by name
[RelatedEntity("{OrderId}#LINE#*")]
public List<OrderLine> Lines { get; set; } = new();

// Wildcard-only (also supported)
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**Reason:** Named placeholders in `[RelatedEntity]` sort key patterns make patterns self-documenting. `{PropertyName}` tokens are resolved against entity properties at compile time while `*` wildcards are preserved. Documentation added alongside existing wildcard-only examples.

---

### File: docs/reference/AttributeReference.md

**Change:** Updated `[Computed]` attribute section with: named placeholder format string syntax documentation, detection rule (single `params` arg containing `{`), format specifier support with named placeholders, FDDB091–FDDB096 diagnostic references, and backward compatibility note. Updated `[RelatedEntity]` attribute section with: "Named Placeholders in Sort Key Patterns" subsection documenting `{PropertyName}` token resolution, source property inference from patterns, and updated pattern examples table.

**Before:**
```csharp
// [Computed] section — only positional syntax
[Computed("InvoiceNumber", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]

// [RelatedEntity] section — only wildcard patterns
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
```

**After:**
```csharp
// [Computed] section — named placeholders (recommended) + positional (also supported)
[Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}")]
// Detection rule: single params arg containing '{' → named-placeholder format string

// [RelatedEntity] section — named placeholders + wildcard patterns
[RelatedEntity("{OrderId}#LINE#*")]
// {PropertyName} tokens resolved at compile time; SourceProperties inferred from pattern
```

**Reason:** Reference documentation updated to reflect the full named placeholder API surface for both `[Computed]` and `[RelatedEntity]` attributes, including detection rules, format specifier support, diagnostic codes, and backward compatibility.

---

### File: docs/core-features/format-strings-guide.md

**Change:** Added "Format Strings in Computed Keys" section with "Named Placeholders (Recommended)" listed before "Positional Placeholders (Also Supported)". Includes complete entity examples for both syntaxes, format specifier examples with named placeholders, and a "Named vs Positional Comparison" table labeling named as recommended.

**Before:**
```
// No computed key format string section existed in this guide
```

**After:**
```csharp
// Named Placeholders (Recommended)
[Computed("ENTRY#{Date:yyyy-MM-dd}")]
public string Pk { get; set; } = string.Empty;

// Positional Placeholders (Also Supported)
[Computed("Date", Format = "ENTRY#{0:yyyy-MM-dd}")]
public string Pk { get; set; } = string.Empty;
```

**Reason:** The format strings guide is the primary reference for formatting in the library. Added computed key format string section with named syntax presented as recommended, giving users a clear entry point for the preferred approach.

---

### Files: docs/diagnostics/FDDB/FDDB091.md, FDDB092.md, FDDB093.md, FDDB094.md, FDDB095.md, FDDB096.md

**Description:** Created six new diagnostic reference pages for named placeholder diagnostics. Each page follows the existing FDDB diagnostic format with Code & Severity table, Message section, Description, Example triggering the diagnostic, and Fix section with corrected code.

| Code | Severity | Title |
|------|----------|-------|
| FDDB091 | Error | Ambiguous named placeholder usage — multiple positional args with `{`, or named Format with explicit source properties |
| FDDB092 | Error | Unresolved named placeholder — `{Name}` not matching any declared property |
| FDDB093 | Error | Mixed named and positional placeholders in same format string |
| FDDB094 | Error | Malformed placeholder — unclosed brace `{Name` without `}` |
| FDDB095 | Error | Empty placeholder — `{}` in format string |
| FDDB096 | Warning | Ambiguous placeholder name/index — `{0}` matching both property name and positional index |

**Before:**
```csharp
// No diagnostic — ambiguous or invalid named placeholder syntax silently ignored
[Computed("{InvoiceNumber}", "{LineNumber}")]  // Multiple args with '{'
[Computed("INVOICE#{InvoiceNubmer}")]          // Typo in property name
[Computed("{Year}#{0}")]                       // Mixed named and positional
```

**After:**
```
Error FDDB091: Multiple positional arguments containing '{' — use single format string
Error FDDB092: Named placeholder '{InvoiceNubmer}' does not match any property
Error FDDB093: Format string mixes named and positional placeholders
Error FDDB094: Unclosed brace at character offset N
Error FDDB095: Empty placeholder '{}' at character offset N
Warning FDDB096: Placeholder '{0}' matches both property name and positional index
```

**Reason:** Six new compile-time diagnostics provide actionable feedback for common named placeholder mistakes. Each diagnostic page documents the exact compiler message, common causes, example triggering code, and the corrected form.

---

### File: .kiro/steering/fluentdynamodb.md

**Change:** Updated "Computed Keys with Format String" section to show named placeholder syntax first (labeled "preferred") with positional syntax retained below (labeled "also supported"). Updated "Separator vs Format" table to include named format row. Updated `[RelatedEntity]` composite entity example to use `{InvoiceNumber}` named placeholder with wildcard-only pattern noted as alternative.

**Before:**
```csharp
// Computed Keys with Format String — positional only
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;

// RelatedEntity — wildcard only
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
```

**After:**
```csharp
// Named placeholders (preferred) — source properties inferred automatically
[Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
public string Sk { get; set; } = string.Empty;

// Positional placeholders (also supported)
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;

// RelatedEntity — named placeholder with wildcard
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
// Also supported: wildcard-only pattern "INVOICE#*#LINE#*"
```

**Reason:** Steering file updated so AI assistants in consuming projects see the preferred named placeholder syntax first. Named placeholders are self-documenting and eliminate positional index bookkeeping while producing identical generated output.

---

## [2026-09-18]

### AOT-Safe Pattern Matching in Generated Code

**Category:** Clarification

### File: docs/advanced-topics/CompositeEntities.md

**Change:** Updated "Pattern Matching Rules" section and added new "How Pattern Matching Works" subsection documenting that generated code uses AOT-safe `string.Split` + segment comparison instead of `System.Text.RegularExpressions.Regex.IsMatch`. Added generated code example, supported delimiters list, and known limitation about adjacent wildcard-literal patterns.

**Before:**
```
1. **Exact match**: No wildcard, matches SK exactly
2. **Prefix match**: Ends with `*`, matches SK starting with the prefix
3. **Case sensitive**: Patterns are case-sensitive
4. **Order matters**: Items are returned in sort key order
```

**After:**
```
1. **Exact match**: No wildcard, matches SK exactly (or starts with pattern followed by `#`)
2. **Wildcard match**: `*` matches any single segment between delimiters
3. **Case sensitive**: Patterns are case-sensitive
4. **Order matters**: Items are returned in sort key order

[New subsection: "How Pattern Matching Works" with generated code example, delimiter inference explanation, and known limitation]
```

**Reason:** Generated code changed from `Regex.IsMatch` to `string.Split` + segment comparison for Native AOT compatibility. Documentation updated to reflect the actual matching mechanism and document a known limitation with adjacent wildcard-literal patterns (e.g., `"PREFIX#*SUFFIX"`).

---

### File: docs/reference/AttributeReference.md

**Change:** Updated `[RelatedEntity]` Behavior section to clarify that pattern matching is AOT-safe using `string.Split`, note delimiter inference, and list supported custom delimiters.

**Before:**
```
- The source generator creates the mapping logic automatically
```

**After:**
```
- The source generator creates AOT-safe mapping logic automatically using `string.Split` + segment comparison (no regex)
- The delimiter is inferred from the character before the first `*` in the pattern (defaults to `#`)
- Custom delimiters (`_`, `:`, `|`) are supported and auto-detected
```

**Reason:** Same AOT-safe pattern matching change. Reference documentation updated for consistency with the CompositeEntities guide.

---

## [2026-08-17]

### New Feature: Compound Key Discrimination (FDDB104)

**Category:** New Feature Documentation

### File: docs/advanced-topics/Discriminators.md

**Description:** Added "Compound Key Discrimination" section documenting the new automatic compound promotion behavior. When two entities share the same discriminator pattern on one key property (same specificity score), the source generator inspects the other key's pattern and, if different, generates a compound `MatchesEntity` check that verifies both key patterns. This suppresses FDDB102/DISC004 false positives and emits FDDB104 info diagnostics. Section covers: symmetric positive constraints, asymmetric exclusion guards, resolution rules table, multi-entity group behavior, and generated code examples.

### File: docs/diagnostics/FDDB/FDDB104.md

**Description:** Created new diagnostic documentation page for FDDB104 (Info severity). Documents the message format, when it fires, example triggering code, generated behavior, and relationship to FDDB102/DISC004 suppression.

### File: .kiro/steering/fluentdynamodb.md

**Description:** Added compact "Compound Key Discrimination (Multi-Entity Tables)" reference section with code example, behavior table, and diagnostics reference. Updated file date to 2026-08-17.

**Before:**
```csharp
// Two entities with same SK prefix on same table → DISC004 error or FDDB102 warning
// No automatic resolution for same-score overlaps
```

**After:**
```csharp
// Two entities with same SK prefix but different PK prefixes → FDDB104 info
// Generated MatchesEntity checks BOTH sk StartsWith("CAP#") AND pk StartsWith("PLATFORM#"/"TENANT#")
// FDDB102/DISC004 suppressed — resolved automatically via compound promotion
```

**Reason:** New compound key discrimination feature automatically resolves same-score discriminator overlaps by inspecting cross-key patterns. Documentation added across all relevant files: human-readable advanced topics guide, diagnostic reference page, and AI steering file.

---

## [2026-08-14]

### New Diagnostic: FDDB126 — Constant Key Non-Const Reference Detection

**Category:** New Feature Documentation

### File: docs/diagnostics/FDDB/FDDB126.md

**Description:** Added diagnostic documentation page for FDDB126, which is emitted when a key property (`[PartitionKey]` or `[SortKey]`) uses expression-body (`=>`) or read-only auto-property (`{ get; }`) syntax but references a non-compile-time-constant value (e.g., `static readonly` field, property access, or method call). The diagnostic has Error severity and halts code generation for the affected entity.

| Code | Severity | Title |
|------|----------|-------|
| FDDB126 | Error | Key property references non-compile-time-constant value |

**Before:**
```csharp
// No diagnostic — generator silently produces uncompilable code (CS0200)
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => DynamoDB.DefaultSortKeyValue;  // static readonly — NOT const
}
// Generated: entity.Sk = attrValue.S; → CS0200 "property has no setter"
```

**After:**
```csharp
// FDDB126 Error: Property 'Sk' uses expression-body or read-only auto-property syntax
// but its value is not a compile-time constant — use a string literal or a 'const' field instead
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => "PROFILE";  // ✅ String literal — compile-time constant
    // OR
    public string Sk => Constants.SortKey;  // ✅ const field — compile-time constant
}
```

**Reason:** New diagnostic detects when a read-only key property references a value that `SemanticModel.GetConstantValue()` cannot resolve at compile time. Previously the source generator silently fell through to normal code generation, emitting property assignments for properties with no setter — producing uncompilable output. The diagnostic guides users to use string literals or `const` field references instead.

---

### File: docs/diagnostics/README.md

**Change:** Updated diagnostic index to include FDDB126. Incremented total count and added row to the FDDB table.

---

### File: docs/core-features/ConstantKeyDetection.md

**Change:** Added "Non-Compile-Time Constants (FDDB126)" subsection documenting which patterns are NOT supported as constant keys and why, with examples of `static readonly`, property access, and method call patterns that trigger FDDB126.

**Reason:** Users need to understand the boundary between valid constant key patterns (string literals, `const` fields) and invalid patterns (runtime values) that trigger the new diagnostic.

---

## [2026-08-14]

### Unified Keys Class API — Breaking Change Documentation

**Category:** Pattern Update

**Summary:** All documentation files referencing `BuildPk()`/`BuildSk()` or `Keys.Key()` have been updated to use the unified `Pk()`/`Sk()` API. The `Key()` composite method and `BuildPk()`/`BuildSk()` methods have been removed from the generated Keys class. Bare keys (no prefix, no computed) no longer generate passthrough methods.

---

### File: .kiro/steering/fluentdynamodb.md

**Before:**
```csharp
// Generated methods:
Order.Keys.Pk("12345")           // Returns "ORDER#12345"
Order.Keys.Sk("abc")             // Returns "META#abc" (if SK has prefix)
Order.Keys.Key("12345", "abc")   // Returns ("ORDER#12345", "META#abc")

// Computed keys:
Event.Keys.BuildPk(2024, 12, 25)              // Returns "2024#12#25"

// Best practice:
var (pk, sk) = Order.Keys.Key(orderId, lineId);
```

**After:**
```csharp
// Generated methods:
Order.Keys.Pk("12345")           // Returns "ORDER#12345"
Order.Keys.Sk("abc")             // Returns "META#abc" (if SK has prefix)

// Computed keys use same Pk()/Sk() methods:
Event.Keys.Pk(2024, 12, 25)                   // Returns "2024#12#25"

// Best practice — use Pk() and Sk() separately:
var pk = Order.Keys.Pk(orderId);
var sk = Order.Keys.Sk(lineId);
```

**Reason:** The `Key()` composite method and `BuildPk()`/`BuildSk()` methods have been removed. All key construction now flows through unified `Pk()` and `Sk()` methods, which handle prefix-based, computed, and constant key patterns.

---

### File: .kiro/steering/entity-patterns.md

**Before:**
```csharp
// Quick Reference table:
| Key construction | `Entity.Keys.Pk(value)` | `Entity.CreatePk(value)` |
```

**After:**
```csharp
// Quick Reference table:
| Key construction (prefix) | `Entity.Keys.Pk(value)` | `Entity.CreatePk(value)` |
| Key construction (computed) | `Entity.Keys.Pk(a, b, c)` | `Entity.Keys.BuildPk(a, b, c)` |
| Construct PK and SK separately | `Entity.Keys.Pk(...)` + `Entity.Keys.Sk(...)` | `Entity.Keys.Key(pk, sk)` |
```

**Reason:** Added computed key construction pattern and separate PK/SK construction to the Quick Reference. Added "Common Mistakes" entries for `BuildPk`/`BuildSk` and `Keys.Key()`.

---

### File: docs/core-features/BasicOperations.md

**Before:**
```csharp
// Composite Key Patterns section existed with Keys.Key() examples
var (pk, sk) = User.Keys.Key(userId, profileType);
```

**After:**
Section removed entirely — `Keys.Key()` no longer exists.

**Reason:** The `Key()` composite method has been removed from the generated Keys class. Use `Pk()` and `Sk()` independently.

---

### File: docs/core-features/ConstantKeyDetection.md

**Before:**
```csharp
// Composite Key() Method section:
Customer.Keys.Key("cust-123")  // Returns ("CUSTOMER#cust-123", "PROFILE")
AppConfig.Keys.Key()           // Returns ("APP_CONFIG", "SETTINGS")
```

**After:**
Section removed — use `Pk()` and `Sk` independently.

**Reason:** The `Key()` composite method has been removed. Documentation updated to show `Pk()` and `Sk` used independently.

---

### File: DISCUSSION_whats_new_since_1.0.7.md

**Before:**
```csharp
Event.Keys.BuildPk(2024, 12, 25)
Keys.BuildSk(new DateOnly(2024, 3, 15), "electronics")
var (pk, sk) = Customer.Keys.Key("cust-123");
```

**After:**
```csharp
Event.Keys.Pk(2024, 12, 25)
Keys.Sk(new DateOnly(2024, 3, 15), "electronics")
var pk = Customer.Keys.Pk("cust-123");
var sk = Customer.Keys.Sk;  // constant key
```

**Reason:** Updated all key construction examples to unified API. Added new "Unified Keys Class API" section documenting the consolidation.

---

## [2026-07-17]

### SonarQube S6966 False Positive — Transaction Composition Pattern

**Category:** Clarification

### File: docs/reference/Troubleshooting.md

**Description:** Added new "Third-Party Analyzer False Positives" section documenting SonarQube rule S6966 ("Awaitable method should be used") incorrectly firing on transaction composition patterns. When users pass builders to `DynamoDbTransactions.Write.Add(...)`, SonarQube detects that the builder has an async terminal method (`PutAsync()`, `UpdateAsync()`, `DeleteAsync()`) and suggests awaiting it — but the builder is being composed into a transaction, not executed independently. The section explains the false positive, why it's incorrect, and provides `#pragma warning disable S6966` suppression guidance.

**Before:**
No documentation existed for this third-party analyzer interaction.

**After:**
```csharp
// SonarQube S6966 fires here — suppress with pragma
#pragma warning disable S6966
await DynamoDbTransactions.Write
    .Add(table.Transactions.Put(transaction))
    .Add(table.Orders.Update(orderId).Set(x => new OrderUpdateModel { Status = "shipped" }))
    .ExecuteAsync();
#pragma warning restore S6966
```

**Reason:** Users reported SonarQube S6966 warnings when composing operations into transactions via `.Add()`. The warning is a false positive from SonarAnalyzer.CSharp — the analyzer doesn't understand that builder objects passed to `.Add()` are not meant to be awaited individually. This is the same class of false positive reported for EF Core `DbContext.Add` vs `AddAsync`. Documentation added to help users understand and suppress the warning.

---

## [2026-07-12]

### New Diagnostics: FDDB120–FDDB123 — Constant Key Conflict Detection

**Category:** New Feature Documentation

### Files: docs/diagnostics/FDDB/FDDB120.md, FDDB121.md, FDDB122.md, FDDB123.md

**Description:** Added per-code diagnostic documentation pages for the four new constant key detection diagnostics. Each page includes code identifier, severity, message format, description, triggering example, and fix example. Updated `docs/diagnostics/README.md` index to include the new codes.

| Code | Severity | Title |
|------|----------|-------|
| FDDB120 | Error | Constant key conflicts with computed attribute |
| FDDB121 | Error | Prefix not applicable to constant key |
| FDDB122 | Error | Cannot extract from constant key |
| FDDB123 | Error | Empty constant key value |

**Reason:** The constant key detection feature (introduced in this release) adds four new compile-time diagnostics that catch invalid configurations. Each diagnostic halts code generation for the affected entity. Documentation pages enable the `helpLinkUri` on each `DiagnosticDescriptor` to resolve to a useful page at `https://fluentdynamodb.dev/diagnostics/FDDB12x`.

---

## [2026-07-12]

### New Feature Documentation: Constant Key Detection

**Category:** New Feature Documentation

### File: docs/core-features/ConstantKeyDetection.md

**Description:** Added comprehensive documentation for the constant key detection feature. The source generator now detects key properties returning fixed compile-time string values via expression-body (`=>`) or read-only auto-property syntax and propagates the constant through the entire generation pipeline. Documentation covers: detection patterns, Keys class simplification, convenience method simplification, serialization/deserialization behavior, update model exclusion, auto-discriminator derivation, and four new diagnostics (FDDB120–FDDB123).

**Before:**
```csharp
// Manual discriminator configuration required for fixed sort key values
[DynamoDbTable("Customers", DiscriminatorProperty = "sk", DiscriminatorValue = "PROFILE")]
public partial class Customer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}

// Convenience methods required passing the constant sort key value
var customer = await table.Customers.Get(customerId, "PROFILE").GetItemAsync();
```

**After:**
```csharp
// Constant key detected automatically — no manual discriminator needed
[DynamoDbTable("Customers")]
public partial class Customer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => "PROFILE";  // Constant key — expression body
}

// Convenience methods simplified — constant SK injected internally
var customer = await table.Customers.Get(customerId).GetItemAsync();
```

**Reason:** New feature enables concise declaration of fixed key values using C# language constructs (expression-body and read-only auto-property syntax). The source generator auto-derives discriminator patterns, simplifies generated convenience methods, and handles serialization/deserialization correctly for properties that may lack setters. Four new diagnostics (FDDB120–FDDB123) catch invalid configurations at compile time.

---

## [2026-06-29]

### Fix: Update Method Parameter Ordering in KeyInputMode Documentation

**Category:** API Correction

### File: docs/core-features/KeyInputMode.md

**Before:**
```csharp
// Generated accessor signature
public GetItemRequestBuilder<Order> Get(
    string pK, 
    string sK, 
    KeyInputMode mode = KeyInputMode.Default)
```

(No clarification that Update methods have a different parameter order due to pre-existing KeyCondition parameter)

**After:**
```csharp
// Generated Get/Delete/ConditionCheck accessor signature
public GetItemRequestBuilder<Order> Get(
    string pK, 
    string sK, 
    KeyInputMode mode = KeyInputMode.Default)

// Generated Update accessor signature (KeyCondition before KeyInputMode)
public OrderUpdateBuilder Update(
    string pK,
    string sK,
    KeyCondition keyCondition = KeyCondition.None,
    KeyInputMode mode = KeyInputMode.Default)
```

**Reason:** The "Parameter Position" section only showed the Get signature, implying `KeyInputMode` is always the parameter immediately after keys. For `Update` methods, `KeyCondition` was the pre-existing optional parameter and must come before `KeyInputMode` for backwards compatibility. Added the Update signature to clarify this distinction.

---

## [2026-06-29]

### New Feature Documentation: Computed Field Format Specifiers

**Category:** New Feature Documentation

### File: docs/core-features/ComputedFieldFormatSpecifiers.md

**Description:** Added comprehensive documentation for .NET format specifier support in computed field format strings. Documents usage with DateOnly (`{0:yyyy-MM-dd}`), integer zero-padding (`{0:D4}`), and enum formatting (`{0:G}`). Covers format specifier precedence rules, source property `DynamoDbAttribute.Format` fallback behavior, `CultureInfo.InvariantCulture` usage, and backwards compatibility.

**Before:**
```csharp
// Format specifiers in computed fields were not supported — silently broken
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("EventDate", "Category", Format = "{0}#{1}")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("eventDate")]
    public DateOnly EventDate { get; set; }

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}
// Produced: "03/15/2024#electronics" (locale-dependent ToString())
```

**After:**
```csharp
// Format specifiers now work correctly across all operation paths
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("EventDate", "Category", Format = "{0:yyyy-MM-dd}#{1}")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("eventDate")]
    public DateOnly EventDate { get; set; }

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}
// Produces: "2024-03-15#electronics" (consistent across Put, Update, and Key builder paths)
```

**Reason:** New format specifier support for computed field format strings. Typed values are now passed directly to `string.Format` with `CultureInfo.InvariantCulture` when format specifiers are present, enabling correct formatting via `IFormattable` implementations. Additionally, source properties with `[DynamoDbAttribute(Format = "...")]` now serve as a fallback format specifier when the computed format placeholder has no explicit specifier.

---

## [2026-06-28]

### Breaking Change: Async KMS Key Resolver and Per-Property Key Alias Support

**Category:** Pattern Update

**Summary:** The `IKmsKeyResolver` interface has been converted from synchronous to asynchronous, the `[Encrypted]` attribute gains a `KeyAlias` property for per-property key selection, and the encryption pipeline now threads key alias through `FieldEncryptionContext` to `ResolveKeyIdAsync`. This is a **breaking change** — all `IKmsKeyResolver` implementations must be updated.

---

### File: docs/advanced-topics/FieldLevelSecurity.md

#### IKmsKeyResolver Interface — Breaking Change

**Before:**
```csharp
public interface IKmsKeyResolver
{
    string ResolveKeyId(string? contextId);
}
```

**After:**
```csharp
public interface IKmsKeyResolver
{
    Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default);
}
```

**Reason:** The synchronous `ResolveKeyId` method was the only blocking call in an otherwise fully-async encryption pipeline, forcing multi-tenant implementations into anti-patterns (preloading all mappings, blocking on async contexts). The new async method also accepts a `keyAlias` parameter for per-property key selection and a `CancellationToken` for cooperative cancellation.

---

#### [Encrypted] Attribute — New KeyAlias Property

**Before:**
```csharp
[Encrypted]
[DynamoDbAttribute("ssn")]
public string Ssn { get; set; } = string.Empty;

[Encrypted]
[DynamoDbAttribute("accountNumber")]
public string AccountNumber { get; set; } = string.Empty;
// All encrypted properties use the same KMS key
```

**After:**
```csharp
[Encrypted(KeyAlias = "pii")]
[DynamoDbAttribute("ssn")]
public string Ssn { get; set; } = string.Empty;

[Encrypted(KeyAlias = "financial")]
[DynamoDbAttribute("accountNumber")]
public string AccountNumber { get; set; } = string.Empty;
// Different properties can use different KMS keys based on data classification
```

**Reason:** Per-property key alias support enables different encrypted fields on the same entity to use different KMS keys based on data classification (e.g., PII vs. financial data). The `KeyAlias` property defaults to `null`; when omitted, the resolver falls through to context-based or default key resolution.

---

#### DefaultKmsKeyResolver Constructor — New aliasKeyMap Parameter

**Before:**
```csharp
var resolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/default-key",
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a-key",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b-key"
    });
```

**After:**
```csharp
var resolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/default-key",
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a-key",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b-key"
    },
    aliasKeyMap: new Dictionary<string, string>
    {
        ["pii"] = "arn:aws:kms:us-east-1:123456789012:key/pii-key",
        ["financial"] = "arn:aws:kms:us-east-1:123456789012:key/financial-key"
    });
```

**Reason:** The new `aliasKeyMap` parameter enables mapping key aliases (declared on `[Encrypted(KeyAlias = "...")]`) to specific KMS key ARNs. Resolution priority is: aliasKeyMap → contextKeyMap → defaultKeyId. Both maps use case-sensitive lookups.

---

#### FieldEncryptionContext — New KeyAlias Property

**Before:**
```csharp
public class FieldEncryptionContext
{
    public string? ContextId { get; init; }
    public int CacheTtlSeconds { get; init; } = 300;
    public bool IsExternalBlob { get; init; }
    public string? EntityId { get; init; }
}
```

**After:**
```csharp
public class FieldEncryptionContext
{
    public string? ContextId { get; init; }
    public string? KeyAlias { get; init; }
    public int CacheTtlSeconds { get; init; } = 300;
    public bool IsExternalBlob { get; init; }
    public string? EntityId { get; init; }
}
```

**Reason:** The `KeyAlias` property carries the data classification alias from the `[Encrypted]` attribute through the pipeline to `ResolveKeyIdAsync`. The source generator populates this from `[Encrypted(KeyAlias = "...")]`; when omitted, it defaults to `null`.

---

#### Migration Guide for Existing IKmsKeyResolver Implementations

**Before (custom implementation):**
```csharp
public class MyTenantKeyResolver : IKmsKeyResolver
{
    public string ResolveKeyId(string? contextId)
    {
        // Synchronous lookup
        return _tenantKeyMap[contextId ?? "default"];
    }
}
```

**After (custom implementation):**
```csharp
public class MyTenantKeyResolver : IKmsKeyResolver
{
    public async Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Can now use async operations (database lookups, vault calls, etc.)
        if (keyAlias is not null && _aliasMap.TryGetValue(keyAlias, out var aliasKey))
            return aliasKey;

        return await _tenantKeyService.GetKeyAsync(contextId ?? "default", cancellationToken);
    }
}
```

**Reason:** All `IKmsKeyResolver` implementations must migrate from `ResolveKeyId` to `ResolveKeyIdAsync`. The new method signature enables true async key resolution (e.g., from databases, secrets managers, or external APIs), per-property key selection via `keyAlias`, and cooperative cancellation via `CancellationToken`.

---

## [2026-06-27]

### New Feature Documentation: Named Blob Providers

**Category:** New Feature Documentation

### File: docs/core-features/NamedBlobProviders.md

**Description:** Added comprehensive documentation for the Named Blob Providers feature, which extends `FluentDynamoDbOptions` to support registering multiple `IBlobStorageProvider` instances by name and extends the `[BlobStorage]` attribute with an optional `Provider` property for per-property blob backend routing.

Documentation covers:
- Motivation (multiple blob backends per entity)
- `[BlobStorage(Provider = "name")]` attribute usage with examples
- `FluentDynamoDbOptions` registration patterns (default + named providers)
- `GetBlobProvider(string? name)` resolution behavior and error scenarios
- Backwards compatibility (existing entities work unchanged)
- Complete end-to-end example with multiple providers

### New Attribute Property: `BlobStorageAttribute.Provider`

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Provider` | `string?` | `null` | Name of the blob storage provider to use. When null, the default provider is used. |

**Before:**
```csharp
// Single provider for all blob properties — no per-property routing
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(new S3BlobProvider(s3Client, "my-bucket"));

[DynamoDbTable("Documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [BlobStorage]
    [DynamoDbAttribute("content")]
    public Stream Content { get; set; } = Stream.Null;

    [BlobStorage]
    [DynamoDbAttribute("thumbnail")]
    public Stream Thumbnail { get; set; } = Stream.Null;
}
// Both Content and Thumbnail use the same S3 bucket
```

**After:**
```csharp
// Multiple named providers for different blob properties
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(new S3BlobProvider(s3Client, "default-bucket"))
    .WithBlobStorage("images", new S3BlobProvider(s3Client, "images-bucket"))
    .WithBlobStorage("documents", new S3BlobProvider(s3Client, "docs-bucket"));

[DynamoDbTable("Documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [BlobStorage(Provider = "documents")]
    [DynamoDbAttribute("content")]
    public Stream Content { get; set; } = Stream.Null;

    [BlobStorage(Provider = "images")]
    [DynamoDbAttribute("thumbnail")]
    public Stream Thumbnail { get; set; } = Stream.Null;
}
// Content routes to "docs-bucket", Thumbnail routes to "images-bucket"
```

**Reason:** New feature enables per-property blob provider routing. Entities can now store different blob properties in different backends (e.g., images in one S3 bucket, documents in another). The `Provider` property on `[BlobStorage]` specifies which named provider to use; when omitted, the default provider is used, preserving full backwards compatibility.

---

## [2026-06-27]

### Removed Per-Call IBlobStorageProvider Examples from FluentResults Documentation

**Category:** Pattern Update

### File: docs/core-features/FluentResults.md

**Description:** Removed four code examples that showed passing `IBlobStorageProvider` directly to FluentResults terminal methods. These overloads were removed as part of the hydration path consolidation (see CHANGELOG.md `[Unreleased]` → `### Removed`). Blob storage is now configured exclusively via `FluentDynamoDbOptions.WithBlobStorage(...)` at table construction time.

**Before:**
```csharp
// With blob storage support
var result = await table.Users.Get(userId)
    .GetItemAsyncResult(blobProvider);

// With blob storage
var result = await table.Users.Put(user).PutAsyncResult(blobProvider);

// With blob storage
var result = await table.Users.Query()
    .Where(x => x.TenantId == tenantId)
    .ToListAsyncResult(blobProvider);

// With blob storage
var result = await table.Logs.Scan()
    .ToListAsyncResult(blobProvider);
```

**After:**
```csharp
// All terminal methods resolve the blob provider automatically from options
var result = await table.Users.Get(userId).GetItemAsyncResult();
var result = await table.Users.Put(user).PutAsyncResult();
var result = await table.Users.Query()
    .Where(x => x.TenantId == tenantId)
    .ToListAsyncResult();
var result = await table.Logs.Scan().ToListAsyncResult();
```

**Reason:** The `IBlobStorageProvider` parameter overloads on `GetItemAsyncResult`, `PutAsyncResult`, and `ToListAsyncResult` have been removed. Blob storage is now configured at table construction time via `new FluentDynamoDbOptions().WithBlobStorage(provider)`. Documentation updated to reflect the only supported pattern.

---

## [2026-06-27]

### New Feature Documentation: Schema Versioning Attribute

**Category:** New Feature Documentation

### File: docs/advanced-topics/SchemaVersioning.md

**Description:** Added comprehensive documentation for the new `FluentDynamoDbSchemaVersionAttribute` assembly-level attribute, which provides a schema versioning mechanism that decouples generated code shapes from the NuGet package version. Consumers declare a target schema version, and the source generator uses that declaration to determine which code shape to emit.

Documentation covers:
- Purpose and motivation (graceful generated code evolution)
- Consumer usage with `[assembly: FluentDynamoDbSchemaVersion(1, 0)]`
- Versioning semantics (major = breaking changes, minor = additive-only)
- Support window policy (N and N-1 major versions)
- Migration guidance template for future version bumps
- All seven new diagnostic codes (FDDB110–FDDB116)

### New Diagnostics: FDDB110–FDDB116

| Code | Severity | Description |
|------|----------|-------------|
| FDDB110 | Warning | Assembly does not declare `[FluentDynamoDbSchemaVersion]` — defaults to 1.0 |
| FDDB111 | Error | Declared schema version is below the minimum supported version |
| FDDB112 | Error | Declared schema version is above the current (unrecognized future version) |
| FDDB113 | Info | Declared version is older but still supported — upgrade available |
| FDDB114 | Error | Major version must be at least 1 |
| FDDB115 | Error | Minor version must be at least 0 |
| FDDB116 | Error | Multiple `[FluentDynamoDbSchemaVersion]` attributes detected |

**Before:**
```csharp
// No schema version declaration — consumer has no explicit contract with the
// source generator about which code shape they target. Generated code may
// change silently on NuGet package upgrade.
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

**After:**
```csharp
// Explicit schema version contract — consumer declares which generated code
// shape they target. Generator emits compatible code and diagnostics guide
// migration when needed.
[assembly: FluentDynamoDbSchemaVersion(1, 0)]

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

**Reason:** New schema versioning mechanism enables graceful generated code evolution. Consumers can now migrate at their own pace by bumping their declared version when ready to adopt new code shapes, rather than being forced to adapt on NuGet package upgrade. The attribute acts as a contract: the generator emits code compatible with the declared version, and consumers use only APIs from that version.

---

## [2026-06-26]

### New Feature Documentation: Centralized Diagnostics Reference

**Category:** New Feature Documentation

**Description:** Added `docs/diagnostics/` directory containing structured documentation for all 103 diagnostic codes emitted by the source generator. Organized into five prefix subdirectories:
- `DYNDB/` — Core entity validation (62 codes)
- `FDDB/` — Table/index generation (25 codes)
- `PROJ/` — Projection model validation (8 codes)
- `DISC/` — Discriminator configuration (6 codes)
- `SEC/` — Security and package dependencies (2 codes)

Each code has a dedicated markdown page with: code identifier, severity, message format, description, triggering example, and fix example.

An index page at `docs/diagnostics/README.md` provides grouped tables with links to all per-code pages.

**Reason:** The fluentdynamodb.dev website team can serve per-code diagnostic pages at the URL pattern `https://fluentdynamodb.dev/diagnostics/{CODE}` (e.g., `https://fluentdynamodb.dev/diagnostics/DYNDB001`). This matches the `helpLinkUri` now set on all `DiagnosticDescriptor` definitions, making diagnostics clickable directly from the IDE error list.

---

## [2026-07-07]

### New Diagnostics: FDDB100–FDDB103 — Unified Key Format & Discriminator Conflict Detection

**Category:** New Feature Documentation

### File: docs/advanced-topics/Discriminators.md

**Description:** Added documentation for four new compile-time diagnostics that detect conflicts and redundancy in key format and discriminator pattern configurations. These diagnostics are emitted by the source generator during entity analysis.

---

#### FDDB100 — PrefixFormatConflict (Error)

**Before:**
```csharp
// No compile-time detection — runtime mismatch between prefix and format
[PartitionKey(Prefix = "ORDER")]
[DynamoDbAttribute("pk")]
[Computed("CustomerId", "OrderId", Format = "TENANT#{0}#{1}")]
public string Pk { get; set; } = string.Empty;
// Key prefix says "ORDER#..." but format produces "TENANT#..." — silent contradiction
```

**After:**
```csharp
// FDDB100 Error: Property 'Pk' has Prefix='ORDER' (expecting format to start with 'ORDER#')
// but ComputedAttribute.Format='TENANT#{0}#{1}' does not match
[PartitionKey(Prefix = "ORDER")]
[DynamoDbAttribute("pk")]
[Computed("CustomerId", "OrderId", Format = "TENANT#{0}#{1}")]
public string Pk { get; set; } = string.Empty;

// Fix: Either remove the Prefix or align the Format
[PartitionKey(Prefix = "ORDER")]
[DynamoDbAttribute("pk")]
[Computed("CustomerId", "OrderId", Format = "ORDER#{0}#{1}")]
public string Pk { get; set; } = string.Empty;
```

**Reason:** FDDB100 detects when a key property's explicit `Prefix` conflicts with an explicit `ComputedAttribute.Format` that doesn't start with `"{Prefix}{Separator}"`. This prevents silent runtime mismatches between key building and discriminator logic.

---

#### FDDB101 — DiscriminatorKeyFormatConflict (Error)

**Before:**
```csharp
// No compile-time detection — explicit discriminator silently disagrees with key shape
[DynamoDbTable("orders", DiscriminatorProperty = "sk", DiscriminatorPattern = "USER#*")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Key produces "ORDER#..." but discriminator expects "USER#..." — incorrect filtering
}
```

**After:**
```csharp
// FDDB101 Error: Entity 'Order' specifies DiscriminatorPattern on attribute 'sk' as 'USER#*'
// but the key format derives pattern 'ORDER#*'
[DynamoDbTable("orders", DiscriminatorProperty = "sk", DiscriminatorPattern = "USER#*")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}

// Fix: Align the discriminator with the key format, or remove it (auto-derived)
[DynamoDbTable("orders")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Auto-derives DiscriminatorPattern = "ORDER#*" from key format
}
```

**Reason:** FDDB101 detects when an explicit `DiscriminatorPattern` on `DynamoDbTableAttribute` contradicts the pattern that would be derived from the referenced key property's format. This prevents incorrect entity filtering in multi-entity tables.

---

#### FDDB102 — OverlappingAutoDerivedPatterns (Warning)

**Before:**
```csharp
// No warning — overlapping auto-derived patterns silently resolved by exclusion guards
[DynamoDbTable("shared")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Derived: "ORDER#*"
}

[DynamoDbTable("shared")]
public partial class OrderLine
{
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("OrderId", "LineId", Format = "ORDER#{0}#LINE#{1}")]
    public string Sk { get; set; } = string.Empty;
    // Derived: "ORDER#*#LINE#*" — overlaps with Order's "ORDER#*"
}
```

**After:**
```csharp
// FDDB102 Warning: Entities 'Order' and 'OrderLine' have overlapping auto-derived patterns
// 'ORDER#*' and 'ORDER#*#LINE#*' on attribute 'sk' — consider adding more specificity
// to key formats

// Exclusion guards are still generated (warning is advisory).
// Fix: Add more specificity to the less-specific entity's key format
[DynamoDbTable("shared")]
public partial class Order
{
    [SortKey(Prefix = "ORDER_META")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Derived: "ORDER_META#*" — no longer overlaps with "ORDER#*#LINE#*"
}
```

**Reason:** FDDB102 warns when two entities on the same table both have auto-derived discriminator patterns where one is a superset of the other. The source generator still generates correct exclusion guards, but the warning encourages clearer key design. Only emitted when both patterns are auto-derived (not explicit).

---

#### FDDB103 — RedundantExplicitDiscriminator (Info)

**Before:**
```csharp
// Explicit discriminator is specified but matches what would be auto-derived
[DynamoDbTable("orders", DiscriminatorProperty = "sk", DiscriminatorPattern = "ORDER#*")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Developer manually specified what the generator would derive anyway
}
```

**After:**
```csharp
// FDDB103 Info: Entity 'Order' specifies DiscriminatorPattern='ORDER#*' which is
// automatically derivable from the key format — the explicit specification can be removed

// Simplified (remove redundant explicit discriminator):
[DynamoDbTable("orders")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Auto-derives DiscriminatorPattern = "ORDER#*" from sort key format
}
```

**Reason:** FDDB103 informs the developer that their explicit `DiscriminatorPattern` exactly matches the auto-derived pattern from the key format. The explicit specification is redundant and can be removed to simplify the entity definition. This is informational only — no behavior change.

---

### Auto-Derivable DiscriminatorPattern from Key Format

**Category:** New Feature Documentation

### File: docs/advanced-topics/Discriminators.md

**Description:** `DiscriminatorPattern` is now automatically derivable from key format configurations. When a key property has a prefix or computed format, the source generator derives the discriminator pattern by replacing `{N}` placeholders with `*` wildcards. This eliminates the need to manually specify `DiscriminatorPattern` in most cases.

**Before:**
```csharp
// Developer must manually keep discriminator in sync with key format
[DynamoDbTable("orders", DiscriminatorProperty = "sk", DiscriminatorPattern = "ORDER#*")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
```

**After:**
```csharp
// Generator auto-derives discriminator from key format — no manual specification needed
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Auto-derived: NormalizedKeyFormat = "ORDER#{0}"
    // Auto-derived: DiscriminatorPattern = "ORDER#*" (on "sk" attribute)
    // Sort key preferred over partition key for discrimination
}
```

**Reason:** The key format string already describes the shape of a key value (e.g., `"ORDER#{0}"`). By replacing placeholders with `*`, the discriminator pattern (`"ORDER#*"`) is derived automatically. This eliminates redundancy, prevents drift between key definitions and discriminator logic, and reduces boilerplate. Sort keys are preferred over partition keys for discrimination (single-table designs typically discriminate on SK). Explicit discriminators remain supported for cases where discrimination cannot be inferred from key format.

---

## [2026-07-06]

### Internal Simplification: ComputedFieldMetadata Format Normalization

**Category:** Pattern Update

### File: Oproto.FluentDynamoDb/Metadata/ComputedFieldMetadata.cs

**Before:**
```csharp
public class ComputedFieldMetadata
{
    public string[] SourceProperties { get; set; } = Array.Empty<string>();
    public string Separator { get; set; } = "#";
    public string? Prefix { get; set; }
    public string? PrefixSeparator { get; set; }
}
```

**After:**
```csharp
public class ComputedFieldMetadata
{
    public string[] SourceProperties { get; set; } = Array.Empty<string>();
    public string Format { get; set; } = "{0}";
}
```

**Reason:** Internal simplification — all computed field configurations (Separator, Prefix, PrefixSeparator) are now pre-compiled into a single format string at source-generator time. The runtime only needs `string.Format(Format, values)` to reconstruct computed values, aligning the Update path with the existing Put and Key builder paths. The user-facing `ComputedAttribute` API is unchanged.

---

### New Diagnostic: FDDB090 — Format Placeholder Count Mismatch

**Category:** New Feature Documentation

### File: Oproto.FluentDynamoDb.SourceGenerator/Diagnostics/DiagnosticDescriptors.cs

**Before:**
No `FDDB090` diagnostic existed.

**After:**
```csharp
// FDDB090 is emitted when an explicit Format placeholder count doesn't match source property count
// Severity: Error
// Message: "Computed property '{0}' has format '{1}' with {2} placeholders but {3} source properties"
```

**Reason:** Compile-time validation of format string correctness. When a user specifies an explicit `Format` on a `ComputedAttribute`, the source generator now verifies that the number of positional placeholders (`{0}`, `{1}`, etc.) matches the number of declared source properties, and emits an error diagnostic if they don't match.

---

## [2026-07-05]

### New Documentation: Computed Field Updates

**Category:** New Feature Documentation

### File: docs/core-features/ComputedFieldUpdates.md

**Description:** Added comprehensive documentation for the computed field update model redesign. Documents the source-property-based update pattern (setting source properties to trigger automatic recomputation of computed field values), update model property exclusions (key properties, extracted-of-keys, source-of-key-computed excluded at compile time), direct assignment as an alternative, and the three new runtime diagnostics (FDDB071, FDDB072, FDDB073). Includes complete examples for GSI key updates via source properties, multiple independent computed fields, conditional updates, and best practices.

**Key Sections:**
- Update Model Property Exclusions — what's included/excluded and why
- Source-Property-Based Updates — automatic recomputation pattern with prefix handling
- Direct Assignment — alternative approach for pre-computed values
- Diagnostics (FDDB071, FDDB072, FDDB073) — causes, messages, and fixes
- Examples — GSI key updates, multiple computed fields, conditional patterns
- Best Practices — prefer source properties, local variables, don't mix approaches

**Before (runtime error):**
```csharp
// Previously, setting key properties threw at runtime
.Set(x => new ProductUpdateModel { Pk = "new-value" })
// Threw InvalidUpdateOperationException at runtime
```

**After (compile-time error):**
```csharp
// Now, key properties are excluded from the update model entirely
// .Set(x => new ProductUpdateModel { Pk = "new-value" })
// ↑ Compile error: ProductUpdateModel does not contain 'Pk'

// Source-property-based update for non-key computed fields:
.Set(x => new ProductUpdateModel { Status = "Active", Region = "US-East" })
// Automatically generates: SET #gsi1pk = :p0 (value: "Active#US-East")
```

**Reason:** New feature enables type-safe computed field updates with automatic recomputation, replacing manual string concatenation and preventing common bugs (partial updates, mixed assignment, entity parameter references).

## [2026-06-23]

### New Documentation: Put Key Prefix Automatic Application

**Category:** Added

### File: docs/core-features/PutKeyPrefixBehavior.md

**Description:** Added documentation explaining automatic key prefix application during Put operations. Covers how Auto mode detects and applies prefixes to key properties, how Value mode always prepends the prefix, how Raw mode passes key values unchanged, computed key exclusion, and per-call `WithKeyMode(KeyInputMode)` overrides. Includes code examples for each mode and migration guidance for existing users.

**Before:**
```csharp
// Manual prefix construction required before Put
var order = new Order
{
    Pk = Order.Keys.Pk(orderId),  // "ORDER#12345"
    Sk = Order.Keys.Sk(lineId),   // "LINE#abc"
    Total = 99.99m
};
await table.Orders.Put(order).PutAsync();
```

**After:**
```csharp
// Auto mode applies prefix automatically during Put serialization
var order = new Order
{
    Pk = orderId,   // Automatically becomes "ORDER#12345"
    Sk = lineId,    // Automatically becomes "LINE#abc"
    Total = 99.99m
};
await table.Orders.Put(order).PutAsync();
```

**Reason:** Put operations now automatically apply configured key prefixes during serialization based on the resolved `KeyInputMode`. This eliminates the most common source of bugs for new library users who forgot to call `Entity.Keys.Pk(value)` before Put operations. Existing code using `Entity.Keys.Pk(value)` continues to work unchanged because Auto mode detects the prefix is already present and passes through.

## [2026-07-03]

### New Documentation: Computed Key Typed Parameter Overloads

**Category:** New Feature Documentation

### File: docs/core-features/ComputedKeyOverloads.md

**Description:** Added comprehensive documentation for the new typed parameter convenience overloads generated for entities with computed keys. Documents when overloads are generated vs. skipped, before/after patterns, parameter type resolution, computed key with prefix handling, both-keys-computed scenarios, consistency across CRUD methods, table-level overloads, and the relationship with KeyInputMode.

### Updated Documentation: KeyInputMode Per-Call Parameter on Generated Accessors

**Category:** New Feature Documentation

### File: docs/core-features/KeyInputMode.md

**Description:** Added "Per-Call KeyInputMode Parameter on Generated Accessors" section documenting when the `KeyInputMode mode` parameter appears on generated accessor methods, its position in the signature, per-call override examples for Auto/Value/Raw modes, propagation to convenience async methods and table-level methods, and interaction with prefix configuration on individual keys.

## [2026-06-19]

### Non-String Key Type Support — Bugfix Clarification

**Category:** Clarification

**Summary:** Added documentation clarifying that non-string key types (enum, int, long, Guid, DateTime, DateOnly, TimeOnly, and nullable value types) are fully supported as partition keys and sort keys when they have no prefix and are not computed. Previously, the source generator produced uncompilable code for these configurations. The fix ensures correct `AttributeValue` construction in generated accessor methods.

### File: docs/core-features/EntityDefinition.md

**Change:** Added "Non-String Key Types" section documenting support for entities with non-string partition/sort key types (enum, int, Guid, DateTime, etc.) without prefixes. Includes examples showing that the source generator correctly handles type-appropriate DynamoDB serialization (numeric types as `N`, string/enum/Guid/date types as `S`).

**Reason:** The source generator previously produced uncompilable code (CS1503 errors) for entities with non-string key types that had no prefix and were not computed. After the bugfix, non-string keys are a first-class supported pattern that should be documented.

### Tautological Exclusion Guard Detection — New Diagnostic (DISC006)

**Category:** Clarification

**Summary:** Added documentation for the new DISC006 diagnostic to the "Overlapping Pattern Resolution" section in `docs/advanced-topics/Discriminators.md`. DISC006 fires when a computed exclusion guard is tautological — identical to the entity's own positive match criterion — which would make `MatchesEntity` always return `false`.

### File: docs/advanced-topics/Discriminators.md

**Change:** Updated the "Compile-Time Diagnostics" table to include DISC006 (Error severity). Added a complete example showing when DISC006 fires (Contains-strategy entity `*#ROLE#*` overlapping with Complex-strategy entity `USER#*#ROLE#*`), an explanation of why this happens, and resolution steps (use StartsWith instead of Contains, use ExactMatch, or redesign key structure).

**Reason:** New source generator bugfix detects tautological exclusion guards at compile time (emitting DISC006 error) instead of silently generating unreachable code. Users encountering this diagnostic need to understand what it means and how to fix their discriminator patterns.

## [2026-06-20]

### Overlapping Discriminator Pattern Resolution — New Feature Documentation

**Category:** Clarification

**Summary:** Added a new "Overlapping Pattern Resolution" section to `docs/advanced-topics/Discriminators.md` documenting the most-specific pattern matching feature for overlapping discriminator patterns on multi-entity tables.

### File: docs/advanced-topics/Discriminators.md

**Change:** Added comprehensive "Overlapping Pattern Resolution" section covering:
- How specificity scoring works (split on `*`, count non-empty literal segments)
- ExactMatch always wins precedence
- Complete Invoice/InvoiceLine hierarchy example without `entity_type` attribute
- Generated exclusion guard code examples
- DISC004 (error), DISC005 (info), and DISC006 (error) compile-time diagnostics
- When overlap resolution does and does not apply

**Reason:** New source generator feature enables automatic disambiguation of overlapping discriminator patterns using compile-time specificity analysis. Users need to understand how the feature works, what diagnostics they may encounter, and how to resolve DISC004 ambiguity errors and DISC006 tautological exclusion errors.

## [2026-06-16]

### MatchesEntity Three-Tier Discrimination — Behavioral Fix

**Category:** Clarification

**Summary:** Added warnings and best practices to `docs/advanced-topics/Discriminators.md` and `docs/advanced-topics/MultiEntityTables.md` documenting that multi-entity tables without discriminator configuration will only check key attribute presence for entity type filtering. Without a discriminator, items from different entity types sharing the same key structure may pass the `MatchesEntity` check, leading to wrong-type hydration.

### File: docs/advanced-topics/Discriminators.md

**Change:** Added "Best Practice 6: Always Configure Discriminators on Multi-Entity Tables" section with a prominent warning block explaining the Tier 3 behavior, code examples showing the risky pattern vs the correct pattern, and guidance that single-entity tables do not need discriminators.

**Reason:** The `MatchesEntity` method now uses a three-tier approach. Tier 3 (multi-entity without discriminator) only checks key attributes — users need to understand this tradeoff and configure discriminators explicitly.

### File: docs/advanced-topics/MultiEntityTables.md

**Change:** Added "Best Practice 7: Always Configure Discriminators" section with a warning block and code example, cross-linking to the Discriminators guide.

**Reason:** Multi-entity table users should be warned at the point where they're configuring multi-entity tables, not only in the discriminator-specific docs.

## [2026-04-30]

### Index Attribute Redesign — Breaking API Change

**Category:** Pattern Update

**Summary:** All documentation files referencing `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` have been updated to use the new `[GsiPartitionKey]`, `[GsiSortKey]`, and `[LsiSortKey]` attributes. This is a breaking API change — the old attributes have been removed entirely.

**Reason:** The old `[GlobalSecondaryIndex]` attribute required `IsPartitionKey = true` or `IsSortKey = true` boolean flags, which were error-prone. The new attributes encode the key role and index type directly in the attribute name, making misconfiguration impossible. New diagnostic codes DYNDB120–DYNDB127 have been added for compile-time validation of index attribute configurations.

### File: docs/advanced-topics/GlobalSecondaryIndexes.md

**Before:**
```csharp
[GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

[GlobalSecondaryIndex("status-index", IsSortKey = true)]
[DynamoDbAttribute("createdAt")]
public DateTime CreatedAt { get; set; }
```

**After:**
```csharp
[GsiPartitionKey("status-index")]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

[GsiSortKey("status-index")]
[DynamoDbAttribute("createdAt")]
public DateTime CreatedAt { get; set; }
```

**Reason:** Replaced `[GlobalSecondaryIndex]` with `[GsiPartitionKey]` and `[GsiSortKey]`. Replaced `[LocalSecondaryIndex]` with `[LsiSortKey]`.

### File: docs/reference/AttributeReference.md

**Before:**
```csharp
[GlobalSecondaryIndex("index-name", IsPartitionKey = true)]
[LocalSecondaryIndex("index-name")]
```

**After:**
```csharp
[GsiPartitionKey("index-name")]
[GsiSortKey("index-name")]
[LsiSortKey("index-name")]
```

**Reason:** Replaced `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` sections with `[GsiPartitionKey]`, `[GsiSortKey]`, and `[LsiSortKey]` sections.

### File: docs/QUICK_REFERENCE.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("gsi1")]
```

**Reason:** Updated GSI/LSI attribute examples to new syntax.

### File: docs/DeveloperGuide.md

**Before:**
```csharp
[GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("status-index")]
```

**Reason:** Updated index attribute examples to new syntax.

### File: docs/reference/AdoptionGuide.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("gsi1")]
```

**Reason:** Updated index attribute examples to new syntax.

### File: docs/reference/Troubleshooting.md

**Before:**
```csharp
[GlobalSecondaryIndex("index-name", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("index-name")]
```

**Reason:** Updated index attribute examples to new syntax.

### File: docs/core-features/EntityDefinition.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("gsi1")]
```

**Reason:** Updated GSI/LSI attribute examples to new syntax.

### File: docs/getting-started/FirstEntity.md, docs/getting-started/SingleEntityTables.md

**Before:**
```csharp
[GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("status-index")]
```

**Reason:** Updated getting-started examples to new index attribute syntax.

### File: docs/advanced-topics/MultiEntityTables.md, docs/advanced-topics/Discriminators.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true, DiscriminatorProperty = "entityType")]
```

**After:**
```csharp
[GsiPartitionKey("gsi1", DiscriminatorProperty = "entityType")]
```

**Reason:** Updated multi-entity and discriminator examples to new syntax. Discriminator properties remain on `[GsiPartitionKey]`.

### File: docs/advanced-topics/SchemaValidation.md, docs/advanced-topics/TableCreation.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true)]
[LocalSecondaryIndex("lsi1")]
```

**After:**
```csharp
[GsiPartitionKey("gsi1")]
[LsiSortKey("lsi1")]
```

**Reason:** Updated schema validation and table creation examples. Added new diagnostic codes DYNDB120–DYNDB127 for index attribute validation.

## [2026-03-31]

### File: docs/advanced-topics/FieldLevelSecurity.md

**Category:** API Correction

**Before:**
```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true,
    DefaultCacheTtlSeconds = 300,  // 5 minutes
    MaxMessagesPerDataKey = 100,
    MaxBytesPerDataKey = 100 * 1024 * 1024  // 100 MB
};
```

**After:**
```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true
};
```

**Reason:** Removed `DefaultCacheTtlSeconds`, `MaxMessagesPerDataKey`, `MaxBytesPerDataKey`, and `CacheEntryCapacity` properties from `AwsEncryptionSdkOptions`. The AWS Encryption SDK for .NET does not support data key caching, so these properties were non-functional. Since the API is unreleased, they were removed entirely rather than deprecated. The `AwsEncryptionSdkOptions` API reference section was also updated to reflect the current class shape. The `EncryptedAttribute.CacheTtlSeconds` doc comment was updated to remove the reference to the deleted `AwsEncryptionSdkOptions.DefaultCacheTtlSeconds`. Troubleshooting section updated to remove suggestion to increase `DefaultCacheTtlSeconds`.

### File: docs/core-features/Configuration.md

**Category:** API Correction

**Before:**
```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true,
    DefaultCacheTtlSeconds = 300,
    MaxMessagesPerDataKey = 1000
};
```

**After:**
```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true
};
```

**Reason:** Same as above — removed references to deleted `AwsEncryptionSdkOptions` properties.

## [2026-01-20]

### Fresh Start - External Sources Synchronized

**Category:** Documentation Reset

**Summary:** This documentation changelog has been truncated to provide a fresh start. All external documentation sources (e.g., fluentdynamodb.dev) have been synchronized with the current state of the repository documentation.

**Changes Applied:**
- String Comparison Operators (`CompareTo()`) documentation added to Lambda Expressions
- Dynamic Fields Enhancements (prefix-based operations, typed Map operations, bulk operations)
- DateOnly and TimeOnly serialization documentation
- Key Condition Shortcuts for Put, Update, and Delete operations
- Empty Expression Handling documentation
- NoUpdate() method and null behavior change documentation
- SetAt/RemoveAt extension methods for list operations

**Reason:** Previous changelog entries have been applied to all derived documentation. Starting fresh reduces file size and improves maintainability while ensuring all documentation sources are in sync.

## [2025-07-14]

### New Documentation

### File: docs/core-features/KeyInputMode.md

**Description:** Added comprehensive documentation for the new `KeyInputMode` enum and its integration with `FluentDynamoDbOptions`. Documents all four modes (Default, Auto, Value, Raw), configuration options, examples for each mode, and migration guidance for existing users.

**Category:** New Feature Documentation
