# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **Blind Index: Search an `[Encrypted]` `string` Property by Equality (Complete Feature), With a Guide, a Backfill Recipe and a Key Rotation Recipe** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — Final part of the blind index. The feature as a whole: `[BlindIndex(Source = nameof(Ssn))]` on a `string` property declares a keyed hash (HMAC-SHA-256, lowercase hex, no version prefix) of an `[Encrypted]` `string` property of the same entity, with `KeyVersion` (default 1), `Provider`, `Normalization` (`None`, `Trim`, `AsciiLowercase`, `Email`, `DigitsOnly`) and `Bits` (default 256). The generated mapper writes it on `Put`, a put in a batch or a transaction, and keeps it on `Update(...).Set(...)` of the source (also in a transaction). `x.Ssn == value` and `x.SsnIndex == value` are searched in a GSI key condition, a query filter and a scan filter: one hash and one request, then every returned item is decrypted and re-checked, so the result is exact at every `Bits`. `LocalBlindIndexHasher` (main package) and `KmsBlindIndexHasher` (`Oproto.FluentDynamoDb.Encryption.Kms`, `GenerateMac`) are alternatives, registered with `WithBlindIndex(hasher)` or `WithBlindIndex(name, hasher)`; the tenant is the ambient `EncryptionContextId`. A source can have a second index with another `KeyVersion` and its own GSI (key rotation, or a switch between KMS and local); a search names one index property, and `x.Ssn == value` throws while two exist. A page can be short after the re-check, with DynamoDB's own `LastEvaluatedKey` and no second request. Failures of the DynamoDB call of such an entity do not put a stored hash into a message or a log line when the library generated and recorded the hash, and declared index attributes are removed from the item maps of supported exceptions. A hash that a caller supplies through a manual update expression or a prebuilt update request is not content-matched and can appear in an exception message (a cancellation is never replaced). Diagnostics `BIDX001` to `BIDX012` (`BIDX012` warns for `Bits` below 256). Not in this release: an index without a source, prefix and range search, a search across key versions, a library maintenance helper. This entry adds the documentation and the release surface: the guide [Searchable Encryption](docs/core-features/searchable-encryption.md) (declaration, hashers, tenants, writes, searches, truncation, backfill, rotation, failures, what the index reveals, a checklist for an empty search), the compact reference in `.kiro/steering/fluentdynamodb.md`, links from the encryption guide, the quick reference, the query and GSI pages and the KMS package README, the documentation fixture `searchable-encryption`, the compile-time tests `BlindIndexGuideApiSurface` (`ApiConsistencyTests`) and the DynamoDB Local tests `BlindIndexGuideRecipesTests` for the quick start, the backfill loop and the conditioned index-only write. The specification and test vectors are in [Blind Index Specification](docs/reference/BlindIndexSpecification.md). A user type that has its own `BlindIndexAttribute` and imports both namespaces gets an ambiguity (unlikely).
- **`DateTimeEnforcement.Strict` Checks the `Kind` of the `DateTime` Components of a Computed Key; Diagnostic DYNDB151** ([#330](https://github.com/oproto/fluent-dynamodb/issues/330), [#306](https://github.com/oproto/fluent-dynamodb/issues/306)) — Sixth part of the `DateTimeEnforcement` setting. A `DateTime` component of a `[Computed]` key declares its kind on `[Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)]` (a mapped property keeps its `[DynamoDbAttribute(DateTimeKind = ...)]`); the declared kind of a key component is an assertion and never converts the value, so declaring it changes no stored key. In `Declared` the existing warnings apply to key components (DYNDB148 for an `[Extracted]` `DateTime` without a declared kind, DYNDB150, DYNDB152, DYNDB154). In `Strict` they become errors: DYNDB149 for the missing declaration of an `[Extracted]` `DateTime` (the same error that a mapped property without a declared kind already had), the new DYNDB151 for a component that declares `Local` or `Unspecified` while its placeholder has no format specifier (the key text ends in a literal `Z` and cannot carry that kind; reported once for each key that uses the component), and DYNDB153 for a specifier that writes a zone the declared kind does not have. At run time a `Strict` component must have the declared `Kind` or the call throws before anything is built or sent: `Keys.Pk`, `Keys.Sk`, the key builders of an index and the typed `Get`, `Update` and `Delete` overloads that call them throw `ArgumentException` with the parameter name, and `Put` (also in a batch or a transaction) throws `DynamoDbMappingException` naming the entity and the component. The check runs after the check of `default` that the builders always had and never holds the value in its message. A value that passes gives exactly the key text that `Lenient` gives, in every process time zone and culture. **`Lenient` and `Declared` generate byte-identical code** (proved with `scripts/generated-output-diff.sh` against the base commit), and no public member is added. **Adopting `Strict` on an entity with `DateTime` key components can orphan items:** a `Local` or `Unspecified` value gives the key text `clock + Z` in `Lenient`, while `Strict` requires a `Utc` value, which has another clock, so the same moment gets another key text and an item stored under the old text is not found by the new one (a process in UTC hides this). Audit the stored keys before you switch (step 6 of [Adopting Strict](docs/core-features/datetime-kind-guide.md#adopting-strict)). Not changed: the key-text helpers of a bare `DateTime` key (`GetPartitionKey`, `GetSortKey`) are outside the setting, a key read back has the kind that the key read gives it (`Utc` without a specifier), and the key text of a mapped component that is a column converts in the column and not in the key. Documentation: [Strict for key components](docs/core-features/datetime-kind-guide.md#strict-for-key-components), [DYNDB151](docs/diagnostics/DYNDB/DYNDB151.md), the attribute reference and the steering files.
- **`DateTimeEnforcement.Strict` Checks the `Kind` of `DateTime` Values in Lambda Conditions, Filters, Key Conditions and Updates** ([#330](https://github.com/oproto/fluent-dynamodb/issues/330), [#306](https://github.com/oproto/fluent-dynamodb/issues/306)) — Fifth part of the `DateTimeEnforcement` setting. A `DateTime` that a lambda compares with a `Strict` property (`Where`, `WithFilter`, a key condition, both bounds of `Between`) or assigns to it (`Set`, `IfNotExists`, `Append`, `Prepend`, `AppendRange`, `PrependRange`, `SetAt`, a whole `List<DateTime>` or `Dictionary<string, DateTime>`, the recompute of a computed attribute) must have the declared `Kind`, or `Where`, `WithFilter` or `Set` throws `ExpressionTranslationException` before any request exists (a `[TimeToLive]` property rejects `Unspecified` only). The check runs on the raw value before the conversion of the declared kind and the `Format`; a value that passes is written with the text that `Lenient` writes. A value is evaluated once, and the checked value is the written value (a method that returns another `Kind` on its second call cannot pass a bad value); the branch of a conditional value (`flag ? a : b`) must be a constant, a variable or a method call, and any other shape throws `UnsupportedExpressionException` telling the caller to compute it into a local variable. The debug log of a conditional value redacts it for a `[Sensitive]` property. The message names the entity, the property, both kinds, the element index or map key (not the key of a `[Sensitive]` property) and never the value, and the exception carries no expression. The generator emits `PropertyMetadata.DateTimeEnforcement = Strict` for the `DateTime` properties of a `Strict` entity and nothing for any other property, and the translators call the new public static class `Oproto.FluentDynamoDb.Utility.DateTimeKindChecks` (hidden from IntelliSense, no reflection, AOT and trim safe). **`Lenient` and `Declared` generate byte-identical code.** Not checked yet: an update that assigns into a nested map, a condition on one element of a list, and the components of a key; the [guide](docs/core-features/datetime-kind-guide.md#what-strict-does-not-check) lists them. Adding `Strict` to an entity turns a query or an update that passes `DateTime.Now`, `DateTime.Today`, `default` or a parsed `Unspecified` value for a `Utc` property into an exception. Documentation: the [DateTime Kind Guide](docs/core-features/datetime-kind-guide.md#strict-in-conditions-and-updates).
- **Blind Index Query Terminals: a Projection That Lists the Source Answers a Search, and Every Other Terminal Is Decided and Tested** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — Part 6b of the blind index. `ToListAsync<TEntity, TResult>()`, `ToDiscriminatedListAsync<TEntity, TResult>()` and `ToListAsync()` of a Query typed on a projection (`table.SsnIndex.Query<Summary>(x => x.Ssn == value)`) answer a search when the projection lists the source property of every searched index: one request for the projection's attributes, the same re-check as the entity through the generated `IBlindIndexSource`, and `RawItems` with the surviving items only. A projection that does not list the source, or cannot give its text to the re-check, throws `InvalidOperationException` that names the terminal, the projection and the property, before any request is sent. A search through an index whose projection leaves out the source (`KeysOnly`, or `Include` without it) throws before any request too, the run-time counterpart of the build error BIDX010. `Count()`, `WithProjection(string)`, a prebuilt request with a projection, `ToCompositeEntityAsync()`, `ToCompositeEntityListAsync()`, the public `ToDynamoDbResponseAsync()` of a Query or a Scan, `ToQueryRequest()` and `ToScanRequest()` stay rejected with a message that names them and no value; the FluentResults terminals return the same decision as a failed `Result` that carries no value, stored text or item. `Take`, `StartAt` and `Paginate` keep their meaning and a page can be short. A batch get and a transaction get read by key (no search is possible) and PartiQL is raw text (nothing is hashed or checked). The error boundary now also covers a search typed on a projection, whose own metadata does not list the index property. One test per row of the terminal matrix (`BlindIndexTerminalMatrixTests`, and the FluentResults rows), and a test that fails when a public terminal or option of the Query or Scan builders is not classified. The table of terminals is in [Searching a blind index in .NET](docs/reference/BlindIndexSpecification.md#searching-a-blind-index-in-net).
- **Build Warning BIDX012 for a Truncated `[BlindIndex]`** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — A valid `[BlindIndex]` with `Bits` below 256 gets the warning BIDX012: the check that follows a search compares the value only and does not know the tenant, so on a table that tenants share a truncated index can reach an item of another tenant (a tenant-bound encryptor then throws `DynamoDbMappingException`). Keep `Bits = 256`, or put the tenant in the partition key of the index.
- **Blind Index Query Path Core: Search an `[Encrypted]` Property by Equality With `x.Ssn == value`** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — Sixth part of the blind index, the core of the search. `x.Ssn == value` (the source) and `x.SsnIndex == value` (the index property, with the plain value on the right) are translated to an equality on the index attribute: a key condition of the GSI whose key is the index property, a `WithFilter` of a `Query`, and a `WithFilter` of a `Scan`. The translator writes a placeholder and records the search on the builder; `ToListAsync()` of an entity hashes the text for each call with the provider, key version, normalizer and `Bits` of the index and the ambient `EncryptionContextId` of that moment, sends one request, hydrates and decrypts the items, and drops every item whose normalized source is not the normalized search text (a collision of a truncated hash, a stale index, a `null` source). The caller gets the shorter page with DynamoDB's own `LastEvaluatedKey` and `ResultCount`; `RawItems` holds the survivors. A reused builder hashes again under another tenant. With `Bits` below 256 on a table that tenants share, scope the search to the tenant: the re-check compares values only, so a colliding item of another tenant makes a tenant-bound encryptor throw, or is returned when its value is equal. A source with two or more bound indexes throws `UnsupportedExpressionException` for `x.Ssn == value`, which names the index properties: search by an index property. `!=`, ranges, `StartsWith`, `Contains`, `Between`, `Size()`, a member of the property and an equality under `||` or `!` throw with a message that holds no value, and a search value that is empty after normalization throws `BlindIndexException`. `Count()`, a manual projection, the composite terminals and the public `ToDynamoDbResponseAsync()` of a Query or a Scan throw `InvalidOperationException` that names the terminal, before any request is sent. `ToQueryRequest()` and `ToScanRequest()` throw while a search is pending. The error boundary of the write path now also covers the entity `Query` and `Scan` terminals. A cancellation (`OperationCanceledException`, `TaskCanceledException`) of the DynamoDB call is never replaced there either, as on the write paths: the caller gets the exception object that the SDK threw, because an HTTP timeout is a `TaskCanceledException` with a `TimeoutException` inside and callers use that shape to tell a timeout from their own cancellation; the library logs it once without the search value, the stored text or the exception object, and an exception that a caller's token source or a custom transport creates with request content in its message is outside what the library can sanitize. Documentation: new section "Searching a blind index in .NET" of the Blind Index Specification page.
- **`DateTimeEnforcement.Strict` Checks the `Kind` of `DateTime` Attribute Values; Diagnostics DYNDB149, DYNDB153 and DYNDB158** ([#330](https://github.com/oproto/fluent-dynamodb/issues/330), [#306](https://github.com/oproto/fluent-dynamodb/issues/306)) — An entity, nested type or property that sets `DateTimeEnforcement = DateTimeEnforcement.Strict` now requires that the `Kind` of every `DateTime` it writes is the `DateTimeKind` the property declares (an exact match: a `Local` or `Unspecified` value for a property declared `Utc` throws and the message says to convert explicitly). The generated mapper calls the new public static class `Oproto.FluentDynamoDb.Utility.DateTimeKindGuard` (hidden from IntelliSense, no reflection, AOT and trim safe) before the conversion of the declared kind, the `Format` and the `AttributeValue`, for a scalar, a `DateTime?`, an `[Encrypted]` value (before encryption), each element of a list and each value of a `Dictionary<string, DateTime>`, a `[TimeToLive]` value (`Unspecified` is rejected, `Utc` and `Local` pass), a nested type (it resolves its own mode) and the typed bare-key parameters of `Get`, `Update` and `Delete`. A mismatch throws the new `DynamoDbMappingException.DateTimeKindMismatch` (`ArgumentException` for a key parameter) before any request exists, so `Put`, a batch write and a transaction write send nothing; the message names the entity, the property, both kinds, the element index or map key (not the key of a `[Sensitive]` property) and never the value. A value that passes writes the text that `Lenient` writes. New build diagnostics: [DYNDB149](docs/diagnostics/DYNDB/DYNDB149.md) (error: the `Strict` form of DYNDB148 for a mapped property or collection without a declared kind), [DYNDB153](docs/diagnostics/DYNDB/DYNDB153.md) (error: the `Strict` form of DYNDB152 for a `Format` or key specifier that writes a zone the value does not have) and [DYNDB158](docs/diagnostics/DYNDB/DYNDB158.md) (warning: a `Strict` entity holds a nested type with a weaker mode). **The default `Lenient`, and `Declared`, generate byte-identical code for every entity that does not set `Strict`.** `Strict` does not yet check lambda conditions and update values or key components; the [guide](docs/core-features/datetime-kind-guide.md#what-strict-does-not-check) lists every unprotected path. Adding `Strict` to an entity turns writes that pass today into exceptions when the code passes `DateTime.Now`, `DateTime.Today`, `default` or a parsed `Unspecified` value for a `Utc` property. Documentation: the [DateTime Kind Guide](docs/core-features/datetime-kind-guide.md#strict).
- **`DateTimeEnforcement.Declared`: Build Warnings DYNDB148, DYNDB150, DYNDB152, DYNDB154 and DYNDB155 for the `Kind` of a `DateTime`** ([#330](https://github.com/oproto/fluent-dynamodb/issues/330), [#306](https://github.com/oproto/fluent-dynamodb/issues/306)) — An entity, a nested `[DynamoDbEntity]` type or a property that sets `DateTimeEnforcement = DateTimeEnforcement.Declared` gets build warnings: [DYNDB148](docs/diagnostics/DYNDB/DYNDB148.md) for a mapped `DateTime`, `DateTime?`, collection of `DateTime` or `[Extracted]` `DateTime` without a declared `DateTimeKind`; [DYNDB150](docs/diagnostics/DYNDB/DYNDB150.md) for a key component that declares `Local` or `Unspecified` while its key text ends in a literal `Z`; [DYNDB152](docs/diagnostics/DYNDB/DYNDB152.md) for a `Format` or key specifier that writes a zone the value does not have (`u`, `r`, `R`, a literal `Z`, `GMT` or `UTC` word, `z` or `U` on `Unspecified`); [DYNDB154](docs/diagnostics/DYNDB/DYNDB154.md) for a `Local` pattern that drops the zone; and [DYNDB155](docs/diagnostics/DYNDB/DYNDB155.md) for `DateTimeKind` on a type that has no kind (also in `Strict`, as is DYNDB154). The mode emits nothing: generated code, stored text and run-time behavior are unchanged, and **the default `Lenient` reports no new message and generates byte-identical code for every existing entity**. A pattern literal counts as a zone claim only when a whole word of it is `Z`, `GMT` or `UTC`; a literal such as `'CET'` is not detected. `Strict` escalates DYNDB148 and DYNDB152 to errors (DYNDB149 and DYNDB153) and checks the `Kind` of attribute values: see the `Strict` entry above. Documentation: the [DateTime Kind Guide](docs/core-features/datetime-kind-guide.md#what-declared-reports), the [Format Strings Guide](docs/core-features/format-strings-guide.md#zone-behavior-of-datetime-patterns) and the [attribute reference](docs/reference/AttributeReference.md#datetimeenforcement).
- **`DateTimeEnforcement` Setting and Diagnostics DYNDB156 and DYNDB157** ([#330](https://github.com/oproto/fluent-dynamodb/issues/330), [#306](https://github.com/oproto/fluent-dynamodb/issues/306)) — New enum `Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement { Lenient = 0, Declared = 1, Strict = 2 }` and a named property `DateTimeEnforcement` on `[DynamoDbAttribute]` (per property), `[DynamoDbTable]` (default of the entity), `[DynamoDbEntity]` (default of a nested map type) and `[Extracted]` (a key component, which also gets `DateTimeKind`, an assertion that never converts). The mode of a property is its own argument, else the default of its entity, else `Lenient`; a nested type uses its own setting. New `PropertyMetadata.DateTimeEnforcement` (`null` for every property in this version). `DYNDB156` (error) rejects a value that is not a member of the enum, such as `(DateTimeEnforcement)99`, and `DYNDB157` (error) rejects the argument on a property where it has no effect (`DateTimeOffset`, `DateOnly`, `TimeOnly`, a non-date type, a collection of those), both in every mode. **The setting is accepted and validated and has no effect in this version:** an entity that sets `Declared` or `Strict` generates the same code, stores the same text and reports the same build messages as one that sets `Lenient` or nothing, and an entity that sets nothing generates byte-identical files. The modes get their effect in later releases. See [DYNDB156](docs/diagnostics/DYNDB/DYNDB156.md), [DYNDB157](docs/diagnostics/DYNDB/DYNDB157.md) and the [attribute reference](docs/reference/AttributeReference.md#datetimeenforcement).
- **Blind Index Update Path: `Update(...).Set(...)` Keeps the Index of Its Source** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — Fifth part of the blind index. `Update(...).Set(x => new M { Ssn = ... })`, also inside `DynamoDbTransactions.Write`, keeps every `[BlindIndex]` of the assigned `[Encrypted]` source in the same `UpdateItem` request: a value sets the source (encrypted, as before) and each index attribute (the hash is computed when the update runs, with the provider, key version, normalizer, `Bits` and the ambient `EncryptionContextId` of that moment, on a copy of the values, so a builder can run again under another tenant); `null` stores NULL in the source as before and removes only the index attribute (`SET ssn = :null REMOVE ssn_idx`); `x.Ssn.Remove()` removes the source and its indexes; `x.Ssn.NoUpdate()` touches none; a value that is empty after normalization removes that index attribute. `IfNotExists`, arithmetic and collection helpers on the source, an assignment of the index property, a typed dynamic-field update that names an index or source attribute, and a `Where(lambda)` condition on a blind-indexed property in a `Put`, `Update`, `Delete` or `ConditionCheck` throw `UnsupportedExpressionException` (the message names the property, never a value); an update lambda that is rejected leaves nothing in the builder for an entity that has a blind index. The error boundary of the write path now covers `Update`, `Update(...).ToDynamoDbResponseAsync()` and an update in a transaction. New public members: `ParameterMetadata.RequiresBlindIndexHash` and `ParameterMetadata.BlindIndex` (defaults off). An entity without `[BlindIndex]` is unchanged. The search with the index is described in the entry about the query path above.
- **Blind Index Write Path: the Generated Mapper Writes `[BlindIndex]`, With an Error Boundary for Failed Writes** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — Fourth part of the blind index. For a valid `[BlindIndex]` declaration the generated `ToDynamoDbAsync` computes the stored text of each index after the source is encrypted and writes it as an `S` attribute, on `Put`, a put in a transaction and a put in a batch, with the hasher that `WithBlindIndex` registered for the index, its key version, normalization and `Bits`, and the ambient `EncryptionContextId` (read when a transaction or batch executes). A `null` source, or one that is empty after normalization, writes no attribute and calls no hasher. The index property reads back `null`, is `IsSensitive` in the metadata and the security metadata, and is left out of `UpdateModel`, `UpdateExpressions` and the stream mapper. `PropertyMetadata.BlindIndex` and `BoundBlindIndexes` are set, and the entity (and a projection that lists the source) implements the new `IBlindIndexSource`. New public types: `IBlindIndexSource` and the generated-code helper `BlindIndexWriteSupport` (hidden from IntelliSense). When the DynamoDB call of a `Put`, `Delete`, batch write or transaction write of an entity with a blind index fails, the library logs the cause type, the error code and the status without the exception object, removes the declared index attributes in place from `ConditionalCheckFailedException.Item` and `TransactionCanceledException.CancellationReasons[].Item`, and replaces the exception by a `BlindIndexException` only when its text or a remaining item value holds an index text that the operation sent (16 or more hex digits). The update path and the search with the index are described in the entries above. No behavior changes for an entity without `[BlindIndex]`: its generated code is byte-identical and its exceptions and log lines are unchanged. Documentation: [Blind Index Specification](docs/reference/BlindIndexSpecification.md) ("Writing a blind index in .NET"), [Attribute Reference](docs/reference/AttributeReference.md#blindindex).
- **Documentation: Stored Formats of Date and Time Values** ([#330](https://github.com/oproto/fluent-dynamodb/issues/330), [#306](https://github.com/oproto/fluent-dynamodb/issues/306)) — New page `docs/reference/StoredFormats.md` lists the text and the DynamoDB type that every date and time value is stored as (a `DateTime` per declared kind, `Format` and value kind, in a key, as a condition or update value, in a collection, `[TimeToLive]`, `[Encrypted]`), what a read returns, the formats that write a false zone, and the rules for clients that are not .NET. The kind guide's migration step now says that a declared kind changes what is written and how stored text is read. No code changed: the page is backed by new characterization tests of the current behavior (UTC, America/Chicago and Asia/Tokyo; en-US and de-DE).
- **`Between` on a Nullable Value Type Property** ([#393](https://github.com/oproto/fluent-dynamodb/issues/393)) — `x.SeenAt.Between(from, to)` compiles and translates to one `BETWEEN` for a `DateTime?`, `int?`, `decimal?` or any other nullable value type that implements `IComparable<T>`. The new overload is `DynamoDbExpressionExtensions.Between<T>(this T? value, T low, T high) where T : struct, IComparable<T>`; the bounds are not nullable. The existing `Between<T>(this T value, T low, T high) where T : IComparable<T>` is unchanged, and a call on a property that is not nullable still binds to it. Before, `Between` on a nullable property did not compile (`CS0313`), and the workaround `x.P >= a && x.P <= b` produced two conditions. The bounds get the `Format`, the declared `DateTimeKind` and the `[TimeToLive]` conversion of the property.
- **`[BlindIndex]` Attribute, Blind Index Metadata Types and Diagnostics BIDX001 to BIDX011** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — Next part of the blind index for searching `[Encrypted]` properties, after the algorithm core. `[BlindIndex(Source = nameof(Ssn))]` on a mapped string property declares it as the blind index of an `[Encrypted]` string property of the same entity, with `KeyVersion` (default 1), `Provider`, `Normalization` and `Bits` (default 256). `Source` is required in this version (error `BIDX006`) and optional in the attribute, so that a form without a source can be added later without a break. The source generator reads the arguments as constants (`nameof`, named constants, `using static`) and checks the declaration: the property and the source (`BIDX001` to `BIDX004`, the source must be `[Encrypted]`), the settings (`BIDX005`: ranges, constants and defined values; an argument that cannot be read is `BIDX005` or, for `Source`, `BIDX006`, never `DYNDB159`), one index per source and key version (`BIDX007`; a second index of one source with another `KeyVersion` is valid, which is how a key is rotated), table entities only (`BIDX008`, an analyzer), information when the property is not a GSI key (`BIDX009`), a GSI that projects the source (`BIDX010`) and no blind index property in a projection (`BIDX011`). The new public types `BlindIndexMetadata` and the properties `PropertyMetadata.BlindIndex` and `PropertyMetadata.BoundBlindIndexes` describe the declaration. **This part only validates the attribute:** it adds no generated code, so by itself it writes no index value, fills no metadata and changes no query or filter. The write path, the update path and the search are the entries above. An entity without `[BlindIndex]` is generated exactly as before. See [Attribute Reference](docs/reference/AttributeReference.md#blindindex) and the [diagnostics](docs/diagnostics/README.md).
- **`PropertyMetadata.IsBlobStored`** — The generator sets it to `true` in the `GetEntityMetadata()` of an entity and of every projection of it for a `[JsonBlob]` or `[BlobStorage]` property, a property whose attribute is one JSON string or a blob reference and not the native shape of its CLR type. A projection property carries no `[JsonBlob]` or `[BlobStorage]` of its own (the source decides, PROJ008), so the translator reads the stored shape of the source from this flag. The first use: a lambda condition that compares a `[JsonBlob]` `List<DateTime>` or `Dictionary<string, DateTime>` with a whole collection (#378 item (8)) keeps its previous translation on a builder typed on a projection too; the first version of that item converted it to a native list or map there, and an empty one to `attribute_not_exists OR NULL`, because the translator read `[JsonBlob]` from the property of the projection class. The default is `false`; hand-built metadata is unchanged. The generated `GetEntityMetadata()` of an entity or projection with a `[JsonBlob]` or `[BlobStorage]` property gains one line.
- **Blind Index Algorithm Core: `BlindIndexAlgorithm`, `IBlindIndexHasher`, `LocalBlindIndexHasher`, `BlindIndexException` and `WithBlindIndex`** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — First part of the blind index for searching `[Encrypted]` properties. It adds the algorithm and its building blocks only: this part has no attribute, no generated code and no query support (the entries above add them), so by itself it changes no existing entity, query or stored item. `BlindIndexAlgorithm` (`Oproto.FluentDynamoDb.Providers.Encryption`) computes the text that a blind index stores: five named normalizers defined by Unicode code points (`BlindIndexNormalization`: `None`, `Trim`, `AsciiLowercase`, `Email`, `DigitsOnly`), a canonical tenant id (null, empty and white space only are the same as no tenant), the HMAC message (domain constant, tenant id, index attribute name and normalized value, each with a 4-octet length, in strict UTF-8 that rejects a lone surrogate), truncation to 8 to 256 bits and lowercase hexadecimal text with no version prefix. `ComputeStoredValueAsync` returns `null` for a value with no index (null, or empty after normalization) without calling the hasher. `IBlindIndexHasher` computes `HMAC-SHA-256(key, message)`; `LocalBlindIndexHasher` (BCL only, safe for trimming and Native AOT) derives a per-tenant key with HKDF-SHA-256 from a master key per key version, from keys in memory or from a function. `FluentDynamoDbOptions.WithBlindIndex(hasher)` registers the default hasher, `WithBlindIndex(name, hasher)` a named one and `GetBlindIndexHasher(name)` reads it; unlike `WithEncryption(null)`, `WithBlindIndex(null)` clears the default hasher. A failure is a `BlindIndexException` that names the index and the type of the cause and never a value, tenant id, key or tag, and has no inner exception and no `Data`; a cancellation is a bare `OperationCanceledException`. The stored-format rules for clients in other languages and the conformance vectors (`test-vectors.json`: V01 to V23, KD1 to KD6, DK1 to DK3, E01 to E08) are in [`docs/reference/BlindIndexSpecification.md`](docs/reference/BlindIndexSpecification.md).
- **Blind Index With AWS KMS: `KmsBlindIndexHasher`, `IKmsBlindIndexKeyResolver`, `KmsKeyPerVersionResolver` and `KmsKeyPerTenantResolver`** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — Second part of the blind index. `Oproto.FluentDynamoDb.Encryption.Kms` gets the KMS key profile of the [specification](docs/reference/BlindIndexSpecification.md): `KmsBlindIndexHasher` implements `IBlindIndexHasher` and computes the MAC with KMS `GenerateMac` (`HMAC_SHA_256`) over the message that `BlindIndexAlgorithm` builds, so the HMAC key never leaves KMS. An `IKmsBlindIndexKeyResolver` maps (key version, tenant) to a KMS key; `KmsKeyPerVersionResolver` (one key per key version, the documented default) and `KmsKeyPerTenantResolver` (a key per tenant, with an optional shared key per key version) are shipped. The key must be a key id or key ARN of a fixed key: a key reference that is `alias/...` or an ARN of an alias is rejected with `BlindIndexException` before KMS is called, because retargeting an alias would make the stored values of the key version unsearchable. Every failure of the resolver or of KMS, a `BlindIndexException` thrown by a resolver or a client included, is replaced by a `BlindIndexException` that names the type of the cause and never a value, tenant id, key reference, tag or message of the cause (no inner exception, no `Data`); a cancelled token gives a bare `OperationCanceledException`; a MAC that is not 32 octets is rejected. The hasher is registered with `WithBlindIndex(name, hasher)`. This part has no attribute, generated code or query support (the entries above add them), so by itself it changes no existing entity, query or stored item. The main package gains `InternalsVisibleTo` for the KMS package and no public API. The tests use a substitute KMS client; a run against real KMS, and any latency, throughput or price figure, are not part of this change. See the [package README](Oproto.FluentDynamoDb.Encryption.Kms/README.md).
- **Stream Mapper Overloads With `FluentDynamoDbOptions` and `WithOptions` on the Stream Pipeline** ([#341](https://github.com/oproto/fluent-dynamodb/issues/341)) — An entity with `[GenerateStreamConversion]` and a nested `[DynamoDbMap]` entity, a list of nested entities, a `Dictionary<string, T>`, a `[JsonBlob]` or a `GeoLocation` gets a second form of each mapper method that takes the options of the table: `FromDynamoDbStream(image, options)`, `FromStreamImage(record, useNewImage, options)`, and for an entity that also has an `[Encrypted]` property `FromDynamoDbStreamAsync(image, fieldEncryptor, options, cancellationToken)` and `FromStreamImageAsync(record, useNewImage, fieldEncryptor, options, cancellationToken)`. The methods that exist today keep their signatures and call the new ones with `null`. `TypedStreamProcessor<T>`, `DiscriminatorStreamProcessorBuilder` (the default for every `For<T>()`) and `TypeHandlerRegistration<T>` (wins over the builder) have a new `WithOptions(FluentDynamoDbOptions)` that the pipeline passes to those methods; an entity without the second form is read as before. The conversion from the Lambda `DynamoDBEvent.AttributeValue` to the SDK `AttributeValue` is a private method that the generator adds to the entity (`ConvertStreamAttributeValue`): `[GenerateStreamConversion]` needs only `Amazon.Lambda.DynamoDBEvents`, so the generated code cannot call a converter of the optional Streams package. See [Stream Conversion](docs/advanced-topics/StreamConversion.md).
- **Analyzer DYNDB147: Sync Read of an `[Encrypted]` or `[BlobStorage]` Entity** ([#306](https://github.com/oproto/fluent-dynamodb/issues/306)) — The source generator package now ships an analyzer that reports a call of `BatchGetResponse` / `TransactionGetResponse` `GetItem`, `GetItems`, `GetItemsRange`, `BatchPartiQLResponse` `GetItem`, `GetItems`, `CompoundEntityResult` `GetEntities`, `GetFirstEntity` and `OperationContextData` `DeserializeRawItem`, `DeserializeRawItems`, `DeserializePreOperationValue`, `DeserializePostOperationValue` when the entity type argument is a `[DynamoDbTable]` class with an `[Encrypted]` or `[BlobStorage]` property. The warning names the entity, the sync method and the async twin. The run-time exception stays for calls the analyzer cannot see (a type argument that is a type parameter). Raise the severity with `dotnet_diagnostic.DYNDB147.severity = error`. The library marks the sync methods with an internal attribute, so there is no new public API. See [DYNDB147](docs/diagnostics/DYNDB/DYNDB147.md).
- **Documentation: PartiQL Statements Use the `{0}` Placeholder, and the Docs Check Rejects `?`** ([#384](https://github.com/oproto/fluent-dynamodb/issues/384)) — `ExecutePartiQL` and `PartiQLRequestBuilder.WithStatement` replace the placeholders `{0}`, `{1}` (and `{0:o}`) in the statement with PartiQL `?` parameters. A statement that already contains `?` has no placeholder, so the request carries no parameter and DynamoDB answers "Number of parameters in request and statement don't match". `.kiro/steering/fluentdynamodb.md`, `docs/core-features/FluentResults.md`, `Oproto.FluentDynamoDb.FluentResults/README.md` and the XML documentation comments of `FluentResultsExtensions` showed the `?` form. They show the `{0}` form now, `docs/advanced-topics/PartiQL.md` states the rule, and the new banned-pattern rule `partiql-question-mark-placeholder` of `tools/docs-validate` fails a documentation fence that passes arguments with a `?` statement. The library behavior is unchanged: `?` is not accepted as a placeholder. New integration tests run the documented SELECT, INSERT, UPDATE, DELETE and batch forms on DynamoDB Local. Two examples in the batch and PartiQL sections of the steering reference used undefined variables (`oldUserId`, `name`) or declared `response` twice; they compile now. The string literals of the skipped compile-only methods in `Oproto.FluentDynamoDb.ApiConsistencyTests` (`PartiQLApiSurface`, `PartiQLApiSurfaceFluentResults`, `BatchApiSurfaceFluentResults`) use `{0}` too.
- **Documentation: `Oproto.FluentDynamoDb.Encryption.Kms` README and Implementation Status Corrected Again** — The README no longer gives unmeasured latency and throughput numbers for encryption and decryption (the text says that the KMS calls dominate and that the cost depends on the region, the network and KMS throttling). The ambient context example no longer says that the context id is cleared when the request completes (it lives in an `AsyncLocal` and ends with the async flow; `DynamoDbOperationContext.Clear()` resets it). The links to `docs/` and to `IMPLEMENTATION_STATUS.md` are absolute GitHub URLs, because the README is the NuGet page. `IMPLEMENTATION_STATUS.md` no longer says that `IKmsKeyResolver`, `FieldEncryptionContext` and `FieldEncryptionException` are unchanged, and no longer says that all property-based tests pass (five need AWS KMS access and are skipped).
- **Diagnostic PROJ005 Is Reported for an Invalid `[UseProjection]` Type** ([#301](https://github.com/oproto/fluent-dynamodb/issues/301)) — `[UseProjection(typeof(T))]` on the partition key property of a GSI is error `PROJ005` when `T` does not exist, is not a class, or is not a projection model (`[DynamoDbProjection]`, `[DynamoDbTable]`, `[DynamoDbEntity]` or `IReadOnlyEntity`). Before, the descriptor was defined and never reported: a missing type gave only `CS0246`, and a class that is not a projection gave `CS0311` in the generated index class. The generator does not generate code for the entity.
- **`ProjectedProperties` on the Index Attributes** ([#300](https://github.com/oproto/fluent-dynamodb/issues/300)) — `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]` take `ProjectedProperties = new[] { nameof(Total) }`, the C# names of the non-key properties that an index with `ProjectionType.Include` projects. The generator maps them to DynamoDB attribute names and puts them in the index metadata, so `CreateTableAsync` sends them as the `NonKeyAttributes` of the `INCLUDE` projection. Before, no setting listed them: every `Include` index was reported by `FDDB070`, and `CreateTableAsync` built an `INCLUDE` projection that DynamoDB rejects. The `[GsiPartitionKey]` list wins over a `[GsiSortKey]` list. Key properties and repeated names are dropped. New diagnostics: `DYNDB142` (error, a name that is not a stored property of the entity), `DYNDB143` (warning, different lists on `[GsiPartitionKey]` and `[GsiSortKey]`) and `DYNDB144` (warning, a list on an index that is not `Include`). `FDDB070` now clears when a non-key property is listed, and its message says that DynamoDB rejects an `INCLUDE` index without one. Listing the properties does not change the generated index class: it is the same as for `All` (a typed index class on a single-entity table, `DynamoDbIndex` on a multi-entity table). See [FDDB070](docs/diagnostics/FDDB/FDDB070.md) and [Include Projections](docs/advanced-topics/GlobalSecondaryIndexes.md#include-projections).
- **Diagnostic DYNDB141: [RelatedEntity] Type Is Not an Entity** ([#282](https://github.com/oproto/fluent-dynamodb/issues/282)) — A `[RelatedEntity]` with a sort key pattern whose type (the property type, the element type of the collection, or `EntityType`) is not marked `[DynamoDbTable]` or `[DynamoDbEntity]` is error `DYNDB141` on the property, and no code is generated for the entity. Before, the single-valued form `[RelatedEntity("CHILD")] public PlainChild? Child` and the collection form produced `CS0117` in a generated file. A bare `[RelatedEntity]` of such a type is still FDDB130. See `docs/diagnostics/DYNDB/DYNDB141.md`.
- **Diagnostic DYNDB140: [BlobStorage] Cannot Be Combined with [Encrypted]** ([#280](https://github.com/oproto/fluent-dynamodb/issues/280)) — Error on a mapped property that has both attributes (any `BlobData<T>`, `[JsonBlob]`, a named provider, `LazyLoad`). The message names the property and satisfies analyzer rule RS1032. See [DYNDB140](docs/diagnostics/DYNDB/DYNDB140.md). Encrypting the blob content before the upload is not implemented and is deferred to a later release.
- **Diagnostic DYNDB139: Entity Uses an Entity That Has Errors** ([#248](https://github.com/oproto/fluent-dynamodb/issues/248), [#314](https://github.com/oproto/fluent-dynamodb/issues/314)) — An entity with a `[DynamoDbMap]` property, or a `[RelatedEntity]` with a sort key pattern, whose nested or related entity has an error (`DYNDB133` to `DYNDB138` or any other error that stops generation) is not generated either, and the build reports `DYNDB139` for it. Before, the generated code of the using entity called the missing mapper of the rejected entity (`CS0117`). A bare `[RelatedEntity]` is unchanged: its relationship is dropped when the child is not found.
- **Diagnostics DYNDB134 to DYNDB138: Unsupported Map, List, Nested Entity, Property and Entity Shapes** ([#248](https://github.com/oproto/fluent-dynamodb/issues/248)) — Errors that name the property or the type, so the build no longer fails with errors in a generated file. `DYNDB134` map key, map value or list element with no conversion, `DYNDB135` nested entity without `[DynamoDbMap]`, `DYNDB136` init-only, get-only or `required` property, `DYNDB137` struct, abstract or no parameterless constructor (a positional record), `DYNDB138` enum `Format` other than `G`, `F` or `D`. The message texts satisfy analyzer rule RS1032. See `docs/diagnostics/DYNDB/`.
- **`Dictionary<string, T>` of a Scalar, `Dictionary<string, AttributeValue>`, `List<enum>` and Enum `Format`** ([#248](https://github.com/oproto/fluent-dynamodb/issues/248)) — A dictionary with a `string` key and a number, `bool`, `char`, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, enum or `byte[]` value is a DynamoDB map; each value is converted like a property of that type (invariant culture). A `Dictionary<string, AttributeValue>` is the map itself (the type text was never matched, so it did not compile). A `List<enum>` is a list of names and reads back. An enum with `Format` `D`, `G` or `F` (also nullable, also as a sort key) is read back with `Enum.Parse`. The stream mapper still reports these shapes with `DYNDB131`.
- **Diagnostic DYNDB133: [Encrypted] Is Not Supported on This Property Type** ([#314](https://github.com/oproto/fluent-dynamodb/issues/314)) — Error that names the property, its type and the shape (a collection, a map, a nested entity, a `GeoLocation` or a JSON blob). The message text satisfies analyzer rule RS1032. New helper `PropertyShapeValidator` in the generator holds the property shape rules.
- **`byte[]` and `[Encrypted] byte[]` Entity Properties** ([#247](https://github.com/oproto/fluent-dynamodb/issues/247), [#279](https://github.com/oproto/fluent-dynamodb/issues/279)) — A `byte[]` property is stored as a DynamoDB Binary (B) attribute, plain and with `[Encrypted]`, in entities, multi-item entities, nested `[DynamoDbEntity]` types and projections. See `docs/advanced-topics/AdvancedTypes.md` (Binary Data) and `docs/core-features/encryption-guide.md` (Encrypted `byte[]`). The stream mapper and update expressions handle an `[Encrypted] byte[]` too (see #365 under Fixed).
- **Diagnostic DYNDB131: Property Is Not Read by the Generated Stream Mapper** ([#292](https://github.com/oproto/fluent-dynamodb/issues/292)) — A warning that names a property of an entity with `[GenerateStreamConversion]` that the stream mapper does not read, with the reason. See [DYNDB131](docs/diagnostics/DYNDB/DYNDB131.md).
- **Documentation: Stream Conversion** — New page `docs/advanced-topics/StreamConversion.md` with the property types that the stream mapper reads, the properties that it does not read and the encrypted `FromDynamoDbStreamAsync` methods.
- **Diagnostic DYNDB130: Format Specifier on a TimeSpan Key Component** ([#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304)) — `DYNDB130` (error) rejects a format specifier on a `TimeSpan` placeholder of a `[Computed]` key (`{Duration:c}`, `{Duration:g}`, `{Duration:G}`). The specifier wrote text such as `01:30:00.1234567`, which `Keys.Extract*Components` and `[Extracted]` read as a tick count and failed with a `FormatException`. A `TimeSpan` without a specifier is stored as its tick count and is unchanged. See `docs/diagnostics/DYNDB/DYNDB130.md`. The message text satisfies analyzer rule RS1032.
- **Diagnostic FDDB007: Unsupported Accessor Modifier** ([#240](https://github.com/oproto/fluent-dynamodb/issues/240)) — `[GenerateAccessors(Modifier = AccessModifier.Private)]` and `Protected` are reported as error `FDDB007` on the attribute, with the entity name and the rejected modifier in the message. A configuration with `Generate = false` is not reported, because nothing is generated for it. The message points to `Internal` and to `[GenerateEntityProperty(Modifier = ...)]`, which hides the accessor property (`table.Users`) from other code and accepts all four modifiers. The rejected modifier is not applied, so the generated code does not add `CS0122` errors on top of `FDDB007`. See `docs/diagnostics/FDDB/FDDB007.md`. The message text satisfies analyzer rule RS1032.
- **`char` and `TimeSpan` Entity Properties** ([#285](https://github.com/oproto/fluent-dynamodb/issues/285)) — `char`, `char?`, `TimeSpan`, `TimeSpan?`, `List<char>` and `List<TimeSpan>` are supported entity property types. Before, the analyzer rejected the scalar forms with `DYNDB009`. A `char` is stored as a one-character string (`S`). A `TimeSpan` is stored as its tick count in a number (`N`, `TimeSpan.Ticks`, invariant digits), because DynamoDB compares numbers numerically: a sort key `Query`, `BETWEEN`, `<` and `>` return values in time order for negative values, zero, one tick and multi-day values, which the `"c"` text form cannot do (`"10.00:00:00"` sorts before `"2.00:00:00"`). The number holds every value exactly, `TimeSpan.MinValue` to `MaxValue`, and does not depend on the culture. The stored value is not readable in the DynamoDB console. `HashSet<char>` and `HashSet<TimeSpan>` stay unsupported (`DYNDB106`). Bare `char` and `TimeSpan` partition and sort keys, index keys, `[Computed]` keys with `char` and `TimeSpan` components, `[Extracted]` properties, `Keys.Pk/Sk`, `Keys.Extract*Components`, projections and encrypted properties map with the same forms, and filters, conditions, key conditions, update expressions, the format-string API and PartiQL convert both types to the stored form. Limits: a key string that contains a tick count sorts as text, so use a bare `TimeSpan` key when order matters. See `docs/core-features/EntityDefinition.md`. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **Diagnostics DYNDB128 and DYNDB129** ([#285](https://github.com/oproto/fluent-dynamodb/issues/285)) — `DYNDB128` (error) rejects `[DynamoDbAttribute(Format = ...)]` on `char`, `char?`, `TimeSpan` and `TimeSpan?` properties, which generated code that did not compile (`CS0029`). `DYNDB129` (error) rejects a `Prefix` on a `[PartitionKey]` or `[SortKey]` property of those types, because the prefixed string could not be read back. The rule now covers every non-string key type (see the `DYNDB129` entry under Changed, [#291](https://github.com/oproto/fluent-dynamodb/issues/291)). See `docs/diagnostics/DYNDB/DYNDB128.md` and `DYNDB129.md`. The message text satisfies analyzer rule RS1032.
- **`CompareTo` on `char` and `TimeSpan` in Expressions** ([#285](https://github.com/oproto/fluent-dynamodb/issues/285)) — `x.C.CompareTo('a')` and `x.Ts.CompareTo(span)` translate in filters and key conditions. Before, `CompareTo` was translated for `string` only and threw `UnsupportedExpressionException` for these types. Arithmetic on a `TimeSpan` in an update expression (`x.Ts + span`) is not supported, and there is no `Add(...)` (ADD action) overload for `TimeSpan`.
- **`IReadOnlyEntity.FromDynamoDbAsync` and the Async Mapper for Projections** ([#267](https://github.com/oproto/fluent-dynamodb/issues/267), [#268](https://github.com/oproto/fluent-dynamodb/issues/268), [#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — `IReadOnlyEntity` has a new `static virtual Task<TSelf> FromDynamoDbAsync<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options, CancellationToken cancellationToken)`. Types without encrypted or blob properties inherit a default that wraps the sync mapper. The source generator overrides it for every projection that has an `[Encrypted]`, `[BlobStorage]` or `[JsonBlob]` source property. It reads those properties with the same emitter as the entity mapper: the field name passed to `IFieldEncryptor.DecryptAsync` is the property name, `FieldEncryptionContext.EntityId` is not set (so a projection that omits the partition key still decrypts), a blob property loads through `options.GetBlobProvider(...)` and stays lazy only when the source property has `LazyLoad = true`, and a JSON blob needs the serializer of the options. A missing encryptor or provider throws `InvalidOperationException`, which the query terminals wrap in `DynamoDbMappingException`.
- **Projection Diagnostics PROJ007 and PROJ008** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264), [#246](https://github.com/oproto/fluent-dynamodb/issues/246), [#269](https://github.com/oproto/fluent-dynamodb/issues/269)) — The source generator now reports projection properties that cannot be mapped. `PROJ007` (error) covers a matching source property that is a related entity or has no `[DynamoDbAttribute]`, a property without a setter or with an `init` setter, an `[Extracted]` property projected without the property it is extracted from, and a record projection (records were skipped without a message before). `PROJ008` (warning) covers `[Encrypted]`, `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]`, `[Sensitive]`, `[Computed]`, `[Extracted]` and a differing `[DynamoDbAttribute]` name on a projection property, which never had an effect. Projection properties are now discovered from the class symbol, so properties in other partial declarations and accessible inherited properties are seen. The generated projection code is unchanged. A projection that compiled before and matches one of the `PROJ007` cases is now a build error. See `docs/diagnostics/PROJ/PROJ007.md` and `PROJ008.md`. The message text of `FDDB092`, `FDDB114`, `FDDB115` and `FDDB125` was reworded to satisfy analyzer rule RS1032 (ids and severities unchanged).
- **Documentation: Enum Properties** ([#128](https://github.com/oproto/fluent-dynamodb/issues/128)) — `docs/core-features/EntityDefinition.md` (section "Enum Properties"), `docs/CodeExamples.md`, the steering reference `.kiro/steering/fluentdynamodb.md` and the README feature list describe how an enum is stored and read: the member name in an `S` attribute by default; `Format = "D"` the number as text in an `S` attribute (not a number in an `N` attribute, as the issue text assumed); `G` and `F`; a nullable, `List<enum>`, `Dictionary<string, enum>`, a `[DynamoDbMap]` type, a key and an `[Encrypted]` enum (always its name); `HashSet<enum>` is `DYNDB106`. The reader takes a name or a number text for every enum property and does not read an `N` attribute, so attributes that the AWS SDK object persistence model wrote (numbers) need a rewrite to `S`. `docs/advanced-topics/StreamConversion.md` said the entity mapper has no read for an enum `Format`; it reads `D`, `G` and `F` (since [#248](https://github.com/oproto/fluent-dynamodb/issues/248)), and the stream mapper reads none. `docs/core-features/ExpressionFormatting.md` says that a property with `Format = "D"` is compared with `value.ToString("D")`, not with an `(int)` cast. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **Documentation: An Old Encrypted `DateOnly` From an ISO Short-Date Culture Reads** ([#346](https://github.com/oproto/fluent-dynamodb/issues/346)) — The BREAKING entry for [#277](https://github.com/oproto/fluent-dynamodb/issues/277) and [#305](https://github.com/oproto/fluent-dynamodb/issues/305), `docs/core-features/encryption-guide.md`, `docs/core-features/datetime-kind-guide.md` and `docs/reference/DataMigration.md` said that every encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` that a Put of 1.1.1 wrote fails to read under any culture. A `DateOnly` written under a culture whose short date is `yyyy-MM-dd` (sv-SE, en-CA, lt-LT, fr-CA) is `1990-12-28`, which is the `"O"` text, and reads. The other three types fail in every culture. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **Documentation: `Oproto.FluentDynamoDb.Encryption.Kms` README Corrected** — The package README (the NuGet page) described options and APIs that do not exist or have no effect: `AwsEncryptionSdkOptions.DefaultKeyId` and `ContextKeyMap` as the way to choose the key (the encryptor reads only `EnableCaching` and `Algorithm`; the key comes from the `IKmsKeyResolver`), a synchronous `IKmsKeyResolver.ResolveKeyId` (the interface has `ResolveKeyIdAsync(contextId, keyAlias, cancellationToken)`), `[Encrypted(CacheTtlSeconds = ...)]` as a per-field cache setting (no code of the package reads it), `AWS.Cryptography.EncryptionSDK` v4.x (the package references v5.x), an `Oproto.FluentDynamoDb.Attributes` package, `[DynamoDbEntity]` table entities and `PutItem(...).ExecuteAsync()` calls, an `entity` key in the encryption context (it holds `field` and, when set, `context`), the warning `FDDB4001` (it is `SEC001`), `FieldEncryptionException` caught around a Put or Get (a write wraps it in a `DynamoDbMappingException`, a read replaces it with a `FormatException`), error messages that the encryptor does not create, and keyring caching as a way to cut KMS calls or cost (every encryption and decryption calls KMS). `[Encrypted(KeyAlias = ...)]` with `DefaultKmsKeyResolver` alias map is documented as the per-property key setting. The dependency versions in `IMPLEMENTATION_STATUS.md` are the resolved ones (`DafnyRuntime` 4.9.0, `BouncyCastle.Cryptography` 2.6.2, `AWS.Cryptography.MaterialProviders` 2.0.0).
- **Documentation: Data Migration Guide** — `docs/reference/DataMigration.md` explains which stored data needs a one-time rewrite when an application upgrades from 1.1.1 to this release, how to detect it and how to migrate it: encrypted values written as text under the old rules ([#277](https://github.com/oproto/fluent-dynamodb/issues/277), [#305](https://github.com/oproto/fluent-dynamodb/issues/305)), computed key text ([#326](https://github.com/oproto/fluent-dynamodb/issues/326), [#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304)), and encrypted numbers and booleans that an older `Update().Set()` wrote as plaintext ([#297](https://github.com/oproto/fluent-dynamodb/pull/297)). The examples were run against DynamoDB Local with items written by 1.1.1. The page is linked from the **BREAKING** entries below and from release notes only, not from the documentation navigation. New fixture `tools/docs-validate/Fixtures/data-migration`.
- **Documentation: Projection Pages Rewritten** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — `docs/core-features/ProjectionModels.md` and `docs/examples/ProjectionModelsExamples.md` describe the projection design as it is now (names-only projections with aliases, the shared mapper, encrypted, blob and JSON blob properties, `[UseProjection]` indexes, KeysOnly records, lambda conditions), and the diagnostics pages PROJ001 to PROJ004, PROJ101, PROJ102, FDDB060, FDDB061, FDDB070, FDDB072 and DYNDB021 match what the analyzer reports. The projection allowlist entries are gone (snippets 289 to 267, banned 12 to 5). `.kiro/specs/projection-models/design.md` carries a note that the projection-redesign spec supersedes it.
- **Documentation: Projection Pages Updated Across the Remaining Docs** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — The projection design as it is now (names-only projections with aliases, `[UseProjection]` and keys-only indexes, encrypted, blob and JSON blob properties, the read-only interfaces) is documented on the advanced-topics, core-features, reference, getting-started and troubleshooting pages and in `.kiro/steering/fluentdynamodb.md`, which `ApiConsistencyTests` mirrors. `WithProjection` examples in `docs/` and the steering reference alias reserved words (`#name`) instead of passing `name` to DynamoDB. The projection and steering allowlist entries that these changes fixed are gone (snippets 267 to 261). See `docs/DOCUMENTATION_CHANGELOG.md`.
- **Documentation Validation Guidance** — Contributor and agent guidance for `tools/docs-validate`: a "Documentation Validation" section in `.kiro/steering/documentation.md`, a subsection in `CONTRIBUTING.md`, a pull request template and a root `AGENTS.md` that points to the steering files.
- **Documentation Validation Tooling** — New `tools/docs-validate` console app (not part of the solution) that compiles every `csharp` fence in `docs/`, `README.md` and `.kiro/steering/` against the current library and source generator, syntax-checks `json` fences, flags removed API patterns (`banned-patterns.json`, derived from `docs/DOCUMENTATION_CHANGELOG.md`) and checks internal links with lychee. Known failures are tracked in committed allowlists (a ratchet), so only new failures fail. Fence flags `skip` and `fixture=<name>` (or an `<!-- docs-test: skip -->` comment) control individual blocks. A new `docs-validation.yml` workflow runs it on pull requests that touch the documentation, the tool or a library project. See `tools/docs-validate/README.md`.
- **Documentation Examples Compile Against the Current API** — `tools/docs-validate` now also references xunit and `AWSSDK.SecurityToken`, so test and STS examples compile. The code examples on the pages of `docs/` that failed validation (TableGenerationCustomization, FDDB003, ProjectionModels, the logging pages, ScopedSecurity, ClientConfiguration, TroubleshootingGuide, AdvancedTypesExamples, PutKeyPrefixBehavior, encryption-guide and others) were corrected to the real API, and the validation allowlists shrank accordingly. Examples that depend on known library issues stay on the allowlists. See `docs/DOCUMENTATION_CHANGELOG.md` for the corrected concepts.

- **Documentation: STS Client Reuse and Remaining Example Corrections** — The code examples on further `docs/` pages that failed validation were corrected to the real API, and the validation allowlists shrank accordingly. The "Credential Caching" section of `docs/advanced-topics/ScopedSecurity.md` was reworked: it now reuses the assumed-role client within a request first, describes a bounded cross-request cache (`SizeLimit`, expiry before the credentials expire, disposal of evicted clients) as optional, and points to `AssumeRoleAWSCredentials` for automatic refresh. The one-time migration guides `docs/BREAKING_CHANGES_v1.0.md` and `docs/reference/ApiImprovementsMigration.md` were removed, and the empty conditional filter behavior is now documented in `docs/core-features/LinqExpressions.md`. See `docs/DOCUMENTATION_CHANGELOG.md`.
- **`UsingConsistentRead(bool)` Overload on Get, Query and Scan Builders** ([#231](https://github.com/oproto/fluent-dynamodb/issues/231)) — `GetItemRequestBuilder`, `QueryRequestBuilder` and `ScanRequestBuilder` now accept an explicit value, so a single operation can opt out of a `FluentDynamoDbOptions.UseConsistentRead(true)` default with `.UsingConsistentRead(false)`. The parameterless `UsingConsistentRead()` is unchanged and still sets `true`. Previously no builder method could turn consistent read off once an options-level default enabled it.
- **Named Property Placeholders for Computed Keys** — The `[Computed]` attribute now supports `{PropertyName}` and `{PropertyName:format}` tokens directly in format strings, eliminating the need to separately list source property names and correlate them with positional `{N}` indices. The source generator detects named placeholders at compile time, resolves them against the entity's declared properties, and normalizes them to positional form before the downstream pipeline runs — producing identical generated code to the equivalent hand-written positional syntax.

  **Named placeholder syntax (preferred):**
  ```csharp
  [DynamoDbTable("invoices")]
  public partial class InvoiceLine
  {
      [PartitionKey(Prefix = "CUSTOMER")]
      [DynamoDbAttribute("pk")]
      public string Pk { get; set; } = string.Empty;

      [SortKey]
      [DynamoDbAttribute("sk")]
      [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
      public string Sk { get; set; } = string.Empty;

      [Extracted("Sk", 0)]
      public string InvoiceId { get; set; } = string.Empty;

      [Extracted("Sk", 1)]
      public int LineNumber { get; set; }
  }
  ```

  **Equivalent positional syntax (still supported):**
  ```csharp
  [Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
  public string Sk { get; set; } = string.Empty;
  ```

  Both produce identical generated `Keys.Sk("INV-001", 1)` → `"INVOICE#INV-001#LINE#1"`.

  Named placeholders also work in `[RelatedEntity]` sort key patterns, making patterns self-documenting:

  ```csharp
  // Named placeholder syntax (preferred):
  [RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
  public List<InvoiceLine> Lines { get; set; } = new();

  // Equivalent wildcard-only syntax (still supported):
  [RelatedEntity("*#LINE#*", EntityType = typeof(InvoiceLine))]
  public List<InvoiceLine> Lines { get; set; } = new();
  ```

  Named placeholders support .NET format specifiers using `{PropertyName:format}` syntax, with the same formatting control as positional placeholders:

  ```csharp
  // Named with format specifier:
  [Computed("ENTRY#{Date:yyyy-MM-dd}")]
  public string Pk { get; set; } = string.Empty;

  // Equivalent positional:
  [Computed("Date", Format = "ENTRY#{0:yyyy-MM-dd}")]
  public string Pk { get; set; } = string.Empty;

  // Integer padding:
  [Computed("SEQ#{Sequence:D4}")]
  public string Sk { get; set; } = string.Empty;
  ```

  Existing positional `{N}` syntax in `[Computed]` format strings and `[RelatedEntity]` patterns continues to work without changes. Named placeholders are syntactic sugar — normalization occurs early in the source generator pipeline, and all downstream code generation receives positional format strings unchanged.

- **New Compile-Time Diagnostics** — Added 6 new diagnostics for named property placeholder validation:
  - `FDDB091` (Error): Ambiguous named placeholder usage — multiple positional arguments containing `{`, or named-placeholder `Format` combined with explicit source properties
  - `FDDB092` (Error): Unresolved named placeholder — `{Name}` references a property that does not exist on the entity; message includes available property names
  - `FDDB093` (Error): Mixed named and positional placeholders — both `{Name}` and `{N}` in same format string
  - `FDDB094` (Error): Malformed placeholder — unclosed brace `{Name` without closing `}`; message includes character offset
  - `FDDB095` (Error): Empty placeholder — `{}` in format string; message includes character offset
  - `FDDB096` (Warning): Ambiguous placeholder name/index — `{0}` where entity has property named `"0"`; resolved as property name

- **Named-Placeholder Runtime Smoke Tests** — Added 12 integration tests in `NamedPlaceholderRuntimeSmokeTests` that exercise the full source generator pipeline (generate → compile → load → invoke) for entities using the named-placeholder `[Computed("{PropertyName}")]` syntax. The test suite covers FromDynamoDb round-trips with extracted properties, ExtractComponents key decomposition, MatchesEntity discrimination for composite and multi-entity scenarios, three-plus property computed keys, GSI computed keys, and backward compatibility for positional and separator syntax. Each test compiles an entity definition through the source generator, loads the assembly dynamically, and invokes the generated methods at runtime — closing a coverage gap where existing integration tests verified generated code structure but not runtime behavior.

- **Bare `[RelatedEntity]` Inference** — Use `[RelatedEntity]` without a pattern string and the source generator infers the sort key matching pattern from the child entity's `DerivedDiscriminatorPattern`. The child entity type is automatically extracted from the property's generic type argument (e.g., `List<InvoiceLine>` → `InvoiceLine`). Explicit `[RelatedEntity("pattern")]` usage is fully backward compatible and unaffected.

  ```csharp
  // Before (explicit pattern — still supported)
  [RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
  public List<InvoiceLine> Lines { get; set; } = new();

  // After (bare inference — recommended)
  [RelatedEntity]
  public List<InvoiceLine> Lines { get; set; } = new();
  ```

  The bare form eliminates manual pattern duplication by making the child entity's key definition the single source of truth. A deferred Pattern Resolution Pass resolves bare patterns after all entities are analyzed, enabling correct resolution regardless of entity declaration order. Three new compile-time diagnostics (FDDB130, FDDB131, FDDB132) provide actionable error messages when inference cannot determine a valid pattern.


- **Async Twins for Reading Encrypted and Blob Entities** ([#270](https://github.com/oproto/fluent-dynamodb/issues/270)) — `BatchGetResponse` and `TransactionGetResponse` gain `GetItemAsync<T>(index, ct)`, `GetItemsAsync<T>(indices, ct)` and `GetItemsRangeAsync<T>(start, end, ct)`. `BatchPartiQLResponse` gains `GetItemAsync<T>(index, ct)` and `GetItemsAsync<T>(index, ct)`. `CompoundEntityResult` gains `GetEntitiesAsync<T>(ct)` and `GetFirstEntityAsync<T>(ct)`. `OperationContextData` gains `DeserializeRawItemAsync<T>(options, ct)`, `DeserializeRawItemsAsync<T>(options, ct)`, `DeserializePreOperationValueAsync<T>(options, ct)` and `DeserializePostOperationValueAsync<T>(options, ct)`; `options` carries the field encryptor and the blob storage provider. Each twin reads with the entity's registered async hydrator, as `GetItemAsync()` on a builder does, and maps other entities with the sync mapper. The sync methods are unchanged for entities without `[Encrypted]` or `[BlobStorage]` properties. Each item is read with the options (encryptor, blob provider, hydrator registry) of the table whose builder requested it, so a batch, transaction or batch PartiQL that mixes tables with different options reads each item correctly.
- **`WithFieldEncryptor` on the Stream Pipeline** ([#338](https://github.com/oproto/fluent-dynamodb/issues/338)) — `TypedStreamProcessor<T>.WithFieldEncryptor(IFieldEncryptor)` (returns a new processor), `DiscriminatorStreamProcessorBuilder.WithFieldEncryptor(IFieldEncryptor)` (the default for every `For<T>()`) and `TypeHandlerRegistration<T>.WithFieldEncryptor(IFieldEncryptor)` (wins over the builder). `record.Process<T>()`, `Process().WithDiscriminator(...).For<T>()` and `table.OnStream(record)` then read an entity with `[Encrypted]` properties through `FromStreamImageAsync` and `FromDynamoDbStreamAsync`. A null argument throws `ArgumentNullException`. See [Stream Conversion](docs/advanced-topics/StreamConversion.md#the-process-pipeline).
### Fixed
- **`DynamoDbOperationContext.Current` Set by a Terminal Is Readable by the Caller After the `await`** ([#418](https://github.com/oproto/fluent-dynamodb/issues/418)) — `Current` is documented as readable after an operation (`RawItem`, `RawItems`, `ConsumedCapacity`, `ItemCount`, `ScannedCount`, `ResponseMetadata`, `PreOperationValues`, ...), but a caller read `null` (or the previous call's data) because every terminal assigned it inside its own `async` method, and an `AsyncLocal` assignment made inside an async method does not flow back to the caller. This was the same in 1.1.1. Each terminal that sets the context is now a non-async method that installs a fresh holder in the caller's flow (a copy of the existing `EncryptionContextId`) and passes it to its async body, which fills it when the call completes. This covers `GetItemAsync`, the Query and Scan `ToListAsync`, `ToCompositeEntityAsync`, `ToCompositeEntityListAsync`, the projection terminals, `PutAsync`, `UpdateAsync`, `DeleteAsync`, the PartiQL and batch PartiQL terminals (including `ExecuteAndMapAsync`), `DynamoDbBatch.WriteAsync/GetAsync`, `DynamoDbTransactions.WriteAsync/GetAsync` and the `...AsyncResult()` terminals of the FluentResults package. `Current` stays the last completed operation: a call that is running, or that failed (also at the mapping of the response to entities), leaves it unchanged; a mapper or hydrator still reads the response of its own call while it runs. Each call fills only its own holder, so parallel calls never overwrite each other's data and a call never changes an object that a parent or sibling flow holds ([#311](https://github.com/oproto/fluent-dynamodb/issues/311)). After `Task.WhenAll` of calls started from one flow, `Current` points at the call that started last, so do not rely on it for parallel calls. An async method of your own between the caller and the terminal (a helper `async Task`) still keeps the context inside its own flow; the generated convenience methods no longer do (see the next entry). The survivors-only `RawItems` of a blind index search is now readable as well. Nothing sent to DynamoDB and no returned entity changes, and no public signature changes. The internal `ContextAssigned` diagnostics event now also fires for `ToCompositeEntityAsync`.
- **`DynamoDbOperationContext.Current` Is Readable After the Generated Convenience Methods** ([#421](https://github.com/oproto/fluent-dynamodb/issues/421)) — The generated convenience methods (`table.Users.GetAsync(id)`, `PutAsync`, `UpdateAsync`, `DeleteAsync` and their typed, composite-key, constant-key, raw-item and `KeyCondition` variants, on the entity accessors and on the generated table, plus the table shortcuts for a pre-built SDK request such as `table.GetAsync<T>(GetItemRequest)`) were `async` methods that awaited a terminal, so the holder that the terminal installs stayed in the convenience method's own flow and the caller read `null` or the previous call's data after the `await` (a follow-up of [#418](https://github.com/oproto/fluent-dynamodb/issues/418)). They are now non-async methods that call the terminal in the caller's flow and return its task. The `QueryAsync`/`ScanAsync` and the pre-built request shortcuts of the internal `GenericTable` and of `DynamicTable` follow the same pattern. A failure while the builder is configured (a rejected key, a null entity, an exception of the `configureUpdate` callback) is still reported through the returned task, not thrown by the call; `Current` stays the last completed operation when that happens or when the terminal fails. The `...AsyncResult` convenience methods were already non-async and are unchanged. A cancellation thrown while the builder is configured (the `configureUpdate` callback) still gives a canceled task. The `ExecuteAsync()` of the batch get, batch write, transaction get and transaction write builders now set `Current` as well, with the fields that `DynamoDbBatch.GetAsync/WriteAsync(client, request)` and `DynamoDbTransactions.GetAsync/WriteAsync(client, request)` set (`OperationType` `BatchGetItem`, `BatchWriteItem`, `TransactGetItems` or `TransactWriteItems`, `EncryptionContextId`, the first `ConsumedCapacity`, `ResponseMetadata`; no `RawItems`, `ItemCount` or `TableName`), so that no call leaves the API in a mixed state. Their `ExecuteAndMapAsync()` overloads (batch get and transaction get, 1 to 8 entities) and the FluentResults `ExecuteAsyncResult()` wrappers of the four builders and the `ExecuteAndMapAsyncResult()` wrappers of the batch get and transaction get builders are non-async, so the caller reads `Current` after their `await`; a failed batch or transaction, or a failure while mapping the response, leaves `Current` as the last completed operation. Public signatures, what is sent to DynamoDB and the returned entities do not change. An `async` method of your own between the caller and the terminal still keeps the context inside its own flow.
- **`Set<T, TEntity, TUpdateExpressions, TUpdateModel>(lambda)` Encrypts an `[Encrypted]` Source** ([#320](https://github.com/oproto/fluent-dynamodb/issues/320)) — The extension overload with four type arguments (`IWithUpdateExpression<T>`) did not store its expression context in the update builder, so the async terminal never encrypted the assigned value of an `[Encrypted]` property and sent its plaintext. It now stores the context as the three-argument overload does, so the source is encrypted and, for an entity with `[BlindIndex]`, the index attribute holds the hash and not the assigned text.
- **Generated Metadata of a `DateTime` Property With a Declared `DateTimeKind` That Is a Source of a Computed Attribute Compiles** — The generator wrote `DateTimeKind = DateTimeKind.Utc` in the property metadata without a trailing comma, so the next member (`ComputedFieldTargets`) was a syntax error in the generated file (`CS1003`) for an entity whose `[DynamoDbAttribute(DateTimeKind = ...)]` `DateTime` property is a source of a non-key `[Computed]` attribute. The line has a trailing comma now. Found while adding the nested metadata member.
- **A Property Without `[DynamoDbAttribute]` Is Not Validated (No `DYNDB009` or `DYNDB106` for It)** ([#361](https://github.com/oproto/fluent-dynamodb/issues/361)) — The mapper never reads or writes a property that has no `[DynamoDbAttribute]`, but the analyzer still checked its type: `public Cache? Cache { get; set; }` (a plain class) was `DYNDB009`, an error, and an unmapped `HashSet<Guid>` was `DYNDB106`, an error, so the build failed for an entity that compiles and works. Neither is reported for an unmapped property now, and no unmapped property is mapped. A mapped property of the same type is still reported, and so is an `[Extracted]` property of an unsupported type (it has no attribute name but is filled from the key text). **Changed for existing code:** an entity that did not build only because of such a property now builds; a build that relied on the error to find a forgotten `[DynamoDbAttribute]` no longer gets it (add the attribute to map the property).
- **The Static `GetPartitionKey(item)` of an Entity Returns the Key Text for a Key That Is Not a String** ([#356](https://github.com/oproto/fluent-dynamodb/issues/356)) — The generated `GetPartitionKey(Dictionary<string, AttributeValue> item)` read only `S`: for a partition key stored as `N` (`int`, `long`, `decimal`, `double`, `TimeSpan`, ...) it returned an empty string. `ToCompositeEntityListAsync` on a Query or a Scan groups the items by that text, so every item of an entity with such a key fell into one group and the list held one entity instead of one per key (found on DynamoDB Local: three items, one entity returned). The method now reads the key with the attribute value form of the entity mapper and returns its canonical key text, the text of `Keys.Pk` and of the `GetPartitionKey()` of a keys-only record. **Decision for a `string` key:** it stays the stored text, so a prefixed key is `ORDER#123` and a computed key is `TENANT#acme#USER#7`, as before and as the keys-only record returns. **Changed for existing code:** a key stored as `S` that is not a string used to return the stored text and now returns the canonical text: a `DateTime` key `2024-12-25T14:30:45.1230000Z` (stored with `o`) is `2024-12-25T14:30:45.123Z`, a `DateTimeOffset` key is its UTC instant, and a number with a `Format` (`00042`) is the number (`42`). `ToCompositeEntityListAsync` on a Query or a Scan no longer groups by this text: it groups by the stored partition key attribute (its type and value), so two stored keys that have the same canonical text (`DateTime` keys that differ below a millisecond) stay two entities, and grouping of existing `S` keys is unchanged. Code that calls `GetPartitionKey(item)` itself and compares it with the stored attribute sees the canonical text. Projections delegate to the entity method and follow.
- **A Number Key With a `Format` Is Declared `S` by Table Creation** ([#355](https://github.com/oproto/fluent-dynamodb/issues/355)) — A number key with a `Format` (`[DynamoDbAttribute("pk", Format = "D5")] public int Pk`) is written by the mapper as the text `00042` (`S`), but `PartitionKeyAttributeType` and `SortKeyAttributeType` of the entity metadata, of each projection, of each keys-only record and of each index (what `CreateTableAsync` sends) said `N`, because they came from the C# type alone. A `PutAsync` after `CreateTableAsync` failed with "Type mismatch for Index Key". The type now follows the write: `S` for a number with a `Format`. See the entry under Changed for what this does to an existing table.
- **An `sbyte` Key Is Declared `N` by Table Creation** ([#354](https://github.com/oproto/fluent-dynamodb/issues/354)) — The attribute type of a key came from a list of number types that did not include `sbyte`, so `PartitionKeyAttributeType` and `SortKeyAttributeType` of the entity metadata and of each index (what `CreateTableAsync` sends) said `S` for an `sbyte` key although the mapper writes `N`. A `PutAsync` after `CreateTableAsync` failed with "Type mismatch for Index Key". The type is `N` now. See the entry under Changed for what this does to an existing table.
- **`[TimeToLive]` Together with `[RelatedEntity]` Compiles** ([#348](https://github.com/oproto/fluent-dynamodb/issues/348)) — An entity with a `[TimeToLive]` property and a `[RelatedEntity]` collection generated a multi-item mapper that read the TTL attribute from `item`, which does not exist there (`CS0103`, the item of the entity is `primaryItem`). The shared property mapping took the name of the item variable and ignored it for a TTL property, a `GeoLocation` property and the collection form, so a `GeoLocation` property on an entity with `[RelatedEntity]` had the same defect. All three now read from the variable of the surrounding method. Entities that compiled before generate the same code.
- **Collection Properties Declared as an Interface Compile and Round Trip** ([#339](https://github.com/oproto/fluent-dynamodb/issues/339)) — `IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>` and `IReadOnlyCollection<T>` (stored as a list, L) and `ISet<T>` and `IReadOnlySet<T>` (stored as a set, SS, NS or BS) entity properties generated code with `CS0266` (`List<object>` assigned to the interface) because the type text was matched without the `System.Collections.Generic.` prefix that the analyzer stores. They are now stored like `List<T>` and `HashSet<T>`, read back into a `List<T>` or `HashSet<T>`, work in projections, in `[DynamoDbMap]` lists of nested entities and in the stream mapper (which did not read `IReadOnlySet<T>`). An element type that has no conversion (`IList<Plain>`, `IEnumerable<int?>`) is `DYNDB134` and a nested entity element without `[DynamoDbMap]` is `DYNDB135`, as for `List<T>`. The list and set update operations (`Append`, `Add`, ...) are still written on `List<T>` and `HashSet<T>` properties; an interface-typed property is assigned as a whole value. An `IEnumerable<T>` property is copied into a list once when the entity is written, so a sequence that can be enumerated only once is stored with all its elements.
- **`FDDB072` Message and Description Match the Generated Output** ([#301](https://github.com/oproto/fluent-dynamodb/issues/301)) — The text said that the Keys Only projection record "will not be generated" or "will not be used" when `[UseProjection]` is on a `KeysOnly` index. The record `{IndexName}KeysProjection` is generated in the table class and `Query<{IndexName}KeysProjection>()` works. Only the non-generic `Query()` methods return the `[UseProjection]` type. The generated code is unchanged.
- **Entity Named Like a C# Keyword or Like a Table Member** ([#351](https://github.com/oproto/fluent-dynamodb/issues/351)) — `[RelatedEntity("CHILD#*", EntityType = typeof(@do))]` was rejected with DYNDB015 because the check required an upper case first character of the syntax text. DYNDB015 is now reported from the resolved type symbol: a type named `@do` or `invoiceLine` is accepted, and a type that does not exist is reported (it was not reported for a name that starts with an upper case letter). An entity whose class name is also the name of a member of the generated table class (an accessor property named `do` for an entity `@do`, `[GenerateEntityProperty(Name = "Widget")]` on `Widget`, or an entity named `Options`) gave CS0120 in the typed computed-key methods, `CreateTableAsync` and `ValidateSchemaAsync`, because `Entity.Keys.Pk(...)` and `Entity.GetEntityMetadata()` bound to the member. Those references are now written `global::Namespace.Entity` when the names collide, and are unchanged otherwise. `ProjectionInterfaceImplementationPropertyTests` no longer draws reserved words as projection names: the generator writes them with a leading `@`, which its text assertions did not expect.
- **`[GenerateEntityProperty(Modifier = ...)]` and `[GenerateAccessors(Operations = ...)]` Read the Constant Value** ([#315](https://github.com/oproto/fluent-dynamodb/issues/315)) — A static import (`Modifier = Private`, `Operations = Scan | Query`), a named constant, a cast or a parenthesized value was ignored without a diagnostic: the accessor property stayed `public` and `Operations` fell back to every operation. Both arguments are now read as constant values like `AccessModifier.Private` and `TableOperation.Scan | TableOperation.Query`. `Get`, `Put`, `Delete` and `Update` cannot be used through `using static TableOperation` because they bind to static members of the entity, so write `TableOperation.Get` for those.
- **BREAKING: `[BlobStorage]` with `[Encrypted]` Is Error DYNDB140, Not `CS0117`** ([#280](https://github.com/oproto/fluent-dynamodb/issues/280)) — The generated read path called `BlobData<T>.Parse(...)`, which does not exist (`CS0117`), and the write path stored the text of the `BlobData` object instead of the reference. No code is generated for an entity with the combination; the build reports `DYNDB140` on the property. Entities with the combination did not compile before. Use `[BlobStorage]` with `[Sensitive]` and let the blob provider encrypt the content, or `[Encrypted]` on an inline property. `AdvancedTypes.md`, `FieldLevelSecurity.md`, `ProjectionModels.md`, `NamedBlobProviders.md`, the KMS package README and the XML documentation of `[Encrypted]` and `[BlobStorage]` describe this.
- **Single-Valued `[RelatedEntity]` Properties Are Allowed** ([#282](https://github.com/oproto/fluent-dynamodb/issues/282)) — `[RelatedEntity("SHIPPING")] public Shipping? Ship { get; set; }` (exact pattern, bare form, explicit `EntityType`, several properties of one type, next to a collection) was rejected with `DYNDB009`, although the attribute documentation and `CompositeEntities.md` use it. The analyzer no longer checks the scalar mapping of a `[RelatedEntity]` property. `ToCompositeEntityAsync` and `ToCompositeEntityListAsync` fill it from the first item that matches the pattern and leave it `null` (or at its initializer) when none matches; this is proven against DynamoDB Local. The asynchronous mapper (an entity with `[Encrypted]` or blob properties) assigned an empty `new T()` to a single-valued property without an explicit `EntityType` and dropped the item silently. It now reads the item with `FromDynamoDbAsync`, as the synchronous mapper does.
- **BREAKING: Unsupported Property and Entity Shapes Are Errors, Not Errors in a Generated File** ([#248](https://github.com/oproto/fluent-dynamodb/issues/248)) — These shapes did not compile before and are now rejected with one diagnostic and no generated code for the entity: `{ get; init; }`, a property without a setter and `required` on a mapped property (`DYNDB136`); a positional record, a class with a primary constructor or a constructor that needs arguments, an `abstract` entity and a `record struct` (`DYNDB137`); a `List<T>` or single nested entity without `[DynamoDbMap]` (`DYNDB135`); `Dictionary<int, T>`, `Dictionary<string, Nested>`, `List<List<T>>`, `List<Dictionary<..>>`, `List<int?>` and the like (`DYNDB134`); an enum `Format` other than `G`, `F`, `D` (`DYNDB138`). `DYNDB009` (unsupported property type) now also stops generation when the property has a `[DynamoDbAttribute]` (`string[]`, `int[]`, `Uri`, `object`); a property without one is not validated (#361). `IList<T>`, `IReadOnlyList<T>`, `ISet<T>` and the other interface collections are supported (#339). An entity that has such a property did not compile, so no stored data is affected. Declare records with properties in the body and `{ get; set; }`; the `EntityDefinition.md` pages that showed positional records, `init`, `required` and `record struct` were corrected.
- **BREAKING: `[Encrypted]` on a Collection, Map, Nested Entity, GeoLocation or JSON Blob Is Error DYNDB133** ([#314](https://github.com/oproto/fluent-dynamodb/issues/314)) — `[Encrypted]` encrypts one value per property. On a `List<T>`, `HashSet<T>`, array other than `byte[]`, dictionary, `[DynamoDbMap]` or `[DynamoDbEntity]` property, `GeoLocation` or `[JsonBlob]` property the generated reader did not compile (`CS0117` for `Parse`, `CS1525`), so the entity could not be built. The generated writer would have used `ToString()`, but no application could run it. The generator now reports error `DYNDB133` on the property and generates no code for the entity. A project that has such a property did not compile before, so no stored data was written or lost. Fix: one `[Encrypted]` property per value, or one `[Encrypted]` string that holds serialized JSON. An `[Encrypted]` enum, nullable enum, `byte[]` and every scalar compile and round-trip as before. See `docs/diagnostics/DYNDB/DYNDB133.md`.
- **`byte[]` Properties Compile and Round-Trip** ([#247](https://github.com/oproto/fluent-dynamodb/issues/247), [#279](https://github.com/oproto/fluent-dynamodb/issues/279)) — A `byte[]` property was treated as a collection and generated `.Count` and a `List<object>` (CS0019, CS1503, CS0029), and `[Encrypted]` on it generated `byte[].Parse(...)` (CS1525, CS0443). A plain `byte[]` is now stored as Binary (B). An `[Encrypted]` `byte[]` hands the encryptor a copy of its raw bytes and takes the decrypted bytes as they are, with no text step, so bytes that are not valid UTF-8 round-trip. The stored attribute is the ciphertext in B, as for every encrypted property. A `null` array is not written and an empty array round-trips. `string[]`, `int[]` and other arrays are unchanged (use `List<T>`).
- **`byte[]` in Update, Condition and Format-String Values** ([#247](https://github.com/oproto/fluent-dynamodb/issues/247)) — `Set(x => new M { Payload = bytes })` stored a number set (NS), and `x.Payload == bytes` and a format-string `{0}` value sent the text `System.Byte[]`. All three now send a Binary (B) value, which is what the mapper stores. An `[Encrypted]` `byte[]` in an update expression is encrypted to a B attribute (see #365 under Fixed).
- **The Keys-Only Record Compiles and Works When a Base Table Key Is Not a `string`** ([#293](https://github.com/oproto/fluent-dynamodb/issues/293)) — The record that is generated for a `ProjectionType.KeysOnly` index emitted `public string GetPartitionKey() => Pk;` and `public string? GetSortKey() => Sk;`, so the table class did not compile when the partition key or the sort key of the table was an `int`, `long`, `decimal`, `Guid`, `DateTime`, `DateOnly`, `TimeOnly`, `DateTimeOffset`, an enum, `char`, `TimeSpan` or any other type that is not a `string` (`CS0029`), and its static `GetPartitionKey(item)` read the key as `pkAttr.S ?? pkAttr.N`, which returned the stored text of the attribute (the `S` or the `N` text), not the key text of the value. Now the instance `GetPartitionKey()` and `GetSortKey()` return the canonical key text of the value, the text that `Keys.Pk` and `Keys.Sk` build for a component of that type (`ScalarConversionEmitter.KeyTextWrite`: invariant text, `yyyy-MM-dd` for a `DateOnly`, a `DateTimeOffset` as its UTC instant, the tick count of a `TimeSpan`, the name of an enum), so it does not depend on the current culture. The static `GetPartitionKey(item)` reads the attribute with the attribute value form of the entity mapper for the key type (the formatted parse when the partition key property has a `Format`) and returns the same text. The key properties of the record keep the type of the entity property, and the generated `Get` of a typed key takes that type, so pass the property of the record (`table.Readings.Get(record.SensorId, record.Day)`); the text is for a `string` key, for logging and for building a `string` key. A `string` key is returned as before. The record metadata (`PartitionKeyAttributeType`, `SortKeyAttributeType`) now takes the attribute type from the same function as the entity metadata, so a `float`, `short`, `byte`, `uint`, `ulong` or `ushort` key reports `N` (it reported `S`) and a `bool` key `S` (it reported `BOOL`). Tests: `KeysOnlyBaseTableKeyTypeTests` (83 generator tests that compile each type as a partition key, as a sort key and as both, run the record under en-US, de-DE and sv-SE and compare the text with `Keys.Pk`), `KeysOnlyBaseKeyTypeE2eTests` (DynamoDB Local, 11 tables, en-US, de-DE and sv-SE, `Get` of the stored entity from the keys of the record) and a consumer compilation sample without usings. Not fixed here: the static `GetPartitionKey(item)` of the entity itself still reads only `S`.
- **The Keys-Only Record Reads an Index Key of Any Type** ([#319](https://github.com/oproto/fluent-dynamodb/issues/319)) — The record that is generated for a `ProjectionType.KeysOnly` index read every key type without an arm of its own as `attributes[...].S ?? string.Empty` and assigned it to a property of the key's own type, so the table class did not compile for an index key of type `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, an enum, `Ulid`, `float`, `short`, `byte`, `sbyte`, `ushort`, `uint`, `ulong` or a non-nullable `bool` (a `bool` was read as a `bool?`). The record now reads a key with the attribute value form of the entity mapper (`ScalarConversionEmitter.AttributeValueRead`): the same arm for the type, an invariant parse that does not depend on the current culture, and the declared `DateTimeKind` of a `DateTime`. A `string` key is read as before, and the readers of `int`, `long`, `double`, `decimal`, `TimeSpan` and `char` keep their text. A key property with a `Format` (`[DynamoDbAttribute("d", Format = "yyyyMMdd")]`) is read from its formatted text with `ParseExact` or `Parse` in the invariant culture (`ScalarConversionEmitter.FormattedAttributeValueRead`, for `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` and the number types), as the entity mapper reads it; a type that has no format parse ignores the format, as on write. Tests: `KeysOnlyIndexKeyTypeTests` (112 generator tests), `KeysOnlyFormattedKeyTests` (generator tests that store an item with the entity mapper and read it with the record under en-US, de-DE and sv-SE), `KeysOnlyIndexKeyTypeE2eTests` and `KeysOnlyFormattedKeyE2eTests` (DynamoDB Local, en-US, de-DE and sv-SE).
- **An Entity Whose Accessor Name Is a C# Keyword Generates Compilable Code** ([#337](https://github.com/oproto/fluent-dynamodb/issues/337)) — The table class declared the entity accessor property unescaped, so an entity named `a` (accessor `as`) or `i` (accessor `is`) produced a table class that did not parse. The generator now escapes with `@` every name it derives from an entity, index or property name when that name is a reserved C# keyword: the entity accessor property (derived or set with `[GenerateEntityProperty(Name = ...)]`), index accessor properties, the parameters of the typed key overloads (a property `Namespace` gives the parameter `@namespace`), update model properties, KeysOnly projection records, the tuple element names returned by `Extract*Components` for `[Extracted]` properties named like keywords, the generated `Fields` and `Keys` nested classes of an index named like a keyword (`[GsiPartitionKey("class")]`), and the stream mapper and related entity assignments. An entity or projection class, or a type-based table class (`[DynamoDbTable(typeof(@class))]`), that is itself named like a keyword (declared `@do`) is emitted as `@do` in generated code, and the XML doc `param` tags name a parameter without the `@`. Names that are not keywords generate exactly the same code as before.
- **SECURITY: An Exception Raised While Reading an `[Encrypted]` or `[Sensitive]` Property No Longer Contains the Value** ([#344](https://github.com/oproto/fluent-dynamodb/issues/344)) — When the decrypted text of an `[Encrypted]` property did not parse (for example an item that an older version wrote under the en-US culture, such as `12/28/1990` for a `DateOnly`), the `FormatException` inside the `DynamoDbMappingException` quoted that text, so a logger that wrote the exception chain wrote the plaintext of the property to the log, once per item of a `Scan` or `Query`. The mapper, the multi-item mapper, the projection mappers and `FromDynamoDbStreamAsync` now parse the decrypted text with `TryParse` and `TryParseExact`, so the exception that quotes the text is never created. A text that does not parse throws a `FormatException` whose message names the property and the expected type (`The decrypted value of 'BirthDate' is not a valid DateOnly in the expected invariant text form.`) and which has no inner exception and no `Data`. The same holds for a `[Sensitive]` property that is not encrypted: before, `DynamoDbMappingException.Message`, `Context["AttributeValue"]` and the inner `FormatException` held the stored value (for a `Format` property, for a `GeoLocation` and in the stream mapper too). Now the message says `Attribute value: [redacted]`, the inner exception is a `FormatException` that names the property and the type, and the log calls of the mapper receive that exception. The stored value of a `[Sensitive]` property is also redacted in the `DynamoDbItem` of the exception that a multi-item mapper throws. The exception type and the message changed: the inner exception of a failed read of an encrypted `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, number, `bool`, `Guid`, `TimeSpan` or `char` was the `FormatException`, `OverflowException` or `ArgumentException` of the BCL with the text in its message and is now a `FormatException` with the message above. No property of `DynamoDbMappingException` changed (`EntityType`, `DynamoDbItem`, `PropertyName`, `Operation`, `Context` and the constructors are as before). Two public static factory methods were added, `DynamoDbMappingException.SensitivePropertyConversionFailed(...)` and `DynamoDbMappingException.SanitizeSensitiveFailure(...)`, which the generated code calls. The `FromDynamoDbStreamAsync` method of an entity with a `[Sensitive]` property throws the same sanitized `FormatException` where it threw the BCL exception. A failure of the encryptor (`IFieldEncryptor.DecryptAsync`) for an `[Encrypted]` property is replaced in the entity, projection, `FromDynamoDbStreamAsync` and blob decrypt paths by a `FormatException` such as `Decryption of 'BirthDate' failed (AmazonKeyManagementServiceException). The cause message is not shown because the property is [Encrypted].`: it has no inner exception and no `Data`, because the exception of an encryptor can hold the decrypted text. The type changed (the encryptor's own exception, and for the stream mapper too, is no longer the inner or root exception) and so did the diagnostics: the underlying AWS or KMS error is no longer in the exception chain, so have the encryptor log it. A cancellation passes unchanged in this entry; [#349](https://github.com/oproto/fluent-dynamodb/issues/349) replaces it with an `OperationCanceledException` that names the property (see below). A new public static factory `DynamoDbMappingException.DecryptionFailed(...)` and `SensitiveDataRedactor.RedactAllExcept(...)` were added for the generated code. The same sweep covers the paths around the parse: an `[Encrypted]` enum is now read with `Enum.TryParse` (it did not compile before, [#314](https://github.com/oproto/fluent-dynamodb/issues/314)) and `FromDynamoDbStreamAsync` decrypts it (`DYNDB131` no longer reports it); a failed load of a `[Sensitive]` `[BlobStorage]` property (eager and lazy) shows neither the reference key nor the exception of the provider; the write of a `[Sensitive]` JSON blob, map, list or collection replaces the serializer's exception before it is logged; the text of a `[Sensitive]` key component is not in `Keys.Extract*Components`, the `[Extracted]` read, the failure message of a computed key, the constant-key warning or the related-child warning (when the entity's sort key is sensitive); and the item of a failed composite assembly keeps only its key attributes. A failed parse of a property that is neither sensitive nor encrypted keeps the message of the BCL, which is what the exception is for.
- **SECURITY: The Remaining Paths Where a Decrypted or `[Sensitive]` Value Could Reach an Exception, `Exception.Data` or a Log Call** ([#349](https://github.com/oproto/fluent-dynamodb/issues/349), follow-up to [#344](https://github.com/oproto/fluent-dynamodb/issues/344)) — Four paths are closed, each checked on the whole chain (`Message`, `ToString()`, `Data`, every inner and aggregate exception) and on every log call, with the value `SECRET-12/28/1990-9f3` under en-US and de-DE. (1) A cancelled `IFieldEncryptor.DecryptAsync` kept its message, `Data` and inner exceptions (the generated code let an `OperationCanceledException` through). It is replaced now by an `OperationCanceledException` with the same token and the message `Decryption of 'BirthDate' was cancelled. The cause message is not shown because the property is [Encrypted].`, with no inner exception and no `Data`, so `catch (OperationCanceledException)` still matches. A property setter that throws while the mapper assigns a decrypted value (the exception can hold the value it was given) is replaced by a `FormatException` that names the property and the type (`The stored value of 'Ssn' could not be converted to String. The value is not shown because the property is marked [Sensitive] or [Encrypted].`): it was kept as the inner exception of the `DynamoDbMappingException`, and thrown as it was by `FromDynamoDbStreamAsync`. The stream mapper no longer lets a `DynamoDbMappingException` through its sanitizing catch for a `[Sensitive]` property, so a `Format` value that does not parse now throws that sanitized `FormatException` too (it threw a `DynamoDbMappingException` with a message that did not hold the value). The warning about a collection element of a `[Sensitive]` collection property shows the sanitized text. (2) The write, upload, cleanup and delete paths of a `[Sensitive]` or `[Encrypted]` blob: `BestEffortCleanupStrategy` and `NoCleanupStrategy` log `[redacted]` in place of the reference key (upload success, cleanup success and failure, delete success and failure) and the type name of the provider's exception in place of its message; the `BlobStorageException` they throw for a failed upload has a null `ReferenceKey`, no inner exception and the message `Failed to upload blob for property 'Body' (IOException). The reference key and the cause message are not shown ...` (the exception of the provider, which names the key, was the inner exception, and `NoCleanupStrategy` let it through unchanged); a serializer that quotes the value no longer reaches the caller as a `TargetInvocationException` but as a `BlobStorageException` of the same kind; the generated write of a blob throws `Failed to store blob data for property 'Body' (InvalidOperationException). The reference key and the cause message are not shown ...` with a null `ReferenceKey` and logs `[redacted]` when the blob property OR the partition key or sort key that the suggested key is built from is `[Sensitive]` or `[Encrypted]`, or is a `[Computed]` key with a `[Sensitive]` or `[Encrypted]` component (the message used to end `SuggestedKey: {key}`). A blob and a key that are not sensitive are unchanged. `BlobPropertyContext.IsSensitive` and `BlobDeleteContext.SensitiveReferenceKeys` are new public members (a custom `IBlobStorageStrategy` that logs a key should honor them). (3) The warning `Failed to deserialize related entity ... with sort key {SortKey}` and the `DynamoDbItem` of a composite entity that fails to assemble hide a related child's sort key when the child (or a descendant) declares its sort key `[Sensitive]` or `[Encrypted]`, or computes it with `[Computed]` from a component (`[Extracted]` or a source property) that is, although the parent's sort key is not sensitive. (4) A failed `IFieldEncryptor.EncryptAsync`: see the BREAKING entry under Changed. A new public static factory `DynamoDbMappingException.EncryptionFailed(...)` is called by the generated code. A property that is not sensitive keeps its exceptions and log calls.
- **BREAKING: The Stream Mapper of `[GenerateStreamConversion]` Compiles and Reads Every Property Type** ([#281](https://github.com/oproto/fluent-dynamodb/issues/281), [#292](https://github.com/oproto/fluent-dynamodb/issues/292), [#310](https://github.com/oproto/fluent-dynamodb/issues/310)) — The generated `FromDynamoDbStream` did not compile for an entity with a discriminator (`CS7036`: `DiscriminatorMismatchException` was created without the entity type), for any `List<T>` or `HashSet<T>` property (`CS0136`: the loop variable shadowed the `item` parameter), for an `[Encrypted]` property (`CS0117`, `CS1061`: the removed `FieldEncryptionContext` members and a synchronous `Decrypt`) and for a constant key (`CS0200`: the generated code assigned a property without a setter). The table stream processor did not compile either (`CS1061`: `record.Process()` was not imported, and `WithRegistry` was internal to the Streams package). It also skipped most scalar types without a note: a `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `Guid`, `Ulid` or enum was deserialized as JSON from an `S` attribute and stayed at its default when the text was not valid JSON, and `sbyte`, `ushort`, `uint` and `ulong` were read from `S` instead of `N`. Now the stream mapper reads each property from the attribute member that the entity mapper writes, with the same conversion from `ScalarConversionEmitter` (invariant culture): every scalar and nullable type, `Format` strings, `[TimeToLive]`, `[Computed]` keys and their `[Extracted]` properties, lists, sets and `Dictionary<string, string>`. The discriminator check uses the pattern matching of the projection mapper (a pattern with two wildcards no longer compares a literal `*`) and throws `DiscriminatorMismatchException.Create(typeof(Entity), ...)`. **BREAKING:** (1) an entity with an `[Encrypted]` property gets `FromDynamoDbStreamAsync` and `FromStreamImageAsync` (the stream counterparts of `FromDynamoDbAsync`, decrypting with `IFieldEncryptor.DecryptAsync` and the ambient `DynamoDbOperationContext.EncryptionContextId`); its synchronous `FromDynamoDbStream(item)` and `FromStreamImage(record, bool)` throw `NotSupportedException`, and the `Process<T>()` pipeline does not decrypt. (2) A property that the stream mapper cannot read (`[JsonBlob]`, `[BlobStorage]`, `GeoLocation`, nested entities and lists of them, `Dictionary<string, T>` other than `string`, unsupported element types, `[EnableDynamicFields]`) is no longer deserialized as JSON with `System.Text.Json`: it keeps its default value and the new warning `DYNDB131` names it. (3) A list is built with `Select`, so an element of another attribute type than the entity mapper writes now throws instead of being skipped. (4) A type that was skipped silently (see above) is now read, so a handler can see values that it used to see as defaults. `DiscriminatorStreamProcessorBuilder.WithRegistry` is now public (hidden from IntelliSense) because the generated `OnStream` method calls it from the assembly of the table class. `table.OnStream(record).For<T>()` routes an entity with a discriminator pattern that has an inner wildcard (`INVOICE#*#LINE#*`): the new `DiscriminatorStrategy.Complex` carries the pattern and `DiscriminatorStreamProcessorBuilder` matches it as the stream mapper does (before, the registry held an empty value and `For<T>()` threw `ArgumentException`). A property with `Format` on an enum is reported with `DYNDB131` (the entity mapper writes the formatted text and cannot read it, so the stream mapper does not guess). See [Stream Conversion](docs/advanced-topics/StreamConversion.md) and [DYNDB131](docs/diagnostics/DYNDB/DYNDB131.md).
- **`Set(x => x.Tags.Append(...))` and the Other Single List or Set Operations Work** ([#252](https://github.com/oproto/fluent-dynamodb/issues/252)) — A lambda whose whole body is one update call on a property (`Set(x => x.Tags.Append("a"))`, `Prepend`, `AppendRange`, `PrependRange`, `ListAppend`, `ListPrepend`, `SetAt` (also chained), `RemoveAt`, and set `Add` and `Delete`) compiled, because the generic `Set` infers the property type as the update model, and then threw `UnsupportedExpressionException: Expression body must be an object initializer ... Found: Call`. `UpdateExpressionTranslator.TranslateUpdateExpression` now reads the property name from the receiver of the call and translates it like the same operation inside an object initializer (`SET #tags = list_append(#tags, :p0)`, `SET #tags[0] = :p0`, `REMOVE #tags[2]`, `ADD`, `DELETE`). No public API was added and no overload changed. Nothing that worked before changed behavior: the object initializer form is untouched, and the only calls whose result changed are the ones that threw. A body that is neither form (a constant, a call on a local variable, a property read, or another helper such as numeric `Add`, `Remove`, `IfNotExists` or `NoUpdate`) still throws `UnsupportedExpressionException`, and the message now shows both working forms. The steering reference, `docs/core-features/MapsAndLists.md`, `docs/core-features/ExpressionBasedUpdates.md` and the XML comments describe the single-operation form, and `Update(id).Add(x => x.Categories, ...)` in the steering reference was replaced with the real forms. Not fixed here: reading a nested map member in an update lambda (`x.Meta.Counter + 1`, `x.Meta.Keywords.Append("a")`) still does not compile (CS1061). Nested map updates are documented as assignment-only (`Meta = new MetaUpdateModel { Counter = 5 }`).
- **Numbers and Encrypted Values No Longer Depend on the Current Culture** ([#277](https://github.com/oproto/fluent-dynamodb/issues/277), [#305](https://github.com/oproto/fluent-dynamodb/issues/305)) — The generated mapper wrote a number with `ToString()` and read it with `Parse(text)`, both in the current culture. Under de-DE a `decimal` 3.5 was written as `N = "3,5"` (DynamoDB rejects it), and `1234567.891` read back as `1234567891`. The encrypted text had the same defect, and a `DateTime` also lost its fractional seconds and kind, a `TimeOnly` lost its seconds (`14:30:45` was stored as `14:30`), and the text of a `DateTimeOffset` or a `DateOnly` threw when it was read under another culture. Now every number is written with `ToString(CultureInfo.InvariantCulture)` and read with the invariant culture and a `NumberStyles` without `AllowThousands`, so `3,5` fails with a `FormatException` instead of reading as 35. A `decimal` is read without an exponent as well (`AllowLeadingSign | AllowDecimalPoint`), because `decimal.Parse("1E-300", NumberStyles.Float)` returns 0 without an error; `float` and `double` keep `NumberStyles.Float` for their round-trip text (`1E-05`). This covers `N` attributes, list elements, number sets, the stream mapper, keys-only records, the `[TimeToLive]` epoch seconds, the `Dictionary<string, object>` value text, the `SetKey` code of the table class, and in the runtime library the `AttributeValueInternal`, `PartiQL` and `AttributeValueConverter` number conversions. An encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` is encrypted as `ToString("O", CultureInfo.InvariantCulture)` and read with `ParseExact(text, "O", ...)`, and Put and an update expression now encrypt the same text. An unencrypted `DateTimeOffset` is read with `DateTimeOffset.Parse(text, CultureInfo.InvariantCulture)` (the stored `"O"` text is unchanged). Integers (`short`, `ushort`, `int`, `uint`, `long`, `ulong`, `byte`, `sbyte`) are written with `ToString(CultureInfo.InvariantCulture)` and read with `NumberStyles.Integer` and the invariant culture: the text is the same under en-US, de-DE, en-GB and fr-FR, and it fixes negative numbers under a culture with a non-ASCII minus sign (sv-SE writes U+2212, which DynamoDB rejects in an `N` attribute, and the same text went into an encrypted integer). A `bool`, `Guid`, `char`, `TimeSpan` and `string` have the same text as before. The key text of a computed or prefixed key keeps the current culture; it is a separate change ([#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304), [#326](https://github.com/oproto/fluent-dynamodb/issues/326)). Older encrypted values that no longer read are covered by the **BREAKING** entry under Changed. The change is one edit of `ScalarConversionEmitter` (and the golden rows it changes) plus the runtime conversions above.
- **BREAKING: A `DateTime` in a Computed Key `Format` Is Stored as the Text That `Keys.Pk` and `Keys.Sk` Look Up** ([#326](https://github.com/oproto/fluent-dynamodb/issues/326)) — For a `[Computed]` key with a `Format`, the mapper and the generated `Keys` class wrote different text for a `DateTime` component, so `Keys.Pk(...)`, `Keys.Sk(...)` and the typed `Get`, `Delete` and `Update` overloads never found an item that `Put` had written. The mapper passed the `DateTime` to `string.Format`: the culture's default text (`12/25/2024 2:30:45 PM` in `en-US`, `25.12.2024 14:30:45` in `de-DE`) when no placeholder had a specifier, and the invariant default text (`03/04/2024 09:05:06`) when another placeholder had one. `Keys.*` looked up `yyyy-MM-ddTHH:mm:ss.fffZ` (`2024-12-25T14:30:45.123Z`). The mapper now writes that text, so `Put` and the lookups agree and `Keys.Extract*Components` and `[Extracted]` return the value with its milliseconds (the old text had none). The text of `Keys.Pk` and `Keys.Sk` for a `DateTime` does not change. A component with a format specifier (`{Day:yyyy-MM-dd}`) is not affected. **Migration:** items that the mapper wrote under the old text are not found by `Keys.*` after this change either, and they were not found before it. Re-key them: read the item (the mapper still reads the old text in the culture that wrote it), `Put` it again so that the mapper writes the new key text, then `Delete` the old item by its stored key. The rewritten key ends in `.000` for a value that had no milliseconds in the old text. In the mixed-specifier form the old text is the invariant `MM/dd/yyyy HH:mm:ss`, which a process in `de-DE` or `en-GB` reads as day first (3 April instead of 4 March), so read those items in an `en-US` or invariant culture. A `Format` that mixes placeholders with and without a specifier is now formatted by one rule in both places (the shared `ScalarConversionEmitter.KeyFormatArgument`): a `decimal` or `double` component without a specifier is looked up as the invariant text (`1234.5`) that the mapper already stored, where `Keys.*` used the current culture (`1234,5` in `de-DE`) and missed the item. Stored text of every other type is unchanged. Not changed here and still different between mapper and `Keys.*`: `DateTimeOffset` in every `Format` form, and `DateOnly`, `TimeOnly` and `float` without a specifier in a format that mixes specified and unspecified placeholders. They belong to the change that moves every key text to one invariant form ([#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304)); put a specifier on those components to get equal text today. See `docs/core-features/EntityDefinition.md`. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **A Date or Time Key Component With a Format Specifier Reads Back With That Specifier** ([#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304)) — `Keys.Extract*Components` and an `[Extracted]` property read a `DateTime`, `DateTimeOffset`, `DateOnly` or `TimeOnly` component that has a format specifier (`[Computed("D#{Day:dd.MM.yyyy}#{Seq}")]`) with `ParseExact(text, specifier, InvariantCulture)`. A lenient `Parse` would read a day-first text such as `05.12.2024` month first (12 May) in the invariant culture. The written text is unchanged. A compact specifier such as `{Day:yyyyMMdd}` or `{Time:HHmm}` now reads back (it threw before), and a text that does not match the specifier throws a `FormatException`. A specifier that drops part of the value (`{Day:yyyy-MM}`) reads back what the text holds, and a `DateTimeOffset` specifier without an offset reads with the offset of the machine.
- **Key Components of Type `short`, `ushort`, `uint`, `ulong`, `byte` and `sbyte` Read Back** ([#295](https://github.com/oproto/fluent-dynamodb/issues/295)) — `Keys.Extract*Components` and an `[Extracted]` property read these types with `Enum.Parse` and threw for every value. They are read like `int` and `long` now, with the invariant culture.
- **Numbers and Encrypted Values No Longer Depend on the Current Culture** ([#277](https://github.com/oproto/fluent-dynamodb/issues/277), [#305](https://github.com/oproto/fluent-dynamodb/issues/305)) — The generated mapper wrote a number with `ToString()` and read it with `Parse(text)`, both in the current culture. Under de-DE a `decimal` 3.5 was written as `N = "3,5"` (DynamoDB rejects it), and `1234567.891` read back as `1234567891`. The encrypted text had the same defect, and a `DateTime` also lost its fractional seconds and kind, a `TimeOnly` lost its seconds (`14:30:45` was stored as `14:30`), and the text of a `DateTimeOffset` or a `DateOnly` threw when it was read under another culture. Now every number is written with `ToString(CultureInfo.InvariantCulture)` and read with the invariant culture and a `NumberStyles` without `AllowThousands`, so `3,5` fails with a `FormatException` instead of reading as 35. A `decimal` is read without an exponent as well (`AllowLeadingSign | AllowDecimalPoint`), because `decimal.Parse("1E-300", NumberStyles.Float)` returns 0 without an error; `float` and `double` keep `NumberStyles.Float` for their round-trip text (`1E-05`). This covers `N` attributes, list elements, number sets, the stream mapper, keys-only records, the `[TimeToLive]` epoch seconds, the `Dictionary<string, object>` value text, the `SetKey` code of the table class, and in the runtime library the `AttributeValueInternal`, `PartiQL` and `AttributeValueConverter` number conversions. An encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` is encrypted as `ToString("O", CultureInfo.InvariantCulture)` and read with `ParseExact(text, "O", ...)`, and Put and an update expression now encrypt the same text. An unencrypted `DateTimeOffset` is read with `DateTimeOffset.Parse(text, CultureInfo.InvariantCulture)` (the stored `"O"` text is unchanged). Integers (`short`, `ushort`, `int`, `uint`, `long`, `ulong`, `byte`, `sbyte`) are written with `ToString(CultureInfo.InvariantCulture)` and read with `NumberStyles.Integer` and the invariant culture: the text is the same under en-US, de-DE, en-GB and fr-FR, and it fixes negative numbers under a culture with a non-ASCII minus sign (sv-SE writes U+2212, which DynamoDB rejects in an `N` attribute, and the same text went into an encrypted integer). A `bool`, `Guid`, `char`, `TimeSpan` and `string` have the same text as before. The key text of a computed or prefixed key was a separate change, see the **BREAKING** entry on key text ([#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304)) under Changed. Older encrypted values that no longer read are covered by the **BREAKING** entry under Changed. The change is one edit of `ScalarConversionEmitter` (and the golden rows it changes) plus the runtime conversions above.
- **BREAKING: A `DateTime` in a Computed Key `Format` Is Stored as the Text That `Keys.Pk` and `Keys.Sk` Look Up** ([#326](https://github.com/oproto/fluent-dynamodb/issues/326)) — For a `[Computed]` key with a `Format`, the mapper and the generated `Keys` class wrote different text for a `DateTime` component, so `Keys.Pk(...)`, `Keys.Sk(...)` and the typed `Get`, `Delete` and `Update` overloads never found an item that `Put` had written. The mapper passed the `DateTime` to `string.Format`: the culture's default text (`12/25/2024 2:30:45 PM` in `en-US`, `25.12.2024 14:30:45` in `de-DE`) when no placeholder had a specifier, and the invariant default text (`03/04/2024 09:05:06`) when another placeholder had one. `Keys.*` looked up `yyyy-MM-ddTHH:mm:ss.fffZ` (`2024-12-25T14:30:45.123Z`). The mapper now writes that text, so `Put` and the lookups agree and `Keys.Extract*Components` and `[Extracted]` return the value with its milliseconds (the old text had none). The text of `Keys.Pk` and `Keys.Sk` for a `DateTime` does not change. A component with a format specifier (`{Day:yyyy-MM-dd}`) is not affected. **Migration:** items that the mapper wrote under the old text are not found by `Keys.*` after this change either, and they were not found before it. Re-key them: read the item with the raw AWS SDK (the mapper of this release no longer parses the old text), take the old key text and parse it in the culture that wrote it, `Put` the item under the new key that `Keys.*` builds, then `Delete` the old item by its stored key. The rewritten key ends in `.000` for a value that had no milliseconds in the old text. In the mixed-specifier form the old text is the invariant `MM/dd/yyyy HH:mm:ss`, which a process in `de-DE` or `en-GB` reads as day first (3 April instead of 4 March), so read those items in an `en-US` or invariant culture. A `Format` that mixes placeholders with and without a specifier is now formatted by one rule in both places (the shared `ScalarConversionEmitter.KeyFormatArgument`): a `decimal` or `double` component without a specifier is looked up as the invariant text (`1234.5`) that the mapper already stored, where `Keys.*` used the current culture (`1234,5` in `de-DE`) and missed the item. Stored text of every other type is unchanged. `DateTimeOffset`, `DateOnly`, `TimeOnly` and `float` were left to the change that moves every key text to one invariant form, see the **BREAKING** entry on key text ([#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304)) under Changed. See `docs/core-features/EntityDefinition.md`. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand. Worked migration examples for the stored data: [Data Migration](docs/reference/DataMigration.md#2-computed-key-text-written-under-the-old-text-rules).
- **`AwsEncryptionSdkOptions.Algorithm` Was Ignored** ([#324](https://github.com/oproto/fluent-dynamodb/issues/324)) — The option was documented as the algorithm suite for encryption, but `AwsEncryptionSdkFieldEncryptor` always used `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384`. The encryptor now uses the suite named by `Algorithm`. Accepted values are the Encryption SDK's own suite names, with the `ALG_` prefix: `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384` (default) and the unsigned `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY`. The default value of the property is now `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384` (before, the same name without the prefix, which nothing read). **Behavior change:** any other value, including the same names without the `ALG_` prefix, including `AES_192_GCM_HKDF_SHA384_ECDSA_P384` that the old documentation listed, now throws `ArgumentException` from the `AwsEncryptionSdkFieldEncryptor` constructor (before, it was silently ignored). That AES-192 suite has no key commitment, and the encryptor's default commitment policy refuses to encrypt with it, so it could not have worked. The stored data format is not affected, because the suite id is in each message header. Decryption is unchanged: the suite is read from each message, so existing values and values written with either accepted suite still decrypt. This does not add post-quantum support ([#323](https://github.com/oproto/fluent-dynamodb/issues/323)).
- **`DynamoDbOperationContext.EncryptionContextId` No Longer Leaks Between Concurrent Flows** ([#311](https://github.com/oproto/fluent-dynamodb/issues/311)) — The setter wrote the id into the `OperationContextData` object that the ambient `AsyncLocal` already held. A child task that started after a parent set an id received a reference to that same object, so one child setting a different id changed the id that the parent and the sibling tasks read. With field encryption this could bind ciphertext to another tenant's context id at encrypt time. The setter now assigns a copy with the changed id to the current flow only (internal `OperationContextData.Copy()`, no public API change), so each flow keeps its own id. Setting `Current` and running operations already replaced the object. The "does not leak across threads or requests" wording in `Oproto.FluentDynamoDb.Encryption.Kms/README.md` and `docs/advanced-topics/FieldLevelSecurity.md` now states the per-flow behavior. A value set inside an awaited async method is still not visible to the caller, as with any `AsyncLocal`. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **Entities and Projections in the Global Namespace Compile** ([#294](https://github.com/oproto/fluent-dynamodb/issues/294)) — An entity, projection or table class declared outside any namespace generated `namespace <global namespace>` (reported as `CS1001`, `CS1514` and `CS1061` on every property), so the generated code did not compile. The generator now treats the global namespace as the empty namespace and emits no namespace declaration and no `using` for it, in every generated file (entity, update model and expressions, update builder, security metadata, hydrator, stream mapper and processor, table and projection). The generated code of entities in a namespace is unchanged.
- **`DateTime` Properties That Declare a Kind Are Read Back Without a Time Zone Shift** ([#299](https://github.com/oproto/fluent-dynamodb/issues/299)) — A `DateTime` property with `DateTimeKind = DateTimeKind.Utc` and a `Format` (for example `"o"`, the pattern `datetime-kind-guide.md` recommends) was read back shifted by the machine's UTC offset on a machine whose time zone is not UTC, in entities and in projections. The generated reader parsed with `DateTimeStyles.None`, which converts a string that ends in `Z` to local time, and then relabelled the local time as UTC. The reader now parses so the declared kind is the right label, on every machine: `Utc` uses `DateTimeStyles.AdjustToUniversal` (a stored instant becomes the same UTC instant, a clock time is taken as UTC), `Local` uses `DateTimeStyles.AssumeLocal` (a stored instant is converted to local time, a clock time is taken as local), an explicit `Unspecified` uses `AdjustToUniversal` and drops the kind (the UTC clock time of an instant, a clock time unchanged). This applies with and without a `Format` and to nullable properties. The same shift is fixed for the elements of a `List<DateTime>` (read with `DateTimeStyles.RoundtripKind`, so a `...Z` element is `DateTimeKind.Utc` and no longer `Local`), for a `DateTime` `[Extracted]` from a key (the key text ends in a literal `Z` and is read with `RoundtripKind`, so its clock time does not move and its kind is `Utc`), and for an `[Encrypted]` `DateTime` (read with the current culture and the declared kind instead of `DateTime.Parse(text)`, which ignored the kind and converted the `Z` text that an encrypted update stores to local time; a property without a declared kind keeps the clock time with `Unspecified`). The stored text does not change and existing items read correctly. Behavior change: a `Local` property that holds a stored `...Z` text (written by another writer, the library writes an offset for `Local`) now reads as the same instant in local time; before, a property without a `Format` kept the clock time and labelled it local. A property with an explicit `Unspecified` kind now always returns `DateTimeKind.Unspecified`, where an offset text could return `Local`. Not changed: a property that declares no kind but has a `Format` such as `"o"` and holds a UTC value is read as the same instant with `DateTimeKind.Local`, because there is no declared kind to convert to. Found but not fixed here: a `DateTimeOffset` key component is read back as a different instant ([#304](https://github.com/oproto/fluent-dynamodb/issues/304)), and an `[Encrypted]` `DateTime` is written with `ToString()` (current culture, no fractional seconds, no zone) ([#305](https://github.com/oproto/fluent-dynamodb/issues/305)). GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **Entity Terminals Keep the Ambient `DynamoDbOperationContext.EncryptionContextId`** ([#276](https://github.com/oproto/fluent-dynamodb/issues/276)) — The entity terminals replaced `DynamoDbOperationContext.Current` with a new `OperationContextData` that did not copy `EncryptionContextId`, and hydrated the items after that. The generated decrypt reads `ContextId = DynamoDbOperationContext.EncryptionContextId`, so a context-bound `IFieldEncryptor` (for example one KMS key per tenant) received `null` on every entity read, and data written for tenant `a` failed to decrypt through `Get`, `Query`, `Scan` and the composite entity terminals. Every place that assigns `Current` now carries the ambient id into the new context data: `GetItemAsync`, `Query` `ToListAsync`, `Scan` `ToListAsync`, `ToCompositeEntityAsync`, `ToCompositeEntityListAsync` (query and scan), the `PutAsync`, `UpdateAsync` and `DeleteAsync` terminals of `EntityExecuteAsyncExtensions`, `DynamoDbBatch.Write`, `DynamoDbBatch.Get`, `DynamoDbTransactions.Write`, `DynamoDbTransactions.Get`, `PartiQLRequestBuilder` (three terminals) and `BatchPartiQLBuilder`. Entities and projections now behave the same for one ambient value. Writes were not affected (they serialize before `Current` is replaced). Batch get, transaction get and PartiQL still cannot read an `[Encrypted]` entity, because their response mappers call the sync mapper ([#270](https://github.com/oproto/fluent-dynamodb/issues/270)). GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **`List<char>`, `List<TimeSpan>`, `Keys.Extract*` and `char` Filters** ([#285](https://github.com/oproto/fluent-dynamodb/issues/285)) — A `List<char>` or `List<TimeSpan>` property passed the analyzer but the generated mapper did not compile (`CS1503`); both now compile and round-trip. `Keys.ExtractPkComponents` and `Keys.ExtractSkComponents` threw `ArgumentException: Type provided must be an Enum` at run time for a `char` or `TimeSpan` component; they now parse both. A filter `x.C == 'z'` on a `char` property sent the number `122` (the C# compiler widens `char` to `int` in an expression tree) and never matched a stored string; it now compares `S = "z"`, also for `!=`, `<`, `<=`, `>`, `>=`, `char?` and nested properties. A computed key with `[Computed]` and a `Format` and a `TimeSpan` component wrote the `"c"` text from the mapper while `Keys.Sk` produced ticks; both write ticks. A `TimeSpan` argument in the format-string API (`.Where("ts > {0}", span)`) and in PartiQL was sent as the `"c"` string; it is now sent as the tick count, so a call that filtered a hand-written `"c"` attribute with a raw `TimeSpan` argument must pass the text itself (`span.ToString("c")`) or a `{0:c}` specifier. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **Encrypted Non-String Values Assigned in `Update(...).Set(...)` Are Encrypted** ([#285](https://github.com/oproto/fluent-dynamodb/issues/285), [#297](https://github.com/oproto/fluent-dynamodb/pull/297)) — A value assigned to an `[Encrypted]` property of type `int`, `long`, `decimal`, `double`, `bool`, `TimeSpan` (and their nullable forms, also `short`, `byte`, `float` and the other numeric types) in a lambda `Update(...).Set(...)` was sent to DynamoDB as plaintext `N` or `BOOL`, replacing the ciphertext (`B`) a Put writes and breaking the next read. The update request builder encrypts only string values, and the update translator produced a typed attribute for these types. The translator now converts the value of an `[Encrypted]` property to the text the generated mapper encrypts on Put (`value.ToString()`, the invariant tick count for a `TimeSpan`), and the builder encrypts it and sends `B`. Strings, `char`, `Guid`, enums and the date and time types were already encrypted (date and time values keep their ISO 8601 text, which the generated read mapper parses in any culture). Updates of properties that are not `[Encrypted]` keep their request shape. The text of a number or a boolean is culture-sensitive on both sides, as on Put (the read side calls `T.Parse` without a culture), so the culture at write and read time must match; this is unchanged. Arithmetic on an `[Encrypted]` number (`x.Count + 1`) cannot work with ciphertext and still fails on the server. Items that an older version updated this way hold a plaintext `N` or `BOOL`; how to find and rewrite them: [Data Migration](docs/reference/DataMigration.md#3-encrypted-numbers-and-booleans-written-by-an-update).
- **`Update(...).Set(...)` of an `[Encrypted]` Property With a `Format` Writes the Text of a `Put`** ([#425](https://github.com/oproto/fluent-dynamodb/issues/425)) — A lambda update of an `[Encrypted]` property that declares a `Format` (a `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, number, enum or `Guid`, for example `[Encrypted] [DynamoDbAttribute("test_date", Format = "yyyy-MM-dd")]`) encrypted the text of the `Format` (`2025-03-04`, `20250304`, `14:30`, `1,234,567`), where a `Put` encrypts the invariant text. The write is the same in 1.1.1 and in every earlier 1.2 build; only the reader changed. 1.1.1 read the date and time texts, and this release reads only the invariant text, so a read of such an item throws a `DynamoDbMappingException` (a `FormatException` inside) for the date and time formats, `N0`, `X` and `N2`, also for an item that the 1.2 update itself wrote (11 of the 17 formats that the tests cover). `D5`, the number of an enum (`D`) and a `Guid` written with `N` read the intended value, and `F2`, `E3` and `F1` read the rounded number that the update stored without an error. The update now encrypts the same text as a `Put` for `Set` and `IfNotExists` (the operations that can store a value in an encrypted attribute), also when the property is the source of a computed field, so a `Put` and an update store the same plaintext, and a `Format` that rounds (`F2`, `E3`) no longer rounds the stored number. Items that an older update wrote keep the text of the `Format`, and a failed read does not find all of them: write every such item again with a `Put` or an update, see [Data Migration](docs/reference/DataMigration.md#encrypted-values-with-a-format-that-an-update-wrote). A property that is not encrypted keeps the text of its `Format`, as before.
- **Lambda Key Conditions and Filters Work on Projection Types and KeysOnly Records** ([#259](https://github.com/oproto/fluent-dynamodb/issues/259), [#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — `Query<Summary>(x => x.Status == "a")`, the non-generic `Query(lambda)` of a typed `[UseProjection]` index, `.Where(lambda)` and `.WithFilter(lambda)` on a `[DynamoDbProjection]` type and on the generated KeysOnly record threw `UnsupportedExpressionException` ("marked as non-queryable"), because the generated `GetEntityMetadata()` of a projection listed no supported operations, key flags or indexes. The metadata now comes from the same emitters as the entity's, restricted to the mapped properties: key flags, `SupportedOperations`, `KeyFormat`, `Format`, `DateTimeKind`, `IsEncrypted`, `IsSensitive`, and every index of the source entity (the owning index for a KeysOnly record). A lambda on a projection builds the same expression, names and values as the same lambda on the entity. `GetPartitionKey` of a projection now delegates to the source entity, which gives the right value for computed partition keys. Key values in lambdas are still built with the source entity's `Keys` class. A lambda that compares an `[Encrypted]` projection property with a value (or uses it in any other way except an existence check or a comparison with `null`) compiles and throws `UnsupportedExpressionException` when it is built, as it does on the entity (see the [#251](https://github.com/oproto/fluent-dynamodb/issues/251) entry under Changed). `ProjectionMetadata`, `MetadataInheritanceStrategy` and `ProjectionModel.InheritedMetadata` are removed from the source generator (internal types).
- **Projections With `[Encrypted]` Properties Return Plaintext** ([#267](https://github.com/oproto/fluent-dynamodb/issues/267)) — An encrypted property of a projection did not work: the generated mapper failed to compile or, for the stage 2 sync mapper, threw `NotSupportedException`. `ToListAsync<T>`, `ToListAsync<TEntity, TResult>` and `ToDiscriminatedListAsync` now decrypt it with `FluentDynamoDbOptions.FieldEncryptor`, with the ambient `DynamoDbOperationContext.EncryptionContextId` as the context id. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **Projections With `[BlobStorage]` and `[JsonBlob]` Properties Load Their Blobs** ([#268](https://github.com/oproto/fluent-dynamodb/issues/268)) — A blob property of a projection is loaded from the blob provider of the options (eagerly unless the source property has `LazyLoad = true`), and a `[BlobStorage][JsonBlob]` property is deserialized with the JSON serializer of the options. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **Projections Read Every Property Type Like Entities** ([#246](https://github.com/oproto/fluent-dynamodb/issues/246), [#269](https://github.com/oproto/fluent-dynamodb/issues/269)) — The `FromDynamoDb` mapper of a `[DynamoDbProjection]` class is now emitted by the same `PropertyMappingEmitter` code that maps entities, so `bool`, enums, `DateOnly`, `TimeOnly`, `Guid`, `DateTimeOffset`, collections, maps, nested `[DynamoDbMap]` types, TTL and geospatial properties compile and read exactly as the entity does. `DateTime` is no longer shifted to local time: it follows `DateTimeKind` and `Format` like the entity. `FluentDynamoDbOptions` reach the mapper. Part of [#264](https://github.com/oproto/fluent-dynamodb/issues/264).
- **Single-Entity Tables Get a Typed Index Again** ([#238](https://github.com/oproto/fluent-dynamodb/issues/238)) — The documented "Automatic Entity Projections for Single-Entity Tables" never took effect in the source generator that production runs: for a table with one entity and a plain `[GsiPartitionKey]`, `[GsiSortKey]` or `[LsiSortKey]` index, `TableGenerator` emitted a plain `DynamoDbIndex`, so `table.StatusIndex.Query(x => x.Status == "pending")` failed with CS0411. The generated table class now exposes a nested typed index class (`public StatusIndexIndex StatusIndex`, a `DynamoDbIndex` subclass) whose non-generic `Query()`, `Query(keyCondition)` and `Query(keyCondition, filterCondition)` return the entity. The typed class passes no projection expression, so queries return whole items (or whatever the index projects) instead of only the key attributes. Multi-entity tables and `ProjectionType.KeysOnly` indexes are unchanged. The property type is the generated class, not a literal `DynamoDbIndex<TEntity>` as the "Automatic Index Projections" entry of an earlier release states. `GlobalSecondaryIndexes.md` and `AttributeReference.md` now describe the generated class.
- **`DynamicFields.ChangesOnly()` Cannot Be Used Inside a `Set` Lambda** ([#235](https://github.com/oproto/fluent-dynamodb/issues/235)) — `DynamicFieldCollection.ChangesOnly(bool resetTracking = true)` is now two overloads, `ChangesOnly()` (resets tracking, same as `ChangesOnly(true)`) and `ChangesOnly(bool resetTracking)`. The optional argument made `Set(x => new XUpdateModel { DynamicFields = fields.ChangesOnly() })`, the pattern the documentation and generated XML comments show, fail with CS0854. Existing compiled callers bind to `ChangesOnly(bool)` and keep working, and source calls such as `ChangesOnly(true)` or `ChangesOnly(resetTracking: false)` outside an expression tree still compile. Inside a `Set` lambda, pass the argument by position (`ChangesOnly(false)`), because named arguments are not allowed in expression trees (CS0853). The `DynamicFields` examples that failed for this reason now compile, and 12 entries left the docs-validation snippet allowlist.
- **`IfExists()`, `IfNotExists()` and `WithKeyCondition()` Lose the Lambda `Set` on Entity-Specific Update Builders** ([#236](https://github.com/oproto/fluent-dynamodb/issues/236)) — The generated `{Entity}UpdateBuilder` now declares `IfExists()`, `IfNotExists()` and `WithKeyCondition(KeyCondition)` and returns itself from each. Previously these methods returned the base `UpdateItemRequestBuilder<T>`, so `table.Users.Update("1").IfExists().Set(x => new UserUpdateModel { ... })` failed with CS1660 and only worked when `IfExists()` came after `Set(...)`. The README Basic Operations and Builder API examples and the `BasicOperations.md` key condition example now compile.
- **Generated Projection and KeysOnly Record Code Needed Global Usings** ([#245](https://github.com/oproto/fluent-dynamodb/issues/245)) — Code generated for `[DynamoDbProjection]` classes and for `ProjectionType.KeysOnly` index records did not compile in a project without `global using` directives for `Oproto.FluentDynamoDb`, `Oproto.FluentDynamoDb.Mapping` and `Oproto.FluentDynamoDb.Attributes` (CS0246, CS0535, CS0103). The generators for projections, projection discriminator validation and the KeysOnly record now emit `global::Oproto.FluentDynamoDb...` fully qualified names for every library type (`FluentDynamoDbOptions`, `IReadOnlyEntity`, `IProjectionModel<T>`, `IDiscriminatedProjection<T>`, `EntityMetadata`, `PropertyMetadata`, `IndexMetadata`, `RelationshipMetadata`, `DynamoDbMappingException`, `DiscriminatorMismatchException`, `DynamoDbAttribute`). This also removes CS0104 in projects that import both `Oproto.FluentDynamoDb.Mapping` and `Oproto.FluentDynamoDb.Streams.Exceptions` globally, because both declare a `DiscriminatorMismatchException`. The generated code behaves as before.
- **Duplicate Typed Overload Parameters When PK and SK Share a Source Property** ([#249](https://github.com/oproto/fluent-dynamodb/issues/249)) — When a computed partition key and a computed sort key are built from the same source property (the "daily partition" pattern, for example `[Computed(nameof(Timestamp), Format = "EVENT#{0:yyyy-MM-dd}")]` on the partition key and `[Computed(nameof(Timestamp), Format = "{0:HH:mm:ss.fff}")]` on the sort key), the generated table class no longer fails to compile with CS0100 and CS0229. `OverloadParameterResolver.GetTypedOverloadParameters` now emits one parameter per distinct source property, in first-seen order, so `Get(DateTime timestamp)`, `Delete(...)`, `GetAsync(...)` and `DeleteAsync(...)` take one `timestamp` that feeds both `Keys.Pk(...)` and `Keys.Sk(...)`. Entities whose keys use different source properties generate the same code as before.
- **Generated Typed Index Class Compiles When an Index Uses `[UseProjection]`** ([#234](https://github.com/oproto/fluent-dynamodb/issues/234)) — The typed index class that `TableGenerator` emits for an index with `[UseProjection]` declared its generic `Query<T>` methods with `where T : class`, which is weaker than the `where TEntity : class, IReadOnlyEntity` constraint on `DynamoDbIndex.Query<TEntity>`. The generated `OrdersTable.g.cs` failed with CS0311 and the project did not build. The generated methods now declare `where T : class, IReadOnlyEntity`. The documentation examples in `docs/diagnostics/FDDB/FDDB072.md`, `docs/diagnostics/PROJ/PROJ005.md` and `docs/diagnostics/PROJ/PROJ006.md` that were blocked by this error now compile, and the validation allowlist shrank by four entries.
- **Generated KeysOnly Projection Record Can Be Queried** ([#250](https://github.com/oproto/fluent-dynamodb/issues/250)) — The record that the source generator emits for an index with `ProjectionType = ProjectionType.KeysOnly` (for example `OrdersTable.StatusIndexKeysProjection`) implemented only `IReadOnlyEntity`, so `table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>(...).ToListAsync()` failed to compile with CS0311. The record now also implements `IProjectionModel<TSelf>`, like a hand-written `[DynamoDbProjection]` class, so the projection overloads of `ToListAsync()` apply and the request carries the record's `ProjectionExpression` (the index keys and the base table keys). The record deliberately does not implement `IDiscriminatedProjection<TSelf>`, because a keys-only index does not project the entity discriminator attribute. Lambda key conditions (`Query<T>(x => ...)`) compile for the record but still throw `UnsupportedExpressionException` at runtime, as they do for any generated projection type; use a format string or `Where("...", values)`. The "Usage Pattern" example in `docs/advanced-topics/GlobalSecondaryIndexes.md` now compiles.

- **Documentation Examples Compile Against the Current API** — The code examples in `README.md`, `docs/README.md` and the getting-started, core-feature, reference and guide pages (docs-validation batches 1-12) now compile against the current library and source generator and are checked by `tools/docs-validate`. They no longer use removed APIs such as `[GlobalSecondaryIndex]`, `[Queryable]`, `Keys.BuildPk`, `UserMapper` or `table.Query.Where<T>()`, and prose that contradicted the library was corrected. All 76 failing internal links are fixed and the links allowlist is empty. See `docs/DOCUMENTATION_CHANGELOG.md` for the concept-level changes.
- **Remaining Advanced, Core-Feature and Reference Doc Examples Compile Again (batches 13-18)** — The code examples in the multi-entity, discriminator, composite entity, GSI, expression formatting, manual patterns, advanced types, performance, configuration, computed key overload, developer guide, code examples, source generator guide and attribute reference pages now use the current generated API and are compile-checked by `tools/docs-validate`. Prose that contradicted the library was corrected, such as `ToListAsync()` returning only the matching entity and numeric format specifiers producing numbers. See `docs/DOCUMENTATION_CHANGELOG.md` for the concept-level changes.
- **`DateOnly` and `TimeOnly` Extraction from Computed Keys Fails at Runtime** — The source generator's `GetExtractedPropertyConversionExpression` method in `MapperGenerator` now correctly emits `DateOnly.Parse(...)` and `TimeOnly.Parse(...)` for `[Extracted]` properties of those types. Previously, `DateOnly` and `TimeOnly` were missing from the type switch in the extraction path, causing them to fall through to the default `Enum.Parse<DateOnly>(...)` / `Enum.Parse<TimeOnly>(...)` branch. This produced generated code that compiled successfully but threw `System.ArgumentException` at runtime when `FromDynamoDb` attempted to deserialize a computed key containing a formatted date or time segment. The primary `GetDynamoDbConversionExpression` (for `[DynamoDbAttribute]` properties) already handled these types correctly — only the `[Extracted]` property path was affected.

- **Named Placeholders Cannot Reference `[Extracted]`-Only Properties** — The source generator's `CollectEntityPropertyNames` method in `EntityAnalyzer` now includes properties decorated with `[Extracted]` (without `[DynamoDbAttribute]`) when building the set of available property names for named-placeholder resolution. Previously, only properties with `[DynamoDbAttribute]` were collected, causing `{PropertyName}` references in `[Computed]` format strings to emit FDDB092 ("unresolved named placeholder") when the target property had only `[Extracted]` and no `[DynamoDbAttribute]`. This affected entities where extracted properties intentionally omit `[DynamoDbAttribute]` because their values are derived from the computed key rather than stored as separate DynamoDB attributes.

- **Trailing Bare-Separator `MatchesEntity` Rejection** — The source generator's `GenerateComplexPatternCheck` and `GenerateComplexExclusionCheck` methods now correctly handle discriminator patterns that end with a trailing literal after the last wildcard (e.g., `"EMPLOYEE#*#"` derived from `[Computed("EmployeeId", Format = "EMPLOYEE#{0}#")]`). Previously, all bare-separator segments unconditionally emitted a `< discriminatorValue.S.Length - 1` constraint (return/exclusion modes) or `>= discriminatorValue.S.Length - 1` constraint (negated mode), which incorrectly rejected values where the separator character was the terminal character — for example, `"EMPLOYEE#abc123#"` (length 16, IndexOf returns 15, `15 < 15` → false). The fix detects trailing bare-separator segments (last non-empty segment when the pattern doesn't end with `*`) and omits the length constraint for those, while preserving it for non-trailing bare-separator segments that still need to enforce one-plus wildcard semantics for subsequent wildcards.

- **`[Extracted]` Properties Not Populated on Multi-Item Entities** — The source generator's `GenerateMultiItemFromDynamoDb` (sync) and `GenerateMultiItemFromDynamoDbAsync` (async) methods now call `GenerateExtractedKeyLogic` after primary entity identification, matching the behavior of the single-item paths. Previously, when an entity had any `[RelatedEntity]` property, the `IsMultiItemEntity` flag routed deserialization through the multi-item code paths which were missing the extraction step entirely. This caused `[Extracted]` properties (e.g., a `DateTime` extracted from a `[Computed]` sort key) to silently retain their default values with no error or warning.

- **AOT-Unsafe `Regex.IsMatch` in Generated Code for `[RelatedEntity]` Wildcard Patterns** — The source generator's five emission sites that produced `System.Text.RegularExpressions.Regex.IsMatch` calls in generated code for `[RelatedEntity]` wildcard pattern matching (e.g., `"INVOICE#*#LINE#*"`) now emit AOT-safe `string.Split` + segment comparison instead. Previously, the generated code contained `Regex.IsMatch(sortKey, @"^INVOICE\#[^#]*\#LINE\#[^#]*$")` which relies on the interpreted regex engine — a runtime code path that may be trimmed in Native AOT deployments. The fix replaces all five sites (async primary entity identification, async collection mapping, async single entity mapping, sync primary entity identification, and sync sort key pattern matching) with plain string operations: `sortKey.Split('#')` followed by segment count and literal segment equality checks. The `ConvertWildcardPatternToRegex` method is retained (marked `[Obsolete]`) for test backward compatibility. A new `MatchesWildcardPattern` internal method provides a testable runtime equivalent, confirmed equivalent to the regex approach via 1,300+ property-based test iterations. **Known limitation**: Wildcard patterns where `*` is directly adjacent to a literal without a delimiter between them (e.g., `"PREFIX#*SUFFIX"`) are not supported by either the old regex or new split approach's delimiter inference. Standard delimiter-separated patterns (`"LITERAL#*#LITERAL#*"`) work correctly with all delimiter types (`#`, `_`, `:`, `|`).

- **Unfiltered `Scan()` Rejected by DynamoDB Because of Empty `ExpressionAttributeValues`** — `ScanRequestBuilder<TEntity>.ToScanRequest()` no longer emits an empty `Dictionary<string, AttributeValue>` for `ExpressionAttributeValues`. AWSSDK.DynamoDBv2 4.x marshalled an empty dictionary as `"ExpressionAttributeValues":{}`, which DynamoDB rejects, so `Scan().ToListAsync()`, `ToDynamoDbResponseAsync()`, `ToCompositeEntityListAsync()`, and the FluentResults `ToListAsyncResult()` failed for scans without a filter. When the builder has no values, the property is now `null` and omitted from the request, matching the Query, Put, Update, and Delete builders. An empty `ExpressionAttributeValues` supplied by the caller on a pre-built `ScanRequest` (through `WithRequest` or raw SDK access) is also normalized to `null`, which updates that `ScanRequest` instance. Values added through the builder and a non-empty `ExpressionAttributeValues` on a pre-built `ScanRequest` are unchanged. Fixes #229.

- **Reserved Words and Hyphenated Names in Generated Projections** ([#265](https://github.com/oproto/fluent-dynamodb/issues/265), [#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — A projection query used to send a projection expression that named the attributes directly, so DynamoDB rejected a reserved word (`status`, `name`, `type`) with `ValidationException`, and a hyphenated or dotted name failed as well. The generated projection and the KeysOnly record now expose the plain attribute names (`ProjectedAttributeNames`), and `QueryRequestBuilder` aliases every one of them (`#proj0`, `#proj1`, ...) when it builds the request, so no reserved-word list is needed. A manual `WithProjection(string)` and the projection of a raw SDK request are sent verbatim and win over the generated names, and no unused `ExpressionAttributeNames` are sent.
- **`[UseProjection]` Index Returns the Projection's Attributes** ([#258](https://github.com/oproto/fluent-dynamodb/issues/258), [#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — `Index.Query<Summary>()` on an index with `[UseProjection(typeof(Summary))]` sent only the index and table key attributes (for example `status, pk, sk`), so every non-key property of the projection came back as its default. The typed index class no longer passes a projection, and the result type decides what is requested: `Query<Summary>()` requests the attributes of `Summary`, and `Query<Order>()` returns whole items. The same change makes a multi-entity typed index class return whole index items, so `MatchesEntity` works for entities that discriminate on a non-key attribute.
- **Batch Get, Transaction Get, PartiQL and the Operation Context Read `[Encrypted]` and `[BlobStorage]` Entities** ([#270](https://github.com/oproto/fluent-dynamodb/issues/270)) — `ExecuteAndMapAsync` on `DynamoDbBatch.Get`, `DynamoDbTransactions.Get` and `DynamoDbBatch.PartiQL`, and `ExecutePartiQL<T>().ToListAsync()`, threw `DynamoDbMappingException` with an inner `NotSupportedException` ("... has encrypted properties and requires async methods") for such an entity, before any decrypt. They now read it with the entity's async hydrator, with no change in user code, and `ToCompoundEntityAsync()` results and the operation context read it through the new async twins (see Added). The four tests of #276 for these terminals are enabled. This removes the limit that the #276 entry above names. The async twins check the cancellation token before mapping, so `ExecuteAndMapAsync` and `ExecutePartiQL<T>().ToListAsync()` throw `OperationCanceledException` when the token is cancelled after the response arrived, also for an entity without encrypted or blob properties.
- **`Process<T>()` Reads an Entity With `[Encrypted]` Properties** ([#338](https://github.com/oproto/fluent-dynamodb/issues/338)) — The stream pipeline (`TypedStreamProcessor<T>`, `TypeHandlerRegistration<T>`, `DiscriminatorStreamProcessorBuilder`) found only the synchronous `FromStreamImage` and `FromDynamoDbStream` by reflection and had no `IFieldEncryptor`, so an entity with `[Encrypted]` properties always failed with a `StreamDeserializationException` (inner `NotSupportedException`). The pipeline now prefers `FromStreamImageAsync`, then `FromDynamoDbStreamAsync`, and passes the encryptor of `WithFieldEncryptor`. An entity without encrypted properties is read as before.
- **`[Encrypted] byte[]` Works in Update Expressions and in the Stream Mapper** ([#365](https://github.com/oproto/fluent-dynamodb/issues/365)) — `Update(...).Set(x => new M { Secret = bytes })` on an `[Encrypted] byte[]` property threw `UnsupportedExpressionException`, because the request builder encrypted only `S` values. It now encrypts the raw bytes (an empty array too, as `Put` does) and sends the ciphertext as a `B` attribute, the value a `Put` stores. `null` still sets the attribute to `NULL` without calling the encryptor. This holds for `UpdateAsync()` and for an update in `DynamoDbTransactions.Write`. The stream mapper of `[GenerateStreamConversion]` reported an `[Encrypted] byte[]` with `DYNDB131` and did not read it. `FromDynamoDbStreamAsync`, `FromStreamImageAsync` and `Process<T>().WithFieldEncryptor(...)` now decrypt it to the original bytes.
### Changed
- **BREAKING: A Lambda Condition, Filter or Update Value on a `[TimeToLive]` Property Is the Unix Seconds in an `N`, Like a Put Writes It** ([#391](https://github.com/oproto/fluent-dynamodb/issues/391)) — The generated mapper writes a `[TimeToLive]` `DateTime`, `DateTime?`, `DateTimeOffset` or `DateTimeOffset?` property as the Unix epoch seconds of the UTC instant (`ToUniversalTime()` for a `DateTime`, then whole seconds) in an `N` attribute. The lambda translators had no TTL branch and wrote `value.ToString("o")` in an `S`. A condition such as `Where(x => x.ExpiresAt < DateTime.UtcNow)`, `WithFilter(x => x.ExpiresAt > cutoff)` or a `Put` or `Update` condition therefore compared text with a number and never matched, and `Set(x => new SessionUpdateModel { ExpiresAt = value })` and `x.ExpiresAt.IfNotExists(value)` replaced the number with text that DynamoDB's TTL sweeper ignores, so the item no longer expired. Now the value (a `DateTime`, `DateTimeOffset` or the nullable form, as a bound of `Between` too) is converted the way the mapper converts it, in `Where` and `WithFilter` and in the conditions of `Put`, `Update`, `Delete` and transactions, and in `Set` and `IfNotExists`; a `Format` or `DateTimeKind` that the property also declares is ignored, as the mapper ignores it. The conversion has no range check: a Put rejects a value before 1970 and a `DateTime` after 2038, a condition or update value does not. The TTL attribute is read from the entity metadata (`EntityMetadata.TtlAttributeName`, which the generator emits for entities and projections), so a builder typed on a projection is covered; a property of a nested map with the same attribute name is not. **Who is affected:** (1) code that relied on a TTL condition never matching (a filter that used to return no item now returns the expired or unexpired items it describes); (2) data: an item whose TTL attribute was written by a 1.1.1 `Update().Set()` or `IfNotExists()` holds ISO text in an `S` attribute and never expires. **What to do:** find the items with a scan that filters on `attribute_type(#ttl, :string)`, and rewrite each attribute to the Unix seconds (a dry-run job is in [Data Migration](docs/reference/DataMigration.md#7-a-timetolive-attribute-that-an-update-wrote-as-text), group 7). Repairing an item whose time has passed lets DynamoDB delete it. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **A Formatted Property Compared With a Nullable Value of Its Own Type Gets Its `Format` in a Lambda Condition** ([#394](https://github.com/oproto/fluent-dynamodb/issues/394)) — C# lifts the property operand of `x.Prop == nullableValue` to `Convert(x.Prop, T?)`. The translator looked through that conversion for a `DateTime` property only ([#378](https://github.com/oproto/fluent-dynamodb/issues/378)), so for every other type the property metadata was not found and the value was sent without the `Format` of the property. It now looks through every lifting conversion (`T` to `T?`), and, for an enum, the conversion to the nullable underlying type that the compiler adds when the property is an `E` or `E?` and the other operand is an `E?` value. A number with `Format = "D5"` compared with an `int?` is sent as `00007` (a Put stores `00007`), and the same holds for a `decimal` (`F2`), `DateTimeOffset`, `DateOnly`, `TimeOnly` and an enum with `Format = "D"` compared with an `E?` (the number text `1`). **A nullable enum property (`E?`) with a `Format` is formatted against an `E?` value, an `E` local and an `E` constant**, for `==` and `!=`: it used to send the member name (`Shipped`) against the stored number text `1`, so `==` matched nothing and `!=` matched every item; `x.State == Status.Shipped` and `x.State != localStatus` on such a property now match what a Put wrote. The widening conversions (`int` to `long`, `char` to `int`) and the promotion of `byte`, `sbyte`, `short` and `ushort` to `int` are not lifting conversions and keep the old translation, as does a non-nullable enum property (`E`) compared with a non-nullable `E` local or constant. That comparison did not apply the `Format` before and still does not: an enum constant is sent as an `N` and a local as the member name, so with `Format = "D"` (stored as the text `1`) it matches nothing, on 1.1.1 and now (follow-up issue draft `enum-comparison-constant-and-format`). **Who is affected:** code that compared a formatted property with a nullable value, or an `E?` property that has a `Format` with any enum value. Such a comparison used to send the unformatted value (`N` `7` against the stored text `00007`) and matched nothing, or, for a `!=`, matched every item; it now matches what a Put wrote. Nothing to change in the stored data. A comparison of a non-enum property with a value that is not nullable was formatted before and is unchanged.
- **BREAKING (security): Assigning a Value to an `[Encrypted]` Member of a Nested Map in an Update Is `UnsupportedExpressionException`, Not Clear Text in the Item** ([#392](https://github.com/oproto/fluent-dynamodb/issues/392)) — `Set(x => new ProductUpdateModel { Meta = new MetaUpdateModel { SecretNote = "x" } })` with `[Encrypted]` on `SecretNote` of the `[DynamoDbEntity]` type of `Meta` (also a member of a nested map in a nested map) sent the value without encryption, because the request builder encrypts only the parameters that the metadata of a top-level property marks. The raw item held `meta.secret_note = { "S": "x" }` on DynamoDB Local (a top-level `[Encrypted]` property in the same update holds a `B`). A `Put` of such an entity never worked (the generated mapper of a nested type with an `[Encrypted]` member has only the async form, and the parent entity calls the sync form: `DynamoDbMappingException`, nothing stored), and neither does a read of the entity, so the update rule now matches the Put: the assignment throws `UnsupportedExpressionException` that names the path (`Meta.SecretNote`). The message, `Data`, the inner exception and the log hold no part of the value, the exception carries no expression (a literal would be in it), the encryptor is not called and nothing is written. Unchanged: `= null` (DynamoDB `NULL`), `Remove()`, `NoUpdate()`, the members without `[Encrypted]`, format strings and `WithValue()` (never checked), and an update of an `[Encrypted]` property of the entity. **Who is affected:** code that assigns such a member in an update lambda. It now throws on the first run, so no new clear text is written. Items that 1.1.1 already wrote hold the clear text and can not be read through the entity. **What to do:** declare the sensitive value as a top-level `[Encrypted]` property of the entity (or one encrypted string such as serialized JSON), and stop declaring it on the nested type. **Stored data:** find the items by scanning for the nested attribute with the DynamoDB type `S` (`attribute_type(#map.#member, :string)`), read each one (raw read, mapped to the new entity shape), set the new property from the nested clear text and write the entity with `Put`, conditional on the nested clear text being unchanged. `Put` encrypts through the normal mapper path and, because the nested type no longer maps the member, drops the clear text. `Put` replaces the whole item, so map every attribute of the item first. Rotate the secret if backups or streams hold the clear text. The job is in [Data Migration](docs/reference/DataMigration.md#5-an-encrypted-member-of-a-nested-map-that-an-update-assigned) (run against DynamoDB Local). **Lists of nested entities:** an update had no conversion for a nested entity (`[DynamoDbEntity]`) as a list element and stored `value.ToString()` of each element (assignment, `Append`, `Prepend`, `AppendRange`, `PrependRange`, `ListAppend`, `ListPrepend`, `SetAt`, also in a nested map, in a transaction and as a value of a `Dictionary<string, object>`). For a type with the default `ToString()` that is the type name (an `S` that the entity mapper cannot read); a type whose `ToString()` returns an `[Encrypted]` member (a valid override) stored and logged that member in clear text. Now every such value, whatever the element type, throws `UnsupportedExpressionException` that names the element type (never a value) before it is converted, captured or logged. The rule is wider than the encrypted case on purpose: an update cannot tell which element types hold an `[Encrypted]` member, and the old result for every element type was an item that the entity could not read. **Also affected:** code that appended or assigned elements of a nested type without an `[Encrypted]` member in an update. It stored type names, so the item cannot be read back; the rewrite is the same (read the source of truth, write the item with `Put`). See [Encryption Guide](docs/core-features/encryption-guide.md#updates-through-a-nested-map).
- **A Number That `DynamicTable`, a `BlobData<T>` Upload and a Negative Index Message Write Uses the Invariant Culture** ([#395](https://github.com/oproto/fluent-dynamodb/issues/395)) — Three places wrote a number with the current culture. **`DynamicTable`:** `GetAsync`, `DeleteAsync` and `Update` with a `long` key wrote `value.ToString()`. A negative key under a culture whose negative sign is not the hyphen-minus (sv-SE, fi-FI, fa-IR write U+2212) was sent as `N = "−5"`, which DynamoDB rejects, so the call threw; it works now. A non-negative key, and a process in en-US or de-DE, sent the same text as before. **`BlobData<T>` of a number:** without a configured JSON serializer, the upload of a value that is not `byte[]` or a `Stream` writes `value.ToString()` as UTF-8 text, and for a `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `nint`, `nuint`, `Int128`, `UInt128`, `float`, `double`, `decimal`, `Half`, `BigInteger` or `Complex` that text depended on the current culture. It is the invariant text now (`1234.5`, `-5`, `1E-20`, `Infinity`, `-Infinity`, `NaN`) in every culture. **What changes, by type:** an unsigned integer never changes. A signed integer changes when it is negative and the culture's negative sign is not the hyphen-minus (U+2212 in sv-SE, fi-FI, nb-NO and 19 more cultures, a direction mark with the hyphen-minus in 46 right-to-left script cultures such as the Arabic ones and he-IL, 70 in all). A `decimal` changes under a culture with a decimal comma (303 cultures, `1234,5`) or U+066B (35 Arabic cultures), and when negative as above. A `float`, `double` or `Half` changes the same way and also in the sign of a negative exponent (`1E−20` in sv-SE and fa-IR). **Special values change even in en-US and en-GB:** positive infinity was written as `∞` and negative infinity as `-∞` (`−∞` in sv-SE and fa-IR) in nearly every culture, and now as `Infinity` and `-Infinity`; NaN was localized in 79 cultures (ru-RU `не число`, fa-IR `ناعدد`, ar-SA `ليس رقمًا`, fi-FI `epäluku`) and is `NaN` now. A `Complex` changes in both parts (`<1,5; 2,25>` in de-DE, `<∞; NaN>` in en-US). A finite `float`, `double`, `Half`, `decimal` or `Complex`, and a non-negative integer, written by a process in en-US, en-GB or the invariant culture is the same as before. A `BlobData<T>` of another type (a `DateTime`, an enum) is unchanged. **Who is affected:** a process that used one of these types without a JSON serializer and wrote infinity in nearly any culture, or one of the other differing values in a culture listed above. **What to do:** nothing for `DynamicTable`, which stored nothing before. For a blob object that such a process already wrote, see [Data Migration](docs/reference/DataMigration.md#6-blob-content-of-a-number-written-without-a-json-serializer): detect text that is not in the invariant form (a comma or U+066B, a minus sign other than the hyphen-minus, `∞`, a localized NaN) and rewrite it with the type of the property. The guide also says what a JSON serializer can read afterwards: finite numbers, and `Infinity` and `NaN` only with Newtonsoft.Json, and a `Complex` in neither form. **Messages:** the text that the library writes in the message of a negative list index in a filter or update expression (`List index must be non-negative. Got: ...`) and in the message of a negative `{-1}` format string index writes the number with the invariant culture (`-1`; sv-SE wrote U+2212). Code that matches the message text of a process in such a culture sees the hyphen-minus now. **The exception of a negative list index no longer carries an actual value:** the `ArgumentOutOfRangeException` that the filter and the update translator throw for it had `ActualValue` set to the index, and the BCL appends `Actual value was -1.` as a second line of `Message` for it, formatted with the current culture. `ActualValue` is `null` now and `Message` is `List index must be non-negative. Got: -1 (Parameter 'index')` in every culture, without the second line. Code that reads `ActualValue`, or matches the `Actual value was` line, must read the `Got:` text or the parameter name `index`. No stored attribute changes, so nothing in DynamoDB needs a rewrite. **Not a library defect:** the other failures that issue #395 lists under de-DE were defects of the tests. On current `develop`, the generated mapper writes and reads `decimal`, `double` and `float` list elements and the coordinates of a `GeoLocation` with the invariant culture (the list elements since the earlier [#332](https://github.com/oproto/fluent-dynamodb/pull/332) change in this release), and the tests built or parsed the text with the current culture. Version 1.1.1 wrote and read the list elements with the current culture; the coordinates, the geohash, the S2 token and the H3 index were invariant in 1.1.1 too. See [Data Migration](docs/reference/DataMigration.md).
- **`GeoLocation.ToString()` and `GeoBoundingBox.ToString()` Write the Coordinates With the Invariant Culture** ([#395](https://github.com/oproto/fluent-dynamodb/issues/395)) — The text is `latitude,longitude` as the XML comment says (`37.7749,-122.4194`, a box is `SW: 37.7,-122.5, NE: 37.9,-122.3`). Under a decimal-comma culture such as de-DE or fr-FR it was `37,7749,-122,4194`, which cannot be split at the comma. A process in en-US or en-GB sees no change. Code that read or compared the old culture text of such a process (a log search, a cache key built from `ToString()`) sees the invariant text now. The library never stores or parses this text, so no stored data changes. The existing `ToString` tests of both types asserted the invariant text and failed under de-DE before.
- **BREAKING: A Lambda Condition, Filter, Key Condition or Update Value Applies the Declared `DateTimeKind` Like a Put Does** ([#378](https://github.com/oproto/fluent-dynamodb/issues/378)) — `[DynamoDbAttribute(DateTimeKind = ...)]` converted the value on a `Put` (`Utc` uses `ToUniversalTime()`, `Local` uses `ToLocalTime()`, a declared `Unspecified` converts nothing) and then applied the `Format`. The lambda translators applied the `Format` only and wrote `value.ToString("o")` of the value as it was, so for a value whose `Kind` is not the declared kind the condition and the item disagreed: a filter `x.Ts == local` on a property declared `Utc` compared `...09:30:00.1230000-06:00` with the stored `...15:30:00.1230000Z` and matched nothing, and an update wrote `-06:00` text into a column that a `Put` writes with `Z`, so one column held two zone forms that do not sort by instant. Now `Where` and `WithFilter` on every builder (also on a `Put`, `Update`, `Delete` and a `ConditionCheck`), key conditions on the table and on a GSI or LSI sort key (`==`, `<`, `>`, `<=`, `>=`, `!=`, `Between`), the value of an `Update` `Set` and of `IfNotExists`, and the column of a source property of a recomputed `[Computed]` key convert a `DateTime` or `DateTime?` to the declared kind first, then apply the `Format`, then write the text, the order of a `Put`. A property without a declared kind is not converted, as before, and a `Format` on it is applied to a value as before; the one exception is the source column described in (6). **Who is affected:** code that passes a value whose `Kind` differs from the declared kind of the property. (1) A query that matched nothing (a `Local` or `Unspecified` value against a property declared `Utc`) now matches. (2) An update with such a value now writes the text a `Put` writes (`...15:30:00.1230000Z`, not `...09:30:00.1230000-06:00`). (3) With a `Format` that has no zone (`yyyy-MM-dd`) and a declared `Utc`, the date is the UTC date: a `Local` value of 22:30 on 3 March in Chicago is `2025-03-04` in the filter and in the update, as it already was in a `Put`. (4) Under `TZ=UTC` a `Local` value used to give `+00:00` text where a `Put` writes `Z`; it now gives `Z`. (5) A declared `Utc` converts an `Unspecified` value as a local clock time (`ToUniversalTime()` assumes local), so the stored and the compared text depend on the machine zone, exactly as in a `Put`; pass a value of the declared kind. (6) The column of a `DateTime` source property of a recomputed non-key `[Computed]` attribute (an update that assigns the source properties of a `[Computed]` GSI key, and the property has its own `[DynamoDbAttribute]` column) is formatted like a `Put` formats it, also when the property has a `Format` and no declared kind: an update used to write the `O` text (`2025-03-04T09:30:00.0000000Z`) into that column and now writes the `Format` text (`2025-03-04`). The key text of the computed attribute is unchanged. This affects an entity whose `Format`-only `DateTime` is such a source property and that is updated through that path. (7) A `DateTime` property compared with a `DateTime?` value (`DateTime? since = ...; x.Ts >= since`, or `since <= x.Ts`) is converted like a `DateTime` value: the compiler wraps the property in a nullable `Convert` node, which the translator did not look through, so such a comparison sent the `O` text of the value as it was (`...-06:00`), without the declared kind and without the `Format`. It now sends the text a `Put` writes. This applies to a `DateTime` property only; a `Format` on a property of another type compared with a nullable value of that type is unchanged. A query or filter that passed a `DateTime?` and matched nothing, or matched only in the zone of the stored text, now matches the stored items; a filter that used the nullable value together with a `Format` (`yyyy-MM-dd`) now compares the formatted text where it compared the `O` text before. **What to do:** nothing for a value that already has the declared kind. A workaround that converts the value yourself (`ToUniversalTime()` before the lambda) keeps working, because converting twice changes nothing. **Stored data:** items that an earlier `Update` wrote with `O` text into the `Format` column of a source property (6) hold text that the mapper cannot parse with the `Format`, so a read of such an item throws `DynamoDbMappingException`; read those items as raw attributes and write the `Format` text back. Items that an earlier `Update` wrote with offset text into a column declared `Utc` (`...-06:00`) keep that text. The reader still returns the right instant, but a filter or key condition compares text, so those items match the new `Z` text only after they are rewritten: read the item and `Put` it again, or `Update` the column with a value of the declared kind. A query that matched such an item only because it used the same zone's `Local` value will no longer match it until the item is rewritten. **Not changed:** the elements of a `List<DateTime>` and the values of a `Dictionary<string, DateTime>` (neither a `Put` nor an update converts them), an `[Encrypted]` `DateTime` (the plaintext is the unconverted `O` text, in a `Put` and in an update), a `[TimeToLive]` property, values in a format string (`Where("ts = {0}", value)`), PartiQL parameters and `WithValue`, which have no property. See `docs/core-features/datetime-kind-guide.md`. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **BREAKING: A Lambda Condition, Filter, Key Condition or Update Value Applies the Declared `DateTimeKind` Like a Put Does** ([#378](https://github.com/oproto/fluent-dynamodb/issues/378)) — `[DynamoDbAttribute(DateTimeKind = ...)]` converted the value on a `Put` (`Utc` uses `ToUniversalTime()`, `Local` uses `ToLocalTime()`, a declared `Unspecified` converts nothing) and then applied the `Format`. The lambda translators applied the `Format` only and wrote `value.ToString("o")` of the value as it was, so for a value whose `Kind` is not the declared kind the condition and the item disagreed: a filter `x.Ts == local` on a property declared `Utc` compared `...09:30:00.1230000-06:00` with the stored `...15:30:00.1230000Z` and matched nothing, and an update wrote `-06:00` text into a column that a `Put` writes with `Z`, so one column held two zone forms that do not sort by instant. Now `Where` and `WithFilter` on every builder (also on a `Put`, `Update`, `Delete` and a `ConditionCheck`), key conditions on the table and on a GSI or LSI sort key (`==`, `<`, `>`, `<=`, `>=`, `!=`, `Between`), the value of an `Update` `Set` and of `IfNotExists`, and the column of a source property of a recomputed `[Computed]` key convert a `DateTime` or `DateTime?` to the declared kind first, then apply the `Format`, then write the text, the order of a `Put`. A property without a declared kind is not converted, as before, and a `Format` on it is applied to a value as before; the one exception is the source column described in (6). **Who is affected:** code that passes a value whose `Kind` differs from the declared kind of the property. (1) A query that matched nothing (a `Local` or `Unspecified` value against a property declared `Utc`) now matches. (2) An update with such a value now writes the text a `Put` writes (`...15:30:00.1230000Z`, not `...09:30:00.1230000-06:00`). (3) With a `Format` that has no zone (`yyyy-MM-dd`) and a declared `Utc`, the date is the UTC date: a `Local` value of 22:30 on 3 March in Chicago is `2025-03-04` in the filter and in the update, as it already was in a `Put`. (4) Under `TZ=UTC` a `Local` value used to give `+00:00` text where a `Put` writes `Z`; it now gives `Z`. (5) A declared `Utc` converts an `Unspecified` value as a local clock time (`ToUniversalTime()` assumes local), so the stored and the compared text depend on the machine zone, exactly as in a `Put`; pass a value of the declared kind. (6) The column of a `DateTime` source property of a recomputed non-key `[Computed]` attribute (an update that assigns the source properties of a `[Computed]` GSI key, and the property has its own `[DynamoDbAttribute]` column) is formatted like a `Put` formats it, also when the property has a `Format` and no declared kind: an update used to write the `O` text (`2025-03-04T09:30:00.0000000Z`) into that column and now writes the `Format` text (`2025-03-04`). The key text of the computed attribute is unchanged. This affects an entity whose `Format`-only `DateTime` is such a source property and that is updated through that path. (7) A `DateTime` property compared with a `DateTime?` value (`DateTime? since = ...; x.Ts >= since`, or `since <= x.Ts`) is converted like a `DateTime` value: the compiler wraps the property in a nullable `Convert` node, which the translator did not look through, so such a comparison sent the `O` text of the value as it was (`...-06:00`), without the declared kind and without the `Format`. It now sends the text a `Put` writes. This applies to a `DateTime` property only; a `Format` on a property of another type compared with a nullable value of that type is unchanged. A query or filter that passed a `DateTime?` and matched nothing, or matched only in the zone of the stored text, now matches the stored items; a filter that used the nullable value together with a `Format` (`yyyy-MM-dd`) now compares the formatted text where it compared the `O` text before. (8) A whole `List<DateTime>` or `Dictionary<string, DateTime>` that a condition compares with the property (`Where(x => x.Slots == slots)`, `WithFilter`, a condition on a `Put`, `Update`, `Delete` or `ConditionCheck`) is written as the list (`L`) or map (`M`) that a `Put` writes: each element or value is converted to the declared kind, then formatted with the `Format` or `"O"`, in the invariant culture (`==` is `attr = :p`, `!=` is `attr <> :p`). An empty collection has no stored form of its own: a `Put` omits the attribute (it omits a null collection too) and a whole-value `Set` stores `NULL`, so `x.Slots == empty` is `(attribute_not_exists(attr) OR attr = NULL)` and `x.Slots != empty` is `(attribute_exists(attr) AND attr <> NULL)`; an empty collection equals both stored forms and no stored list or map. A comparison with `null` (`x.Slots == null`) is unchanged. The translators used to write the type name of the collection as a string (`System.Collections.Generic.List`1[System.DateTime]`), so such a condition never matched; it now matches the item that a `Put` wrote with the same collection. This applies to a property that is stored as a native list or map. A `[JsonBlob]` `List<DateTime>` or `Dictionary<string, DateTime>` is stored as one JSON string and keeps the translation it had (the text of the value, which does not match the stored JSON), also when the condition is typed on a projection of the entity (`Query<TProjection>()`, a `[UseProjection]` index), because the generator now sets `PropertyMetadata.IsBlobStored` on the entity and on every projection; `[BlobStorage]` and `[TimeToLive]` on a collection are generator errors, and a set of `DateTime` is DYNDB106. A whole-collection `Set` in an update needs no change from this item: since #380 and #385 it already writes the converted elements. **What to do:** nothing for a value that already has the declared kind. A workaround that converts the value yourself (`ToUniversalTime()` before the lambda) keeps working, because converting twice changes nothing. **Stored data:** items that an earlier `Update` wrote with `O` text into the `Format` column of a source property (6) hold text that the mapper cannot parse with the `Format`, so a read of such an item throws `DynamoDbMappingException`; read those items as raw attributes and write the `Format` text back. Items that an earlier `Update` wrote with offset text into a column declared `Utc` (`...-06:00`) keep that text. The reader still returns the right instant, but a filter or key condition compares text, so those items match the new `Z` text only after they are rewritten: read the item and `Put` it again, or `Update` the column with a value of the declared kind. A query that matched such an item only because it used the same zone's `Local` value will no longer match it until the item is rewritten. **Not changed:** one element of a list in a condition or an update (`x.Slots[0] == value`, `x.Slots.Append(value)`, `x.Slots.SetAt(0, value)`) and one value of a dictionary, which are still written as `ToString("o")` of the value as it is (with the `Format` applied to the text of a condition, as before), so pass a value of the declared kind there; an `[Encrypted]` `DateTime` (the plaintext is the unconverted `O` text, in a `Put` and in an update), a `[TimeToLive]` property, values in a format string (`Where("ts = {0}", value)`), PartiQL parameters and `WithValue`, which have no property. See `docs/core-features/datetime-kind-guide.md`. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **BREAKING: `DateTimeKind` and `Format` of `[DynamoDbAttribute]` Are Read as Constants; an Argument That Cannot Be Read Is Warning `DYNDB159`** ([#379](https://github.com/oproto/fluent-dynamodb/issues/379)) — The generator read `DateTimeKind` only when it was written as a member access (`DateTimeKind.Utc`, `System.DateTimeKind.Utc`) and `Format` only when it was written as a string literal. Any other spelling compiled and was treated as if the argument was not written, with no message, so the property was written, read and queried without its declared kind or format. Now both arguments are read from the semantic model like the other attribute arguments ([#369](https://github.com/oproto/fluent-dynamodb/issues/369)). The spellings that change behavior: `DateTimeKind = Utc` or `Local` with `using static System.DateTimeKind`, a `const DateTimeKind` field (`DateTimeKind = Consts.Kind`), a cast of a constant (`(DateTimeKind)1`, `(DateTimeKind)Consts.UtcNumber`), a parenthesized value (`(DateTimeKind.Utc)`), and, for `Format`, a `const string` field (`Format = Consts.DateFormat`), a concatenation (`Consts.Year + "-MM-dd"`), an interpolation of constants (`$"{Consts.Year}-MM-dd"`) and a parenthesized literal. A verbatim string and a raw string were read before and are not affected. Three more spellings were read before, wrongly, and now change: `Format = null` and `Format = default` were read as the format text `null` and `default` (the text of the literal token, not the value of the constant), so the property was written with `ToString("null")` (the constant text `null` for every value, because the string has no date or time specifier) or `ToString("default")`, and read with that format; they now have no format and are written as the `O` text. `DateTimeKind = default` and `DateTimeKind = default(DateTimeKind)` (the constant `Unspecified`) were ignored and now declare `Unspecified`: a write converts nothing, as before, but a read of the property parses with the styles of a declared kind (`AdjustToUniversal`), so offset text is read as the UTC clock where an undeclared property read it as the clock of the machine zone. An item written with `Format = null` holds the text `null` where the date was (the date is not in the item, so supply it again from your own data); an item written with `Format = default` holds text that the `O` read cannot parse, and the same applies. An argument that is present but is not a constant (`DateTimeKind = Kinds.NotConst` with a `static readonly` field, `(DateTimeKind)99`, a name that does not resolve) is warning `DYNDB159` on the argument and is treated as not written, as before. **Who is affected:** an entity that spelled either argument in one of those ways. The property now behaves as declared, so a stored value can change. (1) **Writes:** a `DateTime` property with a declared `Utc` or `Local` converts the value with `ToUniversalTime()` or `ToLocalTime()` before it is written (a `Local` value used to be written with its offset, `...-06:00`, and is now written as `...Z`), and a `Format` is applied (the full `O` text used to be written, and is now for example `2025-03-04`). The lambda conditions, filters and updates of the property follow ([#378](https://github.com/oproto/fluent-dynamodb/issues/378)). (2) **Reads:** the stored text is parsed with the declared format and labeled with the declared kind. An item that holds the text of the old write (the full `O` text of a property whose `Format` was ignored) does not match the format that applies now: the read throws `DynamoDbMappingException` for that property. A property that declares a kind but no format reads offset text as the declared kind (the instant, `Kind` `Utc`) where it used to read it as the clock of the machine with kind `Unspecified`. (3) **Keys:** a `DateTime` partition, sort or GSI key property whose declaration was ignored is written, looked up by the typed `Get`, `Update` and `Delete` overloads and compared in key conditions with the converted and formatted text from now on. An item that was written under the unconverted text is not found by the new lookup, and a `Put` of the same value writes a second item under the new key. (4) **`Format` on a property that is not a `DateTime`:** `Format` is read for every property type, so a constant spelling on a number, enum, `DateTimeOffset`, `DateOnly` or `TimeOnly` property is applied from now on, like a literal on the same property. A `decimal` or `int` property with `Format = Consts.Money` (`"F2"`) was written as the number `3.5` (`N`) and is now written as the text `3.50` (`S`); filters, arithmetic (`x.Amount + 1`) and sorting on it work on text, and a read of an item that still holds `N` throws `DynamoDbMappingException` (the reader of a formatted number reads text only). A number partition, sort or GSI/LSI key property with such a `Format` changes its key attribute type from `N` to `S` in the key text of every request, in `CreateTableAsync` and in the metadata: on an existing table whose key schema is `N`, every `Put`, `Get` and `Query` of the entity fails with a type-mismatch `ValidationException`, and a key schema cannot be changed in place. An enum with `Format = Consts.Code` (`"D"`) was written as its name (`Monday`) and is now written as the number text (`1`); a stored name still reads, `"G"` is the name as before. A `DateTimeOffset`, `DateOnly` or `TimeOnly` property gets its `Format` instead of the default text, with the stored-data effect of (2). A constant `Format` on a type that takes none now fails the build, as a literal does: `DYNDB145` on a `string`, `Guid`, `Ulid`, `bool` or `byte[]` property, `DYNDB128` on a `char` or `TimeSpan` property, `DYNDB138` on an enum with a format other than `G`, `F` or `D`; the entity compiled before, with the constant ignored. **What to do for (4):** remove the `Format` argument (the only fix for the build errors, and the way to keep the 1.1.1 behavior), or adopt it: rewrite the stored values of a non-key property as described below, and for a number key create a new table (`CreateTableAsync` declares `S`), copy the items with the key written as text and switch the application to it. **What to do:** to keep exactly the 1.1.1 behavior, remove the `DateTimeKind` or `Format` argument. To adopt the declaration, rewrite the stored values first: read the items as raw `Dictionary<string, AttributeValue>` (the mapper cannot read the old text with the new format), convert the attribute text, and write it back with a `Put` or an `UpdateItem`. For a key property, `Put` each item again with the new key text and `Delete` the old item by its stored key. Entities that wrote the literal or the member access are not affected. See [DYNDB159](docs/diagnostics/DYNDB/DYNDB159.md). GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **BREAKING: An Update Into a Nested Map Writes the `[DynamoDbAttribute]` Name of the Nested Property and Applies Its `DateTimeKind` and `Format`** ([#382](https://github.com/oproto/fluent-dynamodb/issues/382)) — The path of an update through a nested `[DynamoDbMap]` entity (`Inner = new InnerUpdateModel { AtUtc = value }`, `x.Inner.HitCount + 1`, `x.Inner.Hits.Add(1)`, `x.Inner.Keywords.Append("a")`) used the C# member name with a lower-case first letter as the attribute name (`atUtc`, `displayName`), not the `[DynamoDbAttribute]` name that the mapper of the nested type writes for a `Put` (`at_utc`, `display_name`), and the value got no `DateTimeKind` and no `Format`. The update therefore created a new attribute next to the stored one, and a read of the entity never saw it. A nested property whose attribute name is the camel-case form of its member name (`City` stored as `city`) worked by accident. Now the generator puts the metadata of a nested entity in the property metadata of the `[DynamoDbMap]` property (new `PropertyMetadata.NestedMetadata`, a provider that returns `NestedType.GetEntityMetadata()`), and the translators resolve each segment of the path with it, at any depth. The attribute name of the nested property is used for every operation on a nested path (assignment, `IfNotExists`, arithmetic, `Add`, `Remove`, `Delete` and the list operations), and the declared `DateTimeKind` (`ToUniversalTime()` or `ToLocalTime()`) and the `Format` are applied to the assigned value (`Inner = new InnerUpdateModel { AtUtc = value }`), and the values of conditions and filters on a nested path (`x.Inner.AtUtc == value`, [#378](https://github.com/oproto/fluent-dynamodb/issues/378)) get the same conversion; a condition looked up the nested member by the name of a property of the entity before, which could pick the `Format` of an unrelated property of the entity that has the same member name. **Who is affected:** an application that updates a nested member whose `[DynamoDbAttribute]` name is not its member name with a lower-case first letter: `[DynamoDbAttribute("at_utc")] AtUtc`, `[DynamoDbAttribute("DisplayName")] DisplayName`, `[DynamoDbAttribute("hits")] ViewCount`. Its updates now change the stored attribute. A nested member whose `[DynamoDbAttribute]` name is its camel-case member name is affected too when it declares a `Format` or a `DateTimeKind`: before, an update or a condition value on a nested path applied neither, so `[DynamoDbAttribute("day", Format = "yyyy-MM-dd")] DateTime Day` was written as the `O` text, `[DynamoDbAttribute("seenAt", DateTimeKind = DateTimeKind.Utc)] DateTime SeenAt` with a `Local` value was written with its offset, and `[DynamoDbAttribute("amount", Format = "F2")] decimal Amount` was written as the number `3.5` (`N`); now they are written as `2025-03-04`, `...Z` and the text `3.50` (`S`), as a `Put` writes them, and a condition on the nested path compares that text. **Stored data:** a value that an earlier update wrote into such a member without the `Format` (the `O` text, the number) cannot be read by the mapper with the `Format` (`DynamoDbMappingException`), and a condition with the new text does not match it; read those items as raw attributes and write the formatted text back (`Update` of the nested attribute, or a `Put`). For a member whose name changes (above): the stray attributes that earlier updates created (`inner.atUtc`) stay in the item, and they hold the newest value that the application wrote; the mapper does not read them. Read them as raw attributes, `Update` the real attribute with the value if it is newer, and remove the stray attribute (`REMOVE #inner.#atUtc`). A nested member named in `[DynamoDbAttribute]` as its camel-case form that declares no `Format` and no `DateTimeKind` (and has no other conversion) is not affected. **Not changed:** metadata that is written by hand (an `EntityMetadata` without `NestedMetadata`) keeps the camel-case name; an `[Encrypted]` nested member is captured as before (its attribute name is resolved, its value is not marked for encryption, and arithmetic, `Add`, `Delete` and list operations on it are still rejected); a path through a list index has no nested metadata. See `docs/core-features/MapsAndLists.md`. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **BREAKING: The Stream Mapper Reads Nested Entities, Lists of Nested Entities, Dictionaries, `[JsonBlob]`, `GeoLocation` and Dynamic Fields With the Code of the Entity Mapper** ([#341](https://github.com/oproto/fluent-dynamodb/issues/341)) — 1.1.1 deserialized every other property type as JSON text from an `S` attribute with `System.Text.Json`, which fit only a `[JsonBlob]` stored with the default `System.Text.Json` settings: a stored map, list or geohash stayed at the default. The unreleased #292 change reported all of them with `DYNDB131` and left the default. Now the generated stream mapper converts the attributes that these properties need to the SDK `AttributeValue` and runs the code of the entity mapper on them. What a caller can notice: (1) A nested `[DynamoDbMap]` entity, a `List<T>` of nested entities, a `Dictionary<string, T>` of another `T` than `string`, a `GeoLocation` (when the geospatial package is referenced) and `[EnableDynamicFields]` are filled from the image, where they kept their default. A value that does not convert throws `DynamoDbMappingException` (wrapped in `StreamDeserializationException` by `Process<T>()`), where the property was skipped. `DYNDB131` is no longer reported for them, and `DynamicFields` is captured and starts change tracking as for the entity mapper. (2) A `[JsonBlob]` is deserialized with the JSON serializer of the `FluentDynamoDbOptions` that you pass (`WithSystemTextJson()` or `WithNewtonsoftJson()`), not with a default `System.Text.Json` as in 1.1.1. Without options (`FromDynamoDbStream(image)`, `Process<T>()` without `WithOptions`), an image that holds the attribute throws `InvalidOperationException` ("no JSON serializer is configured"), as `FromDynamoDb` does; a failed deserialization throws `DynamoDbMappingException`, where 1.1.1 threw the `JsonException`. (3) `[BlobStorage]` is still reported with `DYNDB131`; the text of its reason and of the `GeoLocation` reason (a project without the geospatial package) changed. (4) The entity gets a private static method `ConvertStreamAttributeValue`; a member of that name in your partial class is `CS0111`. No existing public signature changed. For a `[Sensitive]` property, and a `[Sensitive]` member of a nested entity, the exception chain, the log text and the logged exception hold neither the stored value nor the message of the failed parse (tests: `StreamSdkReadPathLeakTests`). The nested entity mappers of a `[Sensitive]` property (a nested entity or a list of them) run in the stream mapper without the logger of the options, because the mapper of the nested entity logs a failed member with its stored text; the failure of the property is still logged, sanitized. See [Stream Conversion](docs/advanced-topics/StreamConversion.md) and [DYNDB131](docs/diagnostics/DYNDB/DYNDB131.md). GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **BREAKING: A Failed `IFieldEncryptor.EncryptAsync` Throws `FieldEncryptionException` That Names the Property and the Type of the Cause Only** ([#349](https://github.com/oproto/fluent-dynamodb/issues/349)) — The exception of an encryptor can hold the plaintext of an `[Encrypted]` property in its message, `Data` or inner exceptions, so it is no longer kept. In the generated `ToDynamoDbAsync` (so `Put`, a `Put` in a transaction or a batch, and every other write of an entity with an `[Encrypted]` property) the exception that the encryptor threw used to surface as it was, for example an `AmazonKeyManagementServiceException`. It is now an `Oproto.FluentDynamoDb.Mapping.FieldEncryptionException` with the message `Encryption of 'Ssn' failed (AmazonKeyManagementServiceException). The cause message is not shown because the property is [Encrypted].`, with no inner exception and no `Data` (the `Put` terminal puts that message in its own `DynamoDbMappingException`); a cancellation stays an `OperationCanceledException` with a message that names the property. A caller that catches the encryptor's own type around a write, or the `FieldEncryptionException` of the `Oproto.FluentDynamoDb.Encryption.Kms` package (a different type), no longer matches: have the encryptor log the underlying error, as for a failed decrypt (#344). `UpdateItemRequestBuilder` keeps `Oproto.FluentDynamoDb.Mapping.FieldEncryptionException` but its message no longer contains `Error: {the encryptor's message}` and it has no inner exception; it names the type of the cause (`... (parameter: :p0) (AggregateException). The cause message is not shown ...`). An encryptor that throws `InvalidOperationException` used to bypass that wrapper (and the `UpdateAsync` terminal rethrew it as it was); it is wrapped like any other exception now, so a transaction that contains such an update throws the `FieldEncryptionException` of the transaction builder as for every other exception of an encryptor. The error-handling sections of the `Oproto.FluentDynamoDb.Encryption.Kms` README and of `docs/advanced-topics/FieldLevelSecurity.md` showed a `catch` of the Kms type around `PutAsync` and now describe this behavior.
- **BREAKING: Exception Types and Messages of the Failure Paths of `[Sensitive]` and `[Encrypted]` Properties and Blobs** ([#349](https://github.com/oproto/fluent-dynamodb/issues/349)) — A caller that matches on the exact type, message or inner exception sees these differences from 1.1.1: a cancelled decrypt is an `OperationCanceledException` with a new message and no inner exception (in `GetItemAsync`, `Query`, `Scan` and projections it is the inner exception of the `DynamoDbMappingException` as before); the exception that a throwing property setter raised while an `[Encrypted]` value was assigned is replaced by a `FormatException` (it was the inner exception); the stream mapper throws a `FormatException` instead of a `DynamoDbMappingException` for a `[Sensitive]` property with a `Format` whose stored value does not parse, or whose setter throws a `DynamoDbMappingException`; a failed upload of a `[Sensitive]` or `[Encrypted]` blob throws a `BlobStorageException` with a null `ReferenceKey`, a new message and no inner exception from `BestEffortCleanupStrategy`, and the same from `NoCleanupStrategy` where the provider's exception used to pass through unchanged; a serializer failure while the blob helper serializes a sensitive blob is a `BlobStorageException` (it was a `TargetInvocationException`); the exception of the generated blob write has a null `ReferenceKey` and a new message (no `SuggestedKey`) for a sensitive blob or a blob under a sensitive partition key or sort key; the log texts of the two strategies write `[redacted]` and the exception type name for a sensitive blob; the `RelatedEntityMappingFailed` warning (`Failed to deserialize related entity ... with sort key {SortKey}`) logs `[redacted]` as the sort key when the related child or a descendant hides its sort key (a `[Sensitive]` or `[Encrypted]` sort key, or a `[Computed]` sort key with a `[Sensitive]` or `[Encrypted]` component), where 1.1.1 logged the key; `DynamoDbMappingException.DynamoDbItem` of a composite entity that fails to assemble no longer contains the key attributes that such a child hides (the other key attributes stay); `DynamoDbItem` (and `ToString()`) of the `EntityConstructionFailed` exception also no longer contains the value of a key attribute that is `[Computed]` from a `[Sensitive]` or `[Encrypted]` component of the entity itself (an `[Extracted]` property or a source property such as `Code` in `[Computed("USER#{Code}")]`), for a single-item entity and for the own keys of a composite entity, where 1.1.1 kept that key attribute (for example `USER#<code>`); the `Failed to deserialize collection element` warning of a `[Sensitive]` collection property logs the sanitized message, where 1.1.1 logged the message of the element exception; the generated blob write of a sensitive blob, or of a blob under a sensitive or `[Computed]`-with-a-sensitive-component partition key or sort key, logs `[redacted]` as the key and logs the new `BlobStorageException` (event id unchanged) where 1.1.1 logged the provider's or serializer's exception and the suggested key, and that exception has no inner exception where 1.1.1 had the provider's or serializer's exception as inner. The log event ids and the log message templates are unchanged.
- **BREAKING: Existence and Null Checks on a Member or Element Below an `[Encrypted]` Property Throw `UnsupportedExpressionException`** ([#318](https://github.com/oproto/fluent-dynamodb/issues/318)) — An `[Encrypted]` attribute is stored as one block of ciphertext, so DynamoDB has no member inside it. On 1.1.1 `x.Ssn.Length.AttributeNotExists()`, `x.Ssn.Length.AttributeExists()`, `x.Pin.Value.AttributeNotExists()`, `x.Profile.TaxId.Length.AttributeNotExists()` were allowed, and so were null comparisons on a member or an element below the attribute: `x.Ssn.Length == null` and `x.Pin.Value == null` built a comparison of a child path (`#attr1.#attr2 = :p1`), `x.Profile.TaxId.Length != null` built `#attr1.#attr2.#attr3 <> :p1`, `x.Tags[0] == null` on an encrypted list built `#attr0[0] = :p0`, and `x.Where.SpatialIndex == null` (on an encrypted `GeoLocation`) built `#attr0 = :p0`, a comparison of the whole attribute with NULL. The existence checks built a condition on a path below the attribute: `AttributeNotExists` was always true, so a conditional `Put`, `Update` or `Delete` could proceed when it should not, and `AttributeExists` was always false, so a filter could drop every item. These lambdas now throw `UnsupportedExpressionException` when the expression is built, in key conditions, filters and write conditions, on entities, projections, KeysOnly records and members of nested maps. The message names the encrypted property (`'Ssn'`, `'Profile.TaxId'`) and says that the checks apply to the encrypted property itself. Unchanged: `x.Ssn.AttributeExists()`, `x.Ssn.AttributeNotExists()`, `x.Ssn == null`, `x.Ssn != null` and the same on `x.Profile.TaxId` build as before, and so does every check on a member below a property that is not encrypted. A lambda that threw on 1.1.1 for another reason still throws. The last sentence of the message of every `[Encrypted]` rejection changed: it said `AttributeExists() and AttributeNotExists() are still supported.` and now says `AttributeExists(), AttributeNotExists() and a comparison with null are supported on the encrypted property itself, not on a member or element of it.` (a caller that matches the exact text sees it). To migrate, write the check on the encrypted property itself, or keep the value that you need to test in a separate attribute that is not encrypted.
- **Interface Collection Properties Compile and Round Trip** ([#339](https://github.com/oproto/fluent-dynamodb/issues/339)) — An entity property of type `IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>`, `ISet<T>` or `IReadOnlySet<T>` gave `CS0266` in the generated mapper on 1.1.1 and builds now. Such a property is stored like `List<T>` or `HashSet<T>` and read back as a `List<T>` or `HashSet<T>`. No entity that built on 1.1.1 generates different code. See the Fixed entry for the supported element types and the diagnostics for the others.
- **`[TimeToLive]` or `GeoLocation` Together with `[RelatedEntity]` Compiles** ([#348](https://github.com/oproto/fluent-dynamodb/issues/348)) — The combination gave `CS0103` in the generated mapper on 1.1.1 and builds now. An entity that built on 1.1.1 generates the same text.
- **`GetPartitionKey(item)` of an Entity Returns the Canonical Key Text for a Key That Is Not a String** ([#356](https://github.com/oproto/fluent-dynamodb/issues/356)) — A key stored as `N` returned an empty string and now returns its text. A key whose C# type is not `string` and that is stored as `S` returns the canonical key text instead of the stored text: `DateTime` `2024-12-25T14:30:45.1230000Z` is `2024-12-25T14:30:45.123Z`, a `DateTimeOffset` is its UTC instant, an enum is its name, and a number with a `Format` (`00042`) is `42`. A `string` key (bare, prefixed or computed) still returns the stored text. `ToCompositeEntityListAsync` on a Query or a Scan groups the items by the stored partition key attribute, not by this text, so its result for a key stored as `S` does not change, and an entity with a key stored as `N` now returns one composite entity per key (before, all its items fell into one group). Code that compares the result of `GetPartitionKey(item)` with the stored attribute value must compare with the canonical text.
- **A Property Without `[DynamoDbAttribute]` Is Not Validated** ([#361](https://github.com/oproto/fluent-dynamodb/issues/361)) — `DYNDB009` and `DYNDB106` are no longer reported for a property that has no `[DynamoDbAttribute]`, because the mapper never reads or writes it. An entity that did not build only because of such a property builds now. A build that relied on the error to find a forgotten `[DynamoDbAttribute]` no longer gets it.
- **BREAKING: `Format` on a `Guid`, `Ulid`, `bool` or `byte[]` Property Is Error `DYNDB145`** ([#362](https://github.com/oproto/fluent-dynamodb/issues/362)) — `[DynamoDbAttribute("x", Format = "...")]` on a `Guid`, `Ulid`, `bool` or `byte[]` (and the nullable forms) generated code that does not compile: the write cast the value to `IFormattable` and the read assigned text to the property (`CS0030`, `CS0029`, `CS0019` or `CS1503`, depending on the type; checked against 1.1.1 too). The build now reports `DYNDB145` on the property and the generator does not generate code for the entity, the same rule as for a `string` (#340). **Decision:** the format is rejected, not ignored. Ignoring it, as `Guid` did in the table-level key text, would store text that differs from the one the attribute asks for, and rejecting matches `DYNDB128` (`char`, `TimeSpan`) and `DYNDB138` (enum). An entity that has this combination did not compile in 1.1.1 either, so no working code stops building; the build error moves from a generated file to the property. **Behavior that changed for a key:** the table-level key helpers (`Get`, `Delete`, `Update`, `ConditionCheck` of the table class) wrote a `Guid` or `bool` partition key with a `Format` as `ToString()`, ignoring the format, but the entity mapper of that entity did not compile, so no such key worked. Remove the `Format` setting; to store another text form of a `Guid`, use a `string` property. See [DYNDB145](docs/diagnostics/DYNDB/DYNDB145.md).
- **BREAKING: An Accessor or Index Property Named Like Another Member of the Table Class Is Error `DYNDB146`** ([#368](https://github.com/oproto/fluent-dynamodb/issues/368)) — `[GenerateEntityProperty(Name = "Options")]` (or `"Name"`, `"Logger"`, `"DynamoDbClient"`, `"Query"`, `"Get"`, ...), an entity whose default accessor name (the class name with an `s`) is one of them (`Option` gives `Options`), a `[GsiPartitionKey("x", Name = "Options")]` index property, an index named `query` (property `Query`), two entities with the same accessor name and an index property named like an accessor gave `CS0102` in the generated table file (checked on 1.1.1 too, where the table class declared the same members). The build now reports `DYNDB146` on the entity or the index, naming the property and the fix, and the generator generates no table class for that table; the entity classes are still generated. The four `...AsyncResult` members count only for a default entity with `[UseFluentResults]` (without it the name is free, as before). Nothing that built before stops building. `[GenerateEntityProperty(Generate = false)]` is not a member and never collides. See [DYNDB146](docs/diagnostics/DYNDB/DYNDB146.md).
- **`CreateTableAsync` and `SchemaValidator` Expect `S` for a Number Key With a `Format`** ([#355](https://github.com/oproto/fluent-dynamodb/issues/355)) — `CreateTableAsync` creates a table or index whose key is a number with a `Format` with the attribute type `S` (it was `N`), and `SchemaValidator` compares the live table with `S`. A table that an older version created for such a key has `N`, never accepted an item (the mapper writes text) and is now reported as a mismatch: recreate the table or the index. A table created by hand with `S` was reported as a mismatch before and validates now. A key without a `Format` is unchanged (`N`).
- **`CreateTableAsync` and `SchemaValidator` Expect `N` for an `sbyte` Key** ([#354](https://github.com/oproto/fluent-dynamodb/issues/354)) — `CreateTableAsync` creates a table or index whose key is an `sbyte` with the attribute type `N` (it was `S`), and `SchemaValidator` compares the live table with `N`. A table that an older version created for an `sbyte` key has `S`, never accepted an item (the mapper writes `N`) and is now reported as a mismatch (`PartitionKeyTypeMismatch`, `SortKeyTypeMismatch`, `GsiPartitionKeyTypeMismatch`, ...): recreate the table or the index. A table created by hand with `N` was reported as a mismatch before and validates now.
- **BREAKING: `Format` on a `string` Property Is Error `DYNDB145`** ([#340](https://github.com/oproto/fluent-dynamodb/issues/340)) — `[DynamoDbAttribute("x", Format = "...")]` on a `string` (or `string?`) generated code that does not compile: the write cast the value to `IFormattable` (`CS0030`; checked against 1.1.1 too). The build now reports `DYNDB145` on the property and the generator does not generate code for the entity. **Decision:** the format is rejected, not ignored. A `string` has no format that the mapper applies and reads back, so ignoring the setting would store text that differs from the one the attribute asks for, and rejecting matches `DYNDB128` (`char`, `TimeSpan`) and `DYNDB138` (enum). An entity that has this combination did not compile in 1.1.1 either, so the build error moves from a generated file to the property. **One shape built in 1.1.1 and stops building:** a constant `string` key (`public string Sk => "PROFILE";` or `public string Sk { get; } = "PROFILE";`) with a `Format`. The mapper writes the constant as it is and ignored the `Format`; it is `DYNDB145` now, like on any other `string`. Remove the `Format` setting from that key; the stored value does not change. A `Format` on an `[Encrypted]` property is not applied and is not reported, and a `Format` on a `List<T>` is not applied to its elements (both as before). Remove the `Format` setting. See [DYNDB145](docs/diagnostics/DYNDB/DYNDB145.md).
- **BREAKING: One Set of Rules for a Discriminator Pattern in `MatchesEntity`, the Stream Mapper, the Projection Mapper and `DiscriminatorStreamProcessorBuilder`** ([#343](https://github.com/oproto/fluent-dynamodb/issues/343), [#374](https://github.com/oproto/fluent-dynamodb/issues/374), corrects the entry of #372) — The condition that the generator wrote into the stream mapper and the projection mapper for a pattern such as `INVOICE#*#LINE#*` checked each part by itself (`StartsWith("INVOICE#")`, `Contains("#LINE#")`), so the parts could overlap and their order was not checked: `INVOICE#LINE#1` matched, because `#LINE#` reused the `#` of `INVOICE#`. `DiscriminatorStreamProcessorBuilder` (`For<T>("INVOICE#*#LINE#*")`, `table.OnStream(record).For<T>()`) and the generated `MatchesEntity` had their own rules. The four places now answer the same for every pattern and every key, including the empty key, and none throws. The rules are in `docs/reference/DiscriminatorPatternMatching.md`: (1) the literal parts appear in the order of the pattern, each after the end of the one before, so they do not overlap; the first part is a prefix unless the pattern starts with `*`; (2) a wildcard may match no text (`INVOICE##LINE#1` matches `INVOICE#*#LINE#*`), except next to a part that is also written inside the first part, where it needs at least one character (the "one-plus rule" that `MatchesEntity` has had since 1.1.0: `EMPLOYEE#abc#` matches `EMPLOYEE#*#`, `EMPLOYEE##` does not, and `A*A` does not match `AA`); (3) a pattern that ends with a literal needs a key that ends with that literal as written (`USER#*#PROFILE` needs `#PROFILE` at the end, `ORDER*END` needs `END`); a pattern that ends with `*` has no such rule. The earlier text of this entry (PR #372) said that every wildcard may match no text, and suggested `INVOICE##LINE#1` as a migration for every pattern. That was wrong for a repeated part: it made the stream mapper, the projection mapper and the router accept `EMPLOYEE##` for `EMPLOYEE#*#` and `CAP##x` for `CAP#*#*`, which `MatchesEntity` rejects. #372 was never released, so no 1.x release has that behavior. Verification: a differential test runs 279 patterns (every pattern of the documentation, the examples and the test entities, and synthetic shapes) against 26,137 keys (keys that follow the pattern, empty wildcards, overlapping, out-of-order and missing parts, extra separators, the empty key) through the generated `MatchesEntity`, the generated stream mapper, the generated projection mapper and the router, and compares each answer with a reference matcher that is written in the test from the specification page; the answers are the same under en-US, de-DE and tr-TR. An exhaustive test also compares every pattern of up to five characters over `A`, `B` and `*` with the reference matcher. The comparison with 1.1.1 on the same corpus (the entries below) is in the pull request that fixes #374. Which items are affected, and what to do, are in the next entries.
- **BREAKING: `MatchesEntity` No Longer Matches a Key Whose Literal Parts Overlap or Appear in Another Order** ([#374](https://github.com/oproto/fluent-dynamodb/issues/374)) — The generated `MatchesEntity` of an entity with an inner-wildcard pattern (`INVOICE#*#LINE#*`, or a pattern derived from a format such as `[Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]`) checked the first part with `StartsWith` and every other part with `Contains`. `INVOICE#LINE#1`, `INVOICE#LINE#x#ADJ#x` for `INVOICE#*#LINE#*#ADJ#*`, `#A#B#` for `*#A#*#B#*` and `xBxA` for `*A*B` matched in 1.1.1. They do not match now, and `ToDiscriminatedListAsync`, composite reads and every other use of `MatchesEntity` skip them for that entity. In the comparison with 1.1.1, 268 pairs of the corpus (59 patterns) lose their match for this reason, and no key that follows its pattern loses a match (0 of 8,637). Who is affected: a table that holds items such as `INVOICE#LINE#1` for an entity with `INVOICE#*#LINE#*`. A key that the generated `Keys.Sk(...)` builder produces from the format of the pattern follows the pattern, so items written through the builder are not affected. What to do: write the pattern the item follows (`INVOICE#*` matches `INVOICE#LINE#1`), or re-key the item so that the parts do not overlap (`INVOICE##LINE#1` follows `INVOICE#*#LINE#*`).
- **BREAKING: `MatchesEntity` Needs the Key to End With the Last Literal of a Pattern That Ends With a Literal** ([#374](https://github.com/oproto/fluent-dynamodb/issues/374)) — For a pattern such as `USER#*#PROFILE`, `INVOICE#*#LINE`, `ORDER*END` or `EMPLOYEE#*#`, `MatchesEntity` checked the last literal with `Contains` (or a positional `IndexOf`) and accepted any text after it, so `USER#42#PROFILE#BACKUP`, `ORDEREND#` and `EMPLOYEE#x#z` matched in 1.1.1. The key has to end with the last literal as it is written in the pattern now; no separator is added or assumed. The stream mapper, the projection mapper and the router already had this rule (the projection mapper of 1.1.1 had it, and the stream mapper and the router had it on develop before #372), so `MatchesEntity` now agrees with them. In the comparison with 1.1.1, 1,381 pairs of the corpus (60 patterns) lose their match for this reason (131 of them also have parts out of order). A key that ends with the last literal is unchanged. Who is affected: a table that holds keys with text after the final literal of a pattern that ends with a literal. 1.1.1 mapped such an item to the entity, and it is not mapped now. What to do: end the pattern with `*` when text may follow (`USER#*#PROFILE*`, or `USER#*` when the key has no more structure), or give the entity a pattern that matches the longer key.
- **BREAKING for Projections: A Projection Rejects an Empty Wildcard Next to a Repeated Separator, Overlapping or Out-of-Order Parts, and Text After the Last Literal** ([#374](https://github.com/oproto/fluent-dynamodb/issues/374)) — A `[DynamoDbProjection]` of an entity with an inner-wildcard pattern (and the generated stream mapper of `[GenerateStreamConversion]`) throws `DiscriminatorMismatchException` for an item whose discriminator does not follow the pattern under the rules above. Against 1.1.1 the projection mapper changes for 1,183 pairs of the corpus: 707 for overlapping or out-of-order parts (`INVOICE#LINE#x` for `INVOICE#*#LINE#*`), 476 for text after the last literal in patterns such as `**A`, and 104 for an empty wildcard next to a repeated separator (`CAP##x` for `CAP#*#*`, `NS::` for `NS:*:`, `EMPLOYEE##` for `EMPLOYEE#*#`; `EMPLOYEE#abc#` still matches). `MatchesEntity` of 1.1.1 already rejected those 104 items, so a query through `MatchesEntity` did not return them. Who is affected: code that reads such items through a projection. What to do: key the item with a non-empty value (`CAP#x#b`), or write the pattern the item follows (`CAP#*`). The overlapping and text-after-the-literal changes are in the unreleased build since #372, and the one-plus rule is the correction of #372.
- **Stream Mapper and `For<T>(pattern)` Match a Pattern With an Inner Wildcard as a Pattern** ([#374](https://github.com/oproto/fluent-dynamodb/issues/374)) — In 1.1.1 the generated stream mapper of an entity with an inner-wildcard discriminator pattern compared the discriminator with the pattern text (`!= "INVOICE#*#LINE#*"`), so it rejected every real item, and it did not compile for an entity with a discriminator (`CS7036`). `DiscriminatorStreamProcessorBuilder` treated the inner `*` as a literal character, so `For<T>("INVOICE#*#LINE#*")` never routed a real record, and a pattern of wildcards only (`*`, `**`) did not match an empty discriminator text. Records of such an entity reached `OnUnknownType` (router) or failed to compile (mapper). They are routed to the handler of the entity now, and `*` and `**` match the empty text. The generated condition for a pattern such as `**` accepted a record that has no discriminator attribute, and rejects it now, as it does for every other pattern. In the comparison, 2,933 pairs of the stream mapper and 2,937 pairs of the router (all keys that follow the pattern) change from no match to match. Who is affected: users of stream conversion with an inner-wildcard pattern, and code that relied on such records being unrouted. What to do: nothing, unless a handler or an `OnUnknownType` branch relied on it. Register the more specific pattern first, because the router tries the registrations in order.
- **`MatchesEntity` Returns `false` for a Key That Is Exactly the First Part of a Pattern With a Repeated Part** ([#374](https://github.com/oproto/fluent-dynamodb/issues/374)) — `MatchesEntity` threw `ArgumentOutOfRangeException` (`IndexOf(part, startIndex)` after the end of the string) for `EMPLOYEE#` against `EMPLOYEE#*#`, `CAP#` against `CAP#*#*`, `ORDER#` against `ORDER#*#*` and `NS:` against `NS:*:`: 34 patterns of the corpus. It returns `false` now. No place of the discriminator matching throws. What to do: nothing. Remove a `catch (ArgumentOutOfRangeException)` that worked around it.
- **Exclusion Guards and Compound Constraints of `MatchesEntity` Are Exact** ([#374](https://github.com/oproto/fluent-dynamodb/issues/374)) — In a table with several entities, the guard of a less specific entity (`ITEM#*`) returned `false` when the key only contained a literal of a more specific pattern (`Contains("#SUB#")` for `ITEM#*#SUB#*`). A key such as `ITEM#SUB#x` (the parts overlap, so it does not follow `ITEM#*#SUB#*`) was claimed by the `SUB` entity in 1.1.1, and `ITEM#xx#ADJ#x` was claimed by no entity, so it was not read. The guard now fires exactly when the more specific pattern matches the key, as the entity of that pattern decides, and a positive or exclusion constraint on the other key (`pk` for a discriminator on `sk`) tests the whole cross-key pattern. On 1.1.1 a positive constraint tested only the text before the first `*` of a cross-key pattern with an inner wildcard: with the same sort key pattern `NODE::*` and the cross-key patterns `ORG::*::ROLE::*` and `TENANT::*::USER::*` on two entities and none on a third, `pk = ORG::o::OTHER::x` was claimed by the `ORG` entity only (the broad exclusion guard of the entity without a cross-key pattern removed it as a claimant). It is claimed by the entity without a cross-key pattern only: the item moves from the specific entity (which no longer reads it) to the entity without a cross-key pattern. In the three tables of `DiscriminatorEntityExclusivityTests` (383 keys: a chain of patterns, a repeated separator, a leading wildcard) every key is claimed by the most specific entity whose pattern matches it and by no other; 1.1.1 gives 25 of those keys another claimant than the specification (12 by none although a pattern matches, 1 by two entities, 12 by an entity whose pattern does not match) and the new code gives none. This does not make entities exclusive in every table: two entities with the same sort key pattern and cross-key patterns that both match an item (`ORG::*::ROLE::*` and `ORG::*::USER::*` against `ORG::o::USER::u::ROLE::r`) have the same specificity, no guard orders them, and both claim the item, as in 1.1.1. Who is affected: a table where one entity's pattern contains the literal part of a more specific pattern of another entity. What to do: nothing. Items that the general entity did not read in 1.1.1 are read now. If code relied on such items being skipped, give them a discriminator that no entity of the table matches.
- **Discriminator and Key Prefix Checks Compare Ordinally** ([#342](https://github.com/oproto/fluent-dynamodb/issues/342)) — The generated discriminator checks (`MatchesEntity`, the projection mapper, the stream mapper), the generated sort-key prefix checks that find the parent item of a composite entity, and `DiscriminatorStreamProcessorBuilder` called `StartsWith(string)`, `EndsWith(string)` and `IndexOf(string, int)`, which compare in the current culture. A culture-sensitive comparison skips ignorable characters (a soft hyphen, a zero-width space), reads a combining sequence (`a` and U+0308) as the composed letter (`ä`) and, in cs-CZ, reads `ch` as one letter. The checks now use `StringComparison.Ordinal`, as the stored key text needs. A stored text such as `"\u00ADORDER#1"` used to match `ORDER#*` and no longer does, and `"ch1"` used to fail `c*` under cs-CZ and now matches. Under en-US, de-DE, tr-TR and similar cultures an ASCII text without ignorable characters compares the same as before; `tr-TR` does not change a case-sensitive comparison, so the tests run the same cases under tr-TR, cs-CZ and en-US. If your items hold such characters in a discriminator or a sort key, they are now matched by their characters. The generator's own analysis of the configuration text compares ordinally too, so a build can now differ for a discriminator pattern, a related-entity sort key pattern or a key `Prefix` that holds an ignorable character, a combining sequence, or (when the build runs in cs-CZ or sk-SK) `ch`: the strategy chosen for a pattern (`StartsWith`, `EndsWith`, `Contains`) and the generated check with it (`"\u00AD*"` used to be treated as an `EndsWith` pattern and is now `StartsWith`), whether a pattern is valid (`DISC003`), the overlap analysis between entity patterns (`DISC004`, `DISC005`, `DISC006`, `FDDB102`), whether two related-entity patterns conflict (`DYNDB017`) and whether a key `Prefix` that ends in its separator reports `DYNDB019`. A configuration without such characters is analysed as before.
- **No DYNDB023 Warning for `byte[]`** ([#247](https://github.com/oproto/fluent-dynamodb/issues/247)) — The performance warning that advised a list or map for a `byte[]` property is gone, because a `byte[]` is now a Binary (B) attribute.
- **BREAKING: A Nullable Key Part Is a Build Error (`DYNDB132`)** ([#329](https://github.com/oproto/fluent-dynamodb/issues/329)) — A key part cannot be null: an item cannot be addressed by a part that is missing. The shapes below used to generate code that does not compile (`int??` and `string??` parameters in the typed `Get`, `Update` and `Delete` overloads, `string.IsNullOrWhiteSpace(int?)` in the `Keys` builder of an index, `.Value` on a non-nullable parameter), so the build failed with errors in generated files (`CS0246`, `CS1001`, `CS1003`, `CS1061`, `CS1503`, `CS1929`) that did not name the property. They are now reported as error `DYNDB132` on the property, with the property, its type and the key in the message ("Key part 'CustomerId' of type 'int?' in the key 'Pk' cannot be null"), and no code is generated for the entity until it is fixed. Reported: a `[PartitionKey]` or `[SortKey]` property of a nullable value type (`int?`, `long?`, `decimal?`, `double?`, `float?`, `bool?`, `Guid?`, `DateTime?`, `DateTimeOffset?`, `DateOnly?`, `TimeOnly?`, `char?`, `TimeSpan?`, an enum that can be null); a nullable value type component of a `[Computed]` key (`Separator`, `Format` or a format specifier) in a partition key, a sort key or an index key (`[GsiPartitionKey]`, `[GsiSortKey]`, `[LsiSortKey]`); a `string?` component of a `[Computed]` partition key or sort key. A nullable value type key with a `Prefix` stays `DYNDB129` and is not reported twice. What changes: a build that already failed with generated-code errors for one of these shapes still fails, now with the one clear diagnostic. No shape that compiled before is reported, and the generated code of every shape that compiled is byte-identical: a `string?` partition or sort key (bare or with a `Prefix`), a `string?` component of a computed index key, a nullable value type as a bare index key, and a nullable property that is not part of a key. Migration: declare the property with the non-nullable type, and store a default value (`0`, `Guid.Empty`) where the item can have no value for the part, or leave the part out of the key. See [DYNDB132](docs/diagnostics/DYNDB/DYNDB132.md).
- **BREAKING: A `Prefix` on a Non-String Key Is a Build Error (`DYNDB129`)** ([#291](https://github.com/oproto/fluent-dynamodb/issues/291)) — `[PartitionKey(Prefix = "...")]` and `[SortKey(Prefix = "...")]` on a property that is not a `string` (`int`, `long`, `decimal`, `double`, `float`, `bool`, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, an enum, `char`, `TimeSpan`, a nullable form or any other type) is reported as error `DYNDB129` on the property, with the property name and type in the message. The rule that `DYNDB129` already applied to `char` and `TimeSpan` now covers every non-string key type, and the diagnostic title is "Prefix is only supported on a string key". Before, such an entity compiled, but the mapper wrote the key as the string `prefix#value` and read it back with the plain typed reader, so `FromDynamoDb` and every typed `GetItemAsync` threw `DynamoDbMappingException` for all of these types, a `bool` key read back as `false`, and `CreateTableAsync` declared the key as `N` for a number type, so the `Put` failed with "Type mismatch for key". No such entity worked, so no stored item can have been read through it. A build that compiled now fails with `DYNDB129`. Migration: use a `string` key property with the prefix (`[PartitionKey(Prefix = "CUSTOMER")] public string CustomerId`), or a `[Computed]` string key with the prefix in the format and the typed value as an `[Extracted]` component (`[Computed("CUSTOMER#{CustomerId}")]`). Items that an older version wrote under a prefixed typed key keep their stored `prefix#value` text: read their raw attributes, write them under the new key and delete the old item. Strings with a `Prefix`, `[Computed]` keys and typed keys without a `Prefix` are unchanged, and their generated code is byte-identical. See [DYNDB129](docs/diagnostics/DYNDB/DYNDB129.md) and `docs/core-features/EntityDefinition.md`. The message text satisfies analyzer rule RS1032.
- **BREAKING: Key Text of Computed and Extracted Key Components Is Culture Independent, and `DateTimeOffset`, `DateOnly` and `TimeOnly` Keys Extract** ([#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304)) — The text of a component in a computed key (`Separator`, `Format`, prefixed) depended on the current culture or lost data, and `Keys.Extract*Components` threw for `DateOnly` and `TimeOnly`. The mapper (`Put`), `Keys.Pk/Sk` (and the typed `Get`, `Delete`, `Update` overloads), `Keys.Extract*Components` and the `[Extracted]` properties now use one invariant text per type, written and read with `CultureInfo.InvariantCulture`. **There is no read fallback**: key text in the old culture form fails with a `FormatException` (`Keys.Extract*Components`) or a `DynamoDbMappingException` with the `FormatException` inside (`Get`, `Query`), or the lookup misses the item. The one exception is a `DateTimeOffset` in a `Separator` or prefixed key at an offset other than 0: its old text (the clock time with a literal `Z`) has the form of the new text, so it is read without an error as the same clock time at offset `+00:00`, which is a different instant (see the migration below). Before and after (a value, in the key text of a `Separator` key, without a specifier):

  | Type | Before | After |
  |------|--------|-------|
  | `DateTimeOffset` `2025-03-04 09:30:00 -06:00` | `2025-03-04T09:30:00.000Z` (clock time, offset dropped; `Format` keys: `3/4/2025 9:30:00 AM -06:00` in en-US, `04.03.2025 09:30:00 -06:00` in de-DE, `04/03/2025 09:30:00 -06:00` in en-GB, `03/04/2025 09:30:00 -06:00` when another placeholder has a specifier, and `Keys.*` looked up `2025-03-04T09:30:00.000Z`) | `2025-03-04T15:30:00.000Z`, the UTC instant (`ToUniversalTime()`, then `yyyy-MM-ddTHH:mm:ss.fffZ`, invariant) |
  | `DateOnly` `2024-12-25` | `12/25/2024` (en-US), `25.12.2024` (de-DE), `25/12/2024` (en-GB) | `2024-12-25` |
  | `TimeOnly` `14:30:45.1234567` | `2:30 PM` (en-US), `14:30` (de-DE, en-GB), without seconds | `14:30:45.1234567` |
  | `decimal`, `double`, `float` `1234.5` | `1234.5` in en-US and en-GB, `1234,5` in de-DE and other comma cultures | `1234.5` |
  | `int`, `long` `-12` | `-12`, but `−12` (U+2212) in sv-SE, fi-FI and fa-IR | `-12` |
  | `DateTime` `2024-12-25 14:30:45.123` | `2024-12-25T14:30:45.123Z`, but the calendar year (th-TH `2567`, ar-SA `1446`, fa-IR `1403`) and the time separator of the culture (fi-FI `14.30.45`) | `2024-12-25T14:30:45.123Z` in every culture |

  **Decisions.** A `DateTimeOffset` key is the UTC instant, so one instant has one key whatever its offset and keys sort by instant. The text is byte-identical to the old text for a value at offset 0. `Keys.Extract*Components` and `[Extracted]` return the same instant at offset `+00:00` (it compares equal with `==`), and the text has three fraction digits, so ticks below one millisecond are cut. A `DateTime` key stays its clock time with a literal `Z`: nothing is converted and `Kind` is not checked, so **pass UTC values for key components**. A mode that enforces `DateTime` kinds in keys is a separate feature ([#330](https://github.com/oproto/fluent-dynamodb/issues/330)). `DateOnly` is `yyyy-MM-dd` and `TimeOnly` is `HH:mm:ss.fffffff`, the `"O"` forms the attribute-value path uses. The text of a placeholder with a format specifier (`{Amount:F2}`, `{Day:yyyy-MM-dd}`, `{Created:O}`) is unchanged, and it is read with the invariant culture now (a `decimal` with `F2` was read in the current culture, so `1234.50` read as 123450 under de-DE). A `DateTimeOffset` with a specifier keeps its offset. A `TimeSpan` placeholder with a specifier (`{Duration:c}`) is the new error `DYNDB130`, see below.

  **Unchanged text:** `string`, `bool`, `Guid`, enums, `char`, `TimeSpan` (tick count), a non-negative `int` or `long`, a negative one in en-US, de-DE and en-GB, a `DateTime` in en-US, de-DE, en-GB, fr-FR, sv-SE, ja-JP, tr-TR and he-IL, a `decimal`, `double` and `float` in en-US, en-GB and the invariant culture, a `DateTimeOffset` at offset 0 in a `Separator` or prefixed key, and every placeholder with a specifier. A number in an `N` attribute is not part of a key string and is unchanged.

  **Who must re-key.** Only items whose key attribute (partition key, sort key or a GSI key that uses the computed text) holds an old text that differs from the new one: `DateTimeOffset` keys at an offset other than 0 (and every `DateTimeOffset` key in a `Format`), `DateOnly` and `TimeOnly` keys (written in the culture of the process), `decimal`, `double` and `float` keys written under a comma culture, `DateTime` keys written under th-TH, ar-SA, fa-IR or fi-FI, negative `int` and `long` keys written under sv-SE, fi-FI or fa-IR. Not recoverable exactly: a `DateTimeOffset` key at an offset other than 0 in a `Separator` or prefixed key holds only the clock time (the offset was dropped), so the instant is known only if you know the offset that wrote it; a `TimeOnly` key never held its seconds, so a rewritten key ends in `:00` seconds. For a `DateTimeOffset` `Format` key the old text kept the offset, so the instant can be rebuilt. **Migration:** the old text is not read as the value that was written (an old `DateTimeOffset` text from a `Separator` or prefixed key is read as another instant, and the instant can be rebuilt only if you know the offset that wrote it), so read the items with the low-level client (a `Scan` or `Query` of the raw items), parse the old key text with the culture that wrote it, build the new key with `Keys.Pk(...)` and `Keys.Sk(...)`, `Put` the item under the new key (also set the GSI key attributes that use the text), and `Delete` the old item by its stored key (a `TransactWriteItems` with the Put and the Delete makes the move atomic, but it does not detect an update of the old item after your read, so pause writes to the table while you move table keys). The new key sorts differently for a `DateTimeOffset` (by instant, before: by clock text). See `docs/core-features/EntityDefinition.md`. GitHub does not close the issues when this change merges (the default branch is `main`), close [#295](https://github.com/oproto/fluent-dynamodb/issues/295), [#304](https://github.com/oproto/fluent-dynamodb/issues/304) by hand.
  **Update expressions.** An update that recomputes a computed key from its source properties (a computed GSI key, see `docs/core-features/ComputedFieldUpdates.md`) wrote components with the current culture (no specifier) or the typed default (mixed format), so it disagreed with `Put` for `DateOnly`, `TimeOnly`, `DateTimeOffset`, `DateTime` (the current culture's `ToString()`), a negative `int` or `long` under a culture with a non-ASCII minus sign (sv-SE, fi-FI, fa-IR) and, under a comma culture, for `decimal`, `double` and `float`. It now writes the same key text as `Put` and `Keys.Pk/Sk` (the new internal `KeyTextHelper`), in every culture. A computed GSI key that an earlier version recomputed through an update holds the old text and has to be re-keyed like any other old key text. The format-string and `WithValue()` expressions are not affected, because the caller gives them the text.
  **Data migration guide.** Worked re-key example with the generated `Keys` class and a transaction: [Data Migration](docs/reference/DataMigration.md#2-computed-key-text-written-under-the-old-text-rules).
- **BREAKING: Encrypted Values and String-Stored Scalar Text Written Under a Non-Invariant Culture No Longer Read** ([#277](https://github.com/oproto/fluent-dynamodb/issues/277), [#305](https://github.com/oproto/fluent-dynamodb/issues/305)) — The reader accepts only the invariant text now. There is no fallback to the old current-culture text, so an encrypted value that an older version wrote throws a `DynamoDbMappingException` (inner `FormatException`) when it is read, unless its old text is the same as the new text. Affected: encrypted `decimal`, `double` and `float` written under a culture with a decimal comma (de-DE, fr-FR and others; `3,5` instead of `3.5`), and every encrypted `DateTime`, `DateTimeOffset` and `TimeOnly` that a **Put** wrote, under **any** culture (the old text, for example `12/28/2024 2:30:45 PM`, is not the `"O"` text), and every encrypted `DateOnly` except one written under a culture whose short date is `yyyy-MM-dd` (sv-SE writes `1990-12-28`, which is the `"O"` text and reads; the list of such cultures depends on the ICU data of the writing machine), which is the biggest impact. Not affected: an encrypted `string`, `bool`, `Guid`, `char`, `TimeSpan`, an integer type (except a negative integer written under a culture with a non-ASCII minus sign such as sv-SE, which is affected and is migrated like the other cases), and a `decimal`, `double` or `float` written under en-US, en-GB or the invariant culture (the old text is the new text), an encrypted date or time that an update expression wrote (it already wrote `"O"`), an encrypted `DateOnly` written under a culture whose short date is `yyyy-MM-dd`, and a number in an `N` attribute (DynamoDB never stored a comma there). An old `TimeOnly` text from a Put (`HH:mm`) never held the seconds. **Migration:** read each item with the previous version of the library under the culture that wrote it and write it again with this version, or decrypt the binary attribute yourself, parse the old text with the writing culture, encrypt the invariant text (see [The Text of an Encrypted Value](docs/core-features/encryption-guide.md#the-text-of-an-encrypted-value)) and write the attribute back. Worked migration examples with the raw SDK and your `IFieldEncryptor`: [Data Migration](docs/reference/DataMigration.md#1-encrypted-values-written-under-the-old-text-rules).
- **BREAKING: Expressions That Compare an `[Encrypted]` Property Throw** ([#251](https://github.com/oproto/fluent-dynamodb/issues/251)) — A lambda key condition, filter or condition expression that uses an `[Encrypted]` property for anything except `AttributeExists()`, `AttributeNotExists()` and a comparison with `null` now throws `UnsupportedExpressionException` when the expression is built. Before, `WithFilter(x => x.Ssn == "123-45-6789")` built `#attr = :p` with the plaintext value and matched nothing, because the stored attribute is ciphertext that differs on every write (`AwsEncryptionSdkFieldEncryptor` is not deterministic). This covers `==`, `!=`, `<`, `<=`, `>`, `>=`, `Between`, `StartsWith`, `Contains`, `CompareTo` and `Size()` (also with a `null` argument), another property on the other side (`x.Ssn == x.Name`), a member or an element of the property, a bare `bool` property, an `[Encrypted]` member of a nested map, a `[DynamoDbProjection]` property whose source is encrypted, and a KeysOnly record key, in key conditions, `WithFilter()` on Query and Scan, and `Where()` on Put, Update, Delete, `ConditionCheck` and transactions. The message names the property and never contains the value. `AttributeExists()`, `AttributeNotExists()` and comparisons with `null` still work. In update expressions, a collection or byte array assigned to an `[Encrypted]` property (`Set()` of a list or set, `Add`, `Delete`, `ListAppend`, `ListPrepend`), and `Append`, `Prepend`, `AppendRange`, `PrependRange` and `SetAt` on one, now throw too: the request builder encrypts only a single string value, so the elements reached DynamoDB unencrypted. Keep sensitive values in `[Encrypted]` string properties, or in one encrypted string such as serialized JSON. A lambda that is rejected leaves nothing in the builder, so catching the exception and reusing the builder does not send a value that was captured before the rejection. Migration: filter the decrypted items in your code, or compare a separate attribute that is not encrypted (for example an HMAC of the value). Format-string and `WithValue()` expressions are not checked, because a placeholder does not say which attribute it is compared with. Whether to offer searchable encryption (a deterministic encryptor or a generated blind index) is still open in #251. The updated entry of [#259](https://github.com/oproto/fluent-dynamodb/issues/259) above, which said a lambda on an `[Encrypted]` projection property sends the plaintext, is superseded by this change.
- **BREAKING:** `[GenerateAccessors]` with `Private` or `Protected` is a build error ([#240](https://github.com/oproto/fluent-dynamodb/issues/240)). The generator emitted the operation methods of the nested accessor class with the configured modifier, and the table class cannot call private or protected members of a nested class. For the table's default entity (every single-entity table) the generated table class failed with `CS0122`, and so did any partial-class code that called the accessor. In a multi-entity table the same attribute on a non-default entity built as long as nothing called the accessor, so that project now fails with `FDDB007`. Use `Modifier = AccessModifier.Internal`, or hide the accessor property with `[GenerateEntityProperty(Modifier = AccessModifier.Private)]`. The XML documentation of `GenerateAccessorsAttribute.Modifier` and `AccessModifier` and the pages that promised private or protected operations (`TableGenerationCustomization.md`, `MultiEntityTables.md`, `InternalArchitecture.md`, `CodeExamples.md`) were corrected. The attribute and the enum are unchanged. Separate and unchanged: `Internal` does not hide the default entity's table-level shortcuts (`table.DeleteAsync(pk)`, `table.PutAsync(...)`), which stay public.
- **BREAKING: Projection Mapper Required-Attribute Rule Narrowed** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — A projection now throws `RequiredAttributeMissing` for an absent attribute only when the property is a non-nullable value-type scalar or enum (`bool`, numeric types, `char`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Guid`, `Ulid`, enums). Absent strings, collections, maps, blobs, TTL, constant-key and nullable properties now take their default value instead of throwing.
- **BREAKING: Projection Constant-Key Properties Are Validated, Not Assigned** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — The projection mapper now treats a property that maps a constant-key entity property (`Pk => "APP_CONFIG"`) like the entity mapper: it validates the stored value and logs a warning through `options.Logger` on a mismatch, and it does not assign the property. The previous mapper copied the stored value into the projection property. A projection property keeps the value it is declared with, so declare it get-only with the same expression as the entity, or leave it out.
- **BREAKING: Projections Now Fill `[Extracted]` Properties** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — A projection that includes the source key property and an `[Extracted]` property now receives the value split from the key, as the entity does. The previous mapper left `[Extracted]` properties at their default.
- **Projection `ProjectionExpression` Content Changed** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — (Superseded: the expression string became `ProjectedAttributeNames`, see below.) The expression is built from the attribute names the mapper reads. It now lists the coordinate attributes of a coordinate-storage `GeoLocation` and no longer lists `[Extracted]` properties, which are not stored. It is unchanged for projections without these properties.
- **`ToListAsync<TEntity, TResult>` and `ToDiscriminatedListAsync` Pass the Table Options to the Projection Mapper** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — Both methods used to call `TResult.FromDynamoDb(item)` with no `FluentDynamoDbOptions`. They now run through the same executor as `ToListAsync<T>` and map every item with `TResult.FromDynamoDbAsync<TResult>(item, options, cancellationToken)` and the options of the table. For projections without encrypted or blob properties the result is the same. Both methods now also fill `builder.Response` and `DynamoDbOperationContext.Current` (before, only `ToListAsync<T>` did), and all three projection terminals keep the ambient `DynamoDbOperationContext.EncryptionContextId` that was set before the call, so a context-bound encryptor receives it as `FieldEncryptionContext.ContextId`. `ToListAsync<T>` used to drop that id. The entity terminals are not changed ([#276](https://github.com/oproto/fluent-dynamodb/issues/276)).
- **BREAKING: `{X}Metadata` Class No Longer Generated for Projections** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — The source generator no longer emits `{X}Metadata.g.cs` for `[DynamoDbProjection]` classes. Nothing generated referenced it. Code that used `{X}Metadata` directly must stop doing so.
- **BREAKING: Projections With `[Encrypted]` or `[BlobStorage]` Source Properties Compile, and the Sync Mapper Throws** ([#267](https://github.com/oproto/fluent-dynamodb/issues/267), [#268](https://github.com/oproto/fluent-dynamodb/issues/268)) — These projections used to fail to compile. They now compile. The sync `FromDynamoDb<T>` throws `NotSupportedException` that names `FromDynamoDbAsync`, as it does for entities, and `FromDynamoDbAsync` reads them. The query terminals call `FromDynamoDbAsync`, so queries work.
- **BREAKING: Projection `DateTime` Values Are No Longer Shifted** ([#269](https://github.com/oproto/fluent-dynamodb/issues/269)) — A projected `DateTime` is read like the entity's: `DateTimeKind` and `Format` are honored and the value is not converted to local time.
- **BREAKING: `IProjectionModel<T>` Extends `IReadOnlyEntity` and `FromDynamoDb(item)` Is Removed From It** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — `IProjectionModel<T>` is now `IProjectionModel<T> : IReadOnlyEntity` and declares only `ProjectionExpression`. The member `static abstract T FromDynamoDb(Dictionary<string, AttributeValue> item)` is removed. Use `T.FromDynamoDb<T>(item, options)` from `IReadOnlyEntity`. The generated projection class and the KeysOnly record keep a public `FromDynamoDb(item, options = null)`, so `X.FromDynamoDb(item)` on a concrete type still compiles, and they no longer emit the explicit `IProjectionModel<X>.FromDynamoDb(item)` member. A hand-written `IProjectionModel<T>` implementation must now implement `IReadOnlyEntity` as well (`FromDynamoDb<TSelf>`, `GetPartitionKey`, `GetEntityMetadata`). Hand-written implementations are not preserved. The new member is `IReadOnlyEntity.FromDynamoDbAsync<TSelf>(item, options, cancellationToken)`, a `static virtual` with a default over the sync mapper, so hand-written entities and projections compile without it. `IDynamoDbEntity` and `IDiscriminatedProjection<T>` are unchanged.

- **BREAKING: `IProjectionModel<T>.ProjectionExpression` Is Replaced by `ProjectedAttributeNames`** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264), [#265](https://github.com/oproto/fluent-dynamodb/issues/265)) — `static abstract string ProjectionExpression { get; }` is now `static abstract IReadOnlyList<string> ProjectedAttributeNames { get; }`: the stored attribute names the projection reads, in order and without duplicates (unaliased). The generated projection classes and the KeysOnly records implement it, so `X.ProjectionExpression` no longer exists on them. A hand-written implementer of `IProjectionModel<T>` must return the names instead of the expression string. `QueryRequestBuilder` aliases the names when it builds the request.
- **BREAKING: Typed Index Classes Pass No Projection** ([#258](https://github.com/oproto/fluent-dynamodb/issues/258), [#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — The generated `{Name}Index` classes call `base(table, "index-name")` and never pass a projection. Two behaviors change: a `[UseProjection]` index no longer requests the index and table key attributes only, so `Query<Summary>()` requests `Summary`'s attributes and `Query<Order>()` returns whole items; and the typed index class of a multi-entity table that has `[UseProjection]` on an index (the only multi-entity case that generates a typed class) returns whole index items instead of keys only. Use a KeysOnly index, a `[UseProjection]` record or `WithProjection(...)` for keys-only results.
- **`ToQueryRequest()` Does Not Keep the Generated Projection After a Projection Terminal** — `ToListAsync<TEntity, TResult>()`, `ToListAsync()` on a projection type and `ToDiscriminatedListAsync()` set the generated names for the duration of the call. A `QueryRequestBuilder` that served one of them can be reused for another result type (the last terminal wins) or for an entity terminal (no projection). A manual `WithProjection` is permanent, as before.
- **CI Runs All Non-Integration Unit Tests** ([#271](https://github.com/oproto/fluent-dynamodb/issues/271)) — The `unit-tests` job in `test.yml` ran only tests tagged `Category=Unit`, which was about 14% of the non-integration tests, and every project overwrote the same trx file, so the test summary reported 0 unit tests. The job now runs every `*Tests.csproj` project of the solution except `IntegrationTests`, `Examples.Tests` (needs DynamoDB Local) and `AotTests`, one project at a time with its own trx file, and fails at the end if any project failed. `Oproto.FluentDynamoDb.SourceGenerator.UnitTests` runs in full on Linux and keeps `Category=Unit` on Windows and macOS. Coverage collection stays off until [#273](https://github.com/oproto/fluent-dynamodb/issues/273) is fixed. `CONTRIBUTING.md`, `.github/WORKFLOWS.md` and `.github/CI_CD_GUIDE.md` describe how to run the same projects locally.
- **`ConvertWildcardPatternToRegex` Marked Obsolete** — The `MapperGenerator.ConvertWildcardPatternToRegex` internal method is no longer called by any emission site after the AOT-safe pattern matching fix. Marked with `[Obsolete]` and retained for backward compatibility with existing test projects (`WildcardPatternMatchingTests`, `WildcardPatternMatchingPropertyTests`, `PrimaryEntityIdentificationPropertyTests`).

- **The Sync Read Methods Name the Async Twin for an Entity That Needs It** ([#270](https://github.com/oproto/fluent-dynamodb/issues/270)) — For an entity with `[Encrypted]` or `[BlobStorage]` properties, `BatchGetResponse`, `TransactionGetResponse` and `BatchPartiQLResponse` `GetItem`, `GetItems` and `GetItemsRange`, and `OperationContextData.DeserializeRawItem`, `DeserializeRawItems`, `DeserializePreOperationValue` and `DeserializePostOperationValue`, still throw `DynamoDbMappingException` with an inner `NotSupportedException`, and `CompoundEntityResult.GetEntities` and `GetFirstEntity` still throw `NotSupportedException`. The message was "X has encrypted properties and requires async methods. Use FromDynamoDbAsync with an IFieldEncryptor instead." and is now, for example, "X has [Encrypted] or [BlobStorage] properties and cannot be read with BatchGetResponse.GetItem<X>. Use BatchGetResponse.GetItemAsync<X> instead." Code that matches the old message text must change. The exception no longer carries the stored item (`DynamoDbItem` is null) in the `DynamoDbMappingException` of these sync methods. When no table of the entity was constructed, no hydrator is registered and the old generated message is what surfaces.
- **Batch Get, Transaction Get and Batch PartiQL Read Each Item With the Options of Its Own Table** ([#270](https://github.com/oproto/fluent-dynamodb/issues/270)) — `BatchGetResponse`, `TransactionGetResponse` and `BatchPartiQLResponse` kept only the `FluentDynamoDbOptions` of the first builder added and mapped every item with them, in the sync `GetItem`, `GetItems` and `GetItemsRange` too. They now record the options of each added builder and map the item of that builder with them, with the first builder's options as the fallback. A batch that mixes tables with different JSON serializers, loggers, encryptors or blob providers reads each item with the settings of its own table; before, a plain table added first made a later encrypted or blob entity fail, and a different encryptor of the first table was used for every item.
- **The Stream Pipeline Fails With a Message That Asks for `WithFieldEncryptor`** ([#338](https://github.com/oproto/fluent-dynamodb/issues/338)) — For an entity with `[Encrypted]` properties and no encryptor, `Process<T>()`, the discriminator builder and `table.OnStream(record)` still throw `StreamDeserializationException` (with `EntityType` set), but the message is now `Cannot deserialize the stream record to X. The entity has [Encrypted] properties and no IFieldEncryptor is configured. Call WithFieldEncryptor(IFieldEncryptor) on the stream processor or on the DiscriminatorStreamProcessorBuilder.` and the inner exception is an `InvalidOperationException` with the same text. Before, the message was `Failed to deserialize stream record to entity type X.` with an inner `TargetInvocationException` that wrapped the `NotSupportedException` of the synchronous method. The failure comes on the first record of such an entity, also for a record whose image has no encrypted attribute.
- **BREAKING: An Entity Whose Only `[Encrypted]` Property Is a `byte[]` Gets Asynchronous Stream Mapper Methods** ([#365](https://github.com/oproto/fluent-dynamodb/issues/365)) — On 1.1.1 the stream mapper skipped an `[Encrypted] byte[]` with the warning `DYNDB131`, so an entity with `[GenerateStreamConversion]` whose only encrypted property was a `byte[]` kept the synchronous `FromDynamoDbStream` and `FromStreamImage`, which returned the entity with that property `null`. Now the generator emits `FromDynamoDbStreamAsync` and `FromStreamImageAsync` for it, the synchronous methods throw `NotSupportedException` that names the asynchronous method (as for every other encrypted entity), and `DYNDB131` is no longer reported for an `[Encrypted] byte[]` (it is still reported for an `[Encrypted]` collection, and its reason text now ends "enum and byte[] property only"). A caller of the synchronous methods must call the asynchronous ones with an `IFieldEncryptor`, or use `Process<T>().WithFieldEncryptor(...)`; `Process<T>()` without an encryptor now throws `StreamDeserializationException` for such an entity.
- **The Update Expression Error for an `[Encrypted]` Collection Says `collection`** ([#365](https://github.com/oproto/fluent-dynamodb/issues/365)) — The `UnsupportedExpressionException` for a collection assigned to an `[Encrypted]` property (`Set()` of a list or set, `Add`, `Delete`, `ListAppend`, `ListPrepend`) no longer says `collection or byte array`, because a `byte[]` is allowed. It still throws for every collection, and the message still names the property and `[Encrypted]`.
- **BREAKING: Members of a Nested Map Can Be Read in Update Lambdas** ([#335](https://github.com/oproto/fluent-dynamodb/issues/335)) — `x.Meta.Counter + 1`, `x.Meta.Keywords.Append("a")`, `x.Meta.Keywords.SetAt(0, "v")` and `x.Meta.Counter.Add(1)` did not compile (`CS1061: 'UpdateExpressionProperty<Meta>' does not contain a definition for 'Counter'`), so nested map updates were assignment-only. In `{Entity}UpdateExpressions`, a `[DynamoDbMap]` property whose type is a `[DynamoDbEntity]` or `[DynamoDbTable]` class (the properties whose update model is a nested `{Type}UpdateModel`) is now the generated `{Type}UpdateExpressions` class of that type, created on first use so that a map type that refers to itself cannot recurse. These forms now translate to document paths: arithmetic (`Meta = new MetaUpdateModel { Counter = x.Meta.Counter + 1 }`, also `-` and `x.Meta.Counter.IfNotExists(0) + 1`, `SET #meta.#counter = #meta.#counter + :p0`), `ADD` (`Counter = x.Meta.Counter.Add(1)`), `REMOVE` (`Note = x.Meta.Note.Remove()`), set `Add` and `Delete`, and the list operations `Append`, `Prepend`, `AppendRange`, `PrependRange`, `SetAt` and `RemoveAt`, both as the whole body of `Set` (`Set(x => x.Meta.Keywords.Append("a"))`) and inside the nested update model (`Keywords = x.Meta.Keywords.Append("a")`). A nested update model can now hold SET, ADD, REMOVE and DELETE parts in one `Set`. What a 1.1.1 user can notice: (1) Code that used `x.Meta` as an `UpdateExpressionProperty<Meta>` no longer compiles (`x.Meta.Remove()`, `x.Meta.IfNotExists(...)`, `x.Meta.NoUpdate()` and the like): as an assignment to `Meta` it already did not compile because the update model property is a `MetaUpdateModel`, and as the whole body of `Set` it compiled and always threw `UnsupportedExpressionException` when the update was built. The compile error replaces that exception. (2) A nested update model that calls `ListAppend`, `ListPrepend` or `IfNotExists` (without arithmetic) throws `UnsupportedExpressionException` as before, and so does arithmetic, `Add`, `Remove` or `Delete` on a member other than the one it assigns; the text of these messages changed (they name the supported operations, or the assigned and the read member). (3) In a nested update model, a list operation whose receiver is a member of the entity itself (`Meta = new MetaUpdateModel { Keywords = x.Tags.Append("a") }`) produces the same request as before. A list operation that reads a path of two or more members must read the assigned member; another path throws `UnsupportedExpressionException`. (4) A nested update model with a `RemoveAt` (`Keywords = x.Tags.RemoveAt(0)`) threw `Only SET operations are supported for nested property updates` and now produces `REMOVE #meta.#tags[0]`. (5) The single-operation form accepts a member chain of any depth (`Set(x => x.Meta.Keywords.Append("a"))`), which did not compile before, and a numeric `Add` on a member of a nested map (`Set(x => x.Meta.Counter.Add(1))`, `ADD #meta.#counter :p0`). A numeric `Add` on a top-level property, and `Remove`, `IfNotExists` and `NoUpdate` anywhere, are still not accepted as the whole body of `Set`; the message of that exception now names the nested numeric `Add` as the one exception. (6) An arithmetic, `Add`, `Delete` or list operation (`Append`, `Prepend`, `AppendRange`, `PrependRange`, `SetAt`) on a member of a nested map that is marked `[Encrypted]` throws `UnsupportedExpressionException` when the update is built, before a value is captured: the value would have been sent to DynamoDB unencrypted (the entity metadata describes top-level properties only), and DynamoDB cannot compute on ciphertext. `Remove` and `RemoveAt` send no value and are allowed. The generator marks the property of an `[Encrypted]` member in every `{Type}UpdateExpressions` class with `[Encrypted]` so that the translator can see it; the generated code of entities with an `[Encrypted]` property changes by that one attribute line. Assigning a value to an encrypted nested member (`Meta = new MetaUpdateModel { Pin = 5 }`) is the existing nested assignment and is not changed by this fix. Nested paths use the camel-case form of the C# member name as the attribute name, as the assignment of a nested update model does ([#382](https://github.com/oproto/fluent-dynamodb/issues/382) tracks nested members whose `[DynamoDbAttribute]` name has another form); the new forms go through the same naming code, so they follow that fix. `docs/core-features/MapsAndLists.md` and `.kiro/steering/fluentdynamodb.md` show the forms, and the statement that nested maps are assignment-only is removed. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **BREAKING: Attribute Arguments Are Read as Constants, and an Argument That Cannot Be Read Is Warning `DYNDB159`** ([#369](https://github.com/oproto/fluent-dynamodb/issues/369)) — The generator read most attribute arguments from the syntax of a literal only, so a `const` field, `nameof(...)`, a concatenation, a `using static` import or a cast was skipped without a message and the entity was generated as if the argument were not set (#315 fixed this for `GenerateEntityProperty.Modifier` and `GenerateAccessors.Operations` only). It now reads these arguments from the semantic model, like #315. Constructor arguments: the table name of `[DynamoDbTable(...)]`, the attribute name of `[DynamoDbAttribute(...)]`, the index name of `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]`, the sort key pattern of `[RelatedEntity(...)]`, the source properties of `[Computed(...)]` and the arguments of `[Extracted(...)]`. Named arguments: `IsDefault`, `Namespace`, `DiscriminatorProperty`, `DiscriminatorValue` and `DiscriminatorPattern` of `[DynamoDbTable]` and `[GsiPartitionKey]`, and the obsolete `EntityDiscriminator` of `[DynamoDbTable]`; `SensitiveLogging` of `[EnableDynamicFields]`; `HideGeneratedAsyncMethods` of `[UseFluentResults]`; `Name` and `Generate` of `[GenerateEntityProperty]`; `Generate` of `[GenerateAccessors]`; `GeoHashPrecision`, `SpatialIndexType`, `S2Level` and `H3Resolution` of `[DynamoDbAttribute]`; `Prefix` and `Separator` of `[PartitionKey]` and `[SortKey]`; `Name` and `ProjectionType` of the three index attributes; `Format` and `Separator` of `[Computed]`; `Separator` of `[Extracted]`; `LatitudeAttributeName` and `LongitudeAttributeName` of `[StoreCoordinates]`; `KeyAlias` and `CacheTtlSeconds` of `[Encrypted]`; `LazyLoad` and `Provider` of `[BlobStorage]`. A project that used one of these forms gets different output after the upgrade, and that output is what the attribute asked for: an entity with `[DynamoDbTable(Names.Users)]` was not generated at all and is now generated (check for new `CS` errors, for example a duplicate table class); a property with `[DynamoDbAttribute(Names.Pk)]` was not mapped (it was neither written nor read) and is now stored under that name; a key with `[PartitionKey(Prefix = Names.Order)]` had no prefix and is now prefixed, so `Put` writes other key text and `Get` looks for other key text than before (items written without the prefix are not found; re-key them); `[Encrypted(KeyAlias = Names.Alias)]` passed no key alias to the encryptor and now passes the alias in the `FieldEncryptionContext`, so the key resolver can choose another key; `ProjectionType = KeysOnly` through a static import or a constant was `All` and is now `KeysOnly`; the same holds for `SpatialIndexType`, `Separator`, `Format` of `[Computed]`, `Provider`, `LazyLoad` and the others. A constant `null` (`Prefix = null`, `Name = null`, `Provider = null`) is the default of the attribute; it used to be read as the text `"null"` (a key prefix `null#`, an accessor named `null`) and is now "not set". New diagnostic `DYNDB159` (warning) names an argument that cannot be read as a constant of its type: a `static readonly` field (the compiler also reports `CS0182`), a method call, or an enum value that the enum does not define (`Modifier = (AccessModifier)99`, which was ignored without a message). `Modifier` and `Operations` no longer fall back to reading the last name of the expression from the syntax when it does not bind (`Modifier = Missing.Private` was applied as `Private` next to the compiler error `CS0103`): the argument is now not applied and reports `DYNDB159`. An element of `ProjectedProperties` on `[GsiPartitionKey]`, `[GsiSortKey]` or `[LsiSortKey]` that is not a constant string (or a `ProjectedProperties` value that is not an array or collection expression) was skipped without a message and now reports `DYNDB159` once for the argument. Not changed: `Format` and `DateTimeKind` of `[DynamoDbAttribute]`, which still need a literal and `DateTimeKind.Member` ([#379](https://github.com/oproto/fluent-dynamodb/issues/379)), and `typeof(...)` arguments. See [DYNDB159](docs/diagnostics/DYNDB/DYNDB159.md).
- **BREAKING: A `Format` or Key Specifier Is Written Into the Generated Code Escaped, so a Backslash, a Quote or a Brace Means What It Says** ([#383](https://github.com/oproto/fluent-dynamodb/issues/383)) — The generator wrote the text of `[DynamoDbAttribute(Format = ...)]` and of a `[Computed]` placeholder specifier (`{Day:yyyy-MM-ddTHH:mm:ss\Z}`) into the generated C# string literals without escaping it: in the writer, the reader, the error messages, the debug log call, the property metadata, the stream mapper, the keys-only record, the table `SetKey` code and the key text of the mapper and of `Keys.Pk`/`Keys.Sk`. Only the key text read (`Extract*Components`, `[Extracted]`) escaped it. On 1.1.1 this had two results. (1) A backslash before a character that C# has no escape for (`\Z`, `\h`, `\%`), a double quote, or a newline did not compile: `CS1009`, `CS1010` or similar errors in the generated file and none in the user's file. A brace in a `Format` broke the interpolated error message of the reader (`CS0103`). (2) A backslash before a character that C# does have an escape for compiled and meant something else. `Format = "yyyy-MM-dd\\tHH"` (the format `yyyy-MM-dd\tHH`, with a literal `t`) was written with a tab, and `"\\\\"` (the format `\\`, a literal backslash) was written as a single backslash, which the format reads as an escape of the next character. The same escapes are `\n`, `\r`, `\0`, `\a`, `\b`, `\f`, `\v`, `\x`, `\u`, `\U` and `\'`. In a computed key the mapper and `Keys.Pk`/`Keys.Sk` wrote that changed text while the key text read used the format as written. Now the text of the `Format` or specifier is the format string itself, whether the C# literal is regular or verbatim. The generated code escapes it (backslash, double quote, newline, carriage return, tab, other control characters, U+2028 and U+2029) and doubles a brace where the text sits in an interpolated error message. No change for a text that has none of these characters. **Who is affected:** an entity whose `Format` or specifier has a backslash before one of the characters in (2) and that built on 1.1.1: the written text changes (`yyyy-MM-dd\tHH` now gives `2024-12-25t14`, not a tab) and an item written on 1.1.1 no longer reads with the new format. Search for a backslash in `Format = ` and in `[Computed(` texts. Migration: rewrite the stored attribute values (and the keys of the affected items) with the new text. A `Format` that did not compile on 1.1.1 now compiles. `ScalarConversionEmitter.StringLiteral` is the one place in the generator that escapes it. A key `Prefix` or `Separator` with a backslash is not covered: it still fails to compile.
- **BREAKING: A Shape That Depends on an Entity With Errors Reports One Clear Error and No Error in a Generated File** ([#366](https://github.com/oproto/fluent-dynamodb/issues/366)) — An entity that has an error (DYNDB001, DYNDB133 to DYNDB138, DYNDB009 and others) gets no generated code. Three shapes that depend on it reported something other than the root cause on 1.1.1. (1) A `[DynamoDbProjection(typeof(Entity))]` of it was `FDDB060` ("could not be found or is not a valid DynamoDB entity"), which is not what is wrong. It is now the new error `DYNDB160` ("Projection 'P' is not generated because its source entity 'E' has errors"), and `FDDB060` stays for a type that does not exist or is not an entity. (2) A bare `[RelatedEntity]` (no sort key pattern, for example `[RelatedEntity] public List<Line> Lines`) whose child has an error was `FDDB130` ("not a known [DynamoDbTable] entity"), and the parent was generated without the relationship. It is now `DYNDB139` on the parent, like `[DynamoDbMap]` and `[RelatedEntity("LINE#*")]` on 1.1.1, and the parent is not generated either. (3) An index with `[UseProjection(typeof(T))]` on a valid entity, where `T` has an error (`PROJ001`, `PROJ002`, `DYNDB160` and others) and gets no code, produced `CS0311` errors in the generated table class (`'T' cannot be used as type parameter ... IReadOnlyEntity`). It is now the new error `DYNDB161` on the attribute, and the table class is generated with the default result type of the index. A keys-only record has no such dependency and is unchanged. **Who is affected:** a project that builds on 1.1.1 is not affected, because all of these cases failed to build. A project that suppresses or raises the severity of `FDDB060` or `FDDB130` by id (`.editorconfig`, `#pragma`, `NoWarn`) does not match the new ids `DYNDB139`, `DYNDB160` and `DYNDB161` for the cases above. The parent of case (2) was generated on 1.1.1 despite the error, so code that used its generated members (`Parent.Keys`, `table.Parents`) gave no `CS` error before and gives them now, in addition to the error of the child.
- **BREAKING: The Declared `DateTimeKind` and `Format` Apply to the Elements of a `List<DateTime>` and the Values of a `Dictionary<string, DateTime>`** ([#380](https://github.com/oproto/fluent-dynamodb/issues/380)) — 1.1.1 wrote a list element as `ToString("O")` of the value as it was, whatever `DateTimeKind` and `Format` the property declared, and read it with `DateTime.Parse(text)` (the current culture; a text with `Z` or an offset became the local time of the machine, with `Local`). The unreleased [#299](https://github.com/oproto/fluent-dynamodb/issues/299) change read it with `RoundtripKind`. A `Dictionary<string, DateTime>` is new in this release ([#248](https://github.com/oproto/fluent-dynamodb/issues/248)) and was written the same way and read like a scalar with no declared kind. In every one of these reads an element or a value stored with an offset was the clock of the machine (the text `09:30+01:00` was `08:30`, `02:30` and `17:30` in UTC, Chicago and Tokyo). Now an element and a value are written and read like a scalar `DateTime` property with the same declaration: `Utc` converts with `ToUniversalTime()`, `Local` with `ToLocalTime()`, `Unspecified` converts nothing, then the `Format` (or `"O"`) is applied in the invariant culture, and the read applies the declared kind (a text with `Z` or an offset is converted to UTC for `Utc`, to local time for `Local`) and the `Format`. The entity mapper, the projection mapper and the stream mapper do the same. What a caller can notice: (1) A list or dictionary with a declared `Utc` or `Local` kind and a value whose `Kind` differs is stored converted (a `Local` element of a `Utc` list was stored with its offset, now with `Z`). Items that were stored before are read with the declared kind and the same instant. (2) **A `Format` on a `List<DateTime>` or `Dictionary<string, DateTime>` was ignored and is now applied.** A property such as `[DynamoDbAttribute("slots", Format = "yyyy-MM-dd")] List<DateTime>` stored full ISO text before, and stores the date only now (the time is lost), and an element or value that was stored with the full text no longer matches the format: the read throws `DynamoDbMappingException`. If the `Format` on a collection was never meant to apply, remove it. If it is intended, rewrite the stored items (read the raw item and write the elements with the format). A `Format` on a collection of another element type (`List<int>`) is still not applied. (3) A dictionary value with an offset text and no declared kind is the same clock in every zone (see the entry for [#381](https://github.com/oproto/fluent-dynamodb/issues/381)). (4) A list element with no declared kind and no `Format` (or `Format = "o"`, which reads the same) keeps the kind of its text (`Utc` for `...Z`, `Unspecified` for a text without a zone, as since [#299](https://github.com/oproto/fluent-dynamodb/issues/299)), and a text with an offset is now the UTC instant with `Utc`, where it was the clock of the machine with `Local`. `HashSet<DateTime>` and a nullable element stay unsupported (`DYNDB106`, `DYNDB134`). The text that an update expression writes for a whole list is not changed here. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **BREAKING: A `DateTime` With No Declared Kind Reads the Date and Time of the Text in Every Time Zone, and `Format = "o"` Reads Any ISO 8601 Text** ([#381](https://github.com/oproto/fluent-dynamodb/issues/381)) — Two reads changed. (1) A property with `Format = "o"` (or `"O"`) was read with `DateTime.TryParseExact(text, "o")`, which needs exactly seven fraction digits, so `2025-03-04T09:30:00.123Z` (JavaScript `toISOString()`), `2025-03-04T09:30:00Z` and the six and nine digit texts of Python and Go threw `DynamoDbMappingException` for the whole item, while a property without a `Format` read them. It is now read like a property without a `Format`: any ISO 8601 round-trip text reads (any number of fraction digits, `Z`, an offset or no zone), with the declared kind applied as before. The text that the property writes does not change. A text that did not throw before reads to the same value as before for a declared kind. The `o` reader also accepts the other dates that `DateTime.Parse` accepts in the invariant culture (`03/04/2025`), where `TryParseExact("o")` threw. This applies to a list element and a dictionary value too ([#380](https://github.com/oproto/fluent-dynamodb/issues/380)), to the stream mapper and to a keys-only record. (2) A property with no declared `DateTimeKind` read a text with an offset as the local time of the machine, so the same item gave `08:30`, `02:30` and `17:30` for `2025-03-04T09:30:00+01:00` on a machine in UTC, Chicago and Tokyo (the value was relabelled `Unspecified`); with a `Format` that has a zone (`o`, `zzz`, `K`) and no declared kind it returned the local time of the machine with `DateTimeKind.Local`, also for a text that ends in `Z` (`03:30` in Chicago for `...09:30:00Z`). Now a property with no declared kind returns the date and time that the text holds, with `DateTimeKind.Unspecified`, in every zone: `...09:30:00Z`, `...09:30:00+01:00` and `...09:30:00` are all 09:30. The rule is the same with and without a `Format` and for an `[Encrypted]` property. A text that ends in `Z` and a text without a zone read this way before, without a `Format`. **Who is affected:** a property with no declared kind that holds a text with an offset or, with a zoned `Format`, a text with `Z`. This is the text that 1.1.1 writes for a `Local` value (`...09:30:00.0000000-06:00`) and for every `Utc` value with a `Format`. On the machine that wrote the value the offset text read as the same clock before, and reads as the same clock now (`09:30-06:00` is 09:30 on a machine in Chicago and now on every machine). On a machine with another zone it read as that machine's clock and now reads the written clock. A value that read as `Local` (a property with `Format = "o"`, no declared kind and a `Z` or offset text) is now `Unspecified`, so `value.ToUniversalTime()` and `value.Kind == DateTimeKind.Local` give different results; the clock is the clock of the text and no longer the local clock of the machine. Nothing is stored differently, so no item needs a rewrite. **What to do:** declare the kind of the property (`DateTimeKind = DateTimeKind.Utc` for an instant): a declared kind returns the instant, with that kind, on every machine (see the `#299` entry). A property with a declared kind is not changed by this entry. A `DateTimeKind.Local` property still returns the local time of the machine, by design. Two more results of the new read differ from 1.1.1, and both can be seen by a user. (3) **A text whose UTC instant lies outside `DateTime.MinValue` to `DateTime.MaxValue` now throws `DynamoDbMappingException` in every zone.** The new read goes through `DateTimeOffset`, which needs the UTC instant in that range. `0001-01-01T00:00:00.0000000+05:00` read without an error in every zone before (to the machine's clock of year 1), and `9999-12-31T23:59:59.9999999-06:00` read on a machine whose offset is -06:00 (it threw on the others). Both are the text that 1.1.1 writes for a `Local` value within the machine's UTC offset of `DateTime.MinValue` or `DateTime.MaxValue`. A list element with no declared kind and a property with a declared `Utc` or `Unspecified` kind read `0001-01-01T00:00:00.0000000+05:00` as before (`DateTimeStyles.AdjustToUniversal`), and the `9999...-06:00` text now throws for a list element with no declared kind in every zone (it read on a machine at -06:00 before). **Who is affected:** items that hold such a value, which only happens for a `Local` value at the limits of the range (`DateTime.MinValue.ToLocalTime()`, `DateTime.MaxValue.ToLocalTime()`), usually a sentinel. **What to do:** store such a sentinel as `DateTimeKind.Utc` or `Unspecified`, or rewrite the stored item with a text whose UTC instant is in range. (4) **A time-only `Format` with no declared kind (`Format = "HH:mm"`) fills in the current UTC date, where it filled in the current local date of the machine.** The two differ only while the local date differs from the UTC date (a machine in Tokyo between 00:00 and 09:00 local time read `2026-12-10T14:30` before and reads `2026-12-09T14:30` now). **Who is affected:** a property with no declared kind whose `Format` has no date part. **What to do:** declare the kind of the property or add the date to the `Format`; a time of day that is read without a date should not be used as a date. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
- **BREAKING: Assigning a Whole `Dictionary<string, T>` in an Update Stores a Map, and a List of `DateTime` Takes the Declared Kind** ([#385](https://github.com/oproto/fluent-dynamodb/issues/385)) — `Update(...).Set(x => new OrderUpdateModel { Labels = labels })` for a dictionary property stored an `L` with one string `[key, value.ToString()]` per entry (the text of a `DateTime` value depended on the current culture: `3/4/2025 9:30:00 AM` under en-US, `04.03.2025 09:30:00` under de-DE). A `Put` stores the same property as an `M`, and the entity mapper reads a dictionary property from an `M` only, so the item read back with an empty dictionary and no error. The update now stores an `M` with the values converted as a `Put` converts them: a string as `S`, a number as `N` in invariant text, a `bool`, a `Guid`, an enum (its name), a `DateTimeOffset`, `DateOnly` and `TimeOnly` as their `"O"` text, a `char`, a `TimeSpan` as its ticks, a `byte[]` as `B`, an `AttributeValue` as it is, a `DateTime` converted to the declared `DateTimeKind` and formatted with the declared `Format` (or `"O"`), and a value of a `Dictionary<string, object>` as its invariant text, as the mapper writes it. A null value is `NULL`, and an empty dictionary is `NULL`, as every other empty collection in an update is. **What a caller can notice:** (1) The stored attribute of such an update is an `M` where it was an `L`, and the dictionary reads back. (2) A dictionary with a value type that the mapper cannot store as a map (a list, a nested entity, another class) used to be stored as a list of strings such as `[k, System.Collections.Generic.List`1[System.Int32]]` and now throws `UnsupportedExpressionException` that names the type. (3) A whole `List<DateTime>` assigned to a property that declares a `DateTimeKind` or a `Format` is stored with the kind converted and the format applied, as the elements of a `Put` are since [#380](https://github.com/oproto/fluent-dynamodb/issues/380); a property with neither is unchanged. **Stored data:** an `L` of strings that 1.1.1 wrote was never readable as a dictionary and still is not. An update that assigns the dictionary again replaces it. Without a source of truth, `docs/reference/DataMigration.md` (section 4) has a job that rebuilds a `Dictionary<string, string>` from the old strings. The list operations (`Append`, `Prepend`, `SetAt`, `AppendRange`) are not changed. GitHub does not close the issue when this change merges (the default branch is `main`), close it by hand.
### Removed
- **Diagnostics `PROJ006` and `FDDB062` Removed** ([#301](https://github.com/oproto/fluent-dynamodb/issues/301)) — The descriptors were defined and never reported, so no build produced them. `PROJ006` (conflicting `[UseProjection]` attributes on one index) has no check: the first `[UseProjection]` found for an index is used, as the attribute documentation says. `FDDB062` (a projection used in a write) is the compiler error `CS1503` or `CS0311`, because `Put`, `Update` and `Delete` take entities. The two pages and their tests are removed. A `NoWarn` or `#pragma` for either code has no effect and can be deleted.
- **BREAKING:** `JsonBlobAttribute.InlineThreshold` Removed, and Documentation of `AutoExternalBlobThreshold`, `ExternalBlobBucket` and `ExternalBlobKeyPrefix` Removed ([#309](https://github.com/oproto/fluent-dynamodb/issues/309)). `JsonBlobAttribute.InlineThreshold` (`int?`) is deleted. Nothing read it: neither the source generator nor the runtime looked at the value, so `[JsonBlob(InlineThreshold = ...)]` never moved a value out of the item, and there was no diagnostic. Code that sets it now fails to compile (CS0246 on the named argument). Migration: delete the `InlineThreshold = ...` argument; stored data does not change, and a property with `[BlobStorage]` is stored externally while one without it is stored inline, as before. `docs/advanced-topics/FieldLevelSecurity.md` and `Oproto.FluentDynamoDb.Encryption.Kms/README.md` showed `AwsEncryptionSdkOptions.AutoExternalBlobThreshold`, `ExternalBlobBucket` and `ExternalBlobKeyPrefix` under "Automatic External Storage". Those three members never existed, so code that used them never compiled, and none of the four settings ever had an effect. Automatic external storage is not provided. `[Encrypted]` together with `[BlobStorage]` does not compile yet ([#280](https://github.com/oproto/fluent-dynamodb/issues/280)).
- **BREAKING:** `[BlobReference]` Attribute, `BlobProvider` Enum and `LogEventIds.ConvertingBlobReference` removed ([#253](https://github.com/oproto/fluent-dynamodb/issues/253)). `BlobReferenceAttribute` and the `BlobProvider` enum (used only by that attribute) are deleted from `Oproto.FluentDynamoDb.Attributes`, and so is the unused log event id constant `LogEventIds.ConvertingBlobReference` (2050; no other event id changes). The attribute did nothing: the source generator never processed it, so a property that carried it was stored inline as a plain attribute, with no S3 upload and no diagnostic, and a large value could exceed the 400 KB item limit at runtime. Code that uses `[BlobReference]` now fails to compile (CS0246). Migration: `[BlobReference(BlobProvider.S3)] public byte[] Data { get; set; }` becomes `[BlobStorage] public BlobData<byte[]> Data { get; set; } = default!;`, with the provider registered through `FluentDynamoDbOptions.WithBlobStorage(...)`. Items written earlier hold the value inline, not an S3 reference; see Scenario 4 in `docs/reference/AdvancedTypesMigration.md` for moving inline data into blob storage.
- **BREAKING: `WithEncryptionContext(...)` on the Request Builders** ([#276](https://github.com/oproto/fluent-dynamodb/issues/276)) — The six `EncryptionExtensions.WithEncryptionContext` overloads (Put, Get, Query, Update, Delete, Scan) and the class `EncryptionExtensions` are removed. They stored the value in a private `AsyncLocal` that nothing read, so they never changed the `FieldEncryptionContext.ContextId` that the encryptor receives, and no code can have depended on an effect. Migration: `builder.WithEncryptionContext("tenant")` becomes `DynamoDbOperationContext.EncryptionContextId = "tenant"` before the call; the ambient id reaches the encryptor on writes and on reads.
- **BREAKING: `ProjectionExpression` on Generated Projections and KeysOnly Records** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — Replaced by `ProjectedAttributeNames`, see above. Migration: `X.ProjectionExpression` becomes `X.ProjectedAttributeNames`; do not pass it to an index constructor.
- **BREAKING: `DynamoDbIndex(IDynamoDbTable, string, string)` and the Optional Third Parameter of `DynamoDbIndex<T>`** ([#258](https://github.com/oproto/fluent-dynamodb/issues/258), [#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — An index no longer applies a projection string of its own. `new DynamoDbIndex(this, "StatusIndex", "id, amount")` becomes `new DynamoDbIndex(this, "StatusIndex")`, and `new DynamoDbIndex<T>(this, "idx", T.ProjectionExpression)` becomes `new DynamoDbIndex<T>(this, "idx")`. Choose the projection per query: a projection type (`Query<Summary>()`, or `[UseProjection]` on the index) or `.WithProjection(...)` on the query, which is sent verbatim (use `WithAttribute` for reserved words). The two-argument constructors are unchanged.

- **BREAKING: `ProjectionValidationException` Deleted** ([#264](https://github.com/oproto/fluent-dynamodb/issues/264)) — The exception type `Oproto.FluentDynamoDb.Mapping.ProjectionValidationException` is removed, together with its mapping in `DynamoDbErrors.FromException`. No library code throws it: its only factory, `GsiProjectionMismatch`, had no caller, and the projection query terminals do not catch it. Code that catches it (a catch block that can never run today) must be deleted, and `DynamoDbErrors.FromException` no longer returns a `ProjectionValidationError` for any exception. The public `ProjectionValidationError` class in `Oproto.FluentDynamoDb.FluentResults` is unchanged. The documentation claim that a query with a wrong projection type throws it was wrong and is removed.
## [1.1.1] - 2026-09-06

### Fixed

- **Typed Convenience Overloads for Constant Sort Keys** — The source generator now correctly omits constant key parameters from typed convenience overloads when an entity has a `[Computed]` partition key and a constant sort key (expression-body or read-only auto-property). Previously, the typed overloads for `Get`, `Delete`, `Update`, and `ConditionCheck` incorrectly included the constant SK as a `string sK` parameter and delegated to 2-argument raw methods that don't exist, producing CS7036 and CS1503 compilation errors. The fix adds `IsConstantKey` guards in `OverloadParameterResolver` (parameter list construction) and `TableGenerator` (delegation argument construction). Also added missing constant-key handling to the `ConditionCheck` raw method generation, which was the only CRUD operation that lacked it.

## [1.1.0] - 2026-09-02

### Added

- **Compound Key Discrimination (FDDB104)** — The source generator now automatically resolves same-score discriminator overlaps between entities on the same table by inspecting cross-key `DerivedDiscriminatorPattern` values. When two entities share an identical discriminator pattern on one key (e.g., both have `CAP#*` on the sort key), the generator checks whether their partition key patterns differ. If they do, it promotes both entities to a compound discriminator check (primary key match AND sort key match) in the generated `MatchesEntity` method, suppresses the previously-emitted FDDB102/DISC004 diagnostics, and emits a new FDDB104 info diagnostic confirming the resolution. This eliminates false overlap warnings in single-table designs where entities are distinguished by the combination of PK and SK prefixes.

- **Internal-Segment Compound Discrimination** — Extended compound key discrimination to resolve same-prefix entity pairs where one entity's original Complex pattern contains a distinguishing internal segment. For example, `TENANT#*#ROLE#*` and `TENANT#*` both reduce to the same prefix `TENANT#*`, but the `#ROLE#` segment in the Complex pattern can now be used as a positional `IndexOf`-based compound constraint to disambiguate the pair. The Complex entity receives a positive constraint (`IndexOf("#ROLE#", 7) >= 0`) and the simpler entity receives a negated exclusion guard. This also handles dual-Complex pairs with different internal segments (e.g., `TENANT#*#ROLE#*` vs `TENANT#*#DEPT#*`) and bare-separator patterns (e.g., `CAP#*#*` vs `CAP#*`). All internal-segment constraints use positional `IndexOf(literal, offset)` instead of `Contains(literal)` to prevent false matches from coincidental substring presence in wildcard values within the prefix portion.

- **Constant Key Detection** - The source generator now detects key properties (`[PartitionKey]`/`[SortKey]`) that return a fixed compile-time string value via expression-body (`=>`) or read-only auto-property syntax. Detected constant keys propagate through the entire generation pipeline:
  - **Auto-discriminator derivation**: Constant keys automatically derive an `ExactMatch` discriminator pattern — no manual `DiscriminatorProperty`/`DiscriminatorValue` needed
  - **Keys class simplification**: Constant keys get parameterless static properties (e.g., `Customer.Keys.Sk` returns `"PROFILE"`); composite `Key()` accepts only variable parameters
  - **Convenience method simplification**: `Get`, `Delete`, and `Update` methods omit constant key parameters — the constant is injected internally
  - **Serialization**: `ToDynamoDb` emits the constant value directly without reading from the entity instance
  - **Deserialization validation**: `FromDynamoDb` validates incoming values match the expected constant, logging warnings on mismatch or missing attributes
  - **Update model exclusion**: Constant key properties are excluded from generated update models
  - **New diagnostics**: FDDB120 (constant+computed conflict), FDDB121 (constant+prefix conflict), FDDB122 (extracted from constant), FDDB123 (empty constant value)

  **Expression-body syntax:**
  ```csharp
  [DynamoDbTable("Customers")]
  public partial class Customer
  {
      [PartitionKey(Prefix = "CUSTOMER")]
      [DynamoDbAttribute("pk")]
      public string CustomerId { get; set; } = string.Empty;

      [SortKey]
      [DynamoDbAttribute("sk")]
      public string Sk => "PROFILE";  // Constant key
  }

  // Generated Keys class:
  Customer.Keys.Sk                  // "PROFILE" (parameterless)
  Customer.Keys.Key("cust-123")    // ("CUSTOMER#cust-123", "PROFILE")

  // Simplified convenience methods:
  var customer = await table.Customers.Get("cust-123").GetItemAsync();
  ```

  **Read-only auto-property syntax:**
  ```csharp
  [DynamoDbTable("Config")]
  public partial class AppConfig
  {
      [PartitionKey]
      [DynamoDbAttribute("pk")]
      public string Pk { get; } = "APP_CONFIG";  // Constant key
  }
  ```

- **Per-Property Key Alias Support for Field-Level Encryption** - Different encrypted properties on the same entity can now use different KMS keys based on data classification.
  - `[Encrypted(KeyAlias = "...")]` attribute property specifies the key alias for a property (e.g., `"pii"`, `"financial"`)
  - `FieldEncryptionContext.KeyAlias` carries the alias through the encryption pipeline to the resolver
  - `DefaultKmsKeyResolver` accepts a new optional `aliasKeyMap` constructor parameter mapping aliases to KMS key ARNs
  - Resolution priority: alias map → context map → default key
  - `FieldEncryptionException` now includes `KeyAlias` for diagnostics in multi-key scenarios

  **Usage:**
  ```csharp
  [DynamoDbTable("Customers")]
  public partial class Customer
  {
      [Encrypted(KeyAlias = "pii")]
      [DynamoDbAttribute("ssn")]
      public string Ssn { get; set; } = string.Empty;

      [Encrypted(KeyAlias = "financial")]
      [DynamoDbAttribute("accountNumber")]
      public string AccountNumber { get; set; } = string.Empty;
  }

  var resolver = new DefaultKmsKeyResolver(
      defaultKeyId: "arn:aws:kms:us-east-1:123456789:key/default",
      aliasKeyMap: new Dictionary<string, string>
      {
          ["pii"] = "arn:aws:kms:us-east-1:123456789:key/pii-key",
          ["financial"] = "arn:aws:kms:us-east-1:123456789:key/financial-key"
      });
  ```

- **Named Blob Providers** - Support for registering multiple blob storage providers by name, enabling entities with properties stored across different blob backends (e.g., images in one S3 bucket, documents in another).
  - `FluentDynamoDbOptions.WithBlobStorage(string name, IBlobStorageProvider provider)` registers a named provider in the immutable options instance (follows existing copy-on-write pattern)
  - `FluentDynamoDbOptions.GetBlobProvider(string? name)` resolves a provider by name, or the default provider when null/empty — throws `InvalidOperationException` with diagnostic messages listing available providers on misconfiguration
  - `[BlobStorage(Provider = "name")]` attribute property specifies which named provider a property uses; omitting `Provider` continues to use the default provider
  - Source generator emits per-property `GetBlobProvider` calls in generated hydrator and mapper code, resolving each blob-annotated property's provider independently at runtime
  - Clear error messages when named providers are misconfigured: includes the requested name, lists all available registered providers, and suggests the correct `WithBlobStorage` call
  - Full backwards compatibility: existing `[BlobStorage]` usage without `Provider` continues to work unchanged — resolves to the default provider via `GetBlobProvider(null)`

  **Migration — single-provider (unchanged):**
  ```csharp
  var options = new FluentDynamoDbOptions()
      .WithBlobStorage(new S3BlobProvider(defaultBucket));
  ```

  **Migration — multi-provider (new):**
  ```csharp
  var options = new FluentDynamoDbOptions()
      .WithBlobStorage(new S3BlobProvider(defaultBucket))           // default
      .WithBlobStorage("images", new S3BlobProvider(imageBucket))   // named: images
      .WithBlobStorage("documents", new S3BlobProvider(docBucket)); // named: documents

  // Entity usage:
  [BlobStorage]                      // uses default provider
  public byte[] Avatar { get; set; }

  [BlobStorage(Provider = "images")]  // uses "images" provider
  public byte[] Photo { get; set; }

  [BlobStorage(Provider = "documents")] // uses "documents" provider
  public byte[] Contract { get; set; }
  ```

- **Computed Field Update Model Redesign** - The source generator now excludes non-updatable properties (partition keys, sort keys, extracted properties of keys, and source properties of key-based computed fields) from generated update model classes, converting runtime errors into compile-time errors. Non-key computed fields and their source properties are included in the update model, enabling a source-property-based update path where setting all source properties triggers automatic recomputation of the concatenated computed field value. Three new runtime diagnostics enforce correctness: FDDB071 (source properties must be assigned constant/local values), FDDB072 (all source properties must be specified), and FDDB073 (cannot mix direct and source-based assignment). Each computed field is validated independently, and backwards compatibility is preserved for all existing non-key non-computed property updates.

- **Typed Parameter Convenience Overloads for Computed Keys** - The source generator now produces additional Get, Delete, Update, and ConditionCheck overloads for entities with computed keys that have two or more source properties. These overloads accept individual source property components as typed parameters (e.g., `table.Events.Get(2024, 12, 25, "EVT#christmas")`) and internally delegate to `Entity.Keys.Pk(...)` / `Entity.Keys.Sk(...)`, eliminating the need to manually compose key strings before every CRUD operation. Parameter types match the declared source property types (int, DateTime, Guid, enums, etc.) for full compile-time type safety. Table-level overloads are also generated where applicable.

- **KeyInputMode Enum and Automatic Key Prefix Application** - New `KeyInputMode` enum (`Default`, `Auto`, `Value`, `Raw`) that controls how key values are interpreted before being sent to DynamoDB operations. `Auto` mode intelligently detects whether a prefix is already applied; `Value` mode always prepends; `Raw` mode passes through unchanged.
  - `FluentDynamoDbOptions.DefaultKeyInputMode` property (defaults to `KeyInputMode.Auto`) and `UseKeyInputMode(mode)` fluent configuration method for setting the global default key interpretation strategy
  - `KeyInputMode mode = KeyInputMode.Default` optional parameter on generated Get, Delete, Update, ConditionCheck, GetAsync, and DeleteAsync accessor methods when the entity has a string key with a configured prefix
  - The source generator now emits `ToDynamoDb` code that automatically applies configured key prefixes to partition key and sort key values during Put serialization, using `KeyPrefixHelper.ApplyKeyPrefix` with the resolved `KeyInputMode` — this eliminates the most common source of bugs for new users who previously had to manually call `Entity.Keys.Pk(value)` before Put operations
  - `PutItemRequestBuilder` exposes a new `WithKeyMode(KeyInputMode)` builder method for per-operation overrides
  - `IAsyncEntityHydrator<TEntity>` gains a new `SerializeAsync` overload accepting `KeyInputMode` for entities with encrypted or blob properties

- **Auto-Derivation of Discriminator Patterns from Key Formats** - The source generator now automatically derives discriminator patterns from key format strings at compile time. When a key property has a prefix (e.g., `[SortKey(Prefix = "ORDER")]`), the normalized format `"ORDER#{0}"` is transformed into the discriminator pattern `"ORDER#*"` by replacing placeholders with wildcards. This eliminates the need to manually specify `DiscriminatorPattern` in most single-table designs. Sort key patterns are preferred over partition key patterns for entity discrimination. Existing explicit discriminators are never overridden — backwards compatibility is fully preserved.

- **Computed Field Format Specifier Support** - Computed key format string placeholders now support .NET format specifiers (e.g., `{0:yyyy-MM-dd}`, `{0:D4}`). All code paths (Keys builder, Put mapper, Update recomputation) correctly pass typed values to `string.Format` when format specifiers are present, and use `CultureInfo.InvariantCulture` to ensure deterministic, locale-independent output.

- **Source Property `DynamoDbAttribute.Format` Fallback in Computed Fields** - The source generator now automatically injects a source property's `DynamoDbAttribute.Format` value into computed format string placeholders that lack an explicit format specifier. This eliminates the need to repeat format information in the computed format string when the source property already declares its format.

  ```csharp
  // Source property declares its format:
  [DynamoDbAttribute("eventDate", Format = "yyyy-MM-dd")]
  public DateOnly EventDate { get; set; }

  // Computed field without explicit format specifier — source Format is injected automatically:
  [Computed("EventDate", "Category")]  // Effective format: "{0:yyyy-MM-dd}#{1}"
  public string Sk { get; set; } = string.Empty;

  // Explicit format specifier takes precedence over source property Format:
  [Computed("EventDate", "Category", Format = "{0:MM/dd/yyyy}#{1}")]  // Uses MM/dd/yyyy, not yyyy-MM-dd
  public string Sk { get; set; } = string.Empty;
  ```

- **`FluentDynamoDbSchemaVersionAttribute` Assembly-Level Attribute** - New `[assembly: FluentDynamoDbSchemaVersion(major, minor)]` attribute that declares which source generator schema version a consumer assembly targets. Schema versions are independent of the NuGet package version — multiple package versions may support the same schema version. Consumers upgrade generated code shapes at their own pace by bumping their declared version. The current schema version is 1.0. Usage:
  ```csharp
  [assembly: FluentDynamoDbSchemaVersion(1, 0)]
  ```
  Seven new diagnostics enforce the versioning contract:
  - `FDDB110` (Warning): Assembly does not declare a schema version — defaults to 1.0
  - `FDDB111` (Error): Declared version is older than the minimum supported — generation halted
  - `FDDB112` (Error): Declared version is newer than the current — package update required
  - `FDDB113` (Info): Declared version is supported but not current — upgrade available
  - `FDDB114` (Error): Major version must be at least 1
  - `FDDB115` (Error): Minor version must be at least 0
  - `FDDB116` (Error): Multiple schema version attributes detected — generation halted

- **Centralized Diagnostics Reference with helpLinkUri** - Added `docs/diagnostics/` directory with structured documentation for all diagnostic codes across five prefix groups (DYNDB, FDDB, PROJ, DISC, SEC). Each `DiagnosticDescriptor` now includes a `helpLinkUri` pointing to `https://fluentdynamodb.dev/diagnostics/{CODE}`, making diagnostic codes clickable in IDE error lists. Per-code pages include severity, message format, description, triggering example, and fix.

- **New Compile-Time Diagnostics** - Added 13 new diagnostics for improved developer experience:
  - `FDDB090` (Error): Format placeholder count mismatch in `[Computed]` format string
  - `FDDB100` (Error): Key prefix conflicts with explicit computed format
  - `FDDB101` (Error): Explicit discriminator pattern conflicts with derived pattern
  - `FDDB102` (Warning): Overlapping auto-derived discriminator patterns
  - `FDDB103` (Info): Redundant explicit discriminator
  - `FDDB104` (Info): Compound promotion resolved a same-score overlap
  - `FDDB120` (Error): Constant key + computed conflict
  - `FDDB121` (Error): Constant key + prefix conflict
  - `FDDB122` (Error): Extracted from constant key
  - `FDDB123` (Error): Empty constant key value
  - `FDDB125` (Warning): Computed key with redundant prefix
  - `FDDB126` (Error): Read-only key property with non-const reference

### Changed

- **BREAKING: `IKmsKeyResolver` Interface — Async with Key Alias Support** - The `IKmsKeyResolver` interface has been converted from synchronous to asynchronous. The `ResolveKeyId(string? contextId)` method is removed and replaced by `ResolveKeyIdAsync(string? contextId, string? keyAlias = null, CancellationToken cancellationToken = default)` returning `Task<string>`. This enables non-blocking key resolution from external sources (databases, vaults, APIs) and adds per-property key differentiation via the new `keyAlias` parameter. All existing implementations must be updated.

  **Migration — custom `IKmsKeyResolver` implementations:**
  ```csharp
  // Before
  public class MyKeyResolver : IKmsKeyResolver
  {
      public string ResolveKeyId(string? contextId)
      {
          return LookupKey(contextId);
      }
  }

  // After
  public class MyKeyResolver : IKmsKeyResolver
  {
      public async Task<string> ResolveKeyIdAsync(
          string? contextId,
          string? keyAlias = null,
          CancellationToken cancellationToken = default)
      {
          return await LookupKeyAsync(contextId, keyAlias, cancellationToken);
      }
  }
  ```

  **Migration — `DefaultKmsKeyResolver` construction:**
  ```csharp
  // Before
  var resolver = new DefaultKmsKeyResolver("arn:aws:kms:...:key/default",
      new Dictionary<string, string> { ["tenant-1"] = "arn:aws:kms:...:key/t1" });

  // After (existing usage works unchanged, new aliasKeyMap parameter is optional)
  var resolver = new DefaultKmsKeyResolver("arn:aws:kms:...:key/default",
      contextKeyMap: new Dictionary<string, string> { ["tenant-1"] = "arn:aws:kms:...:key/t1" },
      aliasKeyMap: new Dictionary<string, string> { ["pii"] = "arn:aws:kms:...:key/pii" });
  ```

- **BREAKING: Computed Key Construction via Unified `Pk(...)`/`Sk(...)` Methods** — Computed keys with multiple source properties are now constructed through the same `Pk(...)` and `Sk(...)` methods that handle prefix keys. The method signature accepts typed parameters matching the source property types and applies the format string internally.

- **BREAKING: Typed Get/Delete/Update Overloads Delegate to `Keys.Pk(...)`/`Keys.Sk(...)`** — Generated typed convenience overloads for Get, Delete, and Update operations now delegate to `Keys.Pk(...)` / `Keys.Sk(...)` instead of `Keys.BuildPk(...)` / `Keys.BuildSk(...)`. No change is required for consumers using the typed overloads directly — they continue to accept the same typed parameters.

  **Migration Guide:**

  | Before | After |
  |--------|-------|
  | `Entity.Keys.BuildPk(a, b)` | `Entity.Keys.Pk(a, b)` |
  | `Entity.Keys.BuildSk(a, b)` | `Entity.Keys.Sk(a, b)` |
  | `Entity.Keys.Key(pk, sk)` | Use `Pk(...)` and `Sk(...)` separately |

  **Examples:**
  ```csharp
  // Before
  var pk = Event.Keys.BuildPk(2024, 12, 25);
  var sk = Invoice.Keys.BuildSk("INV-001");
  var (pk, sk) = Customer.Keys.Key("cust-123");

  // After
  var pk = Event.Keys.Pk(2024, 12, 25);
  var sk = Invoice.Keys.Sk("INV-001");
  var pk = Customer.Keys.Pk("cust-123");
  var sk = Customer.Keys.Sk;  // constant key — no change needed
  ```

- **ComputedFieldMetadata Format Normalization** - `ComputedFieldMetadata` now uses a single `Format` property (pre-compiled .NET composite format string) instead of `Separator`, `Prefix`, and `PrefixSeparator` for runtime computed field recomputation. The source generator translates all computed field configurations into a format string at compile time, and all runtime paths (Put, Keys, Update) now use `string.Format(format, values)` exclusively. This is a non-breaking change for consumers — the user-facing `ComputedAttribute` API is unchanged.

- **Example Projects Modernized** - Updated all 11 example projects to demonstrate recently added features. Changes are non-breaking — existing DynamoDB data shapes and runtime behavior are preserved.
  - Removed explicit `DiscriminatorProperty`/`DiscriminatorPattern`/`DiscriminatorValue` from multi-entity table entities — discriminators are now auto-derived from key prefixes by the source generator
  - Adopted auto key mode for Put operations — entity properties are now set to raw values with prefixes applied automatically during serialization
  - Added `[Encrypted(KeyAlias = "...")]` per-property key aliases to EncryptionDemo
  - Added named blob provider properties to S3BlobDemo with multi-provider registration
  - Added `KeyInputModeSamples.cs`, `TypedOverloadSamples.cs`, and `ComputedFieldUpdateSamples.cs` to OperationSamples
  - Added `[assembly: FluentDynamoDbSchemaVersion(1, 0)]` to all example projects

- **InvoiceManager Example: Multi-Level Menu Navigation** — Refactored the InvoiceManager example from a flat menu to a hierarchical three-level menu: Main → Customer → Invoice. Also added Delete Line Item and Update Line Item operations demonstrating typed convenience method overloads.

### Removed

- **BREAKING: `BuildPk()`/`BuildSk()` Methods from Generated Keys Class** — The `BuildPk(...)` and `BuildSk(...)` methods are removed from the source-generated `Keys` class. Computed key construction now happens via the unified `Pk(...)` and `Sk(...)` methods, which handle both prefix-based and computed key construction.

- **BREAKING: `Key()` Composite Method from Generated Keys Class** — The `Key()` method that returned a tuple of `(pk, sk)` is removed. Use `Pk(...)` and `Sk(...)` independently.

- **BREAKING: Passthrough `Pk(string)`/`Sk(string)` Methods for Bare Keys** — Single-parameter passthrough methods that simply returned the input unchanged (no prefix, no computed format) are no longer generated. These methods added no value and confused the API surface.

- **IBlobStorageProvider Parameter Overloads from EntityExecuteAsyncExtensions** — Removed all legacy terminal method overloads that accept an explicit `IBlobStorageProvider` parameter. These overloads predated the options-based configuration and carried known bugs (broken `PutAsync` for encrypted entities, null-safety mismatches, parallel hydration instead of sequential). The following methods were removed:
  - `GetItemAsync<T>(GetItemRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `ToListAsync<T>(QueryRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `ToListAsync<T>(ScanRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `ToCompositeEntityListAsync<T>(QueryRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `ToCompositeEntityListAsync<T>(ScanRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `ToCompositeEntityAsync<T>(QueryRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `ToCompositeEntityAsync<T>(ScanRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `PutAsync<T>(PutItemRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `WithItemAsync<T>(PutItemRequestBuilder<T>, T, IBlobStorageProvider, CancellationToken)`

- **IBlobStorageProvider Parameter Overloads from FluentResultsExtensions** — Removed all `Result<T>`-returning wrappers that accept an explicit `IBlobStorageProvider` parameter:
  - `GetItemAsyncResult<T>(GetItemRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `ToListAsyncResult<T>(QueryRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `ToListAsyncResult<T>(ScanRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`
  - `PutAsyncResult<T>(PutItemRequestBuilder<T>, IBlobStorageProvider, CancellationToken)`

  **Migration:** Configure the blob storage provider at table construction time via `FluentDynamoDbOptions` instead of passing it per-call:

  ```csharp
  // Before (removed)
  var user = await table.Users.Get(userId).GetItemAsync(blobProvider);
  await table.Users.Put(user).PutAsync(blobProvider);

  // After (use options-based configuration)
  var options = new FluentDynamoDbOptions().WithBlobStorage(blobProvider);
  var table = new MyTable(client, "TableName", options);

  // All terminal methods resolve the provider automatically
  var user = await table.Users.Get(userId).GetItemAsync();
  await table.Users.Put(user).PutAsync();
  ```

- **Separator, Prefix, PrefixSeparator from ComputedFieldMetadata** - Removed `Separator` (string), `Prefix` (string?), and `PrefixSeparator` (string?) properties from `ComputedFieldMetadata`. These are replaced by the single `Format` property. This is an internal breaking change with no impact on the user-facing `ComputedAttribute` API — existing entity configurations using `Separator`, `Prefix`, and `Format` continue to work identically.

### Fixed

- **`Extract{Property}Components()` and `FromDynamoDb` Hydration Use Correct Split Index for Format-String Computed Keys** — `Extract{Property}Components()` and `FromDynamoDb` hydration now use the correct split index for entities with `[Computed(..., Format = "...")]` format strings containing constant literal segments — previously used the placeholder index `{N}` directly as the `parts[]` array index, which returned constant segments instead of variable values.

- **Wildcard `*` in Complex Key Patterns Enforces "One or More Characters" Semantics** — The `*` of a complex key pattern needs at least one character where it is next to a part that is also written inside the first part of the pattern, such as the second `#` of `ORDER#*#*` — values with trailing separators (e.g., `"ORDER#123#"`) or an empty wildcard there (e.g., `"ORDER##LINE1"`) are rejected by the `IndexOf` positional checks in `GenerateComplexPatternCheck` and `GenerateComplexExclusionCheck`. Elsewhere a wildcard may match no text (`INVOICE##LINE#1` matches `INVOICE#*#LINE#*`). The rules for every place are in [Discriminator Pattern Matching](docs/reference/DiscriminatorPatternMatching.md).

- **Complex Pattern Exclusion Produces Tautological Contains Check for Bare Separators** — Fixed `PatternOverlapAnalyzer.CreateExclusionPattern()` generating a `Contains("#")` exclusion guard when a Complex-strategy pattern like `"CAP#*#*"` overlaps with a simpler `"CAP#*"` StartsWith pattern. The `Contains("#")` check is always true for any value that already passes `StartsWith("CAP#")`, causing the less-specific entity's `MatchesEntity` to return `false` for all items. The fix replaces bare separator segments with positional `IndexOf(separator, prefixLength)` checks.

- **Read-Only Key Properties With Non-Const References Generate Uncompilable Code (FDDB126)** - Fixed the source generator silently producing uncompilable `entity.Sk = attrValue.S;` assignments in `FromDynamoDb()` when a key property uses expression-body (`=>`) or read-only auto-property (`{ get; }`) syntax referencing a non-compile-time-constant value. The fix introduces diagnostic FDDB126 (Error), adds `PropertyModel.IsReadOnlyKeyProperty` flag, and guards `MapperGenerator` against generating assignments or serialization for these properties.

- **Non-String Key Types With Prefix Generate Non-Compilable Code** - Fixed the source generator's `MapperGenerator.GenerateKeyPrefixApplication` emitting code that passes non-string key property values (enum, DateTime, Guid, numeric types) directly to `KeyPrefixHelper.ApplyKeyPrefix(string, ...)` without first converting them to a string.

- **DYNDB023 False Positives for Enum, Extracted, and Unmapped Properties** - Fixed the `DYNDB023` performance diagnostic incorrectly firing on properties that are not complex nested DynamoDB types. Enum properties, `[Extracted]` properties, and properties without a `[DynamoDbAttribute]` now skip performance validation.

- **Typed Overload Not Generated for Single-Source Computed Keys** - Fixed `ComputedOverloadEligibility.QualifiesForTypedOverload` requiring `SourceProperties.Length >= 2`, which incorrectly rejected computed keys with a single non-string source property (e.g., `DateTime`).

- **BlobData\<T\> Internal Methods Inaccessible from Generated Code in External Assemblies** - Fixed the source generator emitting calls to `internal` BlobData\<T\> methods that caused CS1061/CS0117 compile errors in external consuming assemblies (NuGet consumers). Introduced a public `BlobDataOperations` helper class (hidden from IntelliSense) and updated the generator to emit calls to the public helpers instead.

- **Compound Discrimination Prefix Subsumption, ExactMatch vs Complex, and Spurious FDDB102** — Fixed three related bugs in the source generator's discriminator analysis: (1) `CompoundPromotionPass` now detects prefix subsumption and adds exclusion guards. (2) `PatternOverlapAnalyzer.ExactValueMatchesPattern` no longer returns `true` unconditionally for Complex patterns. (3) `PatternOverlapAnalyzer.Analyze` now defers FDDB102 emission for different-score auto-derived pairs until after the tautological exclusion check.

- **FDDB110 Warning Emitted Spuriously in Transitive Projects** - Fixed the source generator unconditionally running schema version detection on every compilation where it was loaded, even when no DynamoDB entities or projections were present. Projects that only transitively reference `Oproto.FluentDynamoDb` no longer receive the spurious FDDB110 warning.

- **Update Method Parameter Ordering Breaks Backwards Compatibility** - Fixed the generated `Update()` method signatures placing `KeyInputMode mode` before `KeyCondition keyCondition` in the parameter list. The parameter order is now `KeyCondition` first, `KeyInputMode` second, consistent with the generated `DeleteAsync` convenience methods.

- **Multi-Computed-Field-Target Data Loss** - Fixed `PropertyMetadata.ComputedFieldTarget` silently discarding all but the first computed field target when a source property contributes to multiple non-key computed fields. Renamed and retyped to `ComputedFieldTargets` (`string[]?`).

- **Discriminator Regex Not Matching `{N:format}` Placeholders** - Fixed `EntityAnalyzer.DeriveDiscriminatorPattern` using a regex that only matched simple `{N}` placeholders, causing format specifier placeholders like `{0:yyyy-MM-dd}` to be left as literal text in the derived discriminator pattern.

- **False FDDB090 Diagnostics with Format Specifiers** - Fixed `EntityAnalyzer.ValidateComputedKeyFormat` incorrectly counting placeholders when format specifiers were present. The validator now extracts the numeric index portion before the first colon.

- **Keys Builder Pre-Stringification Ignoring Format Specifiers** - Fixed `KeysGenerator` unconditionally pre-stringifying all source property values via `GetValueExpression()` before passing them to `string.Format`, preventing `IFormattable` implementations from applying format specifiers.

- **Update Recomputation Pre-Stringification Ignoring Format Specifiers** - Fixed `UpdateExpressionTranslator` unconditionally calling `.ToString()` on source property values before passing them to `string.Format` during computed field recomputation.

### Documentation

- **SonarQube S6966 False Positive in Transaction Composition** - Documented a known SonarQube/SonarCloud false positive where rule S6966 ("Awaitable method should be used") fires on each `.Add()` call inside `DynamoDbTransactions.Write`. Added troubleshooting entry with explanation and suppression guidance.

## [1.0.7] - 2026-06-23

### Fixed

- **`[RelatedEntity]` Generic Mapping Not Deserializing Items When `EntityType` Is Omitted** - Fixed the source generator emitting a TODO stub (`new ElementType()`) instead of calling `FromDynamoDb` when a `[RelatedEntity]` attribute does not explicitly specify `EntityType`. The framework now infers the entity type from the property's generic type parameter (e.g., `UserSubscription` from `List<UserSubscription>`) and generates proper deserialization calls. This affected `ToCompositeEntityAsync` returning collections with correct item counts but all-default property values. The fix applies to sync collection mapping, async collection mapping, and single entity mapping paths. Specifying `EntityType = typeof(T)` explicitly continues to work as before.

- **Complex-Type Collection Properties Not Deserialized in Multi-Item `FromDynamoDb` Path** - Fixed the source generator emitting a TODO stub for complex-type collection elements (e.g., `List<Address>` where `Address` is a `[DynamoDbEntity]`) during multi-item entity reconstruction. The generated code now properly deserializes Map AttributeValues via `FromDynamoDb` and handles List-of-Maps as a fallback, with try/catch error handling for graceful degradation. This only affected composite entities retrieved via `ToCompositeEntityAsync` that also had complex-type collection properties alongside `[RelatedEntity]` relationships.

## [1.0.6] - 2026-06-22

### Fixed

- **Extracted Property Type Conversion** - Fixed the source generator producing uncompilable code for `[Extracted]` properties with non-string types (enums, int, long, decimal, etc.). The `MapperGenerator.GenerateExtractedKeyLogic` method unconditionally assigned the raw `string` result of `Split()` without type conversion, causing CS0029 compile errors. The `KeysGenerator.GetExtractionExpression` method relied on a name-based `IsEnumType` heuristic that only matched type names containing "Status", "Type", "Kind", or "State" — enums with other names (e.g., `SnsSubscriptionTopic`) silently generated broken code. The fix adds a `PropertyModel.IsEnum` flag set from Roslyn semantic analysis (`ITypeSymbol.TypeKind == TypeKind.Enum`) and applies type-aware conversion (`Enum.Parse<T>()`, `int.Parse()`, etc.) in both code generation paths. The broken `IsEnumType` heuristic methods in both `KeysGenerator` and `MapperGenerator` have been removed.

- **DYNDB033 False Positive on Computed↔Extracted Bidirectional Mapping** - Fixed the source generator's `EntityAnalyzer` incorrectly reporting DYNDB033 "Circular dependency detected between computed properties" when `[Computed]` and `[Extracted]` attributes form a valid bidirectional mapping pattern on the same property pair. The `[Computed]` attribute operates on the write path (composing source properties into a key) while `[Extracted]` operates on the read path (decomposing the key back into components) — these cannot form a circular dependency. The fix removes the over-broad cross-check from `ValidateExtractedProperty`, relying on the existing DFS-based `ValidateComputedKeyCircularDependencies` which correctly catches genuine Computed→Computed cycles.

- **Non-String Key Accessor Compilation Errors** - Fixed the source generator producing uncompilable code for entities with non-string key types (enum, int, long, Guid, DateTime, DateOnly, TimeOnly, nullable value types) that have no prefix and are not computed. The generated accessor methods (Get, Update, Delete, ConditionCheck) and table-level key overloads now emit `.SetKey(k => { ... })` with inline `AttributeValue` construction instead of `.WithKey()` when the key parameter is a non-string type. This ensures the generated code compiles correctly by constructing the `AttributeValue` with the appropriate DynamoDB type (`N` for numerics, `S` for strings/enums/Guids/dates) and respecting `Format`, `DateTimeKind`, and nullable `.Value` accessor patterns. Entities with string keys, prefixed keys, or computed keys continue to use `.WithKey()` unchanged.

- **Tautological Exclusion Guard Detection** - Fixed the source generator's `PatternOverlapAnalyzer` silently generating contradictory `MatchesEntity` code when a computed exclusion guard is identical to the entity's own positive match criterion. This caused `MatchesEntity` to always return `false` for affected entities (e.g., a Contains-strategy entity `*#ROLE#*` overlapping with a Complex-strategy entity `USER#*#ROLE#*`). The fix adds compile-time detection via a new `DISC006` diagnostic error instead of generating unreachable code. Valid hierarchies (e.g., `USER#*` with `USER#*#ROLE#*`) are unaffected.

- **NuGet Package Including Examples Code** - Fixed the `Oproto.FluentDynamoDb/Examples/` folder being compiled into the library DLL and shipped in the NuGet package. Removed the folder entirely.

- **`ToCompositeEntityAsync` Fails to Populate `[RelatedEntity]` Collections on Encrypted Entities** - Fixed the generated multi-item `FromDynamoDbAsync(IList<...> items, ...)` overload discarding all items after index 0, causing `ToCompositeEntityAsync` to return entities with empty related collections when the parent entity has `[Encrypted]` or `[BlobReference]` properties. The fix:
  - Implements full composite assembly logic in the generated async multi-item method — primary entity identification via regex exclusion of `[RelatedEntity]` sort key patterns, async deserialization of matching related items via `await ChildEntity.FromDynamoDbAsync(...)`, and collection population
  - Adds `FromDynamoDbAsync<TSelf>(IList<...> items, ...)` as a static abstract member on `IDynamoDbEntity`, enabling `ToCompositeEntityAsync` to call the async multi-item path directly without hydrator routing
  - Generates a single-item `FromDynamoDbAsync(Dictionary<...> item, ...)` delegating method for non-encrypted entities, so parent composite assembly can uniformly call `ChildEntity.FromDynamoDbAsync(item, ...)` regardless of the child's encryption status
  - Routes `ToCompositeEntityAsync` through the async path unconditionally, eliminating the behavioral split between encrypted and non-encrypted parent entities
  - Child entities with `[Encrypted]` properties are now correctly decrypted during composite assembly regardless of the parent's encryption status

### Removed

- **Obsolete In-Project Examples** - Removed the `Oproto.FluentDynamoDb/Examples/` folder containing outdated manual entity/table implementations that predated the source generator. The canonical examples now live in the `examples/` solution folder and use the current source-generator patterns.
- **ManualTableImplementationTests** - Removed unit tests that depended on the deleted example classes. The underlying builder functionality is still covered by other tests.
- **Stale RealworldExample exclusion** - Cleaned up a `<Compile Remove="RealworldExample/**" />` entry in the csproj for a folder that no longer exists.

### Added

- **Most-Specific Pattern Matching for Overlapping Discriminators** - The source generator now automatically disambiguates overlapping discriminator patterns using compile-time specificity analysis. When multiple entities on the same table have patterns that could match the same value (e.g., `INVOICE#*` and `INVOICE#*#LINE#*`), the generator:
  - Computes a specificity score for each pattern by counting non-empty literal segments after splitting on `*`
  - Generates exclusion guards in the less-specific entity's `MatchesEntity` method to prevent it from claiming items that match a more-specific entity
  - Ensures `ExactMatch` discriminators always take precedence over wildcard patterns
  - Emits `DISC004` (Error) when two overlapping patterns have the same specificity score (ambiguous — developer must resolve)
  - Emits `DISC005` (Info) when overlapping patterns are automatically resolved by specificity ordering
  - Eliminates the need for a dedicated `entity_type` attribute in hierarchical sort key designs where parent/child entities share a common key prefix

### Improved

- **Discriminator Pattern Overlap Analysis** - Refined the `PatternOverlapAnalyzer` to perform structural analysis of literal segments for Contains and Complex patterns, eliminating false-positive DISC004 errors for common multi-entity table designs:
  - **Contains patterns** (`*literal*`) now use substring analysis instead of conservatively assuming overlap. Two Contains patterns only overlap if one literal is a substring of the other (e.g., `*#DEDUCTION#*` and `*#GARNISHMENT#*` are correctly identified as non-overlapping)
  - **Complex patterns** (multi-wildcard, e.g., `EMPLOYEE#*#DEDUCTION#*`) now use structural segment comparison. Same-structure patterns are non-overlapping if any corresponding segment pair is distinguishing (neither is a substring of the other)
  - **Cross-strategy Complex patterns** (Complex vs StartsWith/EndsWith/Contains) check whether all segments of the simpler pattern appear in the more complex pattern's text
  - Conservative behavior is preserved: when analysis is inconclusive (e.g., degenerate all-wildcard patterns), overlap is assumed to avoid false negatives
  - Common payroll/HR pattern (`EMPLOYEE#*#PAYRATE#*`, `EMPLOYEE#*#DEDUCTION#*`, `EMPLOYEE#*#GARNISHMENT#*`) now compiles cleanly without spurious DISC004 errors

### Fixed

- **`nameof()` and Compile-Time Constant Resolution in Attributes** - Fixed `EntityAnalyzer` silently ignoring `nameof()` expressions and `const` variables used as positional arguments in `[Computed]` and `[Extracted]` attributes. Both `ExtractComputedKeyAttributes()` and `ExtractExtractedKeyAttributes()` only matched `LiteralExpressionSyntax`, causing `nameof(Property)` (an `InvocationExpressionSyntax`) and const references (an `IdentifierNameSyntax`) to be skipped — resulting in empty `SourceProperties`, empty `SourceProperty`, or default `Index = 0`. The fix adds a `semanticModel.GetConstantValue()` fallback after the existing literal check, resolving any compile-time constant expression to its value while preserving the fast-path for string and integer literals.

- **Enum Type Validation in Source Generator** - Fixed `EntityAnalyzer.IsSupportedPropertyType()` incorrectly rejecting user-defined enum types with diagnostic DYNDB009 ("type not supported for DynamoDB mapping"). The downstream `MapperGenerator` already handled enum serialization correctly via `.ToString()` / `Enum.Parse<T>()`, but the validator's hardcoded type allowlist had no enum detection logic. The fix uses the Roslyn semantic model (`TypeKind.Enum`) to identify enum types — including nullable enums (`Status?`) — before the DYNDB009 check, allowing them to flow through to the mapper. Collections of enums (`List<Status>`, `HashSet<Status>`) were already accepted by the collection type check.

- **MatchesEntity Silent Item Drops** - Fixed the source-generated `MatchesEntity` method silently dropping legitimate items from Query, Scan, and Get results. The method used attribute-presence checks on ALL non-nullable properties as a heuristic for entity type discrimination, causing false negatives when any non-nullable property was missing from a DynamoDB item — even when the item legitimately belonged to that entity type. This affected empty collections (not persisted by DynamoDB), schema evolution (new properties added after items were written), and sparse writes (items written with partial attributes). The fix replaces the overly strict heuristic with a three-tier approach:
  - **Tier 1** (discriminator configured): Uses only the discriminator check (`DiscriminatorProperty`/`DiscriminatorValue`/`DiscriminatorPattern`) to determine entity type membership — no data attribute checks
  - **Tier 2** (single-entity table): Uses only key attribute presence (pk/sk) since no type discrimination is needed
  - **Tier 3** (multi-entity table without discriminator): Uses only key attribute presence, accepting the tradeoff of possible wrong-type hydration vs silent data loss
  - Also fixes the legacy `EntityDiscriminator` attribute name: the old code hard-coded `"EntityType"` but the actual DynamoDB attribute (as mapped by `DiscriminatorAnalyzer`) is `"entity_type"`
  - **Migration note**: Multi-entity tables that previously relied on the over-filtering behavior (non-key attribute checks acting as implicit type discrimination) should add explicit discriminator configuration via `DiscriminatorProperty`/`DiscriminatorValue` to maintain correct entity type filtering

## [1.0.5] - 2026-06-11

- **Missing GSI/LSI on Table Creation** - Fixed two bugs that prevented Global Secondary Indexes and Local Secondary Indexes from being provisioned during programmatic table creation:
  1. `IntegrationTestBase.CreateTableAsync<TEntity>()` manually constructed a `CreateTableRequest` without reading `metadata.Indexes`, so entities with GSIs/LSIs got tables without any secondary indexes. Now delegates to `TableCreator.CreateAsync()` which already handles indexes correctly.
  2. The source-generated multi-entity `CreateTableAsync` only used the default entity's metadata, omitting indexes from non-default entities. Now aggregates indexes from all entities sharing the table into a merged metadata before calling `TableCreator`.

## [1.0.4] - 2026-06-11

- **Bare Boolean Expression Translation** - Fixed `ExpressionTranslator` producing invalid DynamoDB syntax for bare boolean property access in filter and condition expressions. `!x.IsDeleted` generated `NOT (#attr0)` and `x.IsActive` generated just `#attr0` — neither is a valid DynamoDB condition. They now correctly translate to `#attr0 = :p0` with the appropriate BOOL value (false for negation, true for affirmative). Affects top-level booleans, booleans in compound AND/OR expressions, and nested boolean properties (e.g., `x.Settings.IsEnabled`).

## [1.0.3] - 2026-06-08

### Fixed

- **Encrypted Composite Entity Read Operations** - Fixed `NotSupportedException` on `ToCompositeEntityAsync` and `ToCompositeEntityListAsync` (Query/Scan) for entities with `[Encrypted]` properties. These methods called the sync multi-item `FromDynamoDb` stub directly instead of using the registered hydrator.

## [1.0.2] - 2026-06-07

### Fixed

- **Automatic Hydrator Registration** - Generated table constructors now auto-register hydrators for entities with `[Encrypted]` or blob storage properties. Previously, users had to manually call `DefaultEntityHydratorRegistry.Instance.Register{Entity}Hydrator()` before any Put/Get operations would work on encrypted entities. This is now handled automatically when the table is instantiated.

- **Encrypted Entity Read Operations** - Fixed `NotSupportedException` on `GetItemAsync`, `ToListAsync` (Query), and `ToListAsync` (Scan) for entities with `[Encrypted]` properties. These methods called the sync `FromDynamoDb` stub directly instead of using the registered hydrator for async deserialization. They now check the hydrator registry and use `HydrateAsync` when a hydrator is available.

- **Options Not Passed to Scan Builder** - The generated `Scan()` method on entity accessors and single-entity tables created a `ScanRequestBuilder` without passing `FluentDynamoDbOptions`. This meant the hydrator had no access to the configured `IFieldEncryptor` during deserialization, causing "no IFieldEncryptor is configured" errors on encrypted entities. All generated builder instantiations now pass options through.

- **Options Not Passed to ConditionCheck Builder** - The generated `ConditionCheck<T>()` method was not passing `FluentDynamoDbOptions` to the `ConditionCheckBuilder`. Fixed for consistency — ensures logger and future options are available.

- **Misleading FromDynamoDb Stub Error Messages** - The generated `FromDynamoDb` stub methods always reported "has blob reference properties" regardless of whether the entity used encryption-only or blob storage. Error messages now correctly identify the entity's actual requirements (encrypted, blob, or both).

### Changed

- **AWS Encryption SDK Updated to 5.0.0** - Updated `AWS.Cryptography.EncryptionSDK` from `[4.0.0,5.0.0)` to `[5.0.0,6.0.0)` and `AWSSDK.KeyManagementService` minimum from `4.0.0` to `4.0.9.4`. The 4.x Encryption SDK's internal `ComAmazonawsKms 1.0.0` package was built against AWSSDK v3 and is incompatible with AWSSDK v4. Version 5.0.0 uses `ComAmazonawsKms 2.0.0` which targets AWSSDK v4. Also adapted `CreateAwsKmsKeyring` calls to provide the now-required `KmsClient` parameter with region extracted from the key ARN.

## [1.0.1] - 2026-06-06

### Fixed

- **Encrypted Entity Put Operations** - Fixed `NotSupportedException` thrown when using `Put(entity)` on entities with `[Encrypted]` properties. Three code paths were eagerly calling the synchronous `ToDynamoDb()` stub instead of deferring serialization to async execution time via the hydrator pipeline:
  - Generated accessor `Put(entity)` method (e.g., `table.Users.Put(user)`)
  - Generated table-level `Put(entity)` shortcut (e.g., `table.Put(user)`)
  - `EntityExecuteAsyncExtensions.WithItem<T>()` (used by generic `table.PutAsync<TEntity>(entity)`)
  
  All three now correctly delegate to `PutItemRequestBuilder.WithItem(TEntity)` which detects encrypted entities and defers serialization to `PutAsync()` resolution via the hydrator registry.

## [1.0.0] - 2026-05-13

### Added

- **String CompareTo Support in Lambda Expressions** - Added support for `string.CompareTo()` method in lambda expressions for string range comparisons
  - Enables intuitive string comparison syntax: `x => x.SortKey.CompareTo("2024-01-01") >= 0`
  - Translates to DynamoDB comparison operators: `#attr >= :p0`
  - Supports all comparison operators: `>`, `>=`, `<`, `<=`, `==`, `!=`
  - Works in both key conditions and filter expressions
  
  **Usage:**
  ```csharp
  // String range query on sort key
  var orders = await table.Orders.Query()
      .Where(x => x.CustomerId == customerId && x.OrderDate.CompareTo("2024-01-01") >= 0)
      .ToListAsync();
  
  // Combined range (alternative to Between)
  var orders = await table.Orders.Query()
      .Where(x => x.CustomerId == customerId && 
             x.OrderDate.CompareTo("2024-01-01") >= 0 && 
             x.OrderDate.CompareTo("2024-12-31") <= 0)
      .ToListAsync();
  ```

- **DateOnly and TimeOnly Serialization** - Native serialization support for .NET 6+ `DateOnly` and `TimeOnly` types
  - **DateOnly Serialization**: Automatically serializes to ISO 8601 date format (`yyyy-MM-dd`) as DynamoDB string attribute
  - **TimeOnly Serialization**: Automatically serializes to ISO 8601 time format (`HH:mm:ss.fffffff`) as DynamoDB string attribute
  - **UpdateExpressionTranslator Support**: Both types work in lambda-based update and filter expressions
  - **Collection Support**: `List<DateOnly>` and `List<TimeOnly>` are fully supported
  - **Custom Format Strings**: Use `[DynamoDbAttribute(Format = "...")]` to specify custom formats
  - **Nullable Support**: `DateOnly?` and `TimeOnly?` handle null values correctly
  - **Round-Trip Consistency**: Serializing then deserializing produces equivalent values
  - _Requirements: 1.1-1.5, 2.1-2.5, 3.1-3.2, 4.1-4.4, 5.1-5.4_
  
  **Usage:**
  ```csharp
  [DynamoDbTable("Events")]
  public partial class Event
  {
      [PartitionKey]
      [DynamoDbAttribute("pk")]
      public string Pk { get; set; } = string.Empty;
      
      // Default ISO 8601 format: "2024-12-28"
      [DynamoDbAttribute("eventDate")]
      public DateOnly EventDate { get; set; }
      
      // Custom format: "12/28/2024"
      [DynamoDbAttribute("displayDate", Format = "MM/dd/yyyy")]
      public DateOnly DisplayDate { get; set; }
      
      // Default ISO 8601 format: "14:30:45.1234567"
      [DynamoDbAttribute("startTime")]
      public TimeOnly StartTime { get; set; }
      
      // Custom format: "2:30 PM"
      [DynamoDbAttribute("displayTime", Format = "h:mm tt")]
      public TimeOnly DisplayTime { get; set; }
      
      // Collections are supported
      [DynamoDbAttribute("availableDates")]
      public List<DateOnly> AvailableDates { get; set; } = new();
  }
  
  // Use in update expressions
  await table.Events.Update(eventId)
      .Set(x => new EventUpdateModel { EventDate = new DateOnly(2024, 12, 31) })
      .UpdateAsync();
  
  // Use in filter expressions
  var events = await table.Events.Query(x => x.Pk == pk)
      .WithFilter(x => x.EventDate > new DateOnly(2024, 1, 1))
      .ToListAsync();
  ```

- **IfNotExists with Arithmetic** - Support for combining `IfNotExists()` with arithmetic operations in update expressions
  - Enables counter patterns with non-zero default values: `x.Count.IfNotExists(100) + 1`
  - Generates DynamoDB expression: `SET #count = if_not_exists(#count, :default) + :increment`
  - Supports both addition and subtraction operators
  - Works with all numeric types (int, long, decimal, etc.)
  
  **Usage:**
  ```csharp
  // Initialize counter to 100 if missing, then increment
  await table.Users.Update(userId)
      .Set(x => new UserUpdateModel { Count = x.Count.IfNotExists(100) + 1 })
      .UpdateAsync();
  
  // Decrement with default
  await table.Users.Update(userId)
      .Set(x => new UserUpdateModel { Balance = x.Balance.IfNotExists(1000m) - 50m })
      .UpdateAsync();
  ```

- **Key Condition Shortcuts** - Simplified conditional patterns for Put, Update, and Delete operations
  - New `KeyCondition` enum with `None`, `MustExist`, and `MustNotExist` values
  - New `IfExists()` and `IfNotExists()` builder methods on `PutItemRequestBuilder`, `UpdateItemRequestBuilder`, and `DeleteItemRequestBuilder`
  - New `WithKeyCondition(KeyCondition)` builder method for explicit enum-based configuration
  - Automatically generates `attribute_exists()` or `attribute_not_exists()` conditions for key attributes
  - Supports both simple (PK only) and composite (PK + SK) key entities
  - Combines with existing `Where()` clauses using AND
  - Optional `KeyCondition` parameter on generated convenience methods (`PutAsync`, `Update`, `DeleteAsync`)
  - Works within transactions and batch operations
  - _Requirements: 1.1-1.4, 2.1-2.5, 3.1-3.3, 4.1-4.3, 5.1-5.4, 6.1-6.4, 7.1-7.4, 8.1-8.4, 9.1-9.3, 10.1-10.3_
  
  **Usage:**
  ```csharp
  // Create only (fail if exists)
  await table.Users.Put(user).IfNotExists().PutAsync();
  await table.Users.PutAsync(user, KeyCondition.MustNotExist);
  
  // Update existing only (prevent upsert)
  await table.Users.Update(pk, sk, KeyCondition.MustExist)
      .Set(x => new UserUpdateModel { Name = newName })
      .UpdateAsync();
  
  // Delete only if exists
  await table.Users.Delete(pk).IfExists().DeleteAsync();
  await table.Users.DeleteAsync(pk, KeyCondition.MustExist);
  
  // Combine with additional conditions
  await table.Users.Update(pk, sk)
      .IfExists()
      .Set(x => new UserUpdateModel { Status = "active" })
      .Where(x => x.Status == "pending")
      .UpdateAsync();
  ```

- **Automatic Index Projections** - Enhanced GSI/LSI generation with automatic projection type support
  - **Automatic Entity Projections for Single-Entity Tables**: Indexes in single-entity tables automatically use the entity type as the default projection, enabling non-generic `Query()` methods
    - Single-entity tables generate `DynamoDbIndex<TEntity>` instead of `DynamoDbIndex`
    - Non-generic `Query()` methods return the entity type directly
    - Multi-entity tables preserve existing behavior with `DynamoDbIndex`
  - **ProjectionType Property on Index Attributes**: New `ProjectionType` property on `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` attributes
    - `ProjectionType.All` (default): All attributes projected
    - `ProjectionType.KeysOnly`: Auto-generates keys-only projection record
    - `ProjectionType.Include`: Use with `[UseProjection]` for custom projection
    - Metadata used by schema validation and table creation
  - **Auto-Generated Keys Only Projection Records**: When `ProjectionType = KeysOnly` is specified, a read-only projection record is automatically generated
    - Record named `{IndexPropertyName}KeysProjection`
    - Contains GSI/LSI keys AND base table keys
    - Implements `IReadOnlyEntity<TSelf>` interface
    - Includes `FromDynamoDb` method and `ProjectionExpression` property
    - `GetPartitionKey()`/`GetSortKey()` return base table keys for entity lookup
  - **New Diagnostic Warnings**:
    - `FDDB070`: Warning when `ProjectionType = Include` but no `ProjectedProperties` defined
    - `FDDB072`: Warning when `ProjectionType = KeysOnly` combined with `[UseProjection]` (UseProjection takes precedence)
  - _Requirements: 1.1-1.4, 2.1-2.5, 3.1-3.9, 4.1-4.5, 5.1-5.4, 6.1-6.3_
  
  **Usage:**
  ```csharp
  // Single-entity table: automatic entity projection
  [DynamoDbTable("orders")]
  public partial class Order
  {
      [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
      [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
      
      [GlobalSecondaryIndex("StatusIndex", IsPartitionKey = true)]
      [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
  }
  
  // Generated: DynamoDbIndex<Order> StatusIndex
  var orders = await table.StatusIndex.Query(x => x.Status == "pending").ToListAsync();
  
  // Keys Only projection: auto-generates projection record
  [GlobalSecondaryIndex("CategoryIndex", IsPartitionKey = true, ProjectionType = ProjectionType.KeysOnly)]
  [DynamoDbAttribute("category")] public string Category { get; set; } = string.Empty;
  
  // Query returns CategoryIndexKeysProjection, use to batch-get full entities
  var keys = await table.CategoryIndex.Query(x => x.Category == "electronics").ToListAsync();
  var orders = await DynamoDbBatch.Get.Add(keys.Select(k => table.Orders.Get(k.Pk, k.Sk))).ExecuteAsync();
  ```

- **List Index API Consistency and Dynamic Index Support** - Unified API for list index operations with dynamic index evaluation
  - **New `SetAt` Extension Method**: Update list elements at specific indices using consistent extension method pattern
    - `x.Tags.SetAt(0, "updated")` → `SET #tags[0] = :v0`
    - Works with nested lists: `x.Metadata.Keywords.SetAt(0, "value")`
    - Supports chaining multiple SetAt calls: `x.Tags.SetAt(0, "a").SetAt(1, "b")` → `SET #tags[0] = :v0, #tags[1] = :v1`
  - **New `RemoveAt` Extension Method**: Remove list elements at specific indices using consistent extension method pattern
    - `x.Tags.RemoveAt(2)` → `REMOVE #tags[2]`
    - Works with nested lists: `x.Metadata.Keywords.RemoveAt(1)`
  - **Dynamic Index Support**: Use variables, method calls, and property access as list indices (evaluated at translation time)
    - Variable index: `int idx = GetIndex(); .Set(x => x.Tags.SetAt(idx, "value"))`
    - Method call index: `.Set(x => x.Tags.SetAt(GetTargetIndex(), "value"))`
    - Property access index: `.Set(x => x.Tags.SetAt(config.Index, "value"))`
    - Works in filter expressions: `int i = 0; .WithFilter(x => x.Tags[i] == "featured")`
    - Works in condition expressions: `.Where(x => x.Tags[index] == "expected")`
  - **Index Validation**: Negative indices throw `ArgumentOutOfRangeException` at translation time
  - **Entity Parameter Rejection**: Indices referencing the entity parameter throw `UnsupportedExpressionException`
  - _Requirements: 1.1-1.5, 2.1-2.5, 3.1-3.6_
  
  **Usage:**
  ```csharp
  using Oproto.FluentDynamoDb.Expressions;
  
  // SetAt with constant index
  await table.Items.Update(itemId)
      .Set(x => x.Tags.SetAt(0, "updated"))
      .UpdateAsync();
  
  // SetAt with dynamic index
  int index = GetIndexToUpdate();
  await table.Items.Update(itemId)
      .Set(x => x.Tags.SetAt(index, "updated"))
      .UpdateAsync();
  
  // Chained SetAt operations
  await table.Items.Update(itemId)
      .Set(x => x.Tags.SetAt(0, "first").SetAt(1, "second"))
      .UpdateAsync();
  
  // RemoveAt
  await table.Items.Update(itemId)
      .Set(x => x.Tags.RemoveAt(2))
      .UpdateAsync();
  
  // Dynamic index in filter
  int idx = 0;
  var items = await table.Items.Query(x => x.Category == category)
      .WithFilter(x => x.Tags[idx] == "featured")
      .ToListAsync();
  ```

- **Nested Map and List Lambda Expression Support** - Full lambda expression support for nested object properties, list indexing, and collection operations
  - **Nested Property Access in Filters/Conditions**: Query nested map properties using lambda expressions in `.WithFilter()` and `.Where()` on Put/Update/Delete operations
    - Single-level: `.WithFilter(x => x.Address.City == "Seattle")`
    - Multi-level: `.WithFilter(x => x.ShippingAddress.Country.Code == "US")`
    - Works with all comparison operators and logical operators
  - **List Index Access in Filters/Conditions**: Filter on specific list elements by index
    - Direct index: `.WithFilter(x => x.Tags[0] == "featured")`
    - Nested list: `.WithFilter(x => x.Metadata.Keywords[0] == "sale")`
    - Object in list: `.WithFilter(x => x.LineItems[0].ProductId == productId)`
  - **Nested Property Updates**: Partially update nested objects without replacing the entire map
    - Single property: `.Set(x => new CustomerUpdateModel { ShippingAddress = new AddressUpdateModel { City = "Portland" } })`
    - Multiple properties in single expression
    - Multi-level nesting support
    - Combined with top-level updates
  - **List Operations**: New extension methods for list manipulation in update expressions
    - `Append<T>(item)` - Add element to end of list
    - `Prepend<T>(item)` - Add element to beginning of list
    - `AppendRange<T>(items)` - Add multiple elements to end
    - `PrependRange<T>(items)` - Add multiple elements to beginning
    - `Set(x => x.List[index], value)` - Update element at specific index
    - `Remove(x => x.List[index])` - Remove element at specific index
    - Works with nested lists: `.Set(x => x.Metadata.Keywords.Append("sale"))`
  - **Set Operations**: New builder methods for DynamoDB set manipulation
    - `Add(x => x.SetProperty, value)` - Add element to set
    - `Add(x => x.SetProperty, values[])` - Add multiple elements
    - `Delete(x => x.SetProperty, value)` - Remove element from set
    - `Delete(x => x.SetProperty, values[])` - Remove multiple elements
    - Supports `HashSet<string>`, `HashSet<int>`, and other set types
  - **Source Generator Enhancement**: Automatically generates nested `*UpdateModel` types for entities with `[DynamoDbMap]` properties
  - _Requirements: 1.1-1.6, 2.1-2.4, 3.1-3.5, 4.1-4.6, 5.1-5.5, 6.1-6.4_
  
  **Usage:**
  ```csharp
  using Oproto.FluentDynamoDb.Expressions;
  
  // Filter on nested property
  var customers = await table.Customers.Query(x => x.CustomerId == tenantId)
      .WithFilter(x => x.ShippingAddress.City == "Seattle")
      .ToListAsync();
  
  // Update nested property
  await table.Customers.Update(customerId)
      .Set(x => new CustomerUpdateModel 
      { 
          ShippingAddress = new AddressUpdateModel { City = "Portland" } 
      })
      .UpdateAsync();
  
  // List operations
  await table.Items.Update(itemId)
      .Set(x => x.Tags.Append("new-tag"))
      .UpdateAsync();
  
  // Set operations
  await table.Items.Update(itemId)
      .Add(x => x.Categories, "electronics")
      .UpdateAsync();
  ```

### Changed

- **BREAKING: Index attribute API redesigned** — `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` have been removed and replaced with three self-describing attributes: `[GsiPartitionKey]`, `[GsiSortKey]`, and `[LsiSortKey]`. The key role (partition key vs sort key) and index type (GSI vs LSI) are now encoded directly in the attribute name, eliminating the error-prone `IsPartitionKey = true` / `IsSortKey = true` boolean flags.
  - `[GlobalSecondaryIndex("index-name", IsPartitionKey = true)]` → `[GsiPartitionKey("index-name")]`
  - `[GlobalSecondaryIndex("index-name", IsSortKey = true)]` → `[GsiSortKey("index-name")]`
  - `[LocalSecondaryIndex("index-name")]` → `[LsiSortKey("index-name")]`
  - All three attributes support optional `Name` and `ProjectionType` properties
  - `[GsiPartitionKey]` additionally supports `DiscriminatorProperty`, `DiscriminatorValue`, and `DiscriminatorPattern`
  - When both `[GsiPartitionKey]` and `[GsiSortKey]` specify `Name` or `ProjectionType` for the same index, the `[GsiPartitionKey]` values take precedence
  - New diagnostic codes DYNDB120–DYNDB127 for index attribute validation:
    - DYNDB120: GSI sort key without partition key
    - DYNDB121: Duplicate GSI partition keys for same index
    - DYNDB122: Duplicate GSI sort keys for same index
    - DYNDB123: Duplicate LSI sort keys for same index
    - DYNDB124: Empty/whitespace index name on `[GsiPartitionKey]`
    - DYNDB125: Empty/whitespace index name on `[GsiSortKey]`
    - DYNDB126: Empty/whitespace index name on `[LsiSortKey]`
    - DYNDB127: Same index name used as both GSI and LSI
  
  **Migration — GSI with partition key only:**
  ```csharp
  // Before
  [GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
  [DynamoDbAttribute("status")]
  public string Status { get; set; } = string.Empty;
  
  // After
  [GsiPartitionKey("status-index")]
  [DynamoDbAttribute("status")]
  public string Status { get; set; } = string.Empty;
  ```
  
  **Migration — GSI with partition key and sort key:**
  ```csharp
  // Before
  [GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
  [DynamoDbAttribute("status")]
  public string Status { get; set; } = string.Empty;
  
  [GlobalSecondaryIndex("status-index", IsSortKey = true)]
  [DynamoDbAttribute("createdAt")]
  public DateTime CreatedAt { get; set; }
  
  // After
  [GsiPartitionKey("status-index")]
  [DynamoDbAttribute("status")]
  public string Status { get; set; } = string.Empty;
  
  [GsiSortKey("status-index")]
  [DynamoDbAttribute("createdAt")]
  public DateTime CreatedAt { get; set; }
  ```
  
  **Migration — LSI sort key:**
  ```csharp
  // Before
  [LocalSecondaryIndex("lsi1")]
  [DynamoDbAttribute("updatedAt")]
  public DateTime UpdatedAt { get; set; }
  
  // After
  [LsiSortKey("lsi1")]
  [DynamoDbAttribute("updatedAt")]
  public DateTime UpdatedAt { get; set; }
  ```

- **ExpressionCache bounded to 1024 entries** - The expression translation cache now has a configurable maximum size (default: 1024) to prevent unbounded memory growth in long-running applications. When the limit is reached, the cache is cleared and repopulates naturally. A new `ExpressionCache(int maxSize)` constructor overload and `MaxSize` property are available for customization.

- **DYNDB023 string property heuristic removed** - The source generator no longer emits DYNDB023 performance warnings for `string` properties named "Description", "Content", or "Body". The heuristic produced too many false positives. Warnings for `byte[]`, complex collections, and nested complex objects remain.

- **`[Queryable]` attribute removed** - The deprecated `[Queryable]` attribute has been removed as promised in the v0.9 deprecation notice. Query capabilities are now exclusively derived from `[PartitionKey]` and `[SortKey]` attributes. The `DynamoDbOperation` enum remains available for use in generated `PropertyMetadata`. The DYNDB113 diagnostic warning is also removed since the attribute no longer exists.

- **System.Text.Json minimum version raised to 8.0.5** - The lower bound of the `System.Text.Json` dependency range was raised from `[8.0.0,11.0.0)` to `[8.0.5,11.0.0)` to exclude versions with known high-severity vulnerabilities (GHSA-8g4q-xg66-9fp4, GHSA-hh2w-p6rv-4g7w). Consumers using System.Text.Json 8.0.0 through 8.0.4 will need to update.

- **ConfigureAwait(false) applied to all library async calls** - All `await` calls across all library projects and source-generated code now use `.ConfigureAwait(false)`. This prevents potential deadlocks when the library is consumed from environments with a `SynchronizationContext` (WPF, WinForms, Blazor WASM). No API changes; this is a behavioral improvement.

### Fixed

- **Source generator hydrator nullability mismatch (CS8767)** - The generated `IAsyncEntityHydrator<T>` implementations now emit `IBlobStorageProvider?` (nullable) for the `blobProvider` parameter, matching the interface declaration. This eliminates CS8767 warnings in consumer projects using encryption-only entities without blob storage.

- **Local Method Evaluation in Update Expressions** - Fixed `UnsupportedExpressionException` when using local method calls like `.ToString()`, `.ToUpper()`, `.Trim()` in update expressions
  - Previously, method calls that don't reference the entity parameter (e.g., `TransactionStatus.Active.ToString()`, `myVar.Trim().ToUpper()`) would throw an exception
  - Now correctly evaluates these method calls at translation time and treats them as simple value assignments
  - Supports enum `.ToString()`, numeric `.ToString()`, `Guid.ToString()`, and chained string methods
  - Consistent with existing behavior in filter/query expressions (`ExpressionTranslator`)
  - _Requirements: US-1, US-2, US-3, US-4, US-5_
  
  **Before (broken):**
  ```csharp
  // This would throw UnsupportedExpressionException
  await table.Users.Update(userId)
      .Set(x => new UserUpdateModel { Status = TransactionStatus.Active.ToString() })
      .UpdateAsync();
  ```
  
  **After (fixed):**
  ```csharp
  // Now works correctly - generates SET #status = :p0 where :p0 = "Active"
  await table.Users.Update(userId)
      .Set(x => new UserUpdateModel { Status = TransactionStatus.Active.ToString() })
      .UpdateAsync();
  
  // Also works with captured variables and chained methods
  var name = "  John Doe  ";
  await table.Users.Update(userId)
      .Set(x => new UserUpdateModel { Name = name.Trim().ToUpper() })
      .UpdateAsync();
  // Generates SET #name = :p0 where :p0 = "JOHN DOE"
  ```

- **Hydration Architecture Consolidation** - Fixed composite entity assembly bug where `[RelatedEntity]` collections fail to populate when child entities have `[DynamoDbMap]` properties
  - **Root Cause Fix**: Removed `MatchesEntity()` check from `GenerateRelatedEntityCollectionMapping` - related entity mapping now relies solely on sort key pattern matching
  - **Consolidated Hydration Paths**: Extracted shared property deserialization logic into `GeneratePropertyDeserialization` helper method, ensuring consistent behavior across single-item, multi-item, and async hydration paths
  - **Recursive Composite Entity Assembly**: Child entities with their own `[RelatedEntity]` properties are now recursively assembled, supporting arbitrary nesting depth
  - **Graceful Error Handling**: Related entity deserialization failures are logged as warnings and skipped rather than throwing exceptions
  - **New Log Event IDs**: Added `RelatedEntityDeserializationFailed` (1001) and `NoPrimaryEntityFound` (1002) for improved diagnostics
  - **Backward Compatible**: Existing patterns with `[JsonBlob]`, entities without `[DynamoDbMap]`, and existing `[RelatedEntity]` configurations continue to work unchanged
  - _Requirements: 1.1-1.4, 2.1-2.5, 3.1-3.4, 4.1-4.2, 5.1-5.4, 6.1-6.4, 7.1-7.5, 8.1-8.4_
  
  **Before (broken):**
  ```csharp
  // Child entity with DynamoDbMap property
  [DynamoDbTable("invoices")]
  public partial class InvoiceLine
  {
      [DynamoDbMap]
      [DynamoDbAttribute("metadata")]
      public LineMetadata Metadata { get; set; } = new();
  }
  
  // Parent with RelatedEntity collection
  [DynamoDbTable("invoices", IsDefault = true)]
  public partial class Invoice
  {
      [RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
      public List<InvoiceLine> Lines { get; set; } = new();
  }
  
  // ToCompositeEntityAsync would return empty Lines collection
  var invoice = await table.Invoices.Query()
      .Where(x => x.Pk == pk)
      .ToCompositeEntityAsync<Invoice>();
  // invoice.Lines was empty!
  ```
  
  **After (fixed):**
  ```csharp
  // Same entity definitions now work correctly
  var invoice = await table.Invoices.Query()
      .Where(x => x.Pk == pk)
      .ToCompositeEntityAsync<Invoice>();
  // invoice.Lines is correctly populated with all matching child entities
  // Each InvoiceLine.Metadata is properly deserialized
  ```

- **DynamoDbMap Multi-Item Deserialization** - Fixed source generator to correctly deserialize `[DynamoDbMap]` properties in composite entity (multi-item) scenarios
  - Previously, the `GeneratePrimaryEntityIdentification` method in the source generator was missing the `ComplexType.IsMap` check, causing incorrect deserialization of nested map types
  - The generated multi-item `FromDynamoDb` code now correctly uses the nested type's `FromDynamoDb` method instead of attempting to use `Enum.Parse`
  - Affects entities with `[DynamoDbMap]` properties that also use `[RelatedEntity]` for composite entity patterns
  - _Requirements: 2.1, 2.2, 2.3, 2.4, 2.5_

- **RelatedEntity Collection Warning Suppression** - Fixed false DYNDB023 performance warnings for `[RelatedEntity]` collections
  - Properties marked with `[RelatedEntity]` attribute no longer trigger DYNDB023 performance warnings
  - Added `IsRelatedEntity` flag to `PropertyModel` to track RelatedEntity properties
  - The `EntityAnalyzer.CheckPropertyPerformance` method now skips performance checks for RelatedEntity properties
  - DYNDB023 warnings continue to be reported for complex collection types without `[RelatedEntity]` attribute
  - _Requirements: 4.1, 4.3, 4.4_

- **Central Package Management** - Implemented NuGet Central Package Management for easier version management
  - All package versions are now defined in `Directory.Packages.props`
  - Individual `.csproj` files no longer specify version attributes on `PackageReference` elements
  - Updated package version ranges to support .NET 10.x:
    - `System.Text.Json`: `[8.0.0,11.0.0)`
    - `Microsoft.Extensions.Logging.Abstractions`: `[8.0.0,11.0.0)`
  - _Requirements: 1.1, 1.2, 1.3, 1.4, 5.1, 5.2, 5.4, 5.5_

- **Complex Conditional OR Pattern in Filter Expressions** - Fixed an issue where complex nested OR patterns with multiple conditional clauses would incorrectly apply filters when they should be skipped
  - Pattern like `skipFlag || (condA && filter1) || (condB && filter2)` now correctly skips all filters when `skipFlag` is true
  - Previously, when combining OR patterns with AND patterns (e.g., `skipAll || (hasValue && x.Attr.AttributeExists()) || (!hasValue && x.Attr.AttributeNotExists())`), one of the entity filters would incorrectly be applied even when `skipAll` was true
  - Root cause: Empty string was used to represent "skip" for both OR and AND patterns, but these have different semantics when combined in complex expressions
  - Fix introduces distinct sentinel values for OR-skip vs AND-skip that are handled correctly when combining expressions

- **Nullable Property NULL Handling** - Fixed an issue where nullable properties (e.g., `DateTime?`, `int?`, `decimal?`) would throw a conversion error when reading back records where `null` was stored
  - DynamoDB represents null values as `{ NULL: true }` which is a valid attribute
  - Previously, the generated `FromDynamoDb` code would find the attribute but fail when trying to parse the non-existent value
  - Error message was: "Failed to convert DynamoDB attribute 'PropertyName' to Type. Attribute type: Null"
  - Now properly checks for `NULL == true` before attempting to parse nullable properties
  - Affects all nullable value types: `DateTime?`, `int?`, `long?`, `decimal?`, `double?`, `float?`, `bool?`, `Guid?`, etc.

### Added

- **Multi-Entity Index Consolidation** - Indexes defined on any entity in a multi-entity table are now consolidated and available on the generated table class
  - Indexes from all entities sharing a table are collected and merged
  - Multiple entities defining the same index with identical configuration generate a single index property
  - Indexes defined on non-default entities are now properly generated
  - New diagnostics for conflicting index configurations:
    - `FDDB053`: Conflicting partition keys on same index name
    - `FDDB054`: Conflicting sort keys on same index name
    - `FDDB055`: Conflicting index types (GSI vs LSI) on same index name
  - Index documentation includes all referencing entities
  - Full backward compatibility with existing single-entity and multi-entity tables
  - _Requirements: 1.1-1.3, 2.1-2.4, 3.1-3.4, 4.1-4.3, 5.1-5.3, 6.1-6.3_
  
  **Usage:**
  ```csharp
  // Multi-entity table with indexes on different entities
  [DynamoDbTable("shared-table", IsDefault = true)]
  public partial class Order
  {
      [GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
      [DynamoDbAttribute("status")]
      public string Status { get; set; }
  }
  
  [DynamoDbTable("shared-table")]
  public partial class Customer
  {
      [GlobalSecondaryIndex("email-index", IsPartitionKey = true)]
      [DynamoDbAttribute("email")]
      public string Email { get; set; }
  }
  
  // Both indexes are available on the generated table class
  var ordersByStatus = await table.StatusIndex.Query<Order>()
      .Where(x => x.Status == "pending")
      .ToListAsync();
  
  var customersByEmail = await table.EmailIndex.Query<Customer>()
      .Where(x => x.Email == "user@example.com")
      .ToListAsync();
  ```

- **Conditional Filter Expressions** - Support for natural `||` and `&&` patterns with local boolean conditions in filter expressions
  - `(localCondition || x.Property == value)` - skip filter when local condition is true
  - `(localCondition && x.Property == value)` - include filter only when local condition is true
  - Works with method calls like `string.IsNullOrWhiteSpace()`, negations (`!flag`), and compound expressions
  - Local conditions are evaluated at translation time, not sent to DynamoDB
  - OR between two entity conditions throws `UnsupportedExpressionException` (DynamoDB limitation)
  - _Requirements: 1.1-1.3, 2.1-2.3, 3.1-3.3, 4.1-4.3, 5.1-5.3, 6.1-6.3, 7.1-7.3_
  
  **Usage:**
  ```csharp
  // Optional filter based on parameter presence
  var orders = await table.Orders.Query(x => x.CustomerId == customerId)
      .WithFilter(x => string.IsNullOrWhiteSpace(status) || x.Status == status)
      .ToListAsync();
  
  // Feature flag controlled filter
  var items = await table.Items.Query(x => x.Key == key)
      .WithFilter(x => enableDateFilter && x.Date > minDate)
      .ToListAsync();
  
  // Multiple optional filters
  var results = await table.Orders.Query(x => x.CustomerId == customerId)
      .WithFilter(x => (skipStatusFilter || x.Status == status) && (skipDateFilter || x.Date > minDate))
      .ToListAsync();
  ```

- **Custom Index Property Naming** - New `Name` property on `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` attributes for customizing generated index property names
  - Specify `Name = "StatusIndex"` to generate `table.StatusIndex` instead of derived name from DynamoDB index name
  - When not specified, property name is derived from DynamoDB index name using PascalCase conversion (e.g., `"status-index"` → `StatusIndex`)
  - Multi-entity tables: when only one entity specifies a `Name`, it applies to all entities sharing that index
  - _Requirements: 1.1, 1.2, 1.3, 1.5_
  
  **Usage:**
  ```csharp
  // Custom index property name
  [GlobalSecondaryIndex("status-index", Name = "StatusIndex", IsPartitionKey = true)]
  [DynamoDbAttribute("status")]
  public string Status { get; set; }
  
  // Generated: table.StatusIndex.Query<T>()
  var orders = await table.StatusIndex.Query<Order>()
      .Where(x => x.Status == "pending")
      .ToListAsync();
  ```

- **Type-Based Table Class References** - New constructor overload on `[DynamoDbTable]` accepting `Type` for compile-time safe table class references
  - Use `[DynamoDbTable(typeof(MyTableClass))]` instead of string-based table names
  - Provides refactoring support and compile-time validation
  - Referenced type must be declared as `partial` class
  - String-based `[DynamoDbTable("name")]` continues to work unchanged
  - _Requirements: 4.1, 4.2, 4.4, 4.5_
  
  **Usage:**
  ```csharp
  // Define your table class as partial
  public partial class OrdersTable { }
  
  // Reference it in entity definition
  [DynamoDbTable(typeof(OrdersTable))]
  public partial class Order
  {
      // Entity properties...
  }
  ```

- **Enhanced Typed Index Classes** - Generated index classes now inherit from `DynamoDbIndex` and provide consistent Query builder methods
  - Index classes are generated as `partial` for extensibility
  - Generic `Query<T>()` methods with lambda, format string, and key+filter overloads
  - Non-generic `Query()` methods when projection type is defined
  - _Requirements: 2.2, 2.3, 2.4, 2.5, 2.6, 3.1, 3.2_
  
  **Usage:**
  ```csharp
  // Generic query methods
  var orders = await table.StatusIndex.Query<Order>()
      .Where(x => x.Status == "pending")
      .ToListAsync();
  
  // With key and filter expressions
  var filtered = await table.StatusIndex.Query<Order>(
      x => x.Status == "active",
      x => x.Amount > 100)
      .ToListAsync();
  
  // Non-generic when projection type defined
  var projected = await table.StatusIndex.Query()
      .Where(x => x.Status == "pending")
      .ToListAsync();
  ```

- **New Diagnostic Codes** - Compile-time validation for index and table configurations
  - `FDDB050` (Error): Conflicting index `Name` values across entities sharing a table
  - `FDDB051` (Error): Type-based table reference must be a partial class
  - `FDDB052` (Warning): Index `Name` specified on multiple entities (informational)
  - _Requirements: 1.4, 4.3, 5.2_

- **Projection Interface Enhancement** - Projections now implement `IReadOnlyEntity<TSelf>` for seamless `QueryRequestBuilder` compatibility
  - New `IReadOnlyEntity<TSelf>` interface as base for both projections and full entities
  - `IDynamoDbEntity<TSelf>` now inherits from `IReadOnlyEntity<TSelf>` (backward compatible)
  - Generated projections implement both `IProjectionModel<TSelf>` and `IReadOnlyEntity<TSelf>`
  - Projections inherit metadata from source entity (table name, partition key, sort key)
  - `QueryRequestBuilder<T>` constraint updated to `where T : class, IReadOnlyEntity<T>`
  - Existing entity types continue to work without modification due to interface inheritance
  - Projections work with standard `ToListAsync()` - projection expression is automatically applied
  - Non-generic `Query()` methods on `DynamoDbIndex<TDefault>` for projection-typed indexes
  - New diagnostic codes for projection configuration errors:
    - `FDDB060` (Error): Projection source entity not found
    - `FDDB061` (Error): Metadata inheritance failure
    - `FDDB062` (Error): Projection interface violation (projection used in write context)
  - _Requirements: 1.1-1.5, 2.1-2.5, 3.1-3.5, 4.1-4.5, 5.1-5.5, 6.1-6.5, 7.1-7.5, 8.1-8.5_
  
  **Interface Hierarchy:**
  ```
  IEntityMetadataProvider
          │
          ▼
    IReadOnlyEntity<TSelf>  ◄── Projections implement this
          │
          ▼
    IDynamoDbEntity<TSelf>  ◄── Full entities implement this
  ```
  
  **Usage:**
  ```csharp
  // Define a projection for an entity
  [DynamoDbProjection(typeof(Order))]
  public partial class OrderSummary
  {
      [DynamoDbAttribute("orderId")]
      public string OrderId { get; set; } = string.Empty;

      [DynamoDbAttribute("status")]
      public string Status { get; set; } = string.Empty;

      [DynamoDbAttribute("totalAmount")]
      public decimal TotalAmount { get; set; }
  }
  
  // Define an index with default projection type
  public DynamoDbIndex<OrderSummary> StatusIndex => 
      new DynamoDbIndex<OrderSummary>(this, "status-index", OrderSummary.ProjectionExpression);
  
  // Query the index - non-generic Query() uses OrderSummary automatically
  var results = await table.StatusIndex.Query().Where(x => x.Status == "pending").ToListAsync();
  var results = await table.StatusIndex.Query("status = {0}", "pending").ToListAsync();
  
  // Projections are read-only - write operations fail at compile time
  // ❌ await table.Put(orderSummary).PutAsync();  // Won't compile
  // ✅ await table.Put(order).PutAsync();         // Use source entity
  ```

- **Dynamic Fields Enhancements** - Extended `DynamicFieldCollection` with prefix-based accessors, typed Map operations, and bulk Set/Remove operations for efficient handling of sparse attribute patterns
  - **Prefix-Based Field Discovery**: `GetFieldNamesByPrefix(prefix)` returns all field names matching a prefix pattern (e.g., `"c_"` for children)
  - **Prefix-Based Field Retrieval**: 
    - `GetByPrefix(prefix)` returns `Dictionary<string, AttributeValue>` with full keys
    - `GetByPrefixWithStrippedKeys(prefix)` returns dictionary with prefix stripped from keys
  - **Prefix-Based Field Removal**: `RemoveByPrefix(prefix)` removes all matching fields and returns count removed
  - **Typed Map Getter**: `GetMap<T>(fieldName)` deserializes Map fields to `[DynamoDbEntity]` types using `IReadOnlyEntity.FromDynamoDb<T>()`
  - **Typed Map Setter**: `SetMap<T>(fieldName, entity)` serializes `[DynamoDbEntity]` types to Map fields using `IDynamoDbEntity.ToDynamoDb()`
  - **Prefix-Based Typed Map Retrieval**:
    - `GetMapsByPrefix<T>(prefix)` returns `Dictionary<string, T>` of typed entities with full keys
    - `GetMapsByPrefixWithStrippedKeys<T>(prefix)` returns dictionary with prefix stripped from keys
  - **Bulk Set Operations**:
    - `SetMany(fields)` sets multiple `AttributeValue` fields at once
    - `SetManyWithPrefix(prefix, fields)` prepends prefix to each key before setting
    - `SetMapsWithPrefix<T>(prefix, entities)` serializes and sets multiple typed entities with prefix
  - **Bulk Remove Operations**: `RemoveMany(fieldNames)` removes multiple fields and returns count removed
  - **Change Tracking Integration**: All operations integrate with existing change tracking for update expression support
  - **AOT Compatible**: Uses static abstract interface methods, no reflection
  - _Requirements: 1.1-1.4, 2.1-2.5, 3.1-3.4, 4.1-4.5, 5.1-5.5, 6.1-6.6, 7.1-7.4, 8.1-8.5, 9.1-9.4, 10.1-10.4_
  
  **Usage - Sparse Attribute Pattern (BalanceTreeNode):**
  ```csharp
  // Entity with dynamic fields for children (c_{id}) and transactions (t_{id})
  [DynamoDbTable("BalanceTree")]
  [EnableDynamicFields]
  public partial class TreeNode
  {
      [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
      [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
      [DynamoDbAttribute("v")] public int Version { get; set; }
  }
  
  // Nested entity for child references
  [DynamoDbEntity]
  public partial class ChildReference
  {
      [DynamoDbAttribute("subtotal")] public decimal Subtotal { get; set; }
  }
  
  // Read all children as typed entities
  var node = await table.TreeNodes.Get(pk, sk).GetItemAsync();
  var children = node.DynamicFields.GetMapsByPrefixWithStrippedKeys<ChildReference>("c_");
  foreach (var (childId, child) in children)
      Console.WriteLine($"Child {childId}: {child.Subtotal}");
  
  // Add multiple children at once
  node.DynamicFields.SetMapsWithPrefix("c_", new Dictionary<string, ChildReference>
  {
      ["child1"] = new ChildReference { Subtotal = 500m },
      ["child2"] = new ChildReference { Subtotal = 300m }
  });
  
  // Remove all old children
  node.DynamicFields.RemoveByPrefix("old_");
  
  // Save with optimistic locking
  await table.TreeNodes.Update(pk, sk)
      .Set(x => new TreeNodeUpdateModel
      {
          Version = x.Version + 1,
          DynamicFields = node.DynamicFields.ChangesOnly()
      })
      .Where(x => x.Version == node.Version)
      .UpdateAsync();
  ```

### Changed

- **Empty Conditional Expression Handling** - Conditional filter/condition expressions that resolve to all-skip conditions now gracefully execute without a filter instead of throwing "Invalid FilterExpression: The expression can not be empty" error
  - When all conditional clauses evaluate to skip (e.g., `x => true || x.Status == status`), the operation executes without a filter/condition
  - Applies to `SetFilterExpression` on `QueryRequestBuilder` and `ScanRequestBuilder`
  - Applies to `SetConditionExpression` on `PutItemRequestBuilder`, `UpdateItemRequestBuilder`, and `DeleteItemRequestBuilder`
  - Eliminates the need to wrap `.WithFilter()` calls in conditional checks when using conditional filter patterns
  - _Requirements: 1.1-1.4, 2.1-2.3, 3.1-3.3, 4.1-4.4_
  
  **Usage:**
  ```csharp
  // Safe to use even when all conditions might skip
  var orders = await table.Orders.Query(x => x.CustomerId == customerId)
      .WithFilter(x => 
          (string.IsNullOrWhiteSpace(status) || x.Status == status) &&
          (string.IsNullOrWhiteSpace(category) || x.Category == category))
      .ToListAsync();
  // If both status and category are null/empty, query executes without filter
  ```

- **Consistent Null Handling in Update Expressions** - **BREAKING CHANGE**: `null` in conditional expressions now consistently sets DynamoDB NULL instead of skipping the update
  - **Before**: `flag ? value : null` would skip the property update when `flag` was false
  - **After**: `flag ? value : null` sets the property to DynamoDB NULL type when `flag` is false
  - **New `NoUpdate()` Method**: Use `x.Property.NoUpdate()` to explicitly skip updating a property
  - **Migration**: Replace `flag ? value : null` with `flag ? value : x.Property.NoUpdate()` for skip behavior
  - _Requirements: 1.1-1.4, 2.1-2.6, 3.1-3.3, 4.1-4.2_
  
  **Migration Example:**
  ```csharp
  // Before (v0.x): null in false branch skipped the update
  .Set(x => new UserUpdateModel 
  { 
      Name = shouldUpdate ? newName : null  // Skipped when !shouldUpdate
  })
  
  // After (v1.0): null sets DynamoDB NULL, use NoUpdate() to skip
  .Set(x => new UserUpdateModel 
  { 
      Name = shouldUpdate ? newName : x.Name.NoUpdate()  // Skipped when !shouldUpdate
  })
  
  // Setting to NULL (new explicit behavior)
  .Set(x => new UserUpdateModel 
  { 
      MiddleName = null  // Sets attribute to DynamoDB NULL type
  })
  ```
  
  **Null vs NoUpdate() vs Remove():**
  | Method | DynamoDB Result | Use Case |
  |--------|-----------------|----------|
  | `= null` | SET attr = NULL | Set attribute to DynamoDB NULL type |
  | `.NoUpdate()` | No operation | Skip updating this property conditionally |
  | `.Remove()` | REMOVE attr | Delete the attribute entirely |

- **PaginationExtensions.GetEncodedPaginationToken()** - Updated to support `QueryOperationResponse` and `ScanOperationResponse` types
  - New overload for `QueryOperationResponse` - use via `builder.Response?.GetEncodedPaginationToken()`
  - New overload for `ScanOperationResponse` - use via `builder.Response?.GetEncodedPaginationToken()`
  - New overload for raw AWS SDK `ScanResponse` for direct SDK usage
  - Existing `QueryResponse` overload retained for backward compatibility
  - All overloads return empty string when `LastEvaluatedKey` is null or empty
  
  **Usage:**
  ```csharp
  // Query pagination (recommended)
  var query = table.Users.Query().Where(x => x.TenantId == tenantId).Take(25);
  var users = await query.ToListAsync();
  var nextToken = query.Response?.GetEncodedPaginationToken() ?? string.Empty;
  
  // Scan pagination
  var scan = table.Logs.Scan().Take(100);
  var logs = await scan.ToListAsync();
  var nextToken = scan.Response?.GetEncodedPaginationToken() ?? string.Empty;
  ```

### Added

- **Comprehensive FluentResults API Integration** - Complete Result<T> pattern alternative to traditional async/exception-based API
  - New `GetItemAsyncResult()`, `PutAsyncResult()`, `UpdateAsyncResult()`, `DeleteAsyncResult()` extension methods for all CRUD operations
  - New `ToListAsyncResult()`, `ToCompositeEntityAsyncResult()`, `ToCompositeEntityListAsyncResult()` for query and scan operations
  - New `ExecuteAsyncResult()` for batch operations (`BatchGetBuilder`, `BatchWriteBuilder`, `BatchPartiQLBuilder`)
  - New `ExecuteAsyncResult()` for transaction operations (`TransactionWriteBuilder`, `TransactionGetBuilder`)
  - New `ExecuteAndMapAsyncResult<T1,...,T8>()` tuple methods for batch get operations
  - New `SpatialQueryAsyncResult()` for geospatial proximity and bounding box queries
  - Comprehensive error type hierarchy with `DynamoDbError` base class and typed errors:
    - Transaction errors: `TransactionCancelledError`, `TransactionConflictError`, `TransactionInProgressError`, `OptimisticLockingError`
    - Configuration errors: `MissingClientError`, `ClientMismatchError`, `EmptyOperationError`, `OperationLimitExceededError`
    - Mapping errors: `MappingError`, `DiscriminatorMismatchError`, `ProjectionValidationError`, `ExpressionTranslationError`
    - Validation errors: `SchemaValidationError`, `EmptyCollectionError`, `FormatStringError`
    - Storage errors: `BlobStorageError`, `EncryptionError`, `DecryptionError`
    - Geospatial errors: `SpatialQueryError`, `InvalidCoordinatesError`, `InvalidBoundingBoxError`
  - `DynamoDbErrors.FromException()` factory method maps all AWS SDK and library exceptions to typed errors
  - `UnprocessedItemsWarning` and `BatchStatementErrorWarning` for partial success scenarios in batch operations
  - All errors include `ErrorCode` property for programmatic error handling
  - Cancellation tokens properly re-throw `OperationCanceledException` without wrapping
  - _Requirements: 1.1-1.5, 2.1-2.7, 3.1-3.3, 4.1-4.5, 5.1-5.5, 6.1-6.5, 7.1-7.4, 10.1-10.3, 11.1-11.3, 12.1-12.2, 14.1-14.17, 16.1-16.3_
  
  **Usage:**
  ```csharp
  using Oproto.FluentDynamoDb.FluentResults;
  
  // Traditional (throws exceptions)
  var user = await table.Users.Get(userId).GetItemAsync();
  
  // FluentResults (returns Result<T>)
  var result = await table.Users.Get(userId).GetItemAsyncResult();
  if (result.IsSuccess)
      var user = result.Value;
  else
      foreach (var error in result.Errors.OfType<DynamoDbError>())
          Console.WriteLine($"[{error.ErrorCode}]: {error.Message}");
  ```

- **`[UseFluentResults]` Attribute** - Source generator attribute for opt-in FluentResults API generation
  - Apply to entity classes to generate Result-returning convenience methods on entity accessors
  - `HideGeneratedAsyncMethods` property (default: `true`) controls whether traditional async methods are suppressed
  - Generated methods: `GetAsyncResult()`, `PutAsyncResult()`, `DeleteAsyncResult()`, `QueryAsyncResult()`
  - _Requirements: 8.1-8.5, 9.1-9.5_
  
  **Usage:**
  ```csharp
  [DynamoDbTable("Users")]
  [UseFluentResults]
  public partial class User { ... }
  
  // Generated convenience methods:
  var result = await table.Users.GetAsyncResult(userId);
  var result = await table.Users.PutAsyncResult(user);
  var result = await table.Users.QueryAsyncResult(x => x.TenantId == tenantId);
  ```

- **Response metadata via `.Response` property** - Request builders now expose a `.Response` property after execution containing operation metadata. This keeps IntelliSense clean during request building while providing access to response details.
  - `QueryOperationResponse` - LastEvaluatedKey, ScannedCount, ResultCount, ConsumedCapacity, HasMorePages
  - `ScanOperationResponse` - LastEvaluatedKey, ScannedCount, ResultCount, ConsumedCapacity, HasMorePages
  - `GetItemOperationResponse` - ConsumedCapacity, ResponseMetadata
  - `PutItemOperationResponse` - ConsumedCapacity, ResponseMetadata, ItemCollectionMetrics
  - `UpdateItemOperationResponse` - ConsumedCapacity, ResponseMetadata, ItemCollectionMetrics
  - `DeleteItemOperationResponse` - ConsumedCapacity, ResponseMetadata, ItemCollectionMetrics
  
  **Usage:**
  ```csharp
  var builder = table.Query<User>().Where(x => x.Pk == tenantId);
  var users = await builder.ToListAsync();
  
  // Access response metadata
  var lastKey = builder.Response?.LastEvaluatedKey;
  var scannedCount = builder.Response?.ScannedCount;
  var hasMore = builder.Response?.HasMorePages ?? false;
  ```

- **DynamicEntity and DynamicTable** - Schema-less access to any DynamoDB table without defining entity classes
  - New `DynamicEntity` class where all attributes are stored in `DynamicFields` collection
  - New `DynamicTable` class for working with `DynamicEntity` instances
  - `DynamicTableKeyOptions` for configuring partition key and sort key names/types
  - Typed key methods (`GetAsync(string pk)`, `GetAsync(string pk, string sk)`, etc.) when key options configured
  - Raw `AttributeValue` key methods always available for maximum flexibility
  - Full Query and Scan support with lambda expressions using `DynamicFields` indexer
  - Expression translator skips key validation for `DynamicEntity` to allow flexible key conditions
  - Ideal for schema exploration, migration tools, and truly schema-less scenarios
  - _Requirements: 5.1-5.8, 7.1-7.6, 8.1-8.6_
  
  **Usage:**
  ```csharp
  // Create DynamicTable with key configuration
  var keyOptions = new DynamicTableKeyOptions
  {
      PartitionKeyName = "pk",
      PartitionKeyType = ScalarAttributeType.S,
      SortKeyName = "sk",
      SortKeyType = ScalarAttributeType.S
  };
  var table = new DynamicTable(client, "my-table", keyOptions);
  
  // Get item with typed keys
  var item = await table.GetAsync("USER#123", "PROFILE");
  var name = item?.DynamicFields.GetString("name");
  
  // Query with lambda expressions
  var items = await table.Query()
      .Where(x => x.DynamicFields["pk"] == "USER#123")
      .ToListAsync();
  
  // Put item
  var entity = new DynamicEntity();
  entity.DynamicFields.SetString("pk", "USER#456");
  entity.DynamicFields.SetString("sk", "PROFILE");
  entity.DynamicFields.SetString("name", "Jane Doe");
  await table.PutAsync(entity);
  ```

- **PartiQL Support** - SQL-like query capability with entity hydration
  - New `PartiQLRequestBuilder<TEntity>` following the same pattern as other request builders
  - `ExecutePartiQL<TEntity>(statement, params)` method on table classes
  - Format string placeholders with format specifiers (`{0}`, `{0:o}` for ISO 8601 dates)
  - `ToListAsync()` for SELECT queries with entity hydration
  - `ToCompoundEntityAsync()` for compound entity table results
  - `ExecuteAsync()` for INSERT/UPDATE/DELETE statements
  - `ToRequest()` to access underlying `ExecuteStatementRequest`
  - Response metadata (`ResponseMetadata`, `ConsumedCapacity`) accessible after execution
  - Batch PartiQL via `DynamoDbBatch.PartiQL` with `BatchPartiQLBuilder` and `BatchPartiQLResponse`
  - `ExecuteAndMapAsync<T1>()` through `ExecuteAndMapAsync<T1...T8>()` tuple convenience methods
  - _Requirements: 3.1-3.6_
  
  **Usage:**
  ```csharp
  // SELECT query with hydration
  var users = await table.ExecutePartiQL<User>(
      "SELECT * FROM Users WHERE pk = {0}",
      "USER#123")
      .ToListAsync();
  
  // SELECT with DateTime formatting
  var recentOrders = await table.ExecutePartiQL<Order>(
      "SELECT * FROM Orders WHERE pk = {0} AND created > {1:o}",
      "ORDER#456", DateTime.UtcNow.AddDays(-7))
      .ToListAsync();
  
  // INSERT/UPDATE/DELETE
  await table.ExecutePartiQL<User>(
      "UPDATE Users SET name = {0} WHERE pk = {1}",
      "Jane Doe", "USER#123")
      .ExecuteAsync();
  
  // Batch PartiQL
  var (user, order) = await DynamoDbBatch.PartiQL
      .Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", "USER#123"))
      .Add(table.ExecutePartiQL<Order>("SELECT * FROM Orders WHERE pk = {0}", "ORDER#456"))
      .ExecuteAndMapAsync<User, Order>();
  ```

- **Direct SDK Request Passing** - Accept native AWS SDK request objects with response hydration
  - `WithRequest()` method on all request builders to inject pre-built SDK requests
  - Table-level convenience methods: `Get(GetItemRequest)`, `Query(QueryRequest)`, `Scan(ScanRequest)`, etc.
  - Async convenience methods: `GetAsync(GetItemRequest)`, `QueryAsync(QueryRequest)`, etc.
  - Response metadata accessible on builder after execution
  - `DynamoDbTransactions.WriteAsync(client, TransactWriteItemsRequest)` for direct transaction execution
  - `DynamoDbTransactions.GetAsync(client, TransactGetItemsRequest)` for direct transaction gets
  - `DynamoDbBatch.WriteAsync(client, BatchWriteItemRequest)` for direct batch writes
  - `DynamoDbBatch.GetAsync(client, BatchGetItemRequest)` for direct batch gets
  - _Requirements: 4.1-4.9_
  
  **Usage:**
  ```csharp
  // Inject pre-built SDK request
  var sdkRequest = new GetItemRequest
  {
      TableName = "users",
      Key = new Dictionary<string, AttributeValue>
      {
          ["pk"] = new AttributeValue { S = "USER#123" }
      }
  };
  var user = await table.Users.GetAsync(sdkRequest);
  
  // Builder pattern for response metadata access
  var builder = table.Users.Get(sdkRequest);
  var user = await builder.GetItemAsync();
  var capacity = builder.Response?.ConsumedCapacity;
  
  // Direct transaction execution
  await DynamoDbTransactions.WriteAsync(client, existingTransactWriteRequest);
  ```

- **Table Creation from Metadata** - Create DynamoDB tables programmatically from entity metadata for integration testing
  - New `TableCreator` class with `CreateAsync` and `BuildCreateTableRequest` methods
  - New `TableCreationOptions` class for configuring billing mode, throughput, TTL, and wait behavior
  - New `TableCreationResult` class with table information (TableName, TableArn, TableStatus, TtlEnabled)
  - New `ProvisionedThroughputConfig` class for PROVISIONED billing mode configuration
  - Source-generated static `CreateTableAsync` method on table classes
  - Supports primary key (partition + optional sort key) configuration
  - Supports Global Secondary Index (GSI) creation with projection types (ALL, KEYS_ONLY, INCLUDE)
  - Supports Local Secondary Index (LSI) creation with projection types
  - Supports TTL enablement when entity metadata defines TTL attribute
  - Supports PAY_PER_REQUEST (default) and PROVISIONED billing modes
  - Configurable wait-for-active behavior with timeout and polling interval
  - Complements `ValidateSchemaAsync` for complete table lifecycle management
  - _Requirements: 1.1-1.5, 2.1-2.6, 3.1-3.5, 4.1-4.3, 5.1-5.4, 6.1-6.2, 7.1-7.3_
  
  **Usage:**
  ```csharp
  using Oproto.FluentDynamoDb.Provisioning;
  
  // Using generated static method (recommended for integration tests)
  var result = await UsersTable.CreateTableAsync(client, "test-users-table");
  
  // With options
  var result = await UsersTable.CreateTableAsync(client, "test-users-table",
      new TableCreationOptions
      {
          EnableTtl = true,
          WaitForActive = true,
          WaitTimeout = TimeSpan.FromSeconds(60)
      });
  
  // Using TableCreator directly
  var creator = new TableCreator();
  var result = await creator.CreateAsync(client, "my-table", User.GetEntityMetadata());
  
  // Inspect request before execution
  var request = creator.BuildCreateTableRequest("my-table", User.GetEntityMetadata());
  ```

- **Schema Validation** - Runtime validation of DynamoDB table schemas against entity metadata
  - New `ValidateSchemaAsync(IAmazonDynamoDB, SchemaValidationOptions?)` method generated on table classes
  - Validates primary key configuration (partition key name/type, sort key name/type/presence)
  - Validates Global Secondary Index configuration (existence, key names, key types)
  - Validates Local Secondary Index configuration (existence, sort key name/type)
  - Validates TTL configuration (enabled status, attribute name)
  - Validates index projection compatibility with projection models
  - `SchemaValidationResult` with `IsValid`, `Errors`, and `Warnings` properties
  - `ThrowOnError()` method to throw `SchemaValidationException` when validation fails
  - `LogResults(IDynamoDbLogger)` method for logging validation results
  - `SchemaValidationOptions` with `Strictness` setting (Relaxed/Strict)
  - Comprehensive error codes (`SchemaValidationErrorCode`) for programmatic handling
  - Warning codes (`SchemaValidationWarningCode`) for non-critical differences
  - Designed for startup-time validation (e.g., Lambda cold start) for fail-fast behavior
  - _Requirements: 1.1-1.5, 2.1-2.6, 3.1-3.6, 4.2-4.6, 5.1-5.3, 6.1-6.4, 8.1-8.5, 9.1-9.4_
  
  **Usage:**
  ```csharp
  // Basic validation
  var result = await UsersTable.ValidateSchemaAsync(dynamoDbClient);
  if (!result.IsValid)
  {
      foreach (var error in result.Errors)
          Console.WriteLine($"Error: {error.Message}");
  }
  
  // Fail-fast validation
  var result = await UsersTable.ValidateSchemaAsync(dynamoDbClient);
  result.ThrowOnError(); // Throws SchemaValidationException if errors exist
  
  // Strict validation (missing projection models are errors)
  var options = new SchemaValidationOptions { Strictness = ValidationStrictness.Strict };
  var result = await UsersTable.ValidateSchemaAsync(dynamoDbClient, options);
  
  // Log validation results
  result.LogResults(logger);
  ```

- **Dynamic Fields Support** - Capture and work with DynamoDB attributes not explicitly defined in entity classes
  - New `[EnableDynamicFields]` attribute to opt-in to dynamic field capture on entities
  - New `DynamicFieldCollection` class with typed accessors for common types (string, int, long, double, decimal, bool, DateTime, DateTimeOffset, byte[])
  - New `DynamicFieldType` enum for runtime type detection of dynamic fields
  - New `DynamicFieldTypeException` for type mismatch errors with descriptive messages
  - Source generator automatically adds `DynamicFields` property to entities with `[EnableDynamicFields]`
  - `FromDynamoDb` captures unmapped attributes into `DynamicFields` collection
  - `ToDynamoDb` includes dynamic fields in serialized output (mapped properties take precedence)
  - Expression translator support for dynamic field filtering: `x.DynamicFields["fieldName"] == value`
  - Support for typed comparisons in expressions: `x.DynamicFields["score"] > 100`
  - `Exists()` and `NotExists()` methods for attribute existence checks in expressions
  - Update expression support via `DynamicFields` property on update models with `DynamicFieldCollection`
  - Dynamic field values redacted in logs by default (configurable via `SensitiveLogging` property)
  - Full AOT compatibility with no reflection at runtime
  - **Change Tracking** - Automatic tracking of dynamic field modifications for efficient updates
    - `DynamicFieldCollection` automatically tracks changes after entity deserialization
    - `ChangesOnly()` method returns a new collection with only added/modified fields and tracked removals
    - `ChangesOnly(resetTracking: false)` preserves tracking for retry scenarios
    - `ResetChangeTracking()` method to manually clear all tracked changes
    - `HasChanges` property to check if any modifications have been made
    - `RemovedFields` property provides access to fields marked for removal
    - Generated update models include nullable `DynamicFields` property for lambda expression updates
    - Null `DynamicFields` in update model leaves existing dynamic fields unchanged
    - _Requirements: 11.1-11.7, 12.1-12.4_
  - _Requirements: 1.1-1.4, 2.1-2.5, 3.1-3.4, 4.1-4.4, 5.1-5.4, 6.1-6.4, 7.1-7.3, 8.1-8.4, 9.1-9.3, 10.1-10.3_
  
  **Usage:**
  ```csharp
  // Enable dynamic fields on entity
  [DynamoDbTable("products")]
  [EnableDynamicFields]
  public partial class Product
  {
      [PartitionKey]
      [DynamoDbAttribute("pk")]
      public string ProductId { get; set; } = string.Empty;
  }
  
  // Read dynamic fields with typed accessors
  var product = await table.Products.GetAsync(productId);
  var color = product.DynamicFields.GetString("color");
  var weight = product.DynamicFields.GetInt("weight_grams");
  
  // Write dynamic fields
  product.DynamicFields.SetString("material", "Cotton");
  product.DynamicFields.SetInt("size_us", 10);
  await table.Products.PutAsync(product);
  
  // Update dynamic fields using change tracking
  product.DynamicFields.SetDecimal("sale_price", 24.99m);
  product.DynamicFields.Remove("temporary_note");
  await table.Products.Update(productId)
      .Set(x => new ProductUpdateModel { DynamicFields = product.DynamicFields.ChangesOnly() })
      .UpdateAsync();
  
  // Filter by dynamic fields
  var blueProducts = await table.Products.Scan()
      .WithFilter(x => x.DynamicFields["color"] == "Blue")
      .ToListAsync();
  
  // Check field existence
  var productsWithWarranty = await table.Products.Scan()
      .WithFilter(x => x.DynamicFields.Exists("warranty_months"))
      .ToListAsync();
  ```

- **`[LocalSecondaryIndex]` Attribute** - Support for Local Secondary Index definitions in entity metadata
  - New `[LocalSecondaryIndex(indexName)]` attribute for marking LSI sort key properties
  - LSIs share the same partition key as the base table
  - `IndexType` enum to distinguish between GSI and LSI in `IndexMetadata`
  - Source generator emits correct `IndexType` for both GSI and LSI attributes
  - Schema validation validates LSI configuration against actual table
  - _Requirements: 4.1, 7.1, 7.2_
  
  **Usage:**
  ```csharp
  [DynamoDbTable("orders")]
  public partial class Order
  {
      [PartitionKey]
      [DynamoDbAttribute("pk")]
      public string CustomerId { get; set; } = string.Empty;
      
      [SortKey]
      [DynamoDbAttribute("sk")]
      public string OrderId { get; set; } = string.Empty;
      
      // Local Secondary Index - shares partition key with base table
      [LocalSecondaryIndex("orders-by-date")]
      [DynamoDbAttribute("order_date")]
      public string OrderDate { get; set; } = string.Empty;
  }
  ```

- **Enhanced `IndexMetadata`** - Additional metadata for schema validation and tooling
  - `IndexType` property to distinguish GSI from LSI
  - `PartitionKeyAttributeName` and `PartitionKeyAttributeType` properties
  - `SortKeyAttributeName` and `SortKeyAttributeType` properties
  - `ProjectionType` property (All, KeysOnly, Include)
  - `HasProjectionModel` property indicating if a projection model is defined
  - _Requirements: 7.1, 7.2, 10.1, 10.2, 10.3_

- **Enhanced `EntityMetadata`** - Additional metadata for schema validation
  - `PartitionKeyAttributeName` and `PartitionKeyAttributeType` properties
  - `SortKeyAttributeName` and `SortKeyAttributeType` properties
  - `TtlAttributeName` property for TTL configuration
  - _Requirements: 2.1, 2.2, 5.1, 5.2_

- **`[RequireWriteTransaction]` Attribute** - New attribute to enforce transactional writes for specific entity types
  - Marks entity classes as requiring write operations within a transaction
  - Put, Update, Delete, and BatchWrite operations throw `InvalidOperationException` when attempted outside a transaction
  - TransactWrite operations are allowed and proceed normally
  - `RequiresWriteTransaction` static property added to `IDynamoDbEntity` interface
  - `RequiresWriteTransaction` property added to `EntityMetadata` for tooling support
  - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.5, 4.6_
  
  **Usage:**
  ```csharp
  [DynamoDbTable("FinancialTransactions")]
  [RequireWriteTransaction]
  public partial class Transaction
  {
      // Properties...
  }
  
  // This throws InvalidOperationException:
  await table.Transactions.Put(transaction).PutAsync();
  
  // This is allowed:
  await DynamoDbTransactions.Write()
      .Put(table.Transactions, transaction)
      .ExecuteAsync();
  ```

- **Default Request Options in FluentDynamoDbOptions** - Configure common request settings once and apply to all operations
  - `UseConsistentRead(bool)` - Default consistent read setting for Get and Query operations
  - `ReturnConsumedCapacity(ReturnConsumedCapacity)` - Default consumed capacity reporting for all operations
  - `ReturnItemCollectionMetrics(ReturnItemCollectionMetrics)` - Default item collection metrics for write operations
  - `ReturnValues(ReturnValue)` - Default return values for Put, Update, and Delete operations
  - Explicit builder method calls override default options
  - Method names match existing request builder methods for consistency
  - _Requirements: 5.1, 5.2, 5.3, 5.4, 5.5, 5.6_
  
  **Usage:**
  ```csharp
  var options = new FluentDynamoDbOptions()
      .UseConsistentRead(true)
      .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
      .ReturnValues(ReturnValue.ALL_NEW);
  
  var table = new UsersTable(client, "users", options);
  
  // All operations now use these defaults
  var user = await table.Users.Get(userId).GetItemAsync();  // Uses consistent read
  ```

- **Custom Namespace Support for Generated Table Classes** - Control the namespace of generated table classes
  - New `Namespace` property on `[DynamoDbTable]` attribute
  - When specified, generated table class is placed in the custom namespace
  - When not specified, uses the entity's namespace (existing behavior)
  - Appropriate using directives generated for referenced types
  - _Requirements: 2.1, 2.2, 2.3_
  
  **Usage:**
  ```csharp
  [DynamoDbTable("users", Namespace = "MyApp.Data.Tables")]
  public partial class User
  {
      // Entity stays in its declared namespace
  }
  // Generated UsersTable class is in MyApp.Data.Tables namespace
  ```

- **New Example Applications** - Three new example applications demonstrating advanced features
  - **JsonBlobDemo** - Demonstrates JSON blob serialization with System.Text.Json (AOT and reflection modes) and Newtonsoft.Json
  - **S3BlobDemo** - Demonstrates S3 blob storage integration with `[BlobReference]` attribute for storing large data externally
  - **EncryptionDemo** - Demonstrates field encryption with `[Encrypted]` attribute and sensitive data logging with `[Sensitive]` attribute
  - All examples follow the established pattern with interactive console menus and comprehensive README documentation
  - _Requirements: 2.1-2.8, 3.1-3.8, 4.1-4.11_

- **TransactionDemo RequireWriteTransaction Demonstration** - Updated TransactionDemo example to showcase the `[RequireWriteTransaction]` attribute
  - New `FinancialTransaction` entity demonstrating transactional write enforcement
  - Interactive demonstration showing direct write failure and transactional write success
  - _Requirements: 5.1-5.6_

- **Blob Storage Redesign** - Complete redesign of the blob storage feature with improved semantics, lazy loading, and failure handling strategies
  - New `[BlobStorage]` attribute replaces `[BlobReference]` with clearer semantics
  - New `BlobData<T>` wrapper type for lazy/eager loading control
  - New `IBlobStorageStrategy` interface for coordinating failure handling between blob storage and DynamoDB operations
  - Built-in `BestEffortCleanupStrategy` (default) - attempts to clean up orphaned blobs on DynamoDB write failure
  - Built-in `NoCleanupStrategy` - simple implementation for non-critical data where orphaned blobs are acceptable
  - `LazyLoad` property on `[BlobStorage]` attribute to defer blob loading until explicitly requested
  - `BlobData<T>.LoadAsync()` method for explicit lazy loading
  - `BlobData<T>.Value`, `ReferenceKey`, `IsLoaded`, `HasPendingData` properties for state inspection
  - `BlobData<T>.Create(T value)` factory method for creating instances with data to be stored
  - `BlobStoreOptions` class for optional metadata (ContentType, Metadata, Tags)
  - `BlobStorageException` for blob storage operation failures
  - Integration with `[JsonBlob]` attribute for JSON serialization before blob upload
  - Integration with `[Encrypted]` attribute for encryption before blob upload
  - Integration with `[Sensitive]` attribute for log redaction
  - Automatic strategy lifecycle invocation in Put, Update, Delete, Batch, and Transaction operations
  - `FluentDynamoDbOptions.WithBlobStorageStrategy(IBlobStorageStrategy)` for custom strategy configuration
  - _Requirements: 1.1-1.3, 2.1-2.7, 3.1-3.4, 4.1-4.6, 5.1-5.4, 6.1-6.3, 7.1-7.4, 8.1-8.4, 9.1-9.3, 10.1-10.3, 11.1-11.5, 12.1-12.6, 13.1-13.4_
  
  **Usage:**
  ```csharp
  // Entity definition with BlobStorage
  [DynamoDbTable("documents")]
  public partial class Document
  {
      [PartitionKey]
      [DynamoDbAttribute("pk")]
      public string Id { get; set; } = string.Empty;
      
      // Eager loading (default) - data loaded during deserialization
      [BlobStorage]
      [DynamoDbAttribute("content")]
      public BlobData<byte[]> Content { get; set; } = default!;
      
      // Lazy loading - data loaded on explicit LoadAsync() call
      [BlobStorage(LazyLoad = true)]
      [DynamoDbAttribute("thumbnail")]
      public BlobData<byte[]> Thumbnail { get; set; } = default!;
  }
  
  // Configuration
  var options = new FluentDynamoDbOptions()
      .WithBlobStorage(new S3BlobProvider(s3Client, "my-bucket"))
      .WithBlobStorageStrategy(new BestEffortCleanupStrategy(provider)); // Optional, this is the default
  
  var table = new DocumentTable(dynamoDbClient, "documents", options);
  
  // Creating and storing blob data
  var document = new Document
  {
      Id = "doc-123",
      Content = BlobData<byte[]>.Create(fileBytes),
      Thumbnail = BlobData<byte[]>.Create(thumbnailBytes)
  };
  await table.Documents.PutAsync(document);
  
  // Retrieving with eager loading
  var loaded = await table.Documents.GetAsync("doc-123");
  var content = loaded.Content.Value; // Already loaded
  
  // Retrieving with lazy loading
  var lazyLoaded = await table.Documents.GetAsync("doc-123");
  await lazyLoaded.Thumbnail.LoadAsync(); // Explicit load
  var thumbnail = lazyLoaded.Thumbnail.Value;
  ```

### Changed
- **DynamoDbTableBase Removed** - Table classes are now fully source-generated without inheritance
  - Generated table classes no longer inherit from `DynamoDbTableBase`
  - All functionality (Client, Name, Options, Query<T>, Get<T>, Put<T>, Update<T>, Delete<T>) is now generated directly
  - Entity accessor visibility controlled by `[GenerateAccessors]` attribute
  - Index accessors generated for all defined GSIs and LSIs
  - **Breaking Change**: Code that directly references `DynamoDbTableBase` will no longer compile
  - **No Migration Required**: Code using generated table classes continues to work unchanged
  - _Requirements: 1.1-1.6_
  
  **Migration (only if directly referencing DynamoDbTableBase):**
  ```csharp
  // Before: Direct reference to base class (rare)
  public void ProcessTable(DynamoDbTableBase table) { ... }
  
  // After: Use the generated table class directly
  public void ProcessTable(UsersTable table) { ... }
  // Or use duck typing / interfaces if needed
  ```

- **Logging Runtime Configuration** - Removed `DISABLE_DYNAMODB_LOGGING` conditional compilation in favor of runtime configuration
  - All `#if !DISABLE_DYNAMODB_LOGGING` preprocessor directives removed from source code
  - Logging is now controlled entirely via `FluentDynamoDbOptions.WithLogger()` at runtime
  - `NoOpLogger.Instance` provides zero-overhead logging when disabled (via `IsEnabled()` check pattern)
  - Users no longer need to recompile to enable/disable logging
  - _Requirements: 1.1, 1.2, 1.3, 1.4, 1.5, 1.6_
  
  **Migration:**
  ```csharp
  // Before: Compile-time conditional (no longer supported)
  // <DefineConstants>DISABLE_DYNAMODB_LOGGING</DefineConstants>
  
  // After: Runtime configuration
  // Logging disabled (default - zero overhead)
  var table = new UsersTable(client, "users");
  
  // Logging enabled
  var options = new FluentDynamoDbOptions()
      .WithLogger(loggerFactory.ToDynamoDbLogger<UsersTable>());
  var table = new UsersTable(client, "users", options);
  ```

- **Documentation Reorganization** - Split `STSIntegration.md` into two focused documents for better discoverability
  - New `docs/advanced-topics/ClientConfiguration.md` covering development environments (DynamoDB Local, LocalStack), custom client settings, multi-region deployments, and proxy configuration
  - New `docs/advanced-topics/ScopedSecurity.md` covering `WithClient()` method for per-request client customization, STS-scoped credentials, and multi-tenancy patterns
  - Deleted `docs/advanced-topics/STSIntegration.md` after content migration
  - Updated `docs/advanced-topics/README.md` to reflect new document structure
- **Example Projects Configuration Pattern** - Refactored all example projects (TodoList, TransactionDemo, InvoiceManager, StoreLocator) to follow the recommended configuration pattern
  - Configuration now built once at application level in Program.cs
  - Table names passed explicitly to constructors for runtime configurability
  - Removed redundant custom table classes that only contained constructors
  - StoreLocator retains utility methods (`SelectS2Level`, `SelectH3Resolution`) while removing constructor boilerplate
  - Updated README files to reflect new project structure and patterns

- **Encrypted Properties Automatically Marked as Sensitive** - Properties with `[Encrypted]` attribute now automatically have `IsSensitive = true`
  - No need to apply both `[Encrypted]` and `[Sensitive]` attributes
  - Encrypted property values are automatically redacted in logs
  - Existing entities with both attributes continue to work without changes
  - _Requirements: 1.1, 1.2, 1.3_

- **Query Capabilities Derived from Key Attributes** - `SupportedOperations` now automatically derived from key metadata
  - Partition key properties: Support `Equals` operation
  - Sort key properties: Support `Equals`, `BeginsWith`, `Between`, `GreaterThan`, `LessThan` operations
  - No longer need to manually specify operations via `[Queryable]` attribute
  - _Requirements: 3.2, 3.3, 3.4_

- **Write Request Builder Type Constraints** - `PutItemRequestBuilder<TEntity>`, `UpdateItemRequestBuilder<TEntity>`, and `DeleteItemRequestBuilder<TEntity>` now require `TEntity : class, IDynamoDbEntity`
  - Enables AOT-safe transaction validation via static interface members
  - Existing code using entities that implement `IDynamoDbEntity` (all source-generated entities) is unaffected
  - _Requirements: 4.2, 4.3, 4.4_

### Deprecated

- **`[Queryable]` Attribute** - Deprecated in favor of automatic derivation from key attributes
  - Compiler warning `DYNDB103` emitted when `[Queryable]` is used
  - Query capabilities are now derived from `[PartitionKey]` and `[SortKey]` attributes
  - Will be removed in v1.0
  - _Requirements: 3.1_
  
  **Migration:**
  ```csharp
  // Before (deprecated):
  [Queryable(SupportedOperations = new[] { DynamoDbOperation.Equals })]
  [PartitionKey]
  [DynamoDbAttribute("pk")]
  public string UserId { get; set; }
  
  // After (automatic):
  [PartitionKey]  // Automatically supports Equals
  [DynamoDbAttribute("pk")]
  public string UserId { get; set; }
  ```

- **`[BlobReference]` Attribute** - Deprecated in favor of `[BlobStorage]` with `BlobData<T>` wrapper type
  - Compiler warning `DYNDB104` emitted when `[BlobReference]` is used
  - New `[BlobStorage]` attribute provides clearer semantics and lazy/eager loading control
  - New `BlobData<T>` wrapper type encapsulates blob storage behavior
  - Will be removed in v1.0
  - _Requirements: 1.2_
  
  **Migration:**
  ```csharp
  // Before (deprecated):
  [BlobReference(BlobProvider.S3)]
  [DynamoDbAttribute("data")]
  public byte[] Data { get; set; }
  
  // After (new pattern):
  [BlobStorage]
  [DynamoDbAttribute("data")]
  public BlobData<byte[]> Data { get; set; } = default!;
  
  // Creating data:
  // Before: entity.Data = bytes;
  // After:  entity.Data = BlobData<byte[]>.Create(bytes);
  
  // Accessing data:
  // Before: var bytes = entity.Data;
  // After:  var bytes = entity.Data.Value;
  ```

### Removed

- **AwsEncryptionSdkOptions Data Key Caching Properties** - Removed non-functional properties from `AwsEncryptionSdkOptions`
  - Removed `DefaultCacheTtlSeconds`, `MaxMessagesPerDataKey`, `MaxBytesPerDataKey`, and `CacheEntryCapacity`
  - The AWS Encryption SDK for .NET does not support data key caching; these properties had no effect
  - `EnableCaching` (keyring object caching) and `Algorithm` properties are retained
  - `EncryptedAttribute.CacheTtlSeconds` and `FieldEncryptionContext.CacheTtlSeconds` on the core library interface are unchanged

### Fixed
- **GeoHash Query Bug** - Fixed interpolated string bug in GeoHash BETWEEN queries
  - Changed `$"geohash_cell BETWEEN {0} AND {1}"` to `"geohash_cell BETWEEN {0} AND {1}"` in StoreLocator example
  - The `$` prefix caused `{0}` and `{1}` to be treated as literal text instead of format placeholders
  - This resulted in "Invalid KeyConditionExpression" errors when executing GeoHash spatial queries
  - _Requirements: 6.1, 6.2, 6.3, 6.4_

- **Documentation API Pattern Corrections** - Fixed incorrect batch and transaction operation examples across documentation
  - Corrected batch operation examples to use `DynamoDbBatch.Write` and `DynamoDbBatch.Get` static entry points instead of constructor-based patterns
  - Corrected transaction operation examples to use `DynamoDbTransactions.Write` and `DynamoDbTransactions.Get` static entry points instead of constructor-based patterns
  - Corrected `CommitAsync()` to `ExecuteAsync()` for transaction execution
  - Files corrected: `BasicOperations.md`, `PerformanceOptimization.md`, `GlobalSecondaryIndexes.md`, `CompositeEntities.md`, `MultiEntityTables.md`, `QUICK_REFERENCE.md`, `DeveloperGuide.md`
  - See `docs/DOCUMENTATION_CHANGELOG.md` for detailed before/after patterns
- **Documentation API Style Corrections** - Fixed incorrect API method names and patterns
  - Corrected `ExecuteAsync<T>()` to `GetItemAsync<T>()` on GetItemRequestBuilder in multiple files
  - Corrected non-existent `DynamoDbTableBase<T>` generic type to use concrete typed table classes with entity accessors
  - Updated migration examples to use lambda expressions and entity accessor patterns
  - Files corrected: `AdvancedTypesMigration.md`, `CodeExamples.md`, `PerformanceOptimization.md`, `AdoptionGuide.md`
  - See `docs/DOCUMENTATION_CHANGELOG.md` Part 6 for detailed before/after patterns

- **NuGet Package Contents** - Fixed packaging to exclude test and example projects
  - Added `<IsPackable>false</IsPackable>` to all unit test projects
  - Added `<IsPackable>false</IsPackable>` to integration test project
  - Added `<IsPackable>false</IsPackable>` to example projects
  - Added `<IsPackable>false</IsPackable>` to AOT and API consistency test projects
  - Removed duplicate icon files from test/example project directories
  - _Requirements: 6.1, 6.2, 6.3, 6.4_

- **HydratorGenerator Parameter Mismatch** - Fixed source generator bug causing compilation errors for entities with `[BlobReference]` attributes
  - `HydratorGenerator` was generating calls to `FromDynamoDbAsync` and `ToDynamoDbAsync` with incorrect parameter order
  - Named parameters were incorrectly used, causing type mismatch errors (e.g., `FluentDynamoDbOptions` passed where `IFieldEncryptor?` expected)
  - Fixed by using positional parameters matching the generated method signatures
  - Affected file: `Oproto.FluentDynamoDb.SourceGenerator/Generators/HydratorGenerator.cs`

### Security

## [0.8.0] - 2025-12-05 (Preview Release)

> **Note:** This is the first public preview release of Oproto.FluentDynamoDb. While the core features are production-ready, some experimental features are still evolving.

### Feature Maturity

**Production-ready (core focus)**
- Strongly-typed entity modeling and repositories
- Single-table, multi-entity patterns (e.g., Invoice + Lines)
- Query and scan builders (LINQ-style expressions)
- Batch operations and transactional helpers
- Source generation (no reflection, AOT-friendly)

**Experimental / evolving**
- Geospatial indexing (GeoHash, S2, H3)
- S3-backed blob storage
- KMS-based field encryption
- Attributes for defining Entities *may* evolve over time

These experimental features are available for early testing and feedback, but may change shape before 1.0 and do not yet have full demo coverage or documentation.

### Breaking Changes
- **Namespace Reorganization** - Internal types moved from `Oproto.FluentDynamoDb.Storage` to dedicated namespaces for better separation of concerns
  - `IDynamoDbEntity`, `IProjectionModel`, `IDiscriminatedProjection` moved to `Oproto.FluentDynamoDb.Entities`
  - `EntityMetadata`, `PropertyMetadata`, `RelationshipMetadata`, `IndexMetadata`, `IEntityMetadataProvider` moved to `Oproto.FluentDynamoDb.Metadata`
  - `IAsyncEntityHydrator`, `IEntityHydratorRegistry`, `DefaultEntityHydratorRegistry` moved to `Oproto.FluentDynamoDb.Hydration`
  - `IFieldEncryptor`, `FieldEncryptionContext` moved to `Oproto.FluentDynamoDb.Providers.Encryption`
  - `IBlobStorageProvider`, `IJsonBlobSerializer` moved to `Oproto.FluentDynamoDb.Providers.BlobStorage`
  - `MappingErrorHandler`, `DynamoDbMappingException`, `DiscriminatorMismatchException`, `ProjectionValidationException`, `FieldEncryptionException` moved to `Oproto.FluentDynamoDb.Mapping`
  - `DynamoDbOperationContext`, `DynamoDbOperationContextDiagnostics`, `OperationContextData` moved to `Oproto.FluentDynamoDb.Context`
  - `Oproto.FluentDynamoDb.Storage` namespace now contains only physical storage abstractions: `DynamoDbTableBase`, `DynamoDbIndex`, `IDynamoDbTable`
  - _Requirements: 1.1, 2.1-2.3, 3.1-3.3, 4.1-4.3, 5.1-5.3, 6.1-6.3, 7.1-7.3, 8.1-8.3, 9.1-9.4, 10.1-10.3, 11.1_
  
  **Migration:**
  ```csharp
  // Before: All types in Storage namespace
  using Oproto.FluentDynamoDb.Storage;
  
  // After: Import specific namespaces as needed
  using Oproto.FluentDynamoDb.Entities;           // IDynamoDbEntity, IProjectionModel, IDiscriminatedProjection
  using Oproto.FluentDynamoDb.Metadata;           // EntityMetadata, PropertyMetadata, etc.
  using Oproto.FluentDynamoDb.Hydration;          // IAsyncEntityHydrator, IEntityHydratorRegistry
  using Oproto.FluentDynamoDb.Providers.Encryption; // IFieldEncryptor, FieldEncryptionContext
  using Oproto.FluentDynamoDb.Providers.BlobStorage; // IBlobStorageProvider, IJsonBlobSerializer
  using Oproto.FluentDynamoDb.Mapping;            // MappingErrorHandler, exceptions
  using Oproto.FluentDynamoDb.Context;            // DynamoDbOperationContext
  using Oproto.FluentDynamoDb.Storage;            // DynamoDbTableBase, DynamoDbIndex (unchanged)
  ```

- **JSON Serializer Runtime Configuration** - `[JsonBlob]` properties now require runtime configuration instead of compile-time assembly attributes
  - `IDynamoDbEntity` interface methods `ToDynamoDb` and `FromDynamoDb` now accept `FluentDynamoDbOptions?` instead of `IDynamoDbLogger?`
  - Removed `[assembly: DynamoDbJsonSerializer]` attribute - no longer supported
  - Removed `JsonSerializerType` enum - no longer needed
  - `[JsonBlob]` properties now require `.WithSystemTextJson()` or `.WithNewtonsoftJson()` on `FluentDynamoDbOptions` at runtime
  - Clear runtime exception thrown when `[JsonBlob]` property is used without configured serializer
  - _Requirements: 1.1, 1.2, 6.1, 6.2_
  
  **Migration:**
  ```csharp
  // Before: Compile-time assembly attribute (no longer supported)
  [assembly: DynamoDbJsonSerializer(JsonSerializerType.SystemTextJson)]
  
  // After: Runtime configuration via FluentDynamoDbOptions
  var options = new FluentDynamoDbOptions()
      .WithSystemTextJson();  // Or .WithNewtonsoftJson()
  
  var table = new DocumentTable(client, "Documents", options);
  ```
  
  **Custom Serializer Options:**
  ```csharp
  // System.Text.Json with custom options
  var options = new FluentDynamoDbOptions()
      .WithSystemTextJson(new JsonSerializerOptions 
      { 
          PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
          WriteIndented = false
      });
  
  // Newtonsoft.Json with custom settings
  var options = new FluentDynamoDbOptions()
      .WithNewtonsoftJson(new JsonSerializerSettings 
      { 
          NullValueHandling = NullValueHandling.Include,
          DateFormatString = "yyyy-MM-dd"
      });
  
  // System.Text.Json with AOT-compatible JsonSerializerContext
  var options = new FluentDynamoDbOptions()
      .WithSystemTextJson(MyJsonContext.Default);
  ```

- **Scan Opt-In Pattern** - Scan operations now require explicit opt-in via `[Scannable]` attribute
  - Removed generic `Scan<TEntity>()` method from `DynamoDbTableBase` to prevent accidental table scans
  - Scan operations are expensive and not a recommended DynamoDB access pattern
  - Entities must now have `[Scannable]` attribute to enable Scan operations
  - Use entity accessor `table.Entitys.Scan()` or `table.Scan()` for default entity
  - Generic `table.Scan<TEntity>()` method is still available when entity has `[Scannable]` attribute
  - _Requirements: 1.1_
  
  **Migration:**
  ```csharp
  // Before: Scan was always available
  var allOrders = await table.Scan<Order>().ToListAsync();
  
  // After: Add [Scannable] attribute to entity
  [DynamoDbEntity]
  [Scannable]  // Required for Scan operations
  public partial class Order : IDynamoDbEntity { ... }
  
  // Then use entity accessor
  var allOrders = await table.Orders.Scan().ToListAsync();
  ```


### Added
- **IJsonBlobSerializer Interface** - New abstraction for JSON serialization of `[JsonBlob]` properties with runtime configuration
  - `IJsonBlobSerializer` interface in core library with `Serialize<T>` and `Deserialize<T>` methods
  - `SystemTextJsonBlobSerializer` implementation in `Oproto.FluentDynamoDb.SystemTextJson` package
  - `NewtonsoftJsonBlobSerializer` implementation in `Oproto.FluentDynamoDb.NewtonsoftJson` package
  - `WithSystemTextJson()` extension method on `FluentDynamoDbOptions` with overloads for default, custom `JsonSerializerOptions`, and AOT-compatible `JsonSerializerContext`
  - `WithNewtonsoftJson()` extension method on `FluentDynamoDbOptions` with overloads for default and custom `JsonSerializerSettings`
  - `JsonSerializer` property on `FluentDynamoDbOptions` for accessing configured serializer
  - `WithJsonSerializer(IJsonBlobSerializer?)` builder method for custom serializer implementations
  - Full AOT compatibility when using `JsonSerializerContext` overload
  - Customizable serializer options (camelCase, null handling, date formats, etc.)
  - Clear runtime exception with guidance when serializer not configured
  - Source generator emits diagnostic warning (DYNDB102) when `[JsonBlob]` used without JSON package reference
  - _Requirements: 2.1, 3.1, 3.2, 3.3, 3.4, 4.1, 4.2, 4.3, 5.1, 5.2_
  
  **Usage Examples:**
  ```csharp
  // Default System.Text.Json configuration
  var options = new FluentDynamoDbOptions()
      .WithSystemTextJson();
  
  // Custom System.Text.Json options
  var options = new FluentDynamoDbOptions()
      .WithSystemTextJson(new JsonSerializerOptions 
      { 
          PropertyNamingPolicy = JsonNamingPolicy.CamelCase 
      });
  
  // AOT-compatible with JsonSerializerContext
  var options = new FluentDynamoDbOptions()
      .WithSystemTextJson(MyJsonContext.Default);
  
  // Newtonsoft.Json with custom settings
  var options = new FluentDynamoDbOptions()
      .WithNewtonsoftJson(new JsonSerializerSettings 
      { 
          NullValueHandling = NullValueHandling.Include 
      });
  
  // Use with table
  var table = new DocumentTable(client, "Documents", options);
  ```

- **Lambda Expression Where() for Put and Delete** - Type-safe condition expressions for Put and Delete operations
  - Added `Where<TEntity>(Expression<Func<TEntity, bool>>)` extension method for `PutItemRequestBuilder<TEntity>`
  - Added `Where<TEntity>(Expression<Func<TEntity, bool>>)` extension method for `DeleteItemRequestBuilder<TEntity>`
  - Supports `AttributeExists()` and `AttributeNotExists()` extension methods in lambda expressions
  - Supports comparison operators (`==`, `!=`, `<`, `>`, `<=`, `>=`) in lambda expressions
  - Consistent API across all request builders (Query, Update, Put, Delete)
  - _Requirements: 2.1, 2.2, 2.3, 2.4, 3.1, 3.2, 3.3, 4.1, 4.2_
  
  **Usage Examples:**
  ```csharp
  // Conditional put - only if item doesn't exist
  await table.Orders.Put(order)
      .Where(x => x.Pk.AttributeNotExists())
      .PutAsync();
  
  // Conditional delete - only if item exists
  await table.Orders.Delete(pk, sk)
      .Where(x => x.Pk.AttributeExists())
      .DeleteAsync();
  
  // Conditional delete with comparison
  await table.Orders.Delete(pk, sk)
      .Where(x => x.Status == "pending")
      .DeleteAsync();
  ```

- **Scan() Method on Entity Accessors** - Type-safe Scan operations via entity accessors
  - Generated `Scan()` method on entity accessors for entities with `[Scannable]` attribute
  - Parameterless `Scan()` returning `ScanRequestBuilder<TEntity>`
  - `Scan(string, params object[])` with filter expression
  - `Scan(Expression<Func<TEntity, bool>>)` with lambda filter
  - _Requirements: 1.1, 1.2, 4.3_
  
  **Usage Examples:**
  ```csharp
  // Simple scan
  var allOrders = await table.Orders.Scan().ToListAsync();
  
  // Scan with lambda filter
  var activeOrders = await table.Orders.Scan(x => x.Status == "active").ToListAsync();
  
  // Scan with format string filter
  var recentOrders = await table.Orders.Scan("CreatedAt > {0}", cutoffDate).ToListAsync();
  ```

- **StoreLocator Adaptive Precision** - Multi-precision spatial indexing for the StoreLocator example application
  - Automatic precision selection based on search radius for optimal query performance
  - S2 precision levels: Level 14 (~284m) for ≤2km, Level 12 (~1.1km) for 2-10km, Level 10 (~4.5km) for >10km
  - H3 precision levels: Resolution 9 (~174m) for ≤2km, Resolution 7 (~1.2km) for 2-10km, Resolution 5 (~8.5km) for >10km
  - Multi-precision storage: stores now indexed at three precision levels simultaneously
  - New GSIs for each precision level (s2-index-fine/medium/coarse, h3-index-fine/medium/coarse)
  - Display of precision level and cell size in search results
  - Eliminates cell limit errors for searches up to 50km radius
  - Property-based tests validating precision selection and multi-precision storage
  - _Requirements: 1.1-1.4, 2.1-2.3, 3.1-3.4_

- **Documentation Overhaul** - Comprehensive documentation improvements for accuracy, organization, and maintainability
  - New `docs/advanced-topics/InternalArchitecture.md` documenting internal interfaces, source generator pipeline, and component relationships
  - New `docs/reference/ApiReference.md` with express list of all request builders, entity accessors, and direct async methods
  - New `.kiro/steering/documentation.md` establishing documentation standards for API style priority, method verification, and attribution
  - H3 third-party attribution added to `THIRD-PARTY-NOTICES.md` following S2 format with Apache License 2.0 notice
  - Organization attribution (Oproto Inc, oproto.com, oproto.io, fluentdynamodb.dev, Dan Guisinger) added to README.md and docs/README.md
  - Updated `docs/INDEX.md` and `docs/README.md` navigation with links to new documentation pages
  - New "Repository Pattern with Table Class" section in `docs/CodeExamples.md` demonstrating how to use table classes as repositories with controlled access using `[GenerateAccessors]` attribute

- **FluentDynamoDbOptions Configuration Pattern** - New centralized configuration object for AOT-compatible service registration
  - `FluentDynamoDbOptions` class with immutable `With*` methods for fluent configuration
  - `WithLogger(IDynamoDbLogger)` for logging configuration
  - `WithBlobStorage(IBlobStorageProvider)` for blob storage integration
  - `WithEncryption(IFieldEncryptor)` for field-level encryption
  - `AddGeospatial()` extension method in Geospatial package for spatial query support
  - Internal `IEntityHydratorRegistry` for async entity hydration without reflection
  - Internal `ICollectionFormatterRegistry` for type-safe collection formatting
  - All services registered at startup, eliminating runtime reflection
  - Thread-safe and immutable - safe for concurrent use across multiple tables
  - Configuration isolation - each table instance maintains independent configuration
  - Default options work for core operations without optional packages
  - _Requirements: 1.1, 1.2, 1.3, 1.4, 5.1, 5.2, 5.3, 7.2, 7.3, 7.4, 8.1, 8.2, 8.3, 8.5_
  
  **Usage Examples:**
  ```csharp
  // Configure options with all services
  var options = new FluentDynamoDbOptions()
      .WithLogger(new ConsoleLogger())
      .WithBlobStorage(new S3BlobStorageProvider(s3Client))
      .WithEncryption(new KmsFieldEncryptor(kmsClient))
      .AddGeospatial();  // Extension from Geospatial package
  
  // Create table with options
  var table = new UserTable(dynamoDbClient, "users", options);
  
  // Or use default options for basic operations
  var simpleTable = new UserTable(dynamoDbClient, "users", new FluentDynamoDbOptions());
  ```
  
  **Migration Notes:**
  - Old constructors accepting individual parameters are deprecated but still work
  - Migrate to `FluentDynamoDbOptions` pattern for AOT compatibility
  - See [Configuration Guide](docs/core-features/configuration-guide.md) for migration examples

- **IGeospatialProvider Interface** - Abstraction for geospatial operations enabling AOT-compatible spatial queries
  - `IGeospatialProvider` interface in main library for geospatial operations
  - `CreateBoundingBox()` methods for radius and coordinate-based bounding boxes
  - `GetGeoHashRange()`, `GetS2CellCovering()`, `GetH3CellCovering()` for cell calculations
  - `GeoBoundingBoxResult` struct for bounding box results
  - `DefaultGeospatialProvider` implementation in Geospatial package
  - Eliminates reflection-based geospatial method discovery
  - Clear exception messages when geospatial provider not configured
  - _Requirements: 2.1, 2.2, 2.3, 2.4_

- **IAsyncEntityHydrator Interface** - Type-safe async entity hydration without reflection
  - `IAsyncEntityHydrator<T>` interface for async entity hydration
  - `IEntityHydratorRegistry` for hydrator registration and lookup
  - Source generator emits hydrator implementations for entities with blob references
  - Eliminates `GetMethod()` reflection for `FromDynamoDbAsync` discovery
  - Automatic fallback to synchronous `FromDynamoDb` when no hydrator registered
  - _Requirements: 3.1, 3.2, 3.4_

- **ICollectionFormatterRegistry Interface** - Type-safe collection formatting without Activator.CreateInstance
  - `ICollectionFormatterRegistry` interface for collection formatter registration
  - Source generator emits type-specific formatters for collection properties with format strings
  - Eliminates `Activator.CreateInstance` for generic collection creation
  - Preserves collection types (HashSet, List, etc.) during formatting
  - _Requirements: 4.1, 4.2, 4.3, 4.4_

- **WithClient Method on Request Builders** - Direct `WithClient(IAmazonDynamoDB client)` method on all request builders for AOT-compatible client swapping
  - Available on `QueryRequestBuilder`, `GetItemRequestBuilder`, `PutItemRequestBuilder`, `UpdateItemRequestBuilder`, `DeleteItemRequestBuilder`, and `ScanRequestBuilder`
  - Returns the same builder instance for fluent chaining
  - Replaces reflection-based `WithClientExtensions` for AOT/trimmer compatibility
  - _Requirements: 5.1, 5.2, 5.4_

- **S2 and H3 Geospatial Indexing** - Advanced spatial indexing support using Google S2 and Uber H3 hierarchical cell systems
  - S2 cell encoding/decoding with configurable precision levels (0-30)
  - H3 hexagonal cell encoding/decoding with configurable resolutions (0-15)
  - Cell covering algorithms for radius and bounding box queries
  - Spiral-ordered results (closest cells first) for optimal pagination
  - Neighbor cell calculation for comprehensive spatial coverage
  - Parent/child cell navigation for hierarchical queries
  - International Date Line crossing support with automatic bounding box splitting
  - Polar region handling with latitude clamping
  - Cell count estimation for query cost prediction
  - Hard limits on cell counts to prevent expensive queries (default: 100, max: 500)
  - `S2Cell` and `H3Cell` value types with bounds, neighbors, parent, and children
  - `S2CellCovering` and `H3CellCovering` for computing cell coverings
  - `S2Encoder` and `H3Encoder` for coordinate-to-cell conversion
  - Extension methods: `ToS2Cell()`, `ToS2Token()`, `ToH3Cell()`, `ToH3Index()`
  - GSI-based spatial query support for efficient DynamoDB queries
  - Fluent query extensions: `WithinRadiusS2()`, `WithinRadiusH3()`, `WithinBoundingBoxS2()`, `WithinBoundingBoxH3()`
  - Continuation token support for paginated spatial queries
  - Full AOT compatibility for Native AOT deployments
  - Comprehensive property-based tests using FsCheck

- **Geospatial Query Support** - New `Oproto.FluentDynamoDb.Geospatial` package for location-based queries using GeoHash
  - GeoHash encoding/decoding with configurable precision (1-12 characters)
  - Efficient proximity queries using GeoHash prefixes
  - Bounding box queries for rectangular regions
  - Radius-based queries (kilometers, miles, meters)
  - `GeoLocation` value type for latitude/longitude coordinates with validation
  - `GeoBoundingBox` for defining rectangular search areas
  - `GeoHashCell` representing GeoHash grid cells with bounds
  - Extension methods for `GeoLocation`: `ToGeoHash()`, `ToGeoHashCell()`, `FromGeoHash()`
  - Extension methods for `GeoBoundingBox`: `GetGeoHashCells()`, `GetGeoHashPrefixes()`
  - Query builder extensions: `WithinRadius()`, `WithinBoundingBox()`
  - Automatic neighbor cell calculation for boundary queries
  - Support for polar regions and international date line
  - Precision guide for accuracy vs. performance tradeoffs
  - Comprehensive documentation with examples and limitations
  - Full AOT compatibility for Native AOT deployments
  - Performance optimized: <1 microsecond encoding/decoding

- **Transaction and Batch API Redesign** - Reusable request builders for composing transaction and batch operations
  - New `DynamoDbTransactions.Write` and `DynamoDbTransactions.Get` entry points for transaction operations
  - New `DynamoDbBatch.Write` and `DynamoDbBatch.Get` entry points for batch operations
  - Reuse existing request builders (Put, Update, Delete, Get, ConditionCheck) within transaction/batch contexts
  - Access to all string formatting, lambda expressions, and source-generated key methods
  - Marker interfaces (`ITransactablePutBuilder`, `ITransactableUpdateBuilder`, etc.) for type-safe builder composition
  - New `ConditionCheckBuilder<TEntity>` for transaction condition checks without data modification
  - Automatic client inference from request builders with validation for consistent client usage
  - `WithClient()` pattern for explicit client specification supporting scoped IAM credentials
  - Transaction-level and batch-level configuration (ReturnConsumedCapacity, ClientRequestToken, ReturnItemCollectionMetrics)
  - Field encryption support in transaction and batch operations with automatic parameter encryption
  - Type-safe response deserialization with `GetItem<TEntity>(index)`, `GetItems<TEntity>(indices)`, and `ExecuteAndMapAsync<T1, T2, ...>()`
  - Comprehensive validation with clear error messages for operation limits and configuration issues
  - Logging and diagnostics for transaction/batch operations with operation counts and consumed capacity
  - Full support for string formatting with placeholders (e.g., `Where("pk = {0}", value)`)
  - Full support for lambda expressions (e.g., `Set(x => new UpdateModel { Value = "123" })`)
  - Source-generated key methods work seamlessly (e.g., `table.Update(pk, sk).Set(...)`)
  - Automatic extraction and preservation of expression attribute names and values
  - Ignores transaction/batch-incompatible settings (item-level ReturnValues, ReturnConsumedCapacity, etc.)

- **Entity-Specific Update Builders** - Simplified update operations with entity-specific builders that eliminate verbose generic parameters
  - Generated entity-specific update builder classes (e.g., `UserUpdateBuilder`) for each entity
  - Automatic type inference - entity type and update expressions type inferred from accessor
  - Simplified `Set()` method requiring only `TUpdateModel` generic parameter instead of three
  - Fluent chaining maintains proper return types throughout the builder chain
  - All extension methods automatically wrapped with entity-specific return types
  - Covariant return types for base class methods (e.g., `ReturnAllNewValues()`)
  - Full backward compatibility - existing base builders continue to work unchanged
  - Better IntelliSense support with cleaner method signatures
  - Reduced cognitive load when writing update operations

- **Convenience Methods** - Simplified methods that combine builder creation and execution in a single call
  - `GetAsync()` - Simple get operations returning entity directly
  - `PutAsync()` - Simple put operations without return values
  - `DeleteAsync()` - Simple delete operations without return values
  - `UpdateAsync()` - Update operations with configuration action
  - Support for both partition key only and composite key operations
  - Overloads for entity objects and raw `Dictionary<string, AttributeValue>`
  - Base class methods on `DynamoDbTableBase` for generic operations
  - Zero performance overhead - thin wrappers around existing extension methods
  - Reduced boilerplate for common CRUD operations
  - Improved code readability for simple operations

- **Raw Dictionary Support** - Direct support for `Dictionary<string, AttributeValue>` in all operations
  - Convenience methods accept raw attribute dictionaries
  - Builder pattern methods accept raw attribute dictionaries
  - Useful for testing, debugging, and migration scenarios
  - Enables dynamic schema scenarios without entity classes
  - Works with all operations: Get, Put, Update, Delete
  - Full support for conditions and return values with raw dictionaries

- **DateTime Kind Preservation** - Explicit timezone handling for DateTime properties
  - New `DateTimeKind` parameter in `[DynamoDbAttribute]` to specify timezone behavior
  - Support for `DateTimeKind.Utc`, `DateTimeKind.Local`, and `DateTimeKind.Unspecified`
  - Automatic conversion to specified kind during serialization (ToDynamoDb)
  - Automatic kind assignment during deserialization (FromDynamoDb)
  - Preserves timezone information across round-trip operations
  - Defaults to `DateTimeKind.Unspecified` for backward compatibility
  - Works seamlessly with format strings for combined timezone and formatting control

- **Format String Application in Serialization** - Consistent format string handling across all operations
  - Format strings from `[DynamoDbAttribute]` now applied during ToDynamoDb serialization
  - Format-aware parsing during FromDynamoDb deserialization
  - Support for DateTime formats (e.g., "yyyy-MM-dd", "o", custom patterns)
  - Support for numeric formats (e.g., "F2" for decimals, "D5" for integers)
  - Support for all IFormattable types with CultureInfo.InvariantCulture
  - Comprehensive error handling with clear messages for invalid formats
  - Backward compatible - properties without format strings use default serialization

- **Encryption Support in Update Expressions** - Field-level encryption now works in expression-based updates
  - Encrypted properties automatically encrypted in update expressions
  - Deferred encryption architecture - encryption happens at request builder layer
  - Async encryption support without blocking calls
  - Parameter metadata tracking for encryption requirements
  - Clear error messages when encryption is required but not configured
  - Support for multiple encrypted properties in single update
  - Works with format strings for encrypted formatted values
  - Consistent encryption behavior across PutItem, UpdateItem, and TransactWrite operations

- **Expression-Based Update Operations** - Type-safe update operations with compile-time validation and IntelliSense support
  - Source-generated `{Entity}UpdateExpressions` and `{Entity}UpdateModel` classes for type-safe updates
  - `UpdateExpressionProperty<T>` wrapper type enabling type-scoped extension methods
  - Extension methods for update operations: `Add()`, `Remove()`, `Delete()`, `IfNotExists()`, `ListAppend()`, `ListPrepend()`
  - Type constraints ensure operations are only available for compatible property types
  - Automatic translation of C# lambda expressions to DynamoDB update expression syntax
  - Support for SET, ADD, REMOVE, and DELETE operations in a single expression
  - Nullable type support - Extension methods work with nullable properties (`int?`, `HashSet<T>?`, `List<T>?`, etc.)
  - Arithmetic operations - Support for arithmetic in SET clauses (e.g., `x.Score + 10`, `x.Total = x.A + x.B`)
  - Format string application - Automatic application of format strings from entity metadata (DateTime, numeric formatting)
  - DynamoDB function support: `if_not_exists()`, `list_append()`, `list_prepend()`
  - Comprehensive error handling with descriptive exception messages
  - Full IntelliSense support with operation discovery based on property types
  - AOT-compatible with no runtime code generation
  - Backward compatible with existing string-based update expressions
  - **Breaking Change**: Cannot mix expression-based and string-based Set() methods in the same builder (throws `InvalidOperationException` with clear guidance)
  - Comprehensive XML documentation with examples for all APIs

- **DynamoDB Streams Support** - New `Oproto.FluentDynamoDb.Streams` package for processing DynamoDB stream events
  - Fluent API for type-safe stream record processing with `Process<TEntity>()` extension method
  - Separate package to avoid bundling Lambda dependencies in non-stream applications
  - `[GenerateStreamConversion]` attribute for opt-in stream conversion code generation
  - Generated `FromDynamoDbStream()` and `FromStreamImage()` methods for Lambda AttributeValue deserialization
  - Event-specific handlers: `OnInsert()`, `OnUpdate()`, `OnDelete()`, `OnTtlDelete()`, `OnNonTtlDelete()`
  - TTL-aware delete handling to distinguish manual vs. automatic deletions
  - LINQ-style entity filtering with `Where()` for post-deserialization filtering
  - Key-based pre-filtering with `WhereKey()` for performance optimization
  - Discriminator-based routing for single-table designs with `WithDiscriminator()`
  - Pattern matching support for discriminators (prefix, suffix, contains, exact)
  - Table-integrated stream processors with generated `OnStream()` methods
  - Automatic discriminator registry generation for table-level stream configuration
  - Comprehensive exception types: `StreamProcessingException`, `StreamDeserializationException`, `StreamFilterException`, `DiscriminatorMismatchException`
  - Full AOT compatibility for Native AOT Lambda deployments
  - Support for encrypted field deserialization in stream records


### Changed
- **API Documentation Style** - All documentation now consistently shows three API styles in priority order
  - Lambda expressions shown first (preferred) with type-safety benefits highlighted
  - Format strings shown second as alternative approach
  - Manual WithValue approach shown third for explicit control scenarios
  - Updated `docs/core-features/BasicOperations.md` and `docs/core-features/QueryingData.md` with consistent ordering
  - Updated `docs/advanced-topics/ManualPatterns.md` to reference preferred lambda approach

- **AOT/Trimmer Compatibility Improvements** - Removed all reflection usage from main library code
  - `MetadataResolver` now uses `IEntityMetadataProvider` interface constraint instead of reflection-based method lookup
  - `ProjectionExtensions` now uses `IProjectionModel` and `IDiscriminatedProjection` interfaces instead of reflection-based property discovery
  - All source-generated entity classes implement the new interfaces automatically
  - Test projects refactored to use `InternalsVisibleTo` instead of reflection for internal member access
  - `DynamicCompilationHelper` centralizes unavoidable reflection in source generator tests with proper suppressions
  - _Requirements: 2.1, 2.2, 2.4, 3.1, 4.1, 4.3_

- **Complete Reflection Elimination in Main Library** - All AOT-unsafe reflection patterns removed
  - `ExpressionTranslator` now uses `IGeospatialProvider` instead of `Assembly.GetType()` and `GetMethod()` for geospatial operations
  - `ExpressionTranslator` uses `MemberExpression.Member` directly instead of `GetProperty()` for property access
  - `UpdateExpressionTranslator` uses `ICollectionFormatterRegistry` instead of `Activator.CreateInstance` for collection formatting
  - `DynamoDbResponseExtensions` uses `IEntityHydratorRegistry` instead of `GetMethod()` for async hydration
  - `EnhancedExecuteAsyncExtensions` uses `IEntityHydratorRegistry` instead of `GetMethod()` for entity conversion
  - All main library files now pass AOT-safety analysis with no reflection warnings
  - _Requirements: 6.1, 6.2, 6.3, 6.4_

- **DynamoDbTableBase Constructor Changes** - Updated to accept FluentDynamoDbOptions
  - Old constructors accepting individual logger/encryptor parameters are deprecated
  - New constructor accepts `FluentDynamoDbOptions` for centralized configuration
  - Request builders receive options for proper service access
  - Logger and encryptor extracted from options internally
  - _Requirements: 7.2, 5.3_

- **IWithDynamoDbClient Interface Extended** - Now exposes FluentDynamoDbOptions
  - Added `Options` property to `IWithDynamoDbClient` interface
  - All request builders (`QueryRequestBuilder`, `ScanRequestBuilder`, `UpdateItemRequestBuilder`) implement the new property
  - Extension methods can access options for proper service configuration
  - _Requirements: 5.3_

- Source generation now uses nested classes to avoid namespace collisions
- Enhanced source generator to support Lambda AttributeValue types alongside SDK AttributeValue types

### Improved
- **Source Code Comment Cleanup** - Removed requirement/fix/issue references from source code comments
  - Cleaned comments in `Oproto.FluentDynamoDb/` and `Oproto.FluentDynamoDb.SourceGenerator/` projects
  - Preserved XML documentation for public APIs and comments explaining complex logic
  - Removed TODO comments referencing completed work
- **Documentation Accuracy** - Verified and updated code examples across all documentation
  - Verified examples in `docs/getting-started/`, `docs/core-features/`, and `docs/advanced-topics/`
  - Updated outdated API references to match current implementation
  - Added documentation for entity accessors, Keys.Pk()/Keys.Sk() usage, and lambda SET operations
- **Example Entity Cleanup** - Cleaned up all example project entities to follow correct attribute patterns
  - Removed incorrect `[DynamoDbEntity]` attribute from table entities (only needed for nested map types)
  - Removed manual `: IDynamoDbEntity` interface implementations (auto-generated by source generator)
  - Removed redundant `CreatePk()` and `CreateSk()` methods that duplicate source-generated `Keys` class functionality
  - Added `Prefix` configuration to `[PartitionKey]` and `[SortKey]` attributes for proper key formatting
  - Updated example code to use source-generated `Entity.Keys.Pk()` and `Entity.Keys.Sk()` methods
  - Affected projects: OperationSamples, InvoiceManager, StoreLocator, TransactionDemo, TodoList
  - Fixed documentation examples in `docs/DOCUMENTATION_CHANGELOG.md`, `docs/examples/ProjectionModelsExamples.md`, `docs/core-features/ProjectionModels.md`, and `docs/advanced-topics/FieldLevelSecurity.md`

### Deprecated

### Removed
- **WithClientExtensions** - Removed `Oproto.FluentDynamoDb/Requests/Extensions/WithClientExtensions.cs`
  - Extension methods replaced with instance methods of the same name and signature
  - No code changes required - existing `builder.WithClient(client)` calls work unchanged
  - _Requirements: 2.1, 2.3_

### Fixed
- **Documentation API Corrections** - Comprehensive fix for incorrect API method references across all documentation
  - Replaced `ExecuteAsync()` with correct method names throughout documentation:
    - `GetItemAsync()` for GetItemRequestBuilder
    - `PutAsync()` for PutItemRequestBuilder
    - `UpdateAsync()` for UpdateItemRequestBuilder
    - `DeleteAsync()` for DeleteItemRequestBuilder
    - `ToListAsync()` for QueryRequestBuilder and ScanRequestBuilder
    - `CommitAsync()` for transaction builders
  - Fixed return value access patterns to use `ToDynamoDbResponseAsync()` when accessing `response.Attributes`
  - Added alternative examples using `DynamoDbOperationContext.Current` for context-based access
  - Updated XML documentation comments in source files (DeleteItemRequestBuilder, UpdateItemRequestBuilder, PutItemRequestBuilder)
  - Corrected examples in 20+ documentation files across getting-started, core-features, advanced-topics, examples, and reference sections
  - Created `docs/DOCUMENTATION_CHANGELOG.md` for tracking documentation corrections separately from code changes
  - Updated `.kiro/steering/documentation.md` with documentation changelog requirements

- **Options Propagation in Batch and Transaction Get Operations** - Fixed `FluentDynamoDbOptions` not being passed to entity deserialization
  - `BatchGetResponse` now accepts and propagates `FluentDynamoDbOptions` to `FromDynamoDb()` calls
  - `TransactionGetResponse` now accepts and propagates `FluentDynamoDbOptions` to `FromDynamoDb()` calls
  - `BatchGetBuilder` captures options from request builders and passes to response
  - `TransactionGetBuilder` captures options from request builders and passes to response
  - Enables JSON deserialization of `[JsonBlob]` properties in batch/transaction get results
  - Enables logging during entity hydration in batch/transaction operations

- **Options Propagation in Source-Generated Hydrators** - Fixed `IAsyncEntityHydrator` not receiving options
  - Added `FluentDynamoDbOptions? options = null` parameter to `IAsyncEntityHydrator<T>` interface methods
  - Updated `HydratorGenerator` to generate code that accepts and passes options to `FromDynamoDbAsync()`
  - Updated `EnhancedExecuteAsyncExtensions` to pass options to `HydrateAsync()` and `SerializeAsync()` calls
  - Enables field encryption and JSON serialization in async hydration scenarios

- **Composite Entity Assembly (ToCompositeEntityAsync)** - Fixed `ToCompositeEntityAsync()` not populating related entity collections
  - Fixed `IsMultiItemEntity` flag not being set for entities with `[RelatedEntity]` attributes
    - `EntityAnalyzer` now sets `IsMultiItemEntity = true` when entity has relationships
    - Enables proper multi-item `FromDynamoDb` code generation for composite entities
  - Fixed wildcard pattern matching for multi-segment sort key patterns
    - Patterns like `"INVOICE#*#LINE#*"` now correctly match sort keys like `"INVOICE#INV-001#LINE#1"`
    - Implemented regex-based pattern matching with proper delimiter handling
    - Supports `#`, `_`, and `:` delimiters with automatic detection
  - Fixed primary entity identification in multi-item queries
    - `FromDynamoDb` now identifies the primary entity item using the entity's sort key pattern
    - Non-collection properties are populated from the primary entity, not the first item
    - Returns `null` when no primary entity item is found in the result set
  - Added comprehensive property-based tests for all correctness properties
  - _Requirements: 1.1, 1.2, 1.3, 2.1, 2.2, 2.3, 3.1, 3.2, 3.3, 4.1, 4.2, 4.3, 5.1, 5.2, 5.3_

- **Compile Warning Reduction** - Eliminated all 1,182 compile-time warnings across the solution
  - Reduced warning count from 1,182 to 0 (target was < 100)
  - Fixed Roslyn analyzer warnings (RS2008, RS1032) in Source Generator project
  - Added analyzer release tracking files (AnalyzerReleases.Shipped.md, AnalyzerReleases.Unshipped.md)
  - Disabled AOT/trimming analysis for Source Generator project (runs at compile time, not in user binaries)
  - Fixed nullable reference type warnings (CS8604, CS8601, CS8602, CS8625, CS8618) in main library
  - Added pragma suppressions for AOT warnings (IL2026, IL3050) in DynamoDbMappingException (debugging only)
  - Added pragma suppressions for example code files (CS0618, CS1998) - documentation examples
  - Suppressed test project warnings appropriately (nullable, async, xUnit, AOT/trimming)
  - Fixed nullable warning in SpatialQueryExtensions for pagination token handling
  - Fixed nullable warning in DynamoDbIndex constructor
  - Fixed nullable warning in UpdateExpressionTranslator for list item handling
  - Improved logger call patterns in BatchGetBuilder, QueryRequestBuilder, and ScanRequestBuilder
  - All test projects now have appropriate NoWarn settings for test-specific warnings
  - Build now completes with 0 warnings and 0 errors on clean build

- **GetItemRequestBuilder** - Fixed bug where empty `ExpressionAttributeNames` dictionary was being set when no attribute names were used, causing DynamoDB to reject requests with "ExpressionAttributeNames can only be specified when using expressions" error

- **GitHub Actions** - Fixed parallel build issues causing file locking conflicts with source generator by adding `/maxcpucount:1` flag to build commands

- **Sensitive Data Redaction** - Fixed sensitive data not being redacted in log messages for properties marked with `[Sensitive]` attribute
  - Added `IsSensitive` property to `PropertyMetadata` for runtime sensitivity detection
  - Updated `ExpressionTranslator.CaptureValue()` to check `PropertyMetadata.IsSensitive` for redaction decisions
  - Updated `MapperGenerator` to populate `IsSensitive = true` in generated `PropertyMetadata` for sensitive properties
  - Sensitive property values now correctly show as `[REDACTED]` in debug logs while actual values are used in DynamoDB queries

- **Source Generator Missing Using Directive** - Fixed compilation errors in generated code when using `FluentDynamoDbOptions`
  - Added missing `using Oproto.FluentDynamoDb;` directive to `TableGenerator.cs` and `EntitySpecificUpdateBuilderGenerator.cs`
  - Generated table classes and update builders now correctly resolve `FluentDynamoDbOptions` type

- Fixed duplicate index generation on tables
- Fixed fluent chaining in `TypeHandlerRegistration` to allow multiple `.For<T>()` calls in discriminator-based routing
- **Format String Application in Update Expressions** - Format strings now consistently applied in all update expression operations
  - Format strings from entity metadata now applied in SET operations
  - Format strings applied in arithmetic operations (e.g., `x.Score + 10`)
  - Format strings applied in DynamoDB functions (IfNotExists, ListAppend, ListPrepend)
  - Ensures data consistency across PutItem, UpdateItem, and TransactWrite operations
  - Previously, format strings were only applied in some contexts, leading to inconsistent data formats
  - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.5_

### Security


## [0.5.0] - 2025-11-01

### Added
- Source generation for automatic entity mapping, field constants, and key builders
- Fluent API for all DynamoDB operations (Get, Put, Query, Scan, Update, Delete)
- Expression formatting with String.Format-style syntax for concise queries
- LINQ expression support for type-safe queries with lambda expressions
- Composite entities support for complex data models and multi-item patterns
- Custom client support via `.WithClient()` for STS credentials and multi-region setups
- Batch operations (BatchGet, BatchWrite) with expression formatting
- Transaction support (TransactWrite, TransactGet) for multi-table operations
- Stream processing with fluent pattern matching for Lambda functions
- Field-level security with `[Sensitive]` attribute for logging redaction
- Field-level encryption with `[Encrypted]` attribute and KMS integration
- Multi-tenant encryption support with per-context keys
- Comprehensive logging and diagnostics system with `IDynamoDbLogger` interface
- Microsoft.Extensions.Logging adapter package (`Oproto.FluentDynamoDb.Logging.Extensions`)
- Conditional compilation support to disable logging in production builds
- Structured logging with event IDs and log levels
- Operation context (`DynamoDbOperationContext`) for accessing metadata
- Global Secondary Index (GSI) support with dedicated query builders
- Pagination support with `IPaginationRequest` interface
- AOT (Ahead-of-Time) compilation compatibility
- Trimmer-safe implementation for Native AOT scenarios
- S3 blob storage integration (`Oproto.FluentDynamoDb.BlobStorage.S3`)
- KMS encryption integration (`Oproto.FluentDynamoDb.Encryption.Kms`)
- FluentResults integration (`Oproto.FluentDynamoDb.FluentResults`)
- Newtonsoft.Json serialization support (`Oproto.FluentDynamoDb.NewtonsoftJson`)
- System.Text.Json serialization support (`Oproto.FluentDynamoDb.SystemTextJson`)
- Comprehensive documentation with guides for getting started, core features, and advanced topics
- Integration test infrastructure with DynamoDB Local support
- Unit test coverage across all major components
- Format specifiers for DateTime (`:o`), numeric (`:F2`), and other types
- Sensitive data redaction in logs to protect PII
- Diagnostic utilities for debugging and troubleshooting
- Performance metrics collection for operation monitoring

### Changed
- N/A (Initial release)

### Deprecated
- N/A (Initial release)

### Removed
- N/A (Initial release)

### Fixed
- N/A (Initial release)

### Security
- Field-level encryption with AWS KMS for protecting sensitive data at rest
- Automatic redaction of sensitive fields in logs to prevent PII exposure
- Multi-tenant encryption key isolation for secure multi-tenancy scenarios

[Unreleased]: https://github.com/oproto/fluent-dynamodb/compare/v0.8.0...HEAD
[0.8.0]: https://github.com/oproto/fluent-dynamodb/compare/v0.5.0...v0.8.0
[0.5.0]: https://github.com/oproto/fluent-dynamodb/releases/tag/v0.5.0
