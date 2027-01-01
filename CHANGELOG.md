# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html) version numbers.

## [Unreleased]
Changes after 1.2.1 are added here.

## [1.2.1] - 2027-01-01

These notes use the Keep a Changelog headings (Added, Changed, Fixed) and add one block of their own, **Before you upgrade**, first. It lists the changes that can affect existing code or stored data.

### Before you upgrade
- **An empty `Dictionary<string, T>` or list is stored as `M: {}` or `L: []` (#471, see Changed).** Stored data changes for items written after the upgrade: where an empty collection used to leave the attribute absent, the item now holds `{}` or `[]`. A filter or condition that uses `attribute_not_exists` on such an attribute to mean "empty" behaves differently for those items. Items that are already stored are unchanged. A 1.2.0 process reads `M: {}` and `L: []` without an error, but a 1.2.0 writer drops the attribute again when it writes an item back, so in a mixed deployment an item can change between "absent" and `{}` or `[]`, and `attribute_exists` fails for an item that a 1.2.0 writer rewrote. Upgrade every writer.
- **Result methods return the error type of the AWS exception (#460, see Fixed).** Code that matches `MappingError` for a failed condition, a missing table or throttling stops matching: a failed condition is an `OptimisticLockingError` now, and the other AWS errors keep their own types.
- **A nested update model held in a variable throws (#452, see Fixed).** `Update().Set(x => new Model { Address = addressModel })` throws `UnsupportedExpressionException` when `Set()` is called. Before, it wrote the type name of the model as a string into the attribute, and items that were updated this way hold that text. Build the nested model inline or skip it with `x.Address.NoUpdate()`.
- **`HasValue` and `.Value` of a nullable property in a lambda condition are translated (#443, see Fixed).** A filter or condition that used them matched nothing before and now matches by `attribute_exists` or the property value. The shapes that no existence check can express throw an error that names the property, when the condition is built.
- **A composite read of an entity with `[RelatedEntity]` reads collection properties from the primary item (#477, see Fixed).** Data that was written back from such a read in an earlier version may need a check, and a `[DynamoDbMap]` list element that fails to map now throws instead of being dropped.

### Added
- `NoUpdate()` on a nested map member of an update lambda: `Set(x => new Model { Address = flag ? new AddressUpdateModel { ... } : x.Address.NoUpdate() })` writes the nested paths when `flag` is true and nothing when it is false. The source generator emits the method on the update expressions class of every entity; an entity with its own property named `NoUpdate` gets no method (#452).

### Changed
- An empty (not null) `Dictionary<string, T>` or list property is stored as an empty map (`M: {}`) or an empty list (`L: []`) by `Put` and by an update that assigns the whole value, and reads back as an empty collection (#471). Before, `Put` left the attribute out and an update stored `NULL`, so `ADD #map.#key :n` on a map that was never created failed. An `L: []` of a list of scalars used to read as `null` (or the property initializer) and reads as an empty list now. `null` still drops the attribute on `Put` and stores `NULL` in an update, `NoUpdate()` and `Remove()` are unchanged, and an empty set is still not written by `Put` because DynamoDB rejects it (an update that assigns an empty set as a whole still stores `NULL`). A lambda condition that compares a `List<DateTime>` or `Dictionary<string, DateTime>` with an empty collection also matches `L: []` and `M: {}`. See [Before you upgrade](#before-you-upgrade), [Empty Collection Handling](docs/advanced-topics/AdvancedTypes.md#empty-collection-handling) and [Data Migration](docs/reference/DataMigration.md#10-changes-that-need-another-action).
- The dependency ranges of `Newtonsoft.Json`, `FluentResults` and `Amazon.Lambda.DynamoDBEvents` have no upper bound any more, so an application can use a newer major version of these packages without a restore warning (#465, #306). This changes the dependencies of `Oproto.FluentDynamoDb.NewtonsoftJson`, `Oproto.FluentDynamoDb.FluentResults` and `Oproto.FluentDynamoDb.Streams`, in both the net8.0 and net10.0 dependency groups. The minimum versions (13.0.3, 4.0.0 and 3.1.1) are unchanged, and the ranges of the `AWSSDK.*` packages and `AWS.Cryptography.EncryptionSDK` are unchanged.
- Documentation (#454, #461, #472). The README reflects 1.2.0 and was reviewed: the feature maturity lists describe each feature in one clause, the Native AOT, key prefix and generated class statements match the library, the complete samples have the `using` they need to compile, the stream record names are INSERT, MODIFY and REMOVE, the composite entity text states the one-page limit, and the documentation section is shorter. It also lists the supported frameworks and the nine packages, and points to the upgrade notes. The nine package READMEs, the QuickStart and Installation samples, the key prefix text (`Get`, `Put`, `Update` and `Delete` apply the prefix) and the documentation hub are corrected. The FluentResults README no longer lists the error types `ProjectionValidationError` and `DecryptionError`, which the library never produces. The pages that showed `catch (ConditionalCheckFailedException)` around `PutAsync()`, `UpdateAsync()` and `DeleteAsync()` now show that a failed condition is a `DynamoDbMappingException` with the AWS exception as `InnerException`, and that `DynamoDbTransactions.Write` throws `TransactionCanceledException` itself (see [A Failed Condition](docs/core-features/BasicOperations.md#a-failed-condition)). A design without the wrapper is tracked in #472.
- A documentation sample that shows `using` lines is a complete sample and shows every `using` it needs, and `tools/docs-validate` checks that (#462). This affects contributors who add samples. Before, the snippet check imported the library and `Amazon.DynamoDBv2` namespaces for every snippet, so 171 samples in 52 files compiled without the `using Oproto.FluentDynamoDb.Requests.Extensions;`, `using Amazon.DynamoDBv2;` and other lines a reader needs. Those lines are added. A snippet with at least one `using` directive is now compiled a second time with only its own usings and fails with the cause `missing-using` that names the lines to add. Fragments and entity-only snippets without `using` lines are unchanged.

### Fixed
- A failed condition in `UpdateAsyncResult`, `PutAsyncResult` and `DeleteAsyncResult` is an `OptimisticLockingError`, and the other AWS errors (a missing table, throttling, a transaction conflict, an idempotency mismatch, a collection size limit, a service error, an expired iterator) keep their own error types: the Result methods map the AWS exception inside the `DynamoDbMappingException` that the typed terminals throw (#460). This applies to every Result method that goes through a typed terminal (get, query and scan lists and composite reads, put, update, delete, the PartiQL select, the spatial queries and the generated convenience methods). Before, every such failure was a `MappingError`, so code that matches `MappingError` for a conditional failure stops matching. An AWS exception that has no error type of its own (a `ValidationException`, for example) is now an `UnexpectedError`, as it already was in the batch, transaction and PartiQL statement methods. The `DynamoDbMappingException` stays in `error.Reasons`, and the throwing methods are unchanged. A `DynamoDbMappingException` with a cause that is not a failure of the DynamoDB service (a value that does not convert, a blob, encryption or blind index failure) stays a `MappingError`.
- `HasValue` and `.Value` of a nullable property in a lambda condition are translated: `HasValue` is `attribute_exists` (negated, `attribute_not_exists`) and `.Value` is the property itself, with its `Format` and the conversion of a `[TimeToLive]` property (#443). This holds in a scan or query filter and in the condition of a put, update, delete and transaction condition check, and for a member of a nested map. Before, they built a path to a child attribute that does not exist, so the condition matched nothing without an error. `HasValue` means that the attribute exists: an explicit DynamoDB `NULL` (`= null` in an update, or another writer) exists, while `x.P == null` matches only an explicit `NULL`. The shapes that no existence check can express throw `UnsupportedExpressionException` that names the property: `GetValueOrDefault()`, `HasValue` compared with another property or condition, a member below `Value` (`x.At.Value.Year`), `Value` under a narrowing, checked or rounding cast, `HasValue` or `Value` of a list element, `.Value` of an `[Encrypted]` property and `x.Status.Value == Status.Shipped` of a nullable enum (use `x.Status == Status.Shipped`). `HasValue` in a key condition throws `InvalidKeyExpressionException`: use it in the filter (`Query(keyCondition, x => x.P.HasValue)`).
- A nested update model held in a variable (captured by the lambda), a field, a property or a method result in `Update().Set(x => new Model { ... })` throws `UnsupportedExpressionException` instead of writing the type name of the model as a string (#452). Build the nested model inline or skip it with `x.Member.NoUpdate()`. A captured `null` is still `SET attr = NULL`.
- The `MicrosoftExtensionsLoggingAdapter` renders the named placeholders of the library's log messages (`{EntityType}`, ...) and keeps them as structured properties (#444). Before, the raw template was logged and the arguments were lost. Values are formatted with the invariant culture, as in every `ILogger` message, and a call with fewer arguments than placeholders logs `(null)` for the missing ones. A logging sink now receives what the library passes as arguments (entity and property names, counts, table and index names, expression text with `:p0` style placeholders, and items after redaction); the adapter does not format or copy the arguments.
- An entity with one computed key and one bare key of a non-string type (`DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `int`, `long`, `Guid`, `decimal`, an enum, `TimeSpan` or `char`), on either the partition key or the sort key, generates typed `Get`, `Delete`, `Update` and `ConditionCheck` overloads that compile, and the bare key takes its own type (#433). Before, the generated accessor did not compile (CS1503).
- A composite read of an entity with a `[RelatedEntity]` property reads every attribute-mapped collection property from the primary item, as a read of that item alone does (#477). This covers `ToCompositeEntityAsync`, `ToCompositeEntityListAsync` and the multi-item `FromDynamoDb` and `FromDynamoDbAsync`. Before, the generated code read such a property one element per item, as if a collection were spread over the items, which nothing writes: `Put` stores a list, set or map as one `L`, `SS`, `NS` or `M` attribute of the primary item. The defect was in every released version since 1.0.0 (1.1.1 and 1.2.0 included) and in v1.2.1-beta.1 and v1.2.1-beta.2, and the empty `L: []` that #471 writes made the most common case fail too. The result depended on the kind: a `List<string>` (and its interface forms, `List<string>?` and `List<Ulid>`) read as `[null]` (for `Ulid`, one empty value) and a `Put` of that entity failed with "Supplied AttributeValue is empty, must contain exactly one of the supported datatypes"; a `List<int>`, `long`, `decimal`, `double`, `float`, `Guid`, `DateTime`, `DateTimeOffset` or `byte[]` list threw `DynamoDbMappingException`; a `List<bool>` read as `[false]`, a `[JsonBlob]` `List<string>` as one element of JSON text and a `[JsonBlob]` list of entities as an empty list, which a `Put` accepts; and the generated code of an entity with a `HashSet<T>`, `ISet<T>`, `IReadOnlySet<T>`, `Dictionary<string, T>`, `List<short>`, `byte`, `sbyte`, `ushort`, `uint`, `ulong`, `List<DateOnly>`, `List<TimeOnly>`, `List<char>`, `List<TimeSpan>`, enum list or `[JsonBlob]` collection of another type did not compile. Only a `[DynamoDbMap]` list of entities read the stored value. The read does not change stored data. **Data that was written back from such a read may need a check:** a `Put` of an entity that a composite read returned replaced a stored `List<bool>`, `[JsonBlob] List<string>` or `[JsonBlob]` list of entities with the wrong value (the other kinds were rejected or the read threw, so nothing was written). Reads of an empty list, an absent attribute and a `NULL` attribute now give what the single-item read gives. **One read changes for a kind that worked:** a `[DynamoDbMap]` list element that fails to map used to be dropped with warning event 1030 while the other elements were kept (and a write-back lost it); it now throws `DynamoDbMappingException`, as the single-item read does.
## [1.2.0] - 2026-12-19

These notes use the Keep a Changelog headings (Added, Changed, Removed, Fixed, Security) and add two blocks of their own: **Before you upgrade** after Security, and **Known limitations** at the end. The breaking changes of this release cut across the Keep a Changelog headings, and a reader who moves from 1.1.1 needs them in one place, grouped by what breaks.

**1.2.0 is a reliability release.** Most of it fixes places where the library wrote or read the wrong data, or produced code that did not compile:

- Entity shapes that used to generate uncompilable code now compile, or fail with one clear diagnostic that names the problem.
- Numbers, dates, times and keys are written as the same text in every culture.
- Conditions, filters and updates write the same text as `Put`. One exception: an `[Encrypted]` `DateTime` with both a `DateTimeKind` and a `Format` (see [Known limitations](#known-limitations)).
- Several paths where a decrypted value could reach an exception or a log are closed.

It also adds the blind index (search an `[Encrypted]` `string` property by equality) and the opt-in `DateTimeEnforcement` setting.

**1.2.0 also changes stored data and key text, and removes or changes some public API.** Every breaking change is listed under *Before you upgrade*.

Who must read what:
- **Everyone upgrading from 1.1.1:** [Security](#security) and [Before you upgrade](#before-you-upgrade).
- **Applications that use `[Encrypted]` number or `bool` properties with `Update(...).Set(...)`:** the first item under Security, and [DataMigration group 3](docs/reference/DataMigration.md#3-encrypted-numbers-and-booleans-written-by-an-update).
- **Applications with computed keys, key prefixes, `DateTime` or `DateTimeOffset` in keys or lists, TTL attributes, or encrypted date, time and number values:** the stored-data table and the [DataMigration](docs/reference/DataMigration.md) page.
- **Code with hand-written projections, `IProjectionModel<T>`, index constructors, `[BlobReference]`, `WithEncryptionContext` or `ProjectionValidationException`:** the removals list.
- **Everything else:** the build-error table and the new diagnostics. Most entities build and run unchanged.

The full per-pull-request log of the 1.2 work (the entries that these notes were written from) is kept in [Changelog 1.2 Detail](docs/reference/Changelog-1.2-Detail.md). Each item below names the issue or pull request numbers to look up there.

### Security

- **1.1.1 wrote plain text instead of ciphertext for an `[Encrypted]` number or `bool` in `Update(...).Set(...)`. Fixed in 1.2.0 (#285, #297).** In 1.1.1 a lambda `Update(...).Set(...)` that assigned a value to an `[Encrypted]` property of type `int`, `long`, `short`, `byte`, `sbyte`, `ushort`, `uint`, `ulong`, `decimal`, `double`, `float` or `bool` (or a nullable form of these) sent a plain `N` or `BOOL` attribute and never called the encryptor. 1.2.0 sends ciphertext (`B`) for the same update. Strings, `Guid` and the date and time types were already encrypted by 1.1.1; `char`, enum, `TimeSpan` and `byte[]` properties with `[Encrypted]` did not compile in 1.1.1.
- **The upgrade does not repair items that 1.1.1 already updated.** Nothing in 1.2.0 rewrites an item on read or at startup, so the plain value stays in the live item until the attribute is written again, and it stays in every existing backup and stream record for as long as those are retained (writing the attribute again does not change them). Both 1.1.1 and 1.2.0 read such an attribute as the default value of the property (`0`, `false`, `null`, or the initializer of a `string`) with no error. A `Put` of the whole entity that was read this way writes that default back as ciphertext and the original value is lost. Find the items with the scan job of [DataMigration group 3](docs/reference/DataMigration.md#3-encrypted-numbers-and-booleans-written-by-an-update) (a dry run prints the key, the attribute name and the stored type, never a value). The job recovers an item only while the plain attribute is still there.
- **A fleet that mixes 1.1.1 and 1.2.0 writers keeps producing plain text until every writer is on 1.2.0.** The 1.1.1 update does not depend on the state of the item: it replaces ciphertext, written by a `Put` or by a 1.2.0 process, with a plain `N` or `BOOL`, and every reader, 1.1.1 or 1.2.0, then reads the default value. A 1.2.0 reader cannot prevent it. Upgrade every writer, then run the job. A 1.1.1 reader of the ciphertext that a 1.2.0 process wrote is correct under en-US and can return a wrong value or throw for `decimal`, `double` and `float` under cultures with a decimal comma (the 1.1.1 culture defect fixed by #277).
- **Unchanged since 1.1.1:** a format-string or manual `Set(...)` and `WithValue(...)` on an `[Encrypted]` property stores the value as you pass it and never calls the encryptor, in every version. Encrypt the value yourself, or use the lambda form (see [Field Encryption](docs/core-features/ExpressionBasedUpdates.md#field-encryption) and the [Encryption Guide](docs/core-features/encryption-guide.md)).
- **SECURITY: An Exception Raised While Reading an `[Encrypted]` or `[Sensitive]` Property No Longer Contains the Value** (#344). The `FormatException` inside a `DynamoDbMappingException` used to quote the decrypted text, so a logger that wrote the exception chain wrote the plain text of the property, once per item of a `Scan` or `Query`. The inner exception now names the property and the expected type and has no inner exception and no `Data`. A `[Sensitive]` property that is not encrypted gets `Attribute value: [redacted]`.
- **SECURITY: The Remaining Paths Where a Decrypted or `[Sensitive]` Value Could Reach an Exception, `Exception.Data` or a Log Call** (#349, follow-up to #344). A cancelled or failed decrypt, a property setter that throws, the write, upload, cleanup and delete paths of a `[Sensitive]` or `[Encrypted]` blob, the sort key of a related child item, and a failed `IFieldEncryptor.EncryptAsync` no longer carry the value, its reference key or the cause message in an exception, `Exception.Data` or a log call. The exception types and messages changed: see the runtime table.
- **BREAKING (security): Assigning a Value to an `[Encrypted]` Member of a Nested Map in an Update Is `UnsupportedExpressionException`, Not Clear Text in the Item** (#392). On 1.1.1 such an update stored the value in clear text. Items that 1.1.1 wrote this way hold clear text: [DataMigration group 5](docs/reference/DataMigration.md#5-an-encrypted-member-of-a-nested-map-that-an-update-assigned).
- **A lambda that used an `[Encrypted]` property in a comparison no longer sends the plain value (#251), and the four-type-argument `Set<T, TEntity, TUpdateExpressions, TUpdateModel>(lambda)` overload now encrypts an `[Encrypted]` source (#320).** `WithFilter(x => x.Ssn == "123-45-6789")` built `#attr = :p` with the plain value on 1.1.1; it throws `UnsupportedExpressionException` now. The four-type-argument overload did not store its expression context on 1.1.1, so the async terminal never encrypted the assigned value and sent its plain text. It stores the context as the three-argument overload does now.
- **`DynamoDbOperationContext.EncryptionContextId` no longer leaks between concurrent flows (#311).** On 1.1.1 a child task that set a different id changed the id that the parent and the sibling tasks read, which could bind ciphertext to another tenant's context id at encrypt time. The id is per flow now.

### Before you upgrade

The tables are grouped by what breaks: build errors, source and binary compatibility, startup, stored data, and run-time behavior. The first column is the label of the entry in the per-PR log, followed by its issue or pull request numbers. [DataMigration](docs/reference/DataMigration.md) says for each stored-data family who is affected, how to detect it and how to rewrite it; [Stored Formats](docs/reference/StoredFormats.md) lists the text that every date and time value is stored as.

> **Mixed fleets: do not run 1.1.1 and 1.2.0 writers side by side on the same data for the families below.** 1.2.0 has no read fallback for old key text or old encrypted text (an `[Encrypted]` property that declares a `Format` is the one exception). A 1.2.0 node reads what both versions write for plain attributes, collections, maps, blobs and enum names; for these families it does not, and a 1.1.1 node keeps writing the old form until it is upgraded:
> - computed and prefixed keys with a `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `decimal`, `double` or `float` component or a non-ASCII-minus integer: one entity gets two key texts, each version misses the other's items, duplicate items appear, and computed GSI keys do not match;
> - encrypted date, time and (outside en-US) number values: a 1.1.1 node writes the old text, a 1.2.0 node throws when it reads it (the reverse works);
> - `List<DateTime>` and `Dictionary<string, DateTime>` with a declared kind or `Format`, and `[TimeToLive]` and `DateTime` values written by a lambda condition or update: different stored text, and a TTL attribute that holds an `S` and an `N` at once;
> - `DateOnly` and `TimeOnly` written through a format string or PartiQL: culture text from 1.1.1 and ISO text from 1.2.0 in one attribute, and a mapper of either version throws on the culture form;
> - an `[Encrypted]` number or `bool` changed by `Update(...).Set(...)` (see Security): a 1.1.1 node writes plain text over ciphertext;
> - tables created by `CreateTableAsync` for a number key with a `Format` or an `sbyte` key, and `SchemaValidator` at startup.
>
> A 1.1.1 node that only reads what 1.2.0 wrote is in good shape for the same bytes, with a few read differences listed in the run-time table. The safe order is: migrate or stop writing the affected families first, then roll every writer.

#### Build errors and new diagnostics

Entities and code that built on 1.1.1 and fail now, and shapes that failed with `CS` errors in a generated file and now give one named error. The codes are listed one by one [below](#new-and-changed-diagnostics).

| Change | What changes and what to do |
|---|---|
| BREAKING (build): Diagnostic DYNDB141: [RelatedEntity] Type Is Not an Entity (#282) | A `[RelatedEntity]` whose type is not `[DynamoDbTable]` or `[DynamoDbEntity]` is error [DYNDB141](docs/diagnostics/DYNDB/DYNDB141.md). On an entity without `[SortKey]` it built with warning DYNDB016 on 1.1.1; on an entity with a sort key it gave `CS0117` in a generated file. Mark the type or remove the property. |
| BREAKING (build, `PROJ007`): Projection Diagnostics PROJ007 and PROJ008 (#264, #246, #269) | [PROJ007](docs/diagnostics/PROJ/PROJ007.md) (error) rejects a projection property that cannot be mapped: an `[Extracted]` property without its key property, a source property without `[DynamoDbAttribute]`, a related entity, no setter or an `init` setter, and a record projection (records were skipped silently). `PROJ008` is a warning for attributes that a projection property ignores. The first two shapes built on 1.1.1. |
| BREAKING (build): `DYNDB129`, `DYNDB141`, `PROJ007` and `FDDB091` Are Build Errors for Code That Built on 1.1.1 (#291, #282, #264, #224) | Four shapes built on 1.1.1 and are errors now, with no source change: `DYNDB129` (a `Prefix` on a non-string key), `DYNDB141` (see above), `PROJ007` (see above) and `FDDB091`. `FDDB091` replaces warning `DYNDB036` for a `[Computed]` `Format` with a named placeholder next to explicit source properties; 1.1.1 built it, but `string.Format` threw the first time a key was built, so no item can have been written with such a key. Each diagnostic page says how to fix the shape. |
| BREAKING: A `Prefix` on a Non-String Key Is a Build Error (`DYNDB129`) (#291) | `[PartitionKey(Prefix = ...)]` or `[SortKey(Prefix = ...)]` on an `int`, `long`, `decimal`, `Guid`, `DateTime`, enum or any other non-`string` key is error [DYNDB129](docs/diagnostics/DYNDB/DYNDB129.md). It built on 1.1.1 and threw on every read. To prefix a typed value use a `[Computed("CUSTOMER#{CustomerId}")]` string key with an `[Extracted]` component. |
| BREAKING: A Nullable Key Part Is a Build Error (`DYNDB132`) (#329) | A nullable key part (a bare `int?`, `Guid?` or `DateTime?` key, a nullable value-type component of a computed key, a `string?` component of a computed pk or sk) is error [DYNDB132](docs/diagnostics/DYNDB/DYNDB132.md). On 1.1.1 these shapes failed with `CS` errors in generated files that did not name the property. Make the part non-nullable. |
| BREAKING: `Format` on a `string` Property Is Error `DYNDB145` (#340) | A `Format` on a `string` or `string?` property is error [DYNDB145](docs/diagnostics/DYNDB/DYNDB145.md). It failed with `CS0030` in a generated file on 1.1.1, except one shape that built: a constant `string` key (`public string Sk => "PROFILE";` or `public string Sk { get; } = "PROFILE";`) with a `Format`. The mapper wrote the constant as it is and ignored the `Format`. Remove the `Format`; the stored value does not change. |
| BREAKING: `Format` on a `Guid`, `Ulid`, `bool` or `byte[]` Property Is Error `DYNDB145` (#362) | A `Format` on a `Guid`, `Ulid`, `bool` or `byte[]` property (and nullable forms) is error [DYNDB145](docs/diagnostics/DYNDB/DYNDB145.md). On 1.1.1 the generated code did not compile (`CS0030`, `CS0029`, `CS0019` or `CS1503`). Remove the `Format`. |
| BREAKING: `[GenerateAccessors]` with `Private` or `Protected` is a build error (#240) | `[GenerateAccessors(Modifier = Private)]` or `Protected` is error [FDDB007](docs/diagnostics/FDDB/FDDB007.md). For the default entity of a table (every single-entity table) the generated table class failed with `CS0122` on 1.1.1, and so did partial-class code that called the accessor. In a multi-entity table the same attribute on a non-default entity built as long as nothing called the accessor, so that project now fails. Use `Modifier = AccessModifier.Internal`, or hide the accessor property with `[GenerateEntityProperty(Modifier = AccessModifier.Private)]`. |
| BREAKING: An Accessor or Index Property Named Like Another Member of the Table Class Is Error `DYNDB146` (#368) | An accessor or index property named like a member of the generated table class (`Options`, `Name`, `Query`, `Get`, ...), or two accessors with one name, is error [DYNDB146](docs/diagnostics/DYNDB/DYNDB146.md). It gave `CS0102` in the generated table file on 1.1.1. Rename the accessor or index property. |
| BREAKING: `[BlobStorage]` with `[Encrypted]` Is Error DYNDB140, Not `CS0117` (#280) | `[BlobStorage]` together with `[Encrypted]` is error [DYNDB140](docs/diagnostics/DYNDB/DYNDB140.md). The generated read path called `BlobData<T>.Parse(...)`, which does not exist (`CS0117`). Use `[BlobStorage]` with `[Sensitive]` and let the blob provider encrypt the content, or `[Encrypted]` on an inline property. |
| BREAKING: Unsupported Property and Entity Shapes Are Errors, Not Errors in a Generated File (#248) | Entity shapes that failed with `CS` errors in a generated file now give one named error and no generated code for the entity: `{ get; init; }`, no setter or `required` on a mapped property (`DYNDB136`), a positional record, primary constructor, `abstract` entity or `record struct` (`DYNDB137`), a nested entity or `List<T>` of one without `[DynamoDbMap]` (`DYNDB135`), `Dictionary<int, T>`, `List<List<T>>` and similar (`DYNDB134`), an enum `Format` (`DYNDB138`). No shape that built on 1.1.1 is affected. |
| BREAKING: `[Encrypted]` on a Collection, Map, Nested Entity, GeoLocation or JSON Blob Is Error DYNDB133 (#314) | `[Encrypted]` on a `List<T>`, `HashSet<T>`, array other than `byte[]`, dictionary, `[DynamoDbMap]` or `[DynamoDbEntity]` property, `GeoLocation` or `[JsonBlob]` is error [DYNDB133](docs/diagnostics/DYNDB/DYNDB133.md). The generated reader did not compile on 1.1.1 (`CS0117`, `CS1525`), so no data was written. Keep the sensitive value in an `[Encrypted]` string, for example serialized JSON. |
| BREAKING: A Shape That Depends on an Entity With Errors Reports One Clear Error and No Error in a Generated File (#366) | A projection, a bare `[RelatedEntity]` or a `[UseProjection]` index that depends on an entity with an error now reports the root cause (`DYNDB139`, `DYNDB160`, `DYNDB161`) and no `CS` error in a generated file. All of these cases failed to build on 1.1.1. A project that suppresses `FDDB060` or `FDDB130` by id does not match the new ids. |
| BREAKING: `DateTimeKind` and `Format` of `[DynamoDbAttribute]` Are Read as Constants; an Argument That Cannot Be Read Is Warning `DYNDB159` (#379) | The generator now reads `DateTimeKind` and `Format` of `[DynamoDbAttribute]` from the semantic model. Spellings that 1.1.1 ignored without a message (`using static`, a `const` field, a cast, a parenthesized value, a constant concatenation) now take effect, so the property is written, read and queried with the declared kind and format: a stored value can change (a `Local` value is written as `...Z`, a `Format` is applied). `Format = null` and `Format = default` were read as the text `null` or `default` and are now "no format". An argument that is not a constant is warning `DYNDB159`. Check the entities that spell either argument in these ways. |
| BREAKING: Attribute Arguments Are Read as Constants, and an Argument That Cannot Be Read Is Warning `DYNDB159` (#369) | The same rule for the other attribute arguments (table name, attribute name, index names, key `Prefix`, `[Computed]` and `[Extracted]` arguments, `[Encrypted(KeyAlias = ...)]`, `ProjectionType` and others). A constant that 1.1.1 skipped now takes effect: an entity with `[DynamoDbTable(Names.Users)]` was not generated and now is; a property with `[DynamoDbAttribute(Names.Pk)]` was not mapped and is now stored under that name; a key with `[PartitionKey(Prefix = Names.Order)]` had no prefix and is now prefixed, so `Get` looks for other key text than before (re-key such items, see [DataMigration group 10](docs/reference/DataMigration.md#10-changes-that-need-another-action)). A constant `null` is "not set". New warning `DYNDB159` names an argument that is not a constant. |

#### Source and binary compatibility

| Change | What changes and what to do |
|---|---|
| BREAKING: `IProjectionModel<T>` Extends `IReadOnlyEntity` and `FromDynamoDb(item)` Is Removed From It (#264) | A hand-written `IProjectionModel<T>` must also implement `IReadOnlyEntity` (`FromDynamoDb<TSelf>`, `GetPartitionKey`, `GetEntityMetadata`), and `static abstract T FromDynamoDb(item)` is gone: use `T.FromDynamoDb<T>(item, options)`. Generated projections keep `FromDynamoDb(item, options = null)`, so `X.FromDynamoDb(item)` still compiles, but a method-group conversion of it to `Func<Dictionary<string, AttributeValue>, X>` does not. Projection code generated by a 1.1.1 generator breaks at run time against the 1.2 library: rebuild. See [Projection Models](docs/core-features/ProjectionModels.md). |
| BREAKING: `IProjectionModel<T>.ProjectionExpression` Is Replaced by `ProjectedAttributeNames` (#264, #265) | `static abstract string ProjectionExpression` is now `static abstract IReadOnlyList<string> ProjectedAttributeNames` (the stored attribute names, in order, unaliased). A hand-written implementer returns the names instead of the expression string; `QueryRequestBuilder` aliases them when it builds the request. |
| BREAKING: `ProjectionExpression` on Generated Projections and KeysOnly Records (#264) | `X.ProjectionExpression` on a generated projection or KeysOnly record becomes `X.ProjectedAttributeNames`. Do not pass it to an index constructor. |
| BREAKING: `{X}Metadata` Class No Longer Generated for Projections (#264) | The generator no longer emits `{X}Metadata.g.cs` for `[DynamoDbProjection]` classes. Nothing generated referenced it; code that used `{X}Metadata` directly must stop doing so. |
| BREAKING: `DynamoDbIndex(IDynamoDbTable, string, string)` and the Optional Third Parameter of `DynamoDbIndex<T>` (#258, #264) | `new DynamoDbIndex(this, "StatusIndex", "id, amount")` becomes `new DynamoDbIndex(this, "StatusIndex")`, and `new DynamoDbIndex<T>(this, "idx", T.ProjectionExpression)` becomes `new DynamoDbIndex<T>(this, "idx")` (source `CS1729`; a compiled caller gets `MissingMethodException`). Choose the projection per query: `Query<Summary>()`, `[UseProjection]` on the index, or `WithProjection(...)`. |
| BREAKING: `[BlobReference]` Attribute, `BlobProvider` Enum and `LogEventIds.ConvertingBlobReference` removed (#253) | `BlobReferenceAttribute`, the `BlobProvider` enum and `LogEventIds.ConvertingBlobReference` (2050) are removed. The attribute did nothing: the generator never processed it, so the property was stored inline. `[BlobReference(BlobProvider.S3)] public byte[] Data` becomes `[BlobStorage] public BlobData<byte[]> Data` with the provider registered through `WithBlobStorage(...)` ([AdvancedTypesMigration](docs/reference/AdvancedTypesMigration.md), Scenario 4). |
| BREAKING: `JsonBlobAttribute.InlineThreshold` Removed, and Documentation of `AutoExternalBlobThreshold`, `ExternalBlobBucket` and `ExternalBlobKeyPrefix` Removed (#309) | `JsonBlobAttribute.InlineThreshold` is removed (`CS0246` on the named argument). Nothing read it, so it never moved a value out of the item. Delete the argument; stored data does not change. The documented `AutoExternalBlobThreshold`, `ExternalBlobBucket` and `ExternalBlobKeyPrefix` never existed. |
| BREAKING: `WithEncryptionContext(...)` on the Request Builders (#276) | The six `EncryptionExtensions.WithEncryptionContext` overloads and the class `EncryptionExtensions` are removed. They never reached the encryptor. `builder.WithEncryptionContext("tenant")` becomes `DynamoDbOperationContext.EncryptionContextId = "tenant"` before the call. |
| BREAKING: `ProjectionValidationException` Deleted (#264) | `ProjectionValidationException` is deleted, and `DynamoDbErrors.FromException` no longer returns a `ProjectionValidationError`. No library code threw it. Delete the catch block. |
| BREAKING (binary): Single-Entity Tables Get a Typed Index Again (#238) | The generated table class of a single-entity table exposes a nested typed index class: `public DynamoDbIndex StatusIndex` becomes `public StatusIndexIndex StatusIndex`. Source code that uses `var` or assigns to `DynamoDbIndex` compiles; an assembly compiled against your table class must be recompiled. The nested class is named `{PropertyName}Index`, where the property name is the `Name` of the index attribute or the index name in PascalCase (`status-index` gives `StatusIndex`), so a property whose name already ends in `Index` gives `StatusIndexIndex`. The naming rule is the one of 1.1.1, where an index with `[UseProjection]` already generated `StatusIndexIndex`; what is new in this release is that a plain index of a single-entity table gets such a class. The name is tracked in #432 and is not changed in 1.2.0. |
| BREAKING: Members of a Nested Map Can Be Read in Update Lambdas (#335) | In `{Entity}UpdateExpressions` a `[DynamoDbMap]` property is now the generated `{Type}UpdateExpressions` and no longer `UpdateExpressionProperty<T>`. Code that names the old type, or calls `x.Meta.Remove()`, `x.Meta.IfNotExists(...)` or `x.Meta.NoUpdate()` on the map itself, stops compiling (it used to compile and throw `UnsupportedExpressionException` when the update was built). In return `x.Meta.Counter + 1`, `x.Meta.Keywords.Append("a")` and `x.Meta.Counter.Add(1)` translate. See [Expression-Based Updates](docs/core-features/ExpressionBasedUpdates.md). |

**Removals, stated plainly.** 1.2.0 is a minor release and it contains removals and interface changes, so it does not meet a strict reading of Semantic Versioning. These removed public members never worked or had no effect in 1.1.1:

| Removed in 1.2.0 | What it did in 1.1.1 | Use instead |
|---|---|---|
| `BlobReferenceAttribute`, `BlobProvider` (enum), `LogEventIds.ConvertingBlobReference` (2050) | Nothing: the generator never processed the attribute and the property was stored inline | `[BlobStorage]` with `BlobData<T>` and `WithBlobStorage(...)` |
| `JsonBlobAttribute.InlineThreshold` | Nothing: neither the generator nor the runtime read it | Delete the argument |
| `EncryptionExtensions` (six `WithEncryptionContext` overloads) | Nothing: the value went to a private `AsyncLocal` that nothing read | `DynamoDbOperationContext.EncryptionContextId = "tenant"` |
| `ProjectionValidationException` (and the `DynamoDbErrors.FromException` mapping to `ProjectionValidationError`) | Never thrown: its only factory had no caller | Delete the catch block |
| `{X}Metadata` class of a projection | Nothing referenced it | Nothing |

Interface and constructor changes that did work in 1.1.1 and break callers: `IProjectionModel<T>` (`ProjectionExpression` replaced by `ProjectedAttributeNames`, `FromDynamoDb(item)` removed, now extends `IReadOnlyEntity`), the generated `X.ProjectionExpression`, `DynamoDbIndex(IDynamoDbTable, string, string)` and the third parameter of `DynamoDbIndex<T>` (use the two-argument constructors and choose the projection per query), the type of the generated index property of a single-entity table, and `UpdateExpressionProperty<T>` for a nested map. A project that did not use these needs no change.

Not labeled BREAKING in the per-PR log, but a 1.1.1 application can notice them:

| Change | What changes and what to do |
|---|---|
| `RelatedEntityAttribute.SortKeyPattern` is `string?` (#223, #228) | Reading `.SortKeyPattern` without a null check warns (`CS8602`, `CS8604`) under `Nullable enable`; `[RelatedEntity(null)]` throws `ArgumentNullException` when the attribute is materialized by reflection. Already in 1.2.0-beta.1 and beta.2. |
| `DiscriminatorStrategy.Complex = 4` and a public `WithRegistry` (#281, #292, #310, #338, #341) | A `switch` expression over `DiscriminatorStrategy` without a discard arm gets `CS8509`. |
| New hidden helper types for generated code, among them `ConvenienceTaskFault`, `DateTimeKindGuard`, `DateTimeKindChecks` and `BlindIndexWriteSupport` (#421, #330, #320, #349) | Code that the 1.2 generator emits needs the 1.2 runtime: rebuild after you upgrade the package. These types are public and hidden from IntelliSense. |

#### Startup

| Change | What changes and what to do |
|---|---|
| BREAKING (startup): A Number Key With a `Format` Is Declared `S` by Table Creation (#355) | `PartitionKeyAttributeType` and `SortKeyAttributeType` of the entity, each projection, each keys-only record and each index (what `CreateTableAsync` sends) are `S` for a number key with a `Format` (they said `N`, although the mapper writes text). A `PutAsync` after `CreateTableAsync` failed with "Type mismatch for Index Key" on 1.1.1. |
| BREAKING (startup): An `sbyte` Key Is Declared `N` by Table Creation (#354) | The key type of an `sbyte` key is `N` (it said `S`, although the mapper writes `N`), in the metadata and in `CreateTableAsync`. |
| BREAKING (startup): `CreateTableAsync` and `SchemaValidator` Expect `S` for a Number Key With a `Format` (#355) | A table or index that 1.1.1 `CreateTableAsync` created for a number key with a `Format` has `N`, never accepted an item, and is now reported by `SchemaValidator` as a mismatch (a startup check that fails). Recreate the table or the index. A key without a `Format` is unchanged. |
| BREAKING (startup): `CreateTableAsync` and `SchemaValidator` Expect `N` for an `sbyte` Key (#354) | A table or index that 1.1.1 created for an `sbyte` key has `S`, never accepted an item, and is now reported as a mismatch (`PartitionKeyTypeMismatch`, `SortKeyTypeMismatch`, `GsiPartitionKeyTypeMismatch`, ...). Recreate the table or the index. |
| BREAKING (startup): `AwsEncryptionSdkOptions.Algorithm` Was Ignored (#324) | `AwsEncryptionSdkFieldEncryptor` now uses the suite named by `Algorithm`; 1.1.1 ignored the setting. Accepted: `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384` (default) and `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY`. Any other value, including the same names without the `ALG_` prefix, throws `ArgumentException` from the encryptor constructor, so a configuration that names another suite now fails at startup. Remove or correct the setting. |

#### Stored data

Stored-data changes need a one-time rewrite when old items exist. See the mixed-fleet warning above before you roll.

| Change | What changes and what to do |
|---|---|
| BREAKING: A `DateTime` in a Computed Key `Format` Is Stored as the Text That `Keys.Pk` and `Keys.Sk` Look Up (#326) | For a `[Computed]` key with a `Format`, the mapper wrote the default `string.Format` text of a `DateTime` component (the culture text, or the invariant default text when another placeholder had a specifier) while `Keys.Pk`, `Keys.Sk` and the typed `Get`/`Delete`/`Update` looked up `yyyy-MM-ddTHH:mm:ss.fffZ`, so they never found an item that `Put` had written. `Put` and the lookups now use that text. There is no read fallback: an item stored under the old text is not found. Re-key it: [DataMigration group 2](docs/reference/DataMigration.md#2-computed-key-text-written-under-the-old-text-rules). |
| BREAKING: Key Text of Computed and Extracted Key Components Is Culture Independent, and `DateTimeOffset`, `DateOnly` and `TimeOnly` Keys Extract (#295, #304) | Key text of `[Computed]`, prefixed and `[Extracted]` components is one invariant text per type: `DateTimeOffset` (the UTC instant), `DateOnly` (`yyyy-MM-dd`), `TimeOnly` (`HH:mm:ss.fffffff`), `decimal`, `double`, `float`, negative integers, and `DateTime` in a non-Gregorian culture; under en-US too for `DateTimeOffset`, `DateOnly`, `TimeOnly` and a `DateTime` in a `Format`. `Keys.Extract*Components` now extracts `DateOnly` and `TimeOnly`. There is no read fallback: old text gives `FormatException` or a lookup miss, and a `DateTimeOffset` in a `Separator` key at an offset other than 0 reads without error as another instant. While 1.1.1 and 1.2.0 processes both write, one entity gets two key texts (duplicate items). Recomputed computed GSI keys in an update write the same text as `Put`. See [DataMigration group 2](docs/reference/DataMigration.md#2-computed-key-text-written-under-the-old-text-rules). |
| BREAKING: Encrypted Values and String-Stored Scalar Text Written Under a Non-Invariant Culture No Longer Read (#277, #305) | The reader accepts only the invariant text now, for a property without a `Format`. There is no fallback to the old current-culture text, so an encrypted value that an older version wrote throws a `DynamoDbMappingException` (inner `FormatException`) when it is read, unless its old text is the same as the new text. A property that declares a `Format` is the one exception: it reads the text of its `Format` first and then the invariant text (#425, #428), so an old text that matches its `Format` reads too, and an old culture text that matches neither still throws. Affected: encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` (also under en-US), encrypted `decimal`, `double` and `float` under decimal-comma cultures, negative integers under non-ASCII-minus cultures. Not affected: an encrypted date or time that an update expression wrote (it already wrote `"O"`, or the text of the `Format` when the property declares one: see the entry on #425). A 1.1.1 process keeps writing the old text. See [DataMigration group 1](docs/reference/DataMigration.md#1-encrypted-values-written-under-the-old-text-rules). |
| BREAKING (stored data): A `Format` on an `[Encrypted]` Property Is Applied Before Encryption, and Reads Fall Back to the Old Text (#425, #428) | The `Format` of an `[Encrypted]` property is applied before encryption, in `Put` and in `Update(...).Set(...)`, for a number, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` and an enum with the format `D`, `G` or `F`; it is ignored for a `string`, `Guid`, `bool` and `byte[]`. On 1.1.1 a `Put` ignored the `Format` and an update applied it, so an item that an update wrote did not read (11 of 17 tested formats threw). The reader now parses the text of the `Format` first and then the invariant text. A hexadecimal `Format = "X"` cannot be read back. Details and deploy order: [Encrypted Values With a Format](docs/reference/DataMigration.md#encrypted-values-with-a-format). |
| BREAKING (stored data): `DateOnly` and `TimeOnly` Values of Format Strings and PartiQL Parameters Are ISO Text in Every Culture (#277, #305) | `Set("SET d = {0}", date)`, format-string `Where` and `WithFilter`, `ExecutePartiQL` and batch PartiQL now write a `DateOnly` as `yyyy-MM-dd` and a `TimeOnly` as `HH:mm:ss.fffffff` in every culture, en-US included (1.1.1: the text of the current culture, such as `3/4/2025` or `2:30 PM`, and a `TimeOnly` lost its seconds). PartiQL values with a format specifier (`{0:d}`, `{0:C2}`) changed too. The text stays ISO by decision. An item that 1.1.1 wrote through these paths is readable by neither version, and a format-string filter matches only the form its own version writes. See [DataMigration group 8](docs/reference/DataMigration.md#8-a-dateonly-or-timeonly-that-a-format-string-or-partiql-wrote). |
| BREAKING: The Declared `DateTimeKind` and `Format` Apply to the Elements of a `List<DateTime>` and the Values of a `Dictionary<string, DateTime>` (#380) | The declared `DateTimeKind` and `Format` apply to the elements of a `List<DateTime>` and the values of a `Dictionary<string, DateTime>` (1.1.1 ignored them and wrote `ToString("O")` of the value as it was). A list with a `Format` that 1.1.1 wrote holds the full ISO text, and 1.2.0 throws when it reads the item. See [DataMigration group 9](docs/reference/DataMigration.md#9-a-list-of-datetime-that-declares-a-format). |
| BREAKING: Assigning a Whole `Dictionary<string, T>` in an Update Stores a Map, and a List of `DateTime` Takes the Declared Kind (#385) | `Update(...).Set(x => new M { Labels = labels })` of a `Dictionary<string, T>` property stores an `M`, as `Put` does. 1.1.1 stored an `L` of strings, and the dictionary read back empty with no error. A `List<DateTime>` takes the declared kind. See [DataMigration group 4](docs/reference/DataMigration.md#4-a-dictionary-property-that-an-update-assigned). |
| BREAKING: A Lambda Condition, Filter or Update Value on a `[TimeToLive]` Property Is the Unix Seconds in an `N`, Like a Put Writes It (#391) | A lambda condition, filter or update value on a `[TimeToLive]` `DateTime` or `DateTimeOffset` property is the Unix seconds of the UTC instant in an `N`, as `Put` writes it. 1.1.1 wrote ISO text in an `S`, so conditions never matched and an `Update().Set(ttl)` or `IfNotExists()` wrote a TTL attribute that DynamoDB never expires. A 1.1.1 process keeps doing that until it is upgraded. See [DataMigration group 7](docs/reference/DataMigration.md#7-a-timetolive-attribute-that-an-update-wrote-as-text). |
| BREAKING (security): Assigning a Value to an `[Encrypted]` Member of a Nested Map in an Update Is `UnsupportedExpressionException`, Not Clear Text in the Item (#392) | `Update(...).Set(...)` that assigns a value to an `[Encrypted]` member of a nested `[DynamoDbMap]` throws `UnsupportedExpressionException`. 1.1.1 sent the value unencrypted: the raw item held `meta.secret_note = { "S": "x" }` on DynamoDB Local. Items that 1.1.1 wrote this way hold clear text; find and rewrite them with [DataMigration group 5](docs/reference/DataMigration.md#5-an-encrypted-member-of-a-nested-map-that-an-update-assigned). |
| BREAKING: An Update Into a Nested Map Writes the `[DynamoDbAttribute]` Name of the Nested Property and Applies Its `DateTimeKind` and `Format` (#382) | An update through a nested `[DynamoDbMap]` path writes the `[DynamoDbAttribute]` name of the nested property (`at_utc`) and applies its `DateTimeKind` and `Format`. 1.1.1 wrote the C# member name with a lower-case first letter (`atUtc`) next to the stored attribute, without kind or format. A stray attribute of that name can exist in 1.1.1 items: [DataMigration group 10](docs/reference/DataMigration.md#10-changes-that-need-another-action). |
| BREAKING: A `Format` or Key Specifier Is Written Into the Generated Code Escaped, so a Backslash, a Quote or a Brace Means What It Says (#383) | A `Format` or key specifier is written into the generated code escaped, so a backslash, a quote or a brace means what it says. On 1.1.1 a backslash before an escapable character changed meaning and one before another character did not compile. Stored text and key text of such formats change: [DataMigration group 10](docs/reference/DataMigration.md#10-changes-that-need-another-action). |
| Encrypted Non-String Values Assigned in `Update(...).Set(...)` Are Encrypted (#285, #297) | Not labeled BREAKING in the per-PR log. Items that 1.1.1 updated hold a plain `N` or `BOOL`; the 1.2.0 reader returns the default value with no error. See Security and [DataMigration group 3](docs/reference/DataMigration.md#3-encrypted-numbers-and-booleans-written-by-an-update). |
| A Number That `DynamicTable`, a `BlobData<T>` Upload and a Negative Index Message Write Uses the Invariant Culture (#395) | Not labeled BREAKING. An S3 object of a `BlobData<T>` number written without a JSON serializer had culture text; [DataMigration group 6](docs/reference/DataMigration.md#6-blob-content-of-a-number-written-without-a-json-serializer) lists the affected objects. Whether an application can have written them through a public path is not established. |

#### Run-time behavior

| Change | What changes and what to do |
|---|---|
| BREAKING (behavior): `DynamoDbOperationContext.EncryptionContextId` No Longer Leaks Between Concurrent Flows (#311) | `DynamoDbOperationContext.EncryptionContextId` is assigned per flow (copy on write). A value that a child task (`Task.Run`) set was visible to the parent on 1.1.1 whenever an operation context object already existed; it is not visible now. Set the id in the flow that runs the operation. On 1.1.1 one child could change the id that the parent and the sibling tasks read, which could bind ciphertext to another tenant's context id. |
| BREAKING (behavior): `DateTime` Properties That Declare a Kind Are Read Back Without a Time Zone Shift (#299) | A `DateTime` property with a declared `DateTimeKind` (and a `Format` such as `"o"`) is read back without the machine's UTC offset: 1.1.1 parsed with `DateTimeStyles.None`, which converts a `Z` text to local time, and relabelled the result. An explicit `DateTimeKind.Unspecified` now reads an offset text as the UTC clock (1.1.1: the written clock), so values written by 1.2.0 do not round-trip in a non-UTC zone for that declaration ([DataMigration group 10](docs/reference/DataMigration.md#10-changes-that-need-another-action)). See [Stored Formats](docs/reference/StoredFormats.md). |
| BREAKING: A Lambda Condition, Filter, Key Condition or Update Value Applies the Declared `DateTimeKind` Like a Put Does (#378) | Lambda conditions, filters, key conditions and update values apply the declared `DateTimeKind` and then the `Format`, as `Put` does (one exception: an update of an `[Encrypted]` `DateTime` that declares both applies the `Format` to the value as it is, see [Known limitations](#known-limitations)). 1.1.1 wrote `ToString("o")` of the value as it was, so a filter on a `Utc` property with a `Local` value matched nothing and an update wrote `-06:00` text into a column that `Put` writes with `Z`. See [Stored Formats](docs/reference/StoredFormats.md). |
| BREAKING: A `DateTime` With No Declared Kind Reads the Date and Time of the Text in Every Time Zone, and `Format = "o"` Reads Any ISO 8601 Text (#381) | A `DateTime` with no declared kind reads the date and time of the text in every time zone (1.1.1 converted an offset text to the machine's local clock), and `Format = "o"` reads any ISO 8601 text, also in a nested map, a list element and a `DateTime` key. An `[Encrypted]` `DateTime` without a declared kind reads as `Unspecified` (1.1.1 read the same text as `Local`). See [Stored Formats](docs/reference/StoredFormats.md). |
| BREAKING: Projection `DateTime` Values Are No Longer Shifted (#269) | A projected `DateTime` is read like the entity's: the declared kind and `Format` are honored and the value is not converted to local time. A projected `decimal` with a `Format` keeps the stored scale. |
| BREAKING: Projection Mapper Required-Attribute Rule Narrowed (#264) | A projection throws `RequiredAttributeMissing` for an absent attribute only when the property is a non-nullable value-type scalar or enum. Absent strings, collections, maps, blobs, TTL, constant-key and nullable properties take their default instead of throwing. |
| BREAKING: Projection Constant-Key Properties Are Validated, Not Assigned (#264) | A projection property that maps a constant-key entity property (`Pk => "APP_CONFIG"`) is validated, with a warning through `options.Logger` on a mismatch, and not assigned. Declare it get-only with the same expression as the entity, or leave it out. |
| BREAKING: Projections Now Fill `[Extracted]` Properties (#264) | A projection that includes the source key property and an `[Extracted]` property now receives the extracted value; 1.1.1 left it at its default. |
| BREAKING: Projections With `[Encrypted]` or `[BlobStorage]` Source Properties Compile, and the Sync Mapper Throws (#267, #268) | Projections with `[Encrypted]` or `[BlobStorage]` source properties compile now. The sync `FromDynamoDb<T>` throws `NotSupportedException` that names `FromDynamoDbAsync`; the query terminals use the async mapper. |
| BREAKING: Typed Index Classes Pass No Projection (#258, #264) | Typed index classes pass no projection. A `[UseProjection]` index no longer requests the index and table key attributes only: `Query<Summary>()` requests the attributes of `Summary` and `Query<Order>()` returns whole items. The typed index class of a multi-entity table with `[UseProjection]` returns whole index items instead of keys only. For keys only, use a KeysOnly index or `WithProjection(...)`. |
| BREAKING: The Stream Mapper of `[GenerateStreamConversion]` Compiles and Reads Every Property Type (#281, #292, #310) | The generated `FromDynamoDbStream` and the table stream processor now compile for every property type (they failed with `CS7036`, `CS0136`, `CS0117`, `CS0200`, `CS1061` on 1.1.1) and read each property with the conversion of the entity mapper in the invariant culture. An entity with an `[Encrypted]` property gets asynchronous methods (`FromDynamoDbStreamAsync`, `FromStreamImageAsync`); the synchronous ones throw `NotSupportedException`, and `Process<T>()` needs `WithFieldEncryptor(...)`. 1.1.1 read `DateTime`, `Guid`, enum and similar properties as JSON text and left them at their default when the text was not valid JSON. See [Stream Conversion](docs/advanced-topics/StreamConversion.md). |
| BREAKING: The Stream Mapper Reads Nested Entities, Lists of Nested Entities, Dictionaries, `[JsonBlob]`, `GeoLocation` and Dynamic Fields With the Code of the Entity Mapper (#341) | 1.1.1 read nested entities, lists of nested entities, dictionaries, `[JsonBlob]`, `GeoLocation` and dynamic fields as JSON text from an `S` attribute, so a stored map, list or geohash stayed at its default. The stream mapper now reads them with the code of the entity mapper. A `[JsonBlob]` uses the JSON serializer of the `FluentDynamoDbOptions` you pass; an image that holds one and no options throws `InvalidOperationException`. A value that does not convert throws `DynamoDbMappingException` where the property was skipped. |
| BREAKING: An Entity Whose Only `[Encrypted]` Property Is a `byte[]` Gets Asynchronous Stream Mapper Methods (#365) | An entity whose only `[Encrypted]` property is a `byte[]` gets `FromDynamoDbStreamAsync` and `FromStreamImageAsync`; the synchronous methods throw `NotSupportedException` (1.1.1 returned the entity with that property `null`). Call the async methods with an `IFieldEncryptor`. |
| BREAKING: A Failed `IFieldEncryptor.EncryptAsync` Throws `FieldEncryptionException` That Names the Property and the Type of the Cause Only (#349) | A failed `IFieldEncryptor.EncryptAsync` in a write of an entity with an `[Encrypted]` property now throws `FieldEncryptionException` that names the property and the type of the cause only (1.1.1: the encryptor's own exception, for example `AmazonKeyManagementServiceException`). A catch block that matches the encryptor's type no longer matches. Have the encryptor log its own error. |
| BREAKING: Exception Types and Messages of the Failure Paths of `[Sensitive]` and `[Encrypted]` Properties and Blobs (#349) | A caller that matches on exact types, messages or inner exceptions of the failure paths of `[Sensitive]` and `[Encrypted]` properties and blobs sees different ones: a cancelled decrypt is an `OperationCanceledException` with a new message and no inner exception, a throwing property setter is replaced by a `FormatException`, a failed blob upload is a `BlobStorageException` with a null `ReferenceKey`, and the `DynamoDbItem` of a multi-item mapper exception of an entity with `[RelatedEntity]` properties hides every non-key attribute. |
| BREAKING: Existence and Null Checks on a Member or Element Below an `[Encrypted]` Property Throw `UnsupportedExpressionException` (#318) | Existence and null checks on a member or element below an `[Encrypted]` property (`x.Ssn.Length.AttributeNotExists()`, `x.Tags[0] == null`) throw `UnsupportedExpressionException`. On 1.1.1 they built a condition on a child path inside the ciphertext attribute (always true or always false). |
| BREAKING: Expressions That Compare an `[Encrypted]` Property Throw (#251) | A lambda key condition, filter or condition that uses an `[Encrypted]` property for anything except `AttributeExists()`, `AttributeNotExists()` and a comparison with `null` throws `UnsupportedExpressionException` when it is built. 1.1.1 built `#attr = :p` with the plaintext value, which never matched. In updates, a collection assigned to an `[Encrypted]` property throws too. Filter the decrypted items in your code, or compare a separate attribute such as an HMAC of the value (or use the blind index, see Added). |
| BREAKING: One Set of Rules for a Discriminator Pattern in `MatchesEntity`, the Stream Mapper, the Projection Mapper and `DiscriminatorStreamProcessorBuilder` (#343, #374) | The generated `MatchesEntity`, the stream mapper, the projection mapper and `DiscriminatorStreamProcessorBuilder` follow one set of rules for a discriminator pattern such as `INVOICE#*#LINE#*`: the literal parts appear in order without overlap, a wildcard may match no text except next to a repeated part, and a pattern that ends with a literal needs a key that ends with it. Comparisons are ordinal. Items that matched before can be skipped, and an item can move from one entity to another in a multi-entity table. See [Discriminator Pattern Matching](docs/reference/DiscriminatorPatternMatching.md). |
| BREAKING: `MatchesEntity` No Longer Matches a Key Whose Literal Parts Overlap or Appear in Another Order (#374) | `MatchesEntity` no longer matches a key whose literal parts overlap or appear in another order (`INVOICE#LINE#1` for `INVOICE#*#LINE#*`). `ToDiscriminatedListAsync`, composite reads and every other use skip such an item for that entity, and `GetItemAsync` returns `null`. |
| BREAKING: `MatchesEntity` Needs the Key to End With the Last Literal of a Pattern That Ends With a Literal (#374) | `MatchesEntity` needs the key to end with the last literal of a pattern that ends with a literal: `USER#42#PROFILE#BACKUP` no longer matches `USER#*#PROFILE`, and `EMPLOYEE#x#z` no longer matches `EMPLOYEE#*#`. |
| BREAKING for Projections: A Projection Rejects an Empty Wildcard Next to a Repeated Separator, Overlapping or Out-of-Order Parts, and Text After the Last Literal (#374) | A `[DynamoDbProjection]` of an entity with an inner-wildcard pattern, and the generated stream mapper, throw `DiscriminatorMismatchException` for an item that does not follow the pattern under the same rules (an empty wildcard next to a repeated separator, overlapping or out-of-order parts, text after the last literal). |
| Numbers and Encrypted Values No Longer Depend on the Current Culture (#277, #305) | Not labeled BREAKING. Numbers in `N` attributes, list elements, sets, TTL, dictionaries, keys-only records, the stream mapper, `WithValue(decimal?)`, the public set and list overloads, format strings and PartiQL are written and read with the invariant culture. Under en-US the stored `N` text is unchanged. On 1.1.1 a comma culture failed or mis-read (`1,5` read as 15) and DynamoDB rejected the statement under de-DE, fr-FR, sv-SE and ar-SA, so nothing was stored. PartiQL specifier forms (`{0:C2}`) changed in en-US too. |
| The Static `GetPartitionKey(item)` of an Entity Returns the Key Text for a Key That Is Not a String (#356, #293) | Not labeled BREAKING. A key stored as `N` returned `''` on 1.1.1 and returns `42`; a formatted number `00042` returns `42`; a `DateTimeOffset` key returns its UTC instant. Only code that compares this text with a stored attribute notices. |
| The Keys-Only Record Reads an Index Key of Any Type (#319, #293, #250) | Not labeled BREAKING. The record reads with the invariant culture (1.1.1 used the current culture: de-DE read `1234.5` as 12345) and its instance `GetPartitionKey()` and `GetSortKey()` return the canonical key text. |
| Unfiltered `Scan()` Rejected by DynamoDB Because of Empty `ExpressionAttributeValues` (#229) | Not labeled BREAKING. `ScanRequest.ExpressionAttributeValues` is `null` instead of an empty dictionary; a caller-supplied empty dictionary on a prebuilt `ScanRequest` is replaced by `null`. |
| `DynamoDbOperationContext.Current` Set by a Terminal Is Readable by the Caller After the `await` (#418) and `DynamoDbOperationContext.Current` Is Readable After the Generated Convenience Methods (#421) | Not labeled BREAKING. 1.1.1 gave `null` or the data of an earlier call. 82 public convenience methods lose the `async` modifier (same parameters and return type); a configuration failure still arrives through the returned task. |

#### New and changed diagnostics

Built on 1.1.1, error now: `DYNDB129` (a `Prefix` on a non-string key), `DYNDB141` (a `[RelatedEntity]` type that is not an entity, on an entity without `[SortKey]`), `FDDB091` (a `[Computed]` `Format` with a named placeholder next to positional sources; it was warning `DYNDB036`), `PROJ007` (a projection property that cannot be mapped), `DYNDB145` (a constant `string` key with a `Format`) and `FDDB007` (`[GenerateAccessors(Modifier = Private|Protected)]` on a non-default entity of a multi-entity table).
Failed with a `CS` error in a generated file on 1.1.1, one named error now: `DYNDB132` (nullable key part), `DYNDB133` (`[Encrypted]` on a collection, map, nested entity, `GeoLocation` or JSON blob), `DYNDB134` to `DYNDB138` (unsupported map, list, nested, property and entity shapes, enum `Format`), `DYNDB139`, `DYNDB160` and `DYNDB161` (depends on an entity with errors), `DYNDB140` (`[BlobStorage]` with `[Encrypted]`), `DYNDB145` (`Format` on `string`, `Guid`, `Ulid`, `bool`, `byte[]`), `DYNDB146` (accessor or index property named like a table member) and `FDDB007` (default entity). `DYNDB128` (a `Format` on `char` or `TimeSpan`) and `DYNDB130` (a format specifier on a `TimeSpan` key component) belong to the new `char` and `TimeSpan` property types.
New warnings on code that built clean (they fail the build only with `TreatWarningsAsErrors`): `DYNDB021` (a `[DynamoDbAttribute(nameof(X))]` or constant attribute name that is a DynamoDB reserved word; on 1.1.1 such a property was not mapped at all, so 1.2.0 starts writing and reading it), `PROJ008` (an attribute that a projection property ignores), `DYNDB147` (analyzer: a synchronous read of an `[Encrypted]` or `[BlobStorage]` entity, which threw at run time on 1.1.1 too) and `DYNDB159` (an attribute argument that is not a constant).
Relaxed: `DYNDB009` and `DYNDB106` are not reported for a property without `[DynamoDbAttribute]` (it is not mapped), and `DYNDB023` is not reported for `byte[]` (#361, #247). Removed descriptors `PROJ006` and `FDDB062` were never reported; the message text of `FDDB070`, `FDDB072`, `FDDB114`, `FDDB115` and `FDDB125` changed, ids and severities did not (#300, #301).
New with a 1.2 feature and so not possible on unchanged 1.1.1 code: `BIDX001` to `BIDX012`, `DYNDB142` to `DYNDB144`, `DYNDB148` to `DYNDB158`, `FDDB092` to `FDDB096` and `FDDB130` to `FDDB133`. See [Diagnostics](docs/diagnostics/README.md).

#### If you ran a beta

The stored-data, key-text, read and request-text changes above were **not** in 1.2.0-beta.2. The audit compared beta.2 with 1.1.1 on 7,575 written records, 569 request builds and every read family it measured, and found no difference in what is stored, keyed, matched or sent; one read family of computed `DateTime` key components differed. An application that ran only on beta.2 has data in the 1.1.1 format, so the [DataMigration](docs/reference/DataMigration.md) groups apply to it as they do to a 1.1.1 application, and a beta.2 user has not yet seen any of these changes. The audit did not run the same comparison on 1.2.0-beta.1, so nothing is claimed for an application that ran on beta.1: run the detection jobs of the DataMigration groups on its data. The removals and interface changes in the source and binary table came after beta.2.

### Added

#### Blind index: search an `[Encrypted]` property by equality

- `[BlindIndex(Source = nameof(Ssn))]` on a `string` property stores a keyed hash (HMAC-SHA-256, lowercase hex) of an `[Encrypted]` `string` property of the same entity, so that property can be found by equality. Options: `KeyVersion` (default 1), `Provider`, `Normalization` (`None`, `Trim`, `AsciiLowercase`, `Email`, `DigitsOnly`) and `Bits` (default 256). Guide: [Searchable Encryption](docs/core-features/searchable-encryption.md) (#320).
- The generated mapper writes the index on `Put`, in a batch put and in a transaction put. `Update(...).Set(...)` of the source keeps the index in the same request, also in a transaction (#320).
- `x.Ssn == value` and `x.SsnIndex == value` search in a GSI key condition, a query filter and a scan filter. The library sends one request with the hash, decrypts every returned item and drops the ones whose decrypted value differs, so the result is exact at every `Bits`. A page can be shorter than DynamoDB's count and keeps DynamoDB's `LastEvaluatedKey` (#320).
- A projection that lists the source property answers a search too. `Count()`, a manual `WithProjection`, the composite terminals, `ToDynamoDbResponseAsync()` and `ToQueryRequest()` throw `InvalidOperationException` for a search, before any request (#320).
- `LocalBlindIndexHasher` and `KmsBlindIndexHasher` (AWS KMS `GenerateMac`, in `Oproto.FluentDynamoDb.Encryption.Kms`) are registered with `WithBlindIndex(hasher)` or `WithBlindIndex(name, hasher)`. The tenant is the ambient `DynamoDbOperationContext.EncryptionContextId` (#320).
- A second index on the same source with another `KeyVersion` and its own GSI supports key rotation and a switch between KMS and local hashing. A search names one index property. The guide has a backfill recipe for items that have no index yet and a rotation recipe (#320).
- Build diagnostics BIDX001 to BIDX011 check each declaration. BIDX012 warns for `Bits` below 256, because the check after a search compares values only and a table that tenants share can return an item of another tenant (#320).
- When a write of an entity with a blind index fails, the library puts no stored hash into an exception message or a log line, and removes the index attributes from the item maps of `ConditionalCheckFailedException` and `TransactionCanceledException` (#320).

#### `DateTimeEnforcement`: check the `Kind` of a `DateTime`

- `DateTimeEnforcement` (`Lenient`, `Declared`, `Strict`) is a named argument of `[DynamoDbAttribute]`, `[DynamoDbTable]`, `[DynamoDbEntity]` and `[Extracted]`. `Lenient` is the default and changes nothing: an entity that sets nothing generates the same code as before (#330, #306).
- `Declared` adds build warnings: DYNDB148 (a `DateTime` without a declared `DateTimeKind`), DYNDB150 (a key component that declares `Local` or `Unspecified` while its key text ends in a literal `Z`), DYNDB152 (a `Format` that writes a zone the value does not have), DYNDB154 (a `Local` pattern that drops the zone) and DYNDB155 (`DateTimeKind` on a type that has no kind) (#330, #306).
- `Strict` makes DYNDB148, DYNDB150 and DYNDB152 errors (DYNDB149, DYNDB151 and DYNDB153), and warns DYNDB158 when a nested type has a weaker mode than its parent (#330, #306).
- Under `Strict`, the `Kind` of every `DateTime` that an entity writes must equal the declared kind. A mismatch throws `DynamoDbMappingException` in `Put`, a batch write and a transaction write, `ArgumentException` in `Keys.Pk`, `Keys.Sk` and the typed `Get`, `Update` and `Delete`, and `ExpressionTranslationException` in a lambda condition, filter, key condition or update. It throws before any request, and the message never holds the value (#330, #306).
- A `DateTime` key component declares its kind on `[Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)]`. The declaration is an assertion and never converts the value, so it changes no stored key (#330, #306).
- DYNDB156 rejects a `DateTimeEnforcement` value that is not a member of the enum, and DYNDB157 rejects the argument on a property where it has no effect (`DateTimeOffset`, `DateOnly`, `TimeOnly`, other types) (#330, #306).
- [Stored Formats](docs/reference/StoredFormats.md) lists the text and DynamoDB type that every date and time value is stored as, what a read returns, the formats that write a false zone, and the rules for clients that are not .NET (#330, #306).

#### Property types and keys

- `char`, `char?`, `TimeSpan`, `TimeSpan?`, `List<char>` and `List<TimeSpan>` are supported property types. A `char` is stored as a one-character `S`. A `TimeSpan` is stored as its tick count in an `N`, so a `TimeSpan` sort key, `Between`, `<` and `>` follow time order (#285).
- `x.C.CompareTo('a')` and `x.Ts.CompareTo(span)` translate in filters and key conditions, and `Keys.Extract*Components` parses `char` and `TimeSpan` components (#285).
- New errors for the new types: DYNDB128 (a `Format` on `char` or `TimeSpan`), DYNDB129 (a `Prefix` on such a key; now every non-string key) and DYNDB130 (a format specifier on a `TimeSpan` key component, which `Keys.Extract*Components` could not read) (#285, #291, #295, #304).
- A `byte[]` property is stored as Binary (`B`), also with `[Encrypted]` (the raw bytes are encrypted), in entities, multi-item entities, nested types and projections. `byte[]` in `Set`, conditions and format-string values sends `B` (#247, #279, #365).
- `Dictionary<string, T>` with a number, `bool`, `char`, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, enum or `byte[]` value is stored as a map. `Dictionary<string, AttributeValue>` is the map itself, and `List<enum>` is a list of names (#248).
- An enum `Format` of `D` stores the number as text in an `S` attribute (not an `N`), `G` stores the name and `F` the flag names. The reader takes a name or a number text and does not read an `N` attribute. An `[Encrypted]` enum encrypts its name, or the text of `D`, `G` or `F` (#248, #128, #425, #428).

#### Projections and indexes

- `IReadOnlyEntity.FromDynamoDbAsync` maps a projection that has an `[Encrypted]`, `[BlobStorage]` or `[JsonBlob]` source property. The query terminals decrypt and load these properties with the encryptor, blob providers and JSON serializer of the table (#267, #268, #264). See [Projection Models](docs/core-features/ProjectionModels.md).
- `ProjectedProperties` on `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]` lists the non-key properties of a `ProjectionType.Include` index, and `CreateTableAsync` sends them as `NonKeyAttributes`. Before, no setting listed them and DynamoDB rejected the `INCLUDE` projection. DYNDB142, DYNDB143 and DYNDB144 check the list (#300).
- PROJ005 is reported for a `[UseProjection(typeof(T))]` where `T` does not exist, is not a class or is not a projection model. Before, the diagnostic was defined and never reported, and the build gave `CS0246` or `CS0311` (#301).

#### Streams

- An entity with `[GenerateStreamConversion]` and a nested `[DynamoDbMap]` entity, a list of nested entities, a `Dictionary<string, T>`, a `[JsonBlob]` or a `GeoLocation` gets mapper overloads that take `FluentDynamoDbOptions`. `WithOptions` passes the options through the stream pipeline (#341). See [Stream Conversion](docs/advanced-topics/StreamConversion.md).
- `WithFieldEncryptor(IFieldEncryptor)` on the stream processor, on `DiscriminatorStreamProcessorBuilder` (the default for every `For<T>()`) and on a `For<T>()` registration decrypts `[Encrypted]` properties in `Process<T>()` and `table.OnStream(record)`. An entity with `[Encrypted]` properties gets `FromDynamoDbStreamAsync` and `FromStreamImageAsync` (#338, #281, #292, #310).
- DYNDB131 warns for a property that the generated stream mapper does not read, and says why (#292). `DiscriminatorStrategy.Complex = 4` routes patterns with an inner wildcard, and `WithRegistry` is public (#281, #292, #310, #338, #341).

#### Builders, expressions and tables

- `UsingConsistentRead(bool)` on the Get, Query and Scan builders: `.UsingConsistentRead(false)` opts one operation out of a `UseConsistentRead(true)` default of the options. `UsingConsistentRead()` is unchanged (#231).
- `Between` on a nullable value type property (`x.SeenAt.Between(from, to)` for a `DateTime?`, `int?` or `decimal?`) translates to one `BETWEEN`. Before, it did not compile (`CS0313`) and the workaround produced two conditions. The bounds are not nullable and get the `Format`, declared kind and TTL conversion of the property (#393).
- Named placeholders in `[Computed]`: `[Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]` and `{Date:yyyy-MM-dd}` replace the list of source properties and positional `{N}` indices, with the same generated code. FDDB092 to FDDB095 reject an unresolved, mixed, malformed or empty placeholder, FDDB091 rejects an ambiguous use, and the warning FDDB096 reports a `{0}` that is also a property name (#224).
- A bare `[RelatedEntity]` takes the child type from `List<T>` and the sort key pattern from the child's `DerivedDiscriminatorPattern`, so the child's key definition is the single source of truth. FDDB130 to FDDB133 say why an inference fails. An explicit pattern works as before (#223).
- Async twins read an entity that has `[Encrypted]` or `[BlobStorage]` properties: `GetItemAsync<T>`, `GetItemsAsync<T>` and `GetItemsRangeAsync<T>` on `BatchGetResponse` and `TransactionGetResponse`, `GetItemAsync<T>` and `GetItemsAsync<T>` on `BatchPartiQLResponse`, `GetEntitiesAsync<T>` and `GetFirstEntityAsync<T>` on `CompoundEntityResult`, and `DeserializeRawItemAsync<T>` and the other `Deserialize...Async<T>` methods on `OperationContextData` (#270).
- Analyzer DYNDB147 warns about a sync read of an `[Encrypted]` or `[BlobStorage]` entity through the batch, transaction, PartiQL, compound-result and operation-context readers, and names the async twin (#306).
- `PropertyMetadata.IsBlobStored` is `true` for a `[JsonBlob]` or `[BlobStorage]` property of an entity and of its projections. A lambda condition on a `[JsonBlob]` `List<DateTime>` or `Dictionary<string, DateTime>` uses it to keep its translation on a builder typed on a projection (#378).

#### Target frameworks
- All nine packages include a `net10.0` build next to `net8.0`. The API is identical. Building the solution requires the .NET 10 SDK (#306).
#### Documentation and tooling

- New pages: [Data Migration](docs/reference/DataMigration.md) (what to detect and rewrite when you upgrade from 1.1.1), [Stored Formats](docs/reference/StoredFormats.md), [Searchable Encryption](docs/core-features/searchable-encryption.md), the [Blind Index Specification](docs/reference/BlindIndexSpecification.md), [Stream Conversion](docs/advanced-topics/StreamConversion.md) and [Discriminator Pattern Matching](docs/reference/DiscriminatorPatternMatching.md). The projection pages describe the current design (#264).
- `tools/docs-validate` compiles the C# snippets of `docs/`, `README.md` and `.kiro/steering/` against the library and the generator, flags removed API patterns and checks links. A CI job runs it, and `AGENTS.md` and the pull request template describe it (#233, #237, #239, #242, #243, #244).

### Changed

Changes that can break an application are in [Before you upgrade](#before-you-upgrade). These are the others.

- `ToListAsync<TEntity, TResult>` and `ToDiscriminatedListAsync` run through the executor of `ToListAsync<T>`. They map each item with `TResult.FromDynamoDbAsync<TResult>` and the options of the table (before, with no options) and fill `builder.Response`. Results are the same for projections without encrypted or blob properties (#264).
- A projection terminal sets the generated attribute names for the duration of the call. A `QueryRequestBuilder` that served one terminal can be reused for another result type or for an entity terminal, and `ToQueryRequest()` does not keep the generated projection. A manual `WithProjection` is permanent, as before (#264).
- Sync read methods of the batch, transaction, PartiQL, compound-result and operation-context readers still throw `DynamoDbMappingException` (inner `NotSupportedException`) for an entity with `[Encrypted]` or `[BlobStorage]` properties, and the message now names the async twin (#270).
- `BatchGetResponse`, `TransactionGetResponse` and `BatchPartiQLResponse` map each item with the options of the builder it came from. 1.1.1 kept the options of the first builder and mapped every item with them, which mattered for a batch that mixes tables with different encryptors or blob providers (#270).
- The stream pipeline still throws `StreamDeserializationException` (with `EntityType`) for an entity with `[Encrypted]` properties and no encryptor, and the message now says to call `WithFieldEncryptor` on the processor or the discriminator builder (#338).
- The `UnsupportedExpressionException` for a collection assigned to an `[Encrypted]` property says `collection` and no longer `collection or byte array`, because a `byte[]` is allowed. It still throws for every collection (#365).
- The dependency ranges of `System.Text.Json`, `Microsoft.Extensions.Logging` and `Microsoft.Extensions.Logging.Abstractions` have no upper bound any more; the minimum versions are unchanged (#306).

### Removed

Removed API (`BlobReferenceAttribute`, `JsonBlobAttribute.InlineThreshold`, `EncryptionExtensions`, `ProjectionValidationException`, `{X}Metadata` of a projection) is listed under "Removals, stated plainly" in [Before you upgrade](#before-you-upgrade). Also removed:

- Diagnostics `PROJ006` and `FDDB062` and their pages. Both were defined and never reported, so no build produced them; a `NoWarn` or `#pragma` for either has no effect (#301).
- The migration documents `docs/BREAKING_CHANGES_v0.9.md`, `docs/BREAKING_CHANGES_v1.0.md` and `docs/reference/ApiImprovementsMigration.md`. [Data Migration](docs/reference/DataMigration.md) and the notes above replace them for an upgrade from 1.1.1 (#231, #243).

### Fixed

Fixes are grouped by theme. The fixes that change stored data, keys or behavior, and the breaking build errors, are in [Before you upgrade](#before-you-upgrade) and Security, and the themes below point to them. [Changelog 1.2 Detail](docs/reference/Changelog-1.2-Detail.md) has the text of each pull request.

#### Culture

- Numbers are written and read with the invariant culture in `N` attributes, list elements, sets, TTL, dictionaries, keys-only records, the stream mapper, `WithValue(decimal?)`, the public set and list overloads, format strings and PartiQL. Under de-DE a `decimal` 3.5 was written as `N = "3,5"`, which DynamoDB rejects, and `1234567.891` read back as `1234567891` (#277, #305).
- Key text, encrypted text, and the `DateOnly` and `TimeOnly` text of format strings and PartiQL are invariant too. They change stored data and are in [Before you upgrade](#before-you-upgrade) (#277, #295, #304, #305).
- An encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` without a `Format` is encrypted as `ToString("O", CultureInfo.InvariantCulture)` and read with `ParseExact(text, "O", ...)`, and `Put` and an update expression encrypt the same text. A property that declares a `Format` is encrypted as the text of its `Format` and read as that text first and then as the invariant text (see the entry on #425) (#277, #305).
- `DynamicTable` `GetAsync`, `DeleteAsync` and `Update` with a negative `long` key sent `N = "−5"` under a culture whose minus sign is not the hyphen-minus (sv-SE, fi-FI, fa-IR), and DynamoDB rejected the call. The key is invariant now (#395).
- `GeoLocation.ToString()` and `GeoBoundingBox.ToString()` write `37.7749,-122.4194` in every culture. Under de-DE or fr-FR they wrote `37,7749,-122,4194`, which cannot be split at the comma. Code that compared or logged the old text of such a process sees the change (#395).
- The keys-only record reads an index key with the invariant culture. 1.1.1 used the current culture, and de-DE read `1234.5` as 12345 (#319).

#### DateTime

- A `DateTime` with a declared kind is read without a time zone shift (#299), one without a declared kind reads the date and time of the text in every zone (#381), and projections do not shift a `DateTime` (#269). Lambda conditions, filters, key conditions and updates apply the declared kind and `Format` like `Put` (#378, #382; an update of an `[Encrypted]` `DateTime` that declares both a kind and a `Format` is the exception listed in [Known limitations](#known-limitations)). Lists and dictionaries of `DateTime` take them too (#380, #385), and `[TimeToLive]` conditions and updates use Unix seconds (#391). All of these are in [Before you upgrade](#before-you-upgrade).
- A formatted property compared with a nullable value of its own type (`x.Count == nullableCount`) gets its `Format`. C# lifts the property to `T?`, and the translator looked through that conversion for a `DateTime` property only, so the value was sent without the `Format` (#394, #378).
- A date or time key component with a format specifier (`[Computed("D#{Day:dd.MM.yyyy}#{Seq}")]`) is read back with `ParseExact` and that specifier, so a day-first text such as `05.12.2024` is not read month first (#295, #304).
- `DateOnly` and `TimeOnly` components of a computed key extract. They were missing from the type switch of the generator, which fell through to `Enum.Parse`, so `FromDynamoDb` threw `ArgumentException` at run time (no issue number).
- The generated metadata of a `DateTime` property with a declared `DateTimeKind` that is the source of a computed attribute compiles. A missing comma gave `CS1003` in the generated file (no issue number).
- A `[TimeToLive]` `DateTime` or `DateTime?` after 2038-01-19 no longer throws on Put (the check was a leftover of a 32-bit assumption; DynamoDB accepts any Unix seconds Number, and `DateTimeOffset` never had the limit). A value before 1970 is still rejected for both types. The whole seconds of a `DateTime` are computed in integer ticks, so `DateTime.MaxValue` is written as `253402300799` and reads back (#446).

#### Encryption

Security fixes (#285, #297, #311, #320, #344, #349, #392) are under [Security](#security).

- Entity terminals keep the ambient `DynamoDbOperationContext.EncryptionContextId`. They replaced `DynamoDbOperationContext.Current` with a holder that did not copy it, so a context-bound `IFieldEncryptor` (for example one KMS key per tenant) got no context id when it decrypted (#276).
- `Update(...).Set(x => new M { Secret = bytes })` on an `[Encrypted] byte[]` property threw `UnsupportedExpressionException`. It encrypts the raw bytes and sends a `B` attribute, as `Put` does, and `null` still sets `NULL` without calling the encryptor. The stream mapper reads an `[Encrypted] byte[]` (#365).
- A projection with an `[Encrypted]` property decrypts it. Before, the generated mapper did not compile, or the sync mapper threw `NotSupportedException` (#267).
- A projection with a `[BlobStorage]` or `[JsonBlob]` property loads the blob through the blob provider and JSON serializer of the options, eagerly unless the source property has `LazyLoad = true` (#268).
- `ExecuteAndMapAsync` of batch get, transaction get and batch PartiQL, and `ExecutePartiQL<T>().ToListAsync()`, read an entity with `[Encrypted]` or `[BlobStorage]` properties. They threw `DynamoDbMappingException` (inner `NotSupportedException`: "has encrypted properties and requires async methods") before any data was read (#270).
- An update of an `[Encrypted]` property that declares a `Format` wrote text that the reader could not read. A `Format` on an `[Encrypted]` property is now applied before the value is encrypted, in `Put` and in `Update(...).Set(...)`, for a number, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` and an enum with the format `D`, `G` or `F`. It is ignored for a `string`, `Guid`, `bool` and `byte[]`. The reader parses the text of the `Format` first and then the invariant text (#425, #428).

#### Keys

- The static `GetPartitionKey(item)` of an entity returns the key text for a key that is not a string. A key stored as `N` returned `''`, and `ToCompositeEntityListAsync` grouped items by that text, so every item of such an entity fell into one group and the list held one entity instead of one per key (#356, #293).
- The keys-only record of a `ProjectionType.KeysOnly` index compiles when a key of the base table is not a `string` (`int`, `long`, `decimal`, `Guid`, `DateTime`, ...), reads an index key of any type (#319), and can be queried: it implements `IProjectionModel<T>` (#293, #319, #250).
- A computed partition key and a computed sort key built from the same source property (the daily partition pattern) generate typed overloads with unique parameter names. The table class did not compile (`CS0100`, `CS0229`) (#249).
- `[Extracted]` properties are populated on an entity that has a `[RelatedEntity]` property. The multi-item read path skipped the extraction and left them at their default (#221).
- A named placeholder can reference a property that has `[Extracted]` and no `[DynamoDbAttribute]`. Before, only properties with `[DynamoDbAttribute]` were found and the placeholder was reported as unresolved (no issue number).
- `Keys.Extract*Components` and `[Extracted]` read `short`, `ushort`, `uint`, `ulong`, `byte` and `sbyte` components. They used `Enum.Parse` and threw for every value (#295).
- Key text that changes stored keys (#295, #304, #326) is in [Before you upgrade](#before-you-upgrade).

#### Discriminators

- One set of rules for a discriminator pattern in `MatchesEntity`, the projection mapper, the stream mapper and `DiscriminatorStreamProcessorBuilder` (#343, #374). The items that these rules reject, and the exact rules, are in [Before you upgrade](#before-you-upgrade) and [Discriminator Pattern Matching](docs/reference/DiscriminatorPatternMatching.md).
- The generated stream mapper of an entity with an inner-wildcard pattern compared the discriminator with the pattern text (`!= "INVOICE#*#LINE#*"`) and rejected every real item. `DiscriminatorStreamProcessorBuilder` treated the inner `*` as a literal, so `For<T>("INVOICE#*#LINE#*")` never routed a real record. Both match the pattern now (#374).
- `MatchesEntity` threw `ArgumentOutOfRangeException` for a key that is exactly the first part of a pattern with a repeated part (`EMPLOYEE#` against `EMPLOYEE#*#`, `CAP#` against `CAP#*#*`). It returns `false` (#374).
- In a table with several entities, the exclusion guard of a less specific entity (`ITEM#*`) is exact. In 1.1.1 `ITEM#SUB#x` was claimed by the entity with the pattern `ITEM#*#SUB#*`, although the parts overlap, and `ITEM#xx#ADJ#x` was claimed by no entity and was not read (#374).
- A trailing bare-separator pattern matches: `EMPLOYEE#abc#` (from `[Computed("EmployeeId", Format = "EMPLOYEE#{0}#")]`) was rejected by `MatchesEntity` (#218).
- Discriminator checks, sort-key prefix checks that find the parent of a composite entity, and `DiscriminatorStreamProcessorBuilder` compare ordinally. A culture-sensitive `StartsWith`, `EndsWith` or `IndexOf` skips ignorable characters such as a soft hyphen (#342).
- Generated `[RelatedEntity]` matching uses `string.Split` and segment comparison instead of `Regex.IsMatch`, so it is AOT-safe. Results are the same (#222).

#### Generator output

Shapes that failed with `CS` errors in a generated file and now give one named error (#248, #314, #329, #280, #366, #368) are in [Before you upgrade](#before-you-upgrade). These shapes now compile and work:

- Properties declared as `IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>`, `ISet<T>` or `IReadOnlySet<T>` (`CS0266` before). They are stored as `List<T>` or `HashSet<T>` and read back as one (#339).
- `[TimeToLive]` or `GeoLocation` together with `[RelatedEntity]` (`CS0103` before) (#348).
- A single-valued `[RelatedEntity]` property (`[RelatedEntity("SHIPPING")] public Shipping? Ship`), which `DYNDB009` rejected although the attribute documentation shows it (#282).
- A related entity named like a C# keyword (`typeof(@do)`), which `DYNDB015` rejected, and an entity whose accessor name is a keyword (`a` gives `as`, `i` gives `is`), which gave a table class that did not parse. The generator escapes derived names with `@` (#351, #337).
- Entities, projections and table classes in the global namespace (`CS1001`, `CS1514`, `CS1061` before) (#294).
- Generated projection and KeysOnly record code in a project without `global using` directives for `Oproto.FluentDynamoDb`, `Oproto.FluentDynamoDb.Mapping` and `Oproto.FluentDynamoDb.Attributes` (`CS0246`, `CS0535`, `CS0103` before) (#245).
- The typed index class of an index with `[UseProjection]` (`CS0311` before, because its `Query<T>` constraint was weaker than the one of `DynamoDbIndex.Query<TEntity>`) (#234).
- The generated typed index classes of a single-entity table compile without warning `CS0108`. The warning was raised only by builds of the 1.2 development between the typed index change (#238, after `v1.2.0-beta.2`) and #427, which declares the two `Query<T>` members `new`. 1.1.1 and `v1.2.0-beta.2` were not affected, and the class name and the bound member are unchanged (#424, #427).
- A `Format` on a `short`, `byte`, `sbyte`, `ushort`, `uint` or `ulong` property (also nullable) compiles and reads back. The entity and projection mappers failed with `CS0029`, and the write already stored the formatted text in an `S` attribute like `int` (#431, #435). A lambda condition, filter or key condition on a `short`, `byte`, `sbyte` or `ushort` property that declares a `Format` finds the item (#436).
- `[GenerateEntityProperty(Modifier = ...)]` and `[GenerateAccessors(Operations = ...)]` read their argument as a constant. A static import (`Modifier = Private`), a named constant, a cast or a parenthesized value was ignored without a message (#315).
- `{Entity}UpdateBuilder` declares `IfExists()`, `IfNotExists()` and `WithKeyCondition(KeyCondition)` and returns itself, so `table.Users.Update("1").IfExists().Set(x => new UserUpdateModel { ... })` compiles. Code recompiled against 1.2 binds to the derived methods, and an existing binary keeps its binding (#236).
- `DynamicFieldCollection.ChangesOnly(bool resetTracking = true)` is two overloads, `ChangesOnly()` and `ChangesOnly(bool resetTracking)`. The optional argument made `Set(x => new XUpdateModel { DynamicFields = fields.ChangesOnly() })`, the documented pattern, fail with `CS0854`. Existing callers compile and run unchanged. Inside a `Set` lambda, pass the argument by position (`ChangesOnly(false)`), because an expression tree does not allow a named argument (#235).
- `DYNDB009` and `DYNDB106` are not reported for a property without `[DynamoDbAttribute]`, because the mapper never reads or writes it, and `DYNDB023` is not reported for `byte[]`. A build that relied on the error to find a forgotten attribute no longer gets it (#361, #247).

#### Expressions and requests

- `Set(x => x.Tags.Append("a"))` and the other single list or set calls as the whole lambda body (`Prepend`, `AppendRange`, `PrependRange`, `ListAppend`, `ListPrepend`, `SetAt` also chained, `RemoveAt`, set `Add` and `Delete`) compiled and threw `UnsupportedExpressionException`. They work (#252).
- Members of a nested map can be read in update lambdas. This changes the type of the map property in `{Entity}UpdateExpressions` and is in [Before you upgrade](#before-you-upgrade) (#335).
- `Update(...).Set(...)` with a `byte[]` stored a number set (`NS`), and `x.Payload == bytes` and a format-string value sent the text `System.Byte[]`. All three send Binary (`B`), which is what the mapper stores (#247).
- Lambda key conditions and filters work on projection types and KeysOnly records. `Query<Summary>(x => x.Status == "a")`, `.Where(lambda)` and `.WithFilter(lambda)` threw `UnsupportedExpressionException` ("marked as non-queryable") (#259, #264).
- An unfiltered `Scan()` is accepted by DynamoDB. `ToScanRequest()` sends no `ExpressionAttributeValues` instead of an empty dictionary, which AWSSDK.DynamoDBv2 4.x serialized as `{}` and DynamoDB rejected. A caller-supplied empty dictionary on a prebuilt `ScanRequest` is replaced by `null` (#229).
- `DynamoDbOperationContext.Current` is readable by the caller after the `await` of a terminal and of a generated convenience method (`GetAsync`, `PutAsync`, `UpdateAsync`, `DeleteAsync` and their variants). Before, the caller read `null` or the data of an earlier call, in 1.1.1 too (#418, #421).
- A lambda condition, filter or key condition on a `short`, `byte`, `sbyte` or `ushort` property that declares a `Format` finds the item, whether the value is nullable or not. C# promotes the property to `int`, and the translator sent `N` where the property is stored as `S`, so a filter or key condition matched nothing, `!=` matched every item and a `Where` of a Put, Update or Delete failed. A value that does not fit the property type (`x.Short == 70000`) throws `ExpressionTranslationException` when the condition is built. A narrowing cast on the property (`(byte)x.Short`), `CompareTo` and `x.ShortN.Value`, `x.ShortN.HasValue` and `x.ShortN.GetValueOrDefault()` throw `UnsupportedExpressionException` that names the property and its `Format` (#436).

#### Streams

The stream mapper that compiles for every property type, reads nested entities, lists, dictionaries, `[JsonBlob]`, `GeoLocation` and dynamic fields, and gets async methods for an entity with `[Encrypted]` properties (#281, #292, #310, #341, #365) is in [Before you upgrade](#before-you-upgrade).

- `Process<T>()`, `Process().WithDiscriminator(...).For<T>()` and `table.OnStream(record)` read an entity with `[Encrypted]` properties when `WithFieldEncryptor` is called. Before, the pipeline found only the sync mapper and the first record failed with `StreamDeserializationException` (#338).

#### Projections and indexes

- A projection query names its attributes through aliases (`ProjectedAttributeNames`). Before, the projection expression named them directly, and DynamoDB rejected a reserved word such as `status`, `name` or `type`, and a hyphenated or dotted name (#265, #264).
- `Query<Summary>()` on an index with `[UseProjection(typeof(Summary))]` requests the attributes of `Summary`. It sent only the index and table keys, so every other property came back as its default. The result type decides what is requested: `Query<Order>()` returns whole items (#258, #264).
- A projection reads every property type like the entity does: `bool`, enums, `DateOnly`, `TimeOnly`, `Guid`, `DateTimeOffset`, collections, maps, nested `[DynamoDbMap]` types, TTL and geospatial properties. The projection mapper is generated by the code that maps entities (#246, #269).

#### Documentation

- PartiQL statements use the `{0}` placeholder. `ExecutePartiQL` replaces `{0}` with a `?` parameter, so a statement that already contains `?` sends no parameter and DynamoDB answers "Number of parameters in request and statement don't match". The steering reference, the FluentResults page and the XML comments showed `?`. They show `{0}` now, and the docs check rejects `?` (#384).
- An old encrypted `DateOnly` that was written under a culture whose short date is `yyyy-MM-dd` (sv-SE, en-CA, lt-LT, fr-CA) reads, because that text is the `"O"` text. The notes and guides said that every old encrypted date and time fails to read. The other three types fail in every culture (#346).
- The enum pages say how an enum is stored (name in an `S`, `Format = "D"` the number as text in an `S`, `G`, `F`), and `HashSet<enum>` is `DYNDB106` (#128).
- The README of `Oproto.FluentDynamoDb.Encryption.Kms` no longer describes options and APIs that do not exist or have no effect (`DefaultKeyId`, `ContextKeyMap`, a sync `ResolveKeyId`, `CacheTtlSeconds`), and no longer gives unmeasured latency numbers (no issue number).
- Code examples in the README, getting-started, core-feature, reference and guide pages compile against the current API and are checked by `tools/docs-validate`. They no longer use removed APIs such as `[GlobalSecondaryIndex]`, `Keys.BuildPk` or `[Queryable]` (#237, #239, #242, #243).
- The Credential Caching section of `docs/advanced-topics/ScopedSecurity.md` reuses the assumed-role client within a request first, describes a bounded cross-request cache (size limit, expiry before the credentials expire, disposal of evicted clients) as optional, and points to `AssumeRoleAWSCredentials` for automatic refresh (#243).

### Known limitations

These behaviors are in 1.2.0. Each names a workaround or a tracking issue where there is one.

- **Typed index class name (unchanged since 1.1.1).** The nested class of an index property is named `{PropertyName}Index`, so a property named `StatusIndex` has the class `StatusIndexIndex`, and index names that map to the same property name (`StatusIndex`, `status-index`, `status_index`) fail with `CS0102`. The property name is not affected, so `table.StatusIndex.Query(...)` works. Not changed in 1.2 (#432).
- **Computed partition key with a non-string bare sort key does not compile.** An entity with a `[Computed]` partition key and a bare `DateTimeOffset` (or other non-string) sort key generates a typed `Get` overload that forwards the string sort key argument without a conversion (`CS1503`). 1.1.1 and 1.2.0 behave the same. This is not new in 1.2.0, tracked in #433.
- **A non-`B` attribute under an `[Encrypted]` property reads as the default value (unchanged since 1.1.1).** An attribute that is not binary (`B`), for example an `N`, `BOOL` or `S` that an old update or another client wrote in clear text, is not an error. The generated reader decrypts only a `B` attribute, so the property keeps its default value (`0`, `false`, `null`, or the initializer of a `string`) and no exception is thrown. A `Put` of the whole entity that was read this way writes that default value back as ciphertext and the original value is lost. Find such items with the scan job of [Data Migration](docs/reference/DataMigration.md#3-encrypted-numbers-and-booleans-written-by-an-update) before you write them again. A field-read hook that lets an application handle this is planned for 1.3 (#429).
- **Values in a format-string or `WithValue` expression are not typed to a property.** `Where("sk = {0}", value)`, `Set("SET ...", value)` and `WithValue(...)` do not know which attribute the value meets, so a number is sent as `N` without the `Format` of the property, and nothing is found where the property stores the text of a `Format` such as `D5`. Pass the formatted text yourself, or use the lambda form. See [Expression Formatting](docs/core-features/ExpressionFormatting.md).
- **A `Put` and an update can write different text for an `[Encrypted]` `DateTime` that declares both a `DateTimeKind` and a `Format`** when the `Kind` of the value differs from the declared kind. `Put` converts to the declared kind first, and the update applies the `Format` to the value as it is. Pass a value that has the declared kind.
- **Hexadecimal `Format = "X"` on an `[Encrypted]` property cannot be read back** (`FF` fails, and a text of digits only reads as the decimal number), as on a property that is not encrypted (#428).
- **Only a single value is encrypted by an update.** A collection assigned to an `[Encrypted]` property in an update (`Set` of a list or set, `Add`, `Delete`, `Append`, `Prepend`, `SetAt`) throws `UnsupportedExpressionException`. `[Encrypted]` on a collection, map, nested entity, `GeoLocation` or JSON blob is error DYNDB133, and `[BlobStorage]` with `[Encrypted]` is error DYNDB140: encrypting blob content before the upload is not implemented (#314, #280).
- **The blind index is maintained by the generated mapper only.** A raw item, a prebuilt request, a manual `Set("SET ...")` expression and PartiQL do not write it, and the guide shows how to write it with `BlindIndexAlgorithm.ComputeStoredValueAsync`. With `Bits` below 256 on a table that tenants share, scope a search to the tenant (BIDX012) (#320).
- **`DateTimeEnforcement.Strict` does not check** an update into a nested map or one element of a list in a condition (#330).
- **`DateTimeEnforcement.Declared` detects a zone in a `Format` only as a whole word** (`Z`, `GMT` or `UTC`). A literal such as `'CET'` is not detected (#330).
- **A `DateTimeOffset` in a computed key keeps three fraction digits.** The key text is the UTC instant with milliseconds, so sub-millisecond ticks are cut. A `DateTimeOffset` read from such a key has offset `+00:00` (#295, #304).
- **Not supported:** `HashSet<char>`, `HashSet<TimeSpan>` and `HashSet<enum>` (DYNDB106), arithmetic on a `TimeSpan` in an update expression and an `Add(...)` overload for `TimeSpan` (#285), and a nested entity as a list element in an update (`Lines = new List<Line> {...}`, `Append`, `SetAt`): write such items with `Put`.
- **Mixed fleets.** Do not run 1.1.1 and 1.2.0 writers side by side on the same data for the families named in [Before you upgrade](#before-you-upgrade); migrate first, then roll every writer.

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

[Unreleased]: https://github.com/oproto/fluent-dynamodb/compare/v1.2.1...HEAD
[1.2.1]: https://github.com/oproto/fluent-dynamodb/compare/v1.2.0...v1.2.1
[1.2.0]: https://github.com/oproto/fluent-dynamodb/compare/v1.1.1...v1.2.0
[0.8.0]: https://github.com/oproto/fluent-dynamodb/compare/v0.5.0...v0.8.0
[0.5.0]: https://github.com/oproto/fluent-dynamodb/releases/tag/v0.5.0
