# Projection redesign: summary for the maintainer

Base: `develop` at `ca43bd8`. Tracking issue #264. Details: [design.md](design.md) and the staged plan in [tasks.md](tasks.md).

## What a projection is, in one paragraph

A projection is a small class that holds a subset of an entity's attributes, for example `OrderSummary` with three of the twenty `Order` attributes. It does two jobs. It tells DynamoDB which attributes to return (a `ProjectionExpression` on the request, so the response is smaller), and it maps only those attributes into the small class. Indexes add a separate idea: when a GSI is created, DynamoDB decides which attributes the index stores (keys only, some, or all). The request-side projection then selects from whatever the index stores. So yes, we can tell DynamoDB which fields we want, and the generated projection does exactly that.

## What is wrong today

The projection code is a second, smaller copy of the entity mapper, and each of the seven open issues is that copy drifting from the entity code:

- **#246, #269**: it handles only a few types, and `DateTime` values shift by the local time zone. The entity code handles all of them correctly.
- **#267, #268**: it has no async path and ignores the options object, so an `[Encrypted]` property comes back `null` and a blob property does not compile.
- **#265**: attribute names go into the expression unquoted, so a reserved word such as `status` or a name with a hyphen is rejected by DynamoDB.
- **#258**: the generated index class sends a hand-built attribute list that wins over the result type, so a `[UseProjection]` index returns only keys, even for `Query<Order>()`. On a table with several entity types the generated index class always asked for key attributes only, the hard-coded behavior you noticed.
- **#259**: the metadata kept for a projection lacks what lambda expressions need, so `x => x.Status == "a"` throws on a projection type.

## What changes for users

- A projection reads every property type exactly like the entity does, including `DateTime`, enums, collections, maps, encrypted, blob and JSON-blob properties. Encrypted and blob projections are read asynchronously, with the table's encryptor and blob provider.
- Attribute names the library generates are aliased, so reserved words and hyphenated names work. A projection string you write yourself with `.WithProjection("...")` is sent unchanged.
- Lambda queries and filters work on projection types and on the generated keys-only record.
- The result type decides what is requested. A `[UseProjection]` index, or a query with a projection class, asks only for that class's attributes. Querying the entity itself asks for nothing special and returns whole items. The generated index class of a multi-entity table no longer asks for keys only.
- Breaking, in one release: `ProjectionExpression` becomes `ProjectedAttributeNames`. The constructors `new DynamoDbIndex(table, "name", "id, amount")` (and the generic one with a string) are removed: pass a projection type, or call `.WithProjection(...)` on the query. Hand-written implementers of the projection interfaces change. `ProjectionValidationException` is deleted because nothing throws it. A projection no longer throws for every missing non-nullable property, only for value types and enums, since the entity mapper never throws.

## The six stages

| Stage | What it does | Closes |
|---|---|---|
| 1 | Move the property-level generator code to a shared class. No change to generated entity code, proven by a before and after comparison | none |
| 2 | Generate the projection mapper from the shared code. New diagnostics `PROJ007` (Error: a projection property cannot be mapped) and `PROJ008` (Warning: an attribute on a projection property is ignored) | #246, #269 |
| 3a | Async path for encrypted and blob properties, one shared executor for the Query overloads, a manual native-AOT publish check | #267, #268 |
| 4 | Names-only projection with automatic aliasing, generated index classes stop sending a projection, the string index constructors are removed | #265, #258 |
| 5 | Queryable metadata for projection types and the keys-only record | #259 |
| 6 | Documentation and steering rewrite, docs allowlist shrinks, `ProjectionValidationException` deleted, changelogs (stage 7 in the earlier plan) | #264, when the e2e skips are gone |

Eight pull requests, one release. The end-to-end suite from PR #266 has three skipped tests (#258, #259, #265). Each stage that fixes one removes its skip, and the suite ends with none.

## Deliberately not in this effort

- **Discriminator reuse** (pattern and compound discriminators on projections). Exact-value discriminators keep working. Pattern discriminators still throw, as today.
- **Scan and Get projection terminals** and a public `WithProjection<T>()`. Query only.
- **Rebuilding the keys-only record** on the shared code, and `[UseProjection]` resolution through the compiler. The record gets three small edits so it keeps working, and still does not support `Guid`, `DateTime` or enum keys.
- **#270** (batch, transaction and PartiQL reads of encrypted or blob entities). Already filed, stays separate.
- **Entity terminals and the ambient encryption context id.** The projection code carries the id itself. The entity code may drop it, to be tested first and then filed.
- **Entity numeric culture bug** (`3,5` written under a German culture). Separate issue.
- A CI job for native AOT (manual check instead), the test-only table generator copy, a manual projection helper, a docs banned-pattern rule for `ProjectionExpression`.

## Decisions made

| # | Decision | Chosen |
|---|---|---|
| 1 | Interface | one async mapper on `IReadOnlyEntity` with a default, `IProjectionModel<T> : IReadOnlyEntity` |
| 2 | Encrypted and blob | full support, no stopgap diagnostic |
| 3 | `ProjectionExpression` string | removed, names only |
| 4 | Index string constructor | removed. The result type decides what is requested |
| 5 | Multi-entity index classes | send no projection |
| 7 | Missing non-nullable attribute | throw only for value types and enums |
| 9 | Release | one release for all stages |
| 12 | Blob loading | follows the source property (eager unless `LazyLoad`) |
| 13 | Keys-only record accessors | `{ get; set; }`, which takes effect only when the record is rebuilt (not in this effort) |
| 14 | `ToListAsync` and `ToDiscriminatedListAsync` | keep both: strict and filtering |
| 16 | `ProjectionValidationException` | delete it |
| 18 | New diagnostics | `PROJ007` Error, `PROJ008` Warning |
| 6, 8, 10, 11, 15, 17, 19, 20, 21 | see the cuts above | cut |

## Open points for you

- Decision 13 has no effect in this effort, because the keys-only record is not rebuilt. If you want `{ get; set; }` on the record now, it is a one-word change in the generator.
- The aliasing work is in `QueryRequestBuilder` only, not in the Scan and Get builders, because nothing in the approved scope calls it there.
- The public `ProjectionValidationError` class in the FluentResults package stays, since decision 16 names only the exception.
