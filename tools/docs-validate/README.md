# docs-validate

Checks the documentation of this repository against the library as it is today. The documentation is plain markdown with no build step, so wrong examples are otherwise only found by readers.

The tool is a standalone .NET console app (`tools/docs-validate`) with an xunit project (`tools/docs-validate.Tests`). Neither is part of `Oproto.FluentDynamoDb.sln`, so library builds and tests do not pay for it.

## What it checks

Scan set for every check: `docs/**/*.md`, `README.md` and `.kiro/steering/*.md`. `.kiro/specs` and `examples/` are not scanned. `--paths` replaces the default set.

| Command | Checks | Ratchet file |
|---|---|---|
| `snippets` | Every `csharp` fence is compiled with Roslyn and the repository's real source generator, against `ProjectReference`s to the library projects. `json` fences are syntax-checked. Other languages are counted and ignored. | `allowlist/snippets.json` |
| `banned` | Removed or incorrect API patterns inside fences (`banned-patterns.json`). | `allowlist/banned.json` |
| `links` | Internal file links and `#anchors` with [lychee](https://lychee.cli.rs) in offline mode. | `allowlist/links.json` |
| `all` | The three checks above, one after the other, with a combined summary and exit code. | |
| `harness --check` | Builds every fixture with the source generator and lists the generated accessors. | |

The tool also references xunit, AWSSDK.SecurityToken and Microsoft.Extensions.Configuration.Abstractions (`IConfiguration`) so test, STS and configuration examples compile. Snippets are compiled against `xunit.core` and `xunit.assert` only: the harness leaves out the xunit runner, abstractions and execution assemblies that the test host adds. `using Xunit;` and `using Amazon.SecurityToken;` are not lenient usings, so a page must show them.

### snippets

`docs/DOCUMENTATION_CHANGELOG.md` is not compiled (same exemption as in `banned`). Its Before/After entries quote wrong code and code fragments on purpose, and the repository's documentation rules require a new entry for every correction.

A block fails on any error from the compiler or the generator (a crash such as `CS8785`, or an error inside a generated `*.g.cs`). Warnings are ignored.

Fragments are wrapped automatically. The block is parsed as a file (usings, types, namespaces, top-level statements). Statements, including `await`, move into an async method of a wrapper class. If that does not parse, the block is retried as class members. If that fails too, the block is a `syntax` failure. `#line` directives map every diagnostic back to `file.md:line`.

The wrapper class derives from a prelude with ready-made variables: `client`, `table` (the harness table), string ids (`userId`, `orderId`, `customerId`, `tenantId`, `pk`, `sk` and more) and sample entities (`user`, `order`, `product`, ...). A snippet's own locals and members shadow them. A snippet that declares its own `[DynamoDbTable]` entities gets `table` rebound to the table class generated for them when that gives fewer errors.

A block is compiled with the SDK's implicit usings (`System`, `System.Linq`, ...), the `DocsHarness` namespace of its fixture, and, by default, the namespaces of the library and `Amazon.DynamoDBv2[.Model]`. Fragments and entity-only blocks have no `using` lines of their own and rely on those namespaces, because for them the goal is to find wrong APIs, not missing `using` lines.

A block that has at least one `using` directive presents itself as a complete sample, so it must also compile with only its own usings. After the block compiles with the harness's usings, it is compiled again with only the implicit usings and `DocsHarness`. If that fails, the block fails with the cause `missing-using`. The first diagnostic, `DOCS001`, names the `using` lines to add, and the compiler errors follow on the lines they occur. The classification rule is:

- A directive counts when it is a `using` directive anywhere in the block: plain, alias (`using X = ...;`) and static (`using static ...;`) usings, in a block of types or in a top-level program. A `using` statement (`using var x = ...;`) is not a directive.
- Blocks without a directive keep the lenient default. Blocks that fail the lenient compile keep their own cause and stay on the ratchet. They get no second compile, so a `using` they lack is not reported until their other defect is fixed.
- There is no flag and no allowlist for this check: it is part of `snippets`, `all` and `all --ci`, and a failing block is a new failure. The extra compile costs a few seconds.

`--strict-usings` is the global form: every block, with or without usings, is compiled with only the implicit usings. It fails most fragments by design and is not run in CI.

Each failure gets a cause (`syntax`, `wrong-api`, `missing-type`, `missing-name`, `generator`, `missing-using`, `other`) and a `missingContext` marker. The marker means every error is a name that another block of the same page declares. v1 does not share types between blocks of one page.

Results of the last run, with all diagnostics: `tools/docs-validate/out/snippets-results.json`.

### banned

`banned-patterns.json` lists rules as `{id, regex, description, evidence, replacement}`. `evidence` names the `docs/DOCUMENTATION_CHANGELOG.md` entry or steering section that recorded the correction. Regexes are .NET regexes matched with `Multiline` against a whole fence, so a rule can span lines. To add a rule, add the entry and a positive and a negative case to `BannedPatternTests`.

Exempt: fences flagged `skip`, any match that touches a line containing the cross mark (U+274C), and `docs/DOCUMENTATION_CHANGELOG.md`, which quotes old patterns on purpose. Prose outside fences is never scanned.

`.kiro/steering/fluentdynamodb.md` is the validated API reference. A hit in it is always a new failure. It cannot be allowlisted, and `--update-allowlist` refuses to write while such a hit exists. If a rule hits there, fix the rule.

### links

`links` runs lychee with `tools/docs-validate/lychee.toml`, `--offline` and `--include-fragments`. Links inside code fences are not checked. If lychee is not on `PATH`, the command prints `SKIPPED, install lychee` and exits 0. With `--require-lychee` (or `--ci`) it exits 2 instead. Lychee is found through `--lychee <file>`, then `DOCS_VALIDATE_LYCHEE`, then `PATH`. The CI workflow pins lychee 0.24.2.

`links --external` also checks URLs. It is informational: it is not ratcheted, never writes an allowlist, and exits 1 when anything fails. CI runs it with `continue-on-error`. `scripts/validate-links.sh` is an older shell check of the same internal links and does not need lychee.

## Running locally

Run from anywhere inside the repository (or pass `--root <dir>`):

```bash
dotnet build-server shutdown        # once, and after every source generator change
dotnet run --project tools/docs-validate -c Release -- all
dotnet run --project tools/docs-validate -c Release -- snippets
dotnet run --project tools/docs-validate -c Release -- banned
dotnet run --project tools/docs-validate -c Release -- links --require-lychee
dotnet run --project tools/docs-validate -c Release -- harness --check
dotnet run --project tools/docs-validate -c Release -- snippets --paths docs/core-features/BasicOperations.md
dotnet test tools/docs-validate.Tests
```

The first run builds the library projects. A full `snippets` run over the documentation takes about 30 seconds on a developer laptop.

The .NET source generator is cached in memory by the build server. After you change `Oproto.FluentDynamoDb.SourceGenerator`, run `dotnet build-server shutdown` before the next run, or the tool compiles snippets against the old generator.

## Options

| Option | Applies to | Meaning |
|---|---|---|
| `--paths <p> [<p> ...]` | all checks | Scan these files or directories instead of the default set. A run with `--paths` only touches the allowlist entries of those files. |
| `--root <dir>` | all | Repository root. Default: found from the working directory by `Oproto.FluentDynamoDb.sln`. |
| `--results <file>` | all | Results JSON. Default: `tools/docs-validate/out/<check>-results.json`. |
| `--allowlist <file>` | all | Allowlist. Default: `tools/docs-validate/allowlist/<check>.json`. |
| `--update-allowlist` | all | Rewrite the allowlist from this run. The only writer. CI never uses it. |
| `--fail-on-stale` | all | Also fail when allowlist entries no longer fail. |
| `--show-new <n>` | all | How many new failures to print (default 40). |
| `--list` | snippets | Only list the fenced blocks by language. |
| `--fixture-dir <dir>` | snippets, harness | Fixture directory. Default: `Fixtures` next to the tool. |
| `--strict-usings` | snippets | Compile every block with only the SDK's implicit usings in scope, not only the blocks that have `using` lines. |
| `--parallelism <n>` | snippets | Compile threads. Default: processor count. |
| `--rules <file>` | banned | Pattern file. Default: `tools/docs-validate/banned-patterns.json`. |
| `--external` | links | Also check external URLs, informational. |
| `--require-lychee` | links | A missing lychee is an error. |
| `--lychee <file>`, `--config <file>` | links | lychee binary and config. |
| `--ci` | all | Implies `--require-lychee`, so CI cannot skip the link check. |
| `--help` | | Print the commands and options. |

`all` accepts the options of the three checks.

## Fence flags

Flags follow the language in the fence's info string:

````markdown
```csharp skip
// Not compiled: pseudo-code, a deliberately wrong example, or a fragment that cannot stand alone
```

```csharp fixture=computed-keys
// Compiled against Fixtures/computed-keys instead of Fixtures/default
```
````

Both flags can be combined (`csharp skip fixture=x`). Any other flag is a tool error (exit 2) that names the file and line, so a typo cannot silently disable a check.

The alternative is an HTML comment on the nearest preceding non-blank line, which applies to the next fence:

```markdown
<!-- docs-test: skip -->
<!-- docs-test: fixture=computed-keys -->
```

GitHub highlights a fence by its first info-string word only and hides HTML comments, so neither form changes the rendered page. Someone who reads the raw markdown sees the flag in both forms. The comment form keeps the fence line itself plain. `skip` also exempts a fence from the `banned` check.

Use `skip` for a block that cannot be valid C# on purpose. Do not use it to hide a wrong API call: fix the example, or leave the failure on the allowlist so it stays visible.

## Harness and fixtures

Fixtures live in `tools/docs-validate/Fixtures/<name>/*.cs`. Each one is compiled once at startup, with the source generator, into an in-memory assembly in the namespace `DocsHarness`. Every snippet is then compiled in its own small compilation that references that assembly. That keeps a snippet's `User` from colliding with the harness `User`, because the generator names its output `{ClassName}.g.cs`.

- `default`: shared sample entities that follow `.kiro/steering/entity-patterns.md` (`User`, `Order`, `OrderLine`, `Product`, `Customer` with an `Address` map, `LogEntry`, `Invoice`/`InvoiceLine`, `Event`), one table class (`DocsTable`) with their accessors and indexes, and the prelude variables.
- `computed-keys`: `[Computed]`/`[Extracted]` entities and a composite entity, to demonstrate `fixture=`.
- `getting-started`: the single-entity tables the getting-started pages build up (`users`, `orders`, `products`, the three `blog_*` tables), so a usage block can use the generated `UsersTable`, `OrdersTable`, `ProductsTable` and `Blog*Table` classes without repeating the entity declaration shown above it.
- `readme-quick-start`: the `User` entity of the README "Define Your First Entity" block in its own single-entity table (`UsersTable`), so the README "Basic Operations" block compiles; the prelude has `client`.
- `key-input-mode`: the `Order` (prefixed partition and sort key), `SimpleEntity` (no prefix) and `MixedEntity` (prefixed partition key only) entities of the KeyInputMode page, each in its own single-entity table (`OrdersTable`, `SimpleTable`, `MixedTable`).
- `expression-updates`: the `User` (counters, sets, lists, optional strings, timestamps) and `Product` (nullable `Discount`, `HashSet<int>` `CategoryIds`) entities of the ExpressionBasedUpdates page, each in its own single-entity table (`UsersTable`, `ProductsTable`); the prelude has `usersTable` and `productsTable`.
- `linq-expressions`: the `User` (key and non-key properties, `[Scannable]`, `[Sensitive]` fields, a GSI on `Region`), `Order` and `Product` entities of the LinqExpressions page in one multi-entity table (`AppTable`: `table.Users`, `table.Orders`, `table.Products`, `table.RegionIndex`); the prelude has `table` and ordinary id strings (`userId`, `tenantId`, `customerId`, `categoryId`).
- `batch-transactions`: the entities of the BatchOperations and Transactions pages (`User`, `Order` with partition and sort key, `OrderItem`, `Account`, `Product`, `Inventory`, `Payment`, `AuditEntry`, `TransactionRecord`, `EmailIndex`), each in its own single-entity table (`UsersTable`, `OrdersTable`, `AccountsTable`, ...); the prelude has one instance per table (`userTable`, `orderTable`, `accountTable`, ...), `client`, `encryptor` and ordinary ids.

- `quick-reference`: the entities of the Quick Reference page: `User` (counters, sets, lists, timestamps) and `Product` (partition and sort key, a GSI, `[Scannable]`) each in a single-entity table (`UsersTable`, `ProductsTable`), `Order`/`OrderLine` in one multi-entity table (`OrdersTable`), and the composite `Invoice`/`InvoiceLine` (`InvoicesTable`); the prelude has one instance per table (`usersTable`, `productsTable`, `ordersTable`, `invoicesTable`), `client`, `scopedClient` and ordinary ids.
- `maps-lists`: the `Customer`, `Order` (`[Scannable]`), `Product`, `Item` and `Setting` entities and the nested `[DynamoDbEntity]` types (`Address`, `Country`, `LineItem`, `Metadata`, `Stats`, `Metrics`, `Preferences`) of the MapsAndLists page in one multi-entity table (`AppTable`: `table.Customers`, `table.Orders`, `table.Products`, `table.Items`, `table.Settings`); the prelude has `table`, `customer` and ordinary ids.
- `fluent-results`: the entities of the FluentResults page (`User` with a tenant GSI and `[UseFluentResults(HideGeneratedAsyncMethods = false)]`, `Order`, `Product`, `Account`, `Audit`, `Inventory`, `LogEntry`, `Store` with a `GeoLocation` and an H3 GSI) in one multi-entity table (`AppTable`); the prelude has `table`, `logger`, `client`, sample `User`/`Order` instances and ordinary ids and values (`userId1`..`userId3`, `warehouseId`, `amount`, `expectedVersion`, `startDate`, ...).
- `dynamic-fields`: the `[EnableDynamicFields]` entities of the DynamicFields page (`Product` and `Node` in one multi-entity table `AppTable`, `BalanceTreeNode` in its own table `BalanceTreeTable`) and the nested `ChildReference` type; the prelude has `table`, `_table`, `logger`, `product`, `node`, `childRef`, ordinary ids and a `ShouldRemove` predicate placeholder.
- `format-specifiers`: the entities of the FormatSpecifiers page (`User`, `Event`, `Schedule`, `Product`, `Order`, `Metric`, `Invoice`, `Account`, `Transaction`) in one multi-entity table (`AppTable`: `table.Users`, `table.Events`, ...); attribute names avoid DynamoDB reserved words. The prelude has `table`, ordinary ids and sample dates.
- `multi-entity`: the e-commerce entities of the MultiEntityTables page (`Order` as the default entity with a `StatusIndex` GSI, `OrderLine`, `Payment` with the same `StatusIndex`, `Shipment`) in one multi-entity table (generated class `EcommerceTable`: `table.Orders`, `table.OrderLines`, `table.Payments`, `table.Shipments`, `table.StatusIndex`). Sort keys are `[Computed]` with `[Extracted]` source properties. The prelude has `ecommerceTable`, `client`, sample `Order`/`OrderLine` instances (`order`, `order1`, `order2`, `line`, `line1`..`line3`) and ordinary ids.
- `discriminators`: the `User` and `Order` entities of the Discriminators page in the `entities` table, told apart by a sort key discriminator pattern (generated class `EntitiesTable`: `table.Users`, `table.Orders`); the prelude has `table` and `client`.
- `global-secondary-indexes`: the entities of the GlobalSecondaryIndexes page (`Order` with a `StatusIndex` GSI and `[Scannable]`, `Event`, `Document`, `User` with a sparse `PremiumIndex`, `Relationship` with an inverted index, `Product`, `WorkItem`) each in its own single-entity table (`OrdersTable`, `EventsTable`, `DocumentsTable`, `UsersTable`, `RelationshipsTable`, `ProductsTable`, `TasksTable`); the prelude has one instance per table (`table` for orders, `eventTable`, `documentTable`, `userTable`, `relationshipTable`, `productTable`, `taskTable`) and `client`.
- `composite-entities`: the entities of the CompositeEntities page in three tables: `OrdersTable` (`Order` with a `[RelatedEntity("ITEM#*")]` collection, `OrderItem`, `OrderLine`, `Payment`), `CustomersTable` (`Address`) and `TransactionsTable` (`Transaction` with a computed partition key and `LedgerEntries`/`AuditTrail` collections, `LedgerEntry`, `AuditEntry`). Single-valued `[RelatedEntity]` properties are left out: the page's fragments for them name child types (`UserProfile`, `CustomerPreferences`) that the fixture does not declare. The prelude has `table` (orders), `customerTable`, `transactionTable`, `client`, `order`, `orderId`, `customerId` and a `_logger`.
- `expression-formatting`: the entities of the ExpressionFormatting page (`User`, `Order` with partition and sort key, `Event`, `Product`, `Sensor`, `Invoice`, `Account`, `Metric`, and the `OrderStatus` enum) in one multi-entity table (`AppTable`: `table.Users`, `table.Orders`, `table.Events`, ...). Partition keys are prefixed, so each entity has a generated `Keys.Pk(...)`; attribute names avoid DynamoDB reserved words. The prelude has `table`, `user`, ordinary ids, `currentVersion`, `sequenceNumber`, `minTotal`, `startDate` and `endDate`.
- `manual-patterns`: the `User` entity of the ManualPatterns page (prefixed partition key, attributes `email`, `name`, `age`, `status`, `createdAt`, `updatedAt`, `version`, `isActive` as the page writes them in its manual expressions) in a single-entity table (generated class `UsersTable`: `table.Users`); the prelude has `table`, `user`, `userId` and `client`.
- `advanced-types`: the `Product` (default entity, `Id` key, `Tags` set and `Metadata` map), `Session` (`[TimeToLive]`) and `Appointment` (`DateTimeOffset`) entities of the AdvancedTypes page in one multi-entity table (generated class `AppTable`: `table.Products`, `table.Sessions`, `table.Appointments`), plus the `Document` entity with a `[JsonBlob]` `DocumentContent` in its own table (generated class `DocumentsTable`) and the `ComplexContent` and `SensitiveContent` payload types. The prelude has `table`, `client`, `dynamoDbClient`, `blobProvider`, `fieldEncryptor`, `logger` (`IDynamoDbLogger`), `productId`, `product` and `document`.
- `advanced-types-migration`: the `Product` entity of the AdvancedTypesMigration page as it looks after Phase 1 (`ProductId` key, the old `TagsString` next to the new `Tags` set, `[Scannable]`) in its own table (generated class `ProductsTable`). The two pages use different shapes of `Product` (`Id` versus `ProductId`), so they have one fixture each. The prelude has `table`, `_table`, `client`, `_logger`, `productId` and `product`.
- `configuration`: the single-entity tables of the Configuration page (`User` in `users`, `Location` in `locations`, `Document` in `documents`, `Secret` in `secrets`, `MyItem` in `my`), so the blocks can build the generated `UsersTable`, `LocationsTable`, `DocumentsTable`, `SecretsTable` and `MyTable` classes. The prelude has `table` (users), `client`, `s3Client`, `loggerFactory`, `logger` (`IDynamoDbLogger`), `encryptor`, `user` and ordinary ids (`userId`, `tenantId`, `otherTenantId`).
- `computed-key-overloads`: the `Event` entity of the ComputedKeyOverloads page (computed partition key from `Year`, `Month` and `Day`, prefixed sort key, `Status`, `Title`) in its own single-entity table (generated class `EventsTable`: `table.Events` and the table-level typed `GetAsync`/`DeleteAsync`/`Get` overloads that only single-entity tables get). The prelude has `table`, `client` and `newEvent`.
- `attribute-reference`: the entities of the usage examples in the AttributeReference page: `User` (`Format = "o"` on `CreatedAt`) and `Product` (`Format = "F2"` on `Price`, partition and sort key) in their own tables (`UsersTable`, `ProductsTable`), the `Order` with two LSIs (`OrdersTable`), and the `[RequireWriteTransaction]` `Transaction` with its `Account` in one table (`FinancialTransactionsTable`, `table.Transactions`, `table.Accounts`). The prelude has one instance per table (`usersTable`, `productsTable`, `ordersTable`, `table`), `client`, `userId`, `date`, `accountId`, `transactionId`, `newBalance` and three `Transaction` samples.
- `developer-guide`: the `User` (key, `Email`, `Name`, `CreatedAt`, `UpdatedAt`, `Version`) and `Product` (partition and sort key, `StatusIndex` GSI) entities of the DeveloperGuide page, each in its own single-entity table (`UsersTable`, `ProductsTable`). The prelude has `table` (users), `productsTable`, `client`, `loggerFactory`, `user`, `newUser` and `currentVersion`.
- `source-generator-guide`: the `Transaction` entity of the SourceGeneratorGuide page (plain keys, `StatusIndex` GSI with a custom property name) in its own single-entity table (generated class `TransactionsTable`: `table.Transactions`, `table.StatusIndex`). The prelude has `table`, `client` and `transaction`.
- `code-examples`: the `TenantResource` (computed keys, GSI, table `saas_data`, generated class `SaasDataTable`) and `MetricData` (computed hierarchical keys, generated class `MetricsTable`) entities of the CodeExamples page, each in its own single-entity table. The page's e-commerce and CMS entities are not included because they declare single-valued `[RelatedEntity]` properties whose child types the page does not declare as entities. The fixture has no `User` or `Order`, so blocks that declare their own `User`/`Order` and a generated table in the same snippet do not collide with the default fixture. The prelude has `client`.
- `table-customization`: the e-commerce entities of the TableGenerationCustomization page (`Order` as the default entity, `OrderLine` and `Payment` with internal entity properties and internal accessors) in one multi-entity table (generated class `EcommerceTable`, only `table.Orders` is public), together with the custom public methods the page's partial classes add to `EcommerceTable` (`GetOrderLinesAsync`, `AddOrderLineAsync`, `CreateOrderAsync`, `GetOrderAsync`, `ProcessPaymentAsync`, ...). The page's usage blocks call those methods, and the page's own partial-class blocks declare them again next to abbreviated entities, because a snippet cannot extend the fixture's generated class. The prelude has `client`.
- `projection-models`: the `Transaction` entity (`Id` key, `StatusIndex` GSI, `Amount`, `Description`, `Metadata`) with the projections `TransactionSummary` and `MinimalTransaction` in its own table (generated class `TransactionsTable`: `table.Transactions`, `table.StatusIndex`), `Product` (`CategoryIndex` GSI) with the projection `ProductListItem` in `ProductsTable`, and `Employee` (an `[Encrypted]` social security number and a lazy `[BlobStorage]` resume) with the projections `EmployeeProfile` and `EmployeeListItem` in `EmployeesTable`, for the usage blocks of the ProjectionModels and ProjectionModelsExamples pages. Blocks that declare a projection also declare its source entity, because the generator only sees entities of the same compilation (FDDB060). Projections of entities with `EntityDiscriminator` are not included (CS0104 in the generated code). The prelude has `table` (transactions), `productsTable`, `client`, `fieldEncryptor`, `blobProvider`, `transactionId` and `employeeId`.
- `logging`: the single-entity tables the logging pages (LoggingConfiguration, LoggingTroubleshooting, StructuredLogging, runtime-logging-configuration) build with different logger options: `Product` in `products` (generated class `ProductsTable`), `VolumeRecord` in `high-volume` (`HighVolumeTable`) and `MyItem` in `my` (`MyTable`). The prelude has `table`, `client`, `loggerFactory`, `logger` (`IDynamoDbLogger`), `logging` (`ILoggingBuilder`), `serviceProvider`, `encryptor`, `entity`, `item`, `invalidItem`, `keys` and ordinary ids and strings (`productId`, `requestId`, `propertyName`, `eventId`, ...). It has no `IHostEnvironment` or ASP.NET `builder`, because the tool does not reference those packages.
- `scoped-security`: the `User` entity of the ScopedSecurity page (`UserId` key and `tenant-index`, `status-index` and `email-index` GSIs) in its own single-entity table (generated class `UsersTable`: `table.Users`, `table.TenantIndex`, `table.StatusIndex`, `table.EmailIndex`), plus the page's own `ITenantScopedDynamoDbService`, `TenantScopedDynamoDbService` and `UserRepository` as minimal copies for the blocks that only use them (the DI setup). A block that declares the same type shadows the copy. The prelude has `table`, `client`, `scopedClient`, `services`, `_stsClient` (`IAmazonSecurityTokenService`), `_scopedService`, `currentUser`, `credentialExpiration`, `user1`, `user2` and ordinary ids and strings (`userId`, `tenantId`, `roleArn`, `sessionName`). It has no ASP.NET types, because the tool does not reference those packages.
- `put-key-prefix`: the `Order` entity of the PutKeyPrefixBehavior page (prefixed partition key `ORDER`, prefixed sort key `META`, `Status`, `Total`) in its own single-entity table (generated class `OrdersTable`, `table.Orders`); the prelude has `table`, `client`, `order`, `anotherOrder` and ordinary strings (`orderId`, `lineId`, `metaType`).
- `troubleshooting-guide`: the `User` entity of the TroubleshootingGuide page (`Id` key with prefix `USER`, `TenantId` and `Status` GSIs, `Name`, `Email`, `Version`, `[Scannable]`) in its own single-entity table (generated class `UsersTable`: `table.Users`, `table.TenantIndex`, `table.StatusIndex`). The prelude has `table`, `_table`, `client`, `user` and ordinary ids and strings (`userId`, `tenantId`, `newName`, `currentVersion`).
- `encryption-guide`: the `User` entity of the encryption guide (`UserId` key, `[Encrypted]` `SocialSecurityNumber`, `CreditCardNumber` and `PassportNumber`, the migration flag `SsnEncrypted`, `[Scannable]`) in its own single-entity table (generated class `UsersTable`: `table.Users`), plus minimal copies of the page's own `KmsFieldEncryptor` and `AesFieldEncryptor` for the blocks that only use them. A block that declares the same type shadows the copy. The prelude has `table`, `client`, `kmsClient` (`IAmazonKeyManagementService`), `kmsKeyId`, `key`, `iv`, `userId` and `newSsn`.
- `client-configuration`: the `User` and `Product` entities of the ClientConfiguration page in single-entity tables (`UsersTable`, `ProductsTable`) and the page's helper classes `MultiRegionClientFactory`, `DynamoDbClientFactory` and `DynamoDbConfiguration` as minimal copies for the blocks that only use them. The prelude has `table`, `client`, `services`, `userId` and `productId`.
- `computed-field-updates`: the `Product` entity of the ComputedFieldUpdates page (computed partition key from `Department` and `Category`, plain sort key, one non-key computed `Gsi1Pk` from `Status` and `Region`, `Name`, `Price`) in its own single-entity table (generated class `ProductsTable`: `table.Products`) and the `Event` entity of the same page (non-key computed `Gsi1Pk` from `EventType` and `Status`, `Gsi2Pk` from `Year` and `Month`) in `EventsTable` (`eventsTable.Events`). The prelude has `table`, `eventsTable`, `client`, `pk` and `sk`.
- `entity-specific-builders`: the `User` (`UserId` key, `Username`, `Phone`, `Role`, `EmailVerified`, `Version`, `LoginCount`, the timestamps and the `Tags`, `Preferences`, `RecentItems` and `Metadata` collections), `Order` (`CustomerId` and `OrderId` key, `Status`, `Total`, `Items` of the nested `OrderItem`, the timestamps) and `Session` entities of the EntitySpecificBuildersExamples page, each in its own single-entity table (generated classes `UsersTable`, `OrdersTable` and `SessionsTable`). The prelude has `client`.
- `dynamic-table`: no entities. The prelude has the `table` the DynamicTable page creates in its first block (a `DynamicTable` with string partition key `pk` and sort key `sk`), `client` and `logger` (`IDynamoDbLogger`), for the blocks that call `table.GetAsync`, `table.Query()`, `table.Scan()` and the other `DynamicTable` methods.
- `internal-architecture`: the `User` entity of the InternalArchitecture page (`TenantId` partition key, `UserId` sort key, `Name`, `Email`, `Status`) in its own single-entity table (generated class `UsersTable`: `table.Users`), for the blocks that call the generated builder and direct async methods. The prelude has `table`, `client`, `tenantId` and `userId`.
- `geospatial`: the GeoHash `Store` entity of the Geospatial page (`Region` partition key, `Location` sort key with GeoHash precision 7, `StoreId`, `Name`) in its own single-entity table (generated class `StoresTable`: `table.Stores`), for the blocks that configure geospatial options, put stores and run proximity, bounding box and `SpatialQueryAsync` queries. The prelude has `table`, `client` and `loggerFactory`.
- `schema-validation`: the `User` (`UserId` key, `Name`) and `Order` (`CustomerId` and `OrderId` key, `Status`) entities in `UsersTable` and `OrdersTable`, for the blocks of the SchemaValidation page that call the generated `ValidateSchemaAsync`. The prelude has `client`, `_table` (`UsersTable`), `_logger`, `loggerFactory` and `userId`.
- `table-creation`: the `User` (`UserId` key, `Name`, `Email`, `Status` as partition key of the `status-index` GSI exposed as `table.StatusIndex`) and `Order` (`CustomerId` and `OrderId` key) entities in `UsersTable` and `OrdersTable`, for the blocks of the TableCreation page that call the generated `CreateTableAsync` and `ValidateSchemaAsync`. The prelude has `client`.
- `searchable-encryption`: the `Employee` entity of the SearchableEncryption page (`TenantId` partition key, `EmployeeId` sort key, an `[Encrypted]` `Ssn` with a `[BlindIndex]` `SsnIndex` that is the partition key of the `ssn-index` GSI, an `[Encrypted]` `Email` with a `[BlindIndex]` `EmailIndex` and no GSI, `Department`, `[Scannable]`) and its projection `EmployeeSummary` (lists `Ssn`) in their own single-entity table (generated class `EmployeesTable`: `employees.Employees`, `employees.SsnIndex`). The two rotation recipes of the page declare their own `Employee` and use the default fixture. The prelude has `client`, `employees`, `options`, `fieldEncryptor`, `masterKey`, `tenantId` and `employeeId`.
- `named-blob-providers`: the `MediaItem` entity (table `Media`, generated class `MediaTable`) with `[BlobStorage]` properties on the default, `images` and `documents` providers, the `TenantDocument` entity (table `TenantDocuments`, generated class `TenantDocumentsTable`) with blob properties on four named providers and a JSON `AuditLog`, and the plain `DocumentMetadata` and `AuditEntry` types of the NamedBlobProviders page. The prelude has `client`, `s3Client`, `services`, `loggerFactory` and `encryptor`.
A fixture replaces the default fixture. It is not added to it. To add a fixture, create `Fixtures/<name>/` with the entities and a `Prelude.cs` that defines `PreludeBase` (copy the one from `default`), then run `harness --check`. Reference it with `fixture=<name>`.

Only add domain entities and variables that documentation uses for ordinary user code. Do not add members, methods or attributes so that a nonexistent library API compiles. That hides the documentation error the tool exists to find.

## Allowlists and the ratchet

The documentation has known failures today. CI must still be green, so each check compares its failures with a committed allowlist:

- a failure that is not on the list is new and fails the run (exit 1);
- an entry whose failure is gone is stale. It prints a warning, and fails the run only with `--fail-on-stale`.

Keys do not contain line numbers, so edits elsewhere in a file do not disturb them:

| Check | Key |
|---|---|
| `snippets` | `file` + `\|` + first 12 hex digits of the SHA-256 of the block's trimmed lines |
| `banned` | `file` + `\|` + rule id + `\|` + hash of the matched line |
| `links` | `file` + `\|` + link target (repository-relative, with `#fragment`) |

Editing a failing snippet without fixing it makes it a new failure. That is intended: touch a broken example and you fix it.

Never edit the allowlist files by hand. They are written only by `--update-allowlist`, in sorted order, so a diff shows exactly what changed.

Burn-down:

1. Fix examples in the documentation (or add `skip` where a block cannot be valid C#).
2. Run `dotnet run --project tools/docs-validate -c Release -- all` and read the `STALE` lines.
3. Regenerate: `... -- snippets --update-allowlist` (also `banned`, `links`), and commit the smaller files together with the documentation fixes.
4. When an allowlist is empty, run with `--fail-on-stale` so it cannot grow back unnoticed.

Never run `--update-allowlist` to get a red run green. Review the new entries in the diff first.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | No new failures. |
| 1 | New failures (or stale entries with `--fail-on-stale`). With `links --external`, any failing link. |
| 2 | Tool or harness error: unknown flag in a fence, a fixture that does not compile, a missing `--paths` file, lychee missing with `--require-lychee`, a crashed lychee. |

`all` returns 2 if any check had a tool error, else 1 if any check had new failures, else 0. One failing check does not stop the others.

## Relation to other checks

- `scripts/check-code-examples.sh` and `scripts/validate-links.sh` are shell heuristics (pattern counts, file existence). They are not replaced and do not compile anything.
- `Oproto.FluentDynamoDb.ApiConsistencyTests` compiles the API patterns that `.kiro/steering/fluentdynamodb.md` documents. `docs-validate` compiles what the whole documentation tree shows, and also runs `fluentdynamodb.md` through the same harness.
- `docs/DOCUMENTATION_CHANGELOG.md` records corrections. The `banned` rules are derived from its Before blocks, so a correction recorded there can be turned into a rule that stops it from coming back.

## CI

`.github/workflows/docs-validation.yml` runs on pull requests to `main`, `develop`, `release/**` and `hotfix/**` that change the documentation, the steering files, this tool, the shared build props or any library project (not the `*.UnitTests` projects), and on manual dispatch. It builds the tool, runs its tests, runs `all --ci`, then `links --external` as a non-blocking step, and uploads `tools/docs-validate/out/` as the `docs-validation-results` artifact. Do not make it a required status check: a path-filtered workflow that does not run leaves a required check pending.
