# Documentation Standards

This steering file defines documentation standards for Oproto.FluentDynamoDb to ensure consistency, accuracy, and proper attribution across all documentation.

## API Style Priority

When documenting DynamoDB operations, always present examples in this priority order:

### 1. Lambda Expressions (PREFERRED)
Type-safe approach with full IntelliSense support. Always show this first.

```csharp
// PREFERRED: Lambda expression - type-safe with IntelliSense
var orders = await table.Orders.Query()
    .Where(x => x.CustomerId == customerId && x.OrderId.StartsWith("2024"))
    .WithFilter(x => x.Category == "books")
    .ToListAsync();
```

### 2. Format Strings (ALTERNATIVE)
Concise approach using placeholders. Show second as an alternative.

```csharp
// ALTERNATIVE: Format string - concise with placeholders
var orders = await table.Orders.Query()
    .Where("pk = {0} AND begins_with(sk, {1})", Order.Keys.Pk(customerId), "ORDER#2024")
    .WithFilter("category = {0}", "books")
    .ToListAsync();
```

### 3. Manual WithValue (EXPLICIT CONTROL)
Low-level approach for complex scenarios requiring explicit control. Show third.

```csharp
// EXPLICIT CONTROL: Manual - for complex scenarios
var orders = await table.Orders.Query()
    .Where("#pk = :pk AND begins_with(#sk, :skPrefix)")
    .WithAttribute("#pk", "pk")
    .WithAttribute("#sk", "sk")
    .WithValue(":pk", Order.Keys.Pk(customerId))
    .WithValue(":skPrefix", "ORDER#2024")
    .ToListAsync();
```

## Method Verification Rules

When documenting or verifying API methods exist, check ALL of these sources:

1. **Generated Code**: Check `obj/Debug/net8.0/generated/` for source-generated methods
2. **Base Classes**: Check `DynamoDbTableBase`, `DynamoDbIndex`, and other base classes
3. **Extension Methods**: Check `Requests/Extensions/` for extension method definitions
4. **Entity Accessors**: Check generated entity-specific accessor properties
5. **Request Builders**: Check builder classes in `Requests/` folder

### Verification Process
- Never assume a method doesn't exist based on checking only one source
- Generated code creates type-specific versions of generic extension methods
- Direct async methods (e.g., `GetAsync`, `QueryAsync`) are generated shortcuts
- Builder methods may be inherited from base classes or interfaces


## Organization Attribution Requirements

All main documentation files (README.md, docs/README.md) must include proper attribution.

### Required Attribution Elements

1. **Organization**: Oproto Inc
2. **Company Website**: https://oproto.com
3. **Developer Portal**: https://oproto.io
4. **Documentation Site**: https://fluentdynamodb.dev
5. **Maintainer**: Dan Guisinger (https://danguisinger.com)

### Standard Attribution Block

Use this format in README and documentation landing pages:

```markdown
## About

**Oproto.FluentDynamoDb** is developed and maintained by [Oproto Inc](https://oproto.com), 
a company building modern SaaS solutions for small business finance and accounting.

### Links
- 🏢 **Company**: [oproto.com](https://oproto.com)
- 👨‍💻 **Developer Portal**: [oproto.io](https://oproto.io)
- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev)

### Maintainer
- **Dan Guisinger** - [danguisinger.com](https://danguisinger.com)
```

### Attribution Placement
- Root `README.md`: Include full attribution block
- `docs/README.md`: Include consistent attribution mirroring root README
- Package metadata: Include organization in NuGet package properties


## Code Example Standards

### General Guidelines
- Always show lambda expression approach first (preferred)
- Include necessary `using` statements when relevant
- Use realistic, meaningful variable names
- Provide complete, compilable examples
- Add comments explaining the approach being demonstrated

### Example Structure
```csharp
// Brief comment explaining what this example demonstrates
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Setup code if needed: create the generated table class once and reuse it
// var table = new OrdersTable(dynamoDbClient);

// The actual operation being demonstrated
var result = await table.Orders.Query()
    .Where(x => x.CustomerId == "value")
    .ToListAsync();
```

### Code Block Formatting
- Use `csharp` language identifier for C# code blocks
- Use `bash` for command-line examples
- Use `json` for configuration examples
- Indent consistently (4 spaces)

## Documentation Update Guidelines

### When to Update Documentation

Documentation MUST be updated when:
1. **New Public APIs**: Any new public method, class, or interface
2. **Signature Changes**: Method parameter changes, return type changes
3. **Deprecations**: Mark deprecated APIs with migration guidance
4. **New Attributes**: Any new attribute that affects entity behavior
5. **Builder Modifications**: Changes to fluent builder patterns
6. **Breaking Changes**: Any change that affects existing user code

### Changelog Requirements

The `CHANGELOG.md` file MUST be updated as part of every pull request that includes:
- New features or functionality
- Bug fixes
- Breaking changes
- Deprecations
- Performance improvements
- Documentation improvements (significant ones)

**Changelog Format**: Follow [Keep a Changelog](https://keepachangelog.com/) conventions with sections for Added, Changed, Deprecated, Removed, Fixed, and Security.

**PR Requirement**: Pull requests will not be merged without an appropriate changelog entry.

### Documentation Changelog Requirements

In addition to the repository `CHANGELOG.md`, a separate **Documentation Changelog** is maintained at `docs/DOCUMENTATION_CHANGELOG.md`. This file is distinct from the repository changelog and serves a specific purpose:

**Purpose**: The documentation changelog records concept-level changes, enabling teams maintaining derived documentation (e.g., website at fluentdynamodb.dev) to synchronize their content. Derived documentation uses its own sample entities and page layout, so entries describe what changed, not the exact wording or code of each example in this repository.

**When to Update**: Add an entry when a documentation change is one of these:
- A method, attribute, type or pattern was removed or renamed: give the old and new form once and list the affected pages
- A documented behavior was wrong and is now corrected: state the correct behavior. This includes an XML documentation comment in source code that was changed to correct a behavior or contract
- Functionality is newly documented: describe it and point to the page that covers it

**When NOT to Update**: Do not add an entry for:
- Sample entity renames or other changes to example data
- Making examples self-contained (declaring entities, adding usings, renaming locals)
- Adding `skip` fences, harness fixtures or allowlist changes
- Link or anchor fixes
- Prose polish, including wording-only changes to XML documentation comments
- Per-snippet changes that do not change a concept

**Entry Format**: Group entries per concept, not per file or per snippet. Each entry MUST include:
1. **Date**: The date of the change (YYYY-MM-DD format) as the `## [date]` heading
2. **Concept**: A heading naming the concept (for example "Removed or Renamed: ..." or "Corrected Behavior: ...")
3. **Affected pages**: The pages where the concept appears
4. **Change**: One bullet per change. Show a compact old and new pattern only where a method or pattern changed

**Example Entry**:
````markdown skip
## [2024-12-01]

### Removed or Renamed: `ExecuteAsync()` on Get builders

**Affected pages:** `docs/core-features/BasicOperations.md`, `docs/QUICK_REFERENCE.md`

- `Get(...).ExecuteAsync()` is now `Get(...).GetItemAsync()`, which returns the entity or `null`. `ExecuteAsync()` does not exist on `GetItemRequestBuilder`.
````

**Important Distinction**: 
- `CHANGELOG.md` (repository root): Tracks code changes, features, bug fixes
- `docs/DOCUMENTATION_CHANGELOG.md`: Tracks concept-level documentation changes for derived documentation

### Documentation Review Checkpoints
- Before each release, review documentation accuracy
- After significant feature additions
- When user feedback indicates confusion
- Quarterly documentation audits

## Documentation Validation

`tools/docs-validate` compiles the C# snippets in `docs/**`, `README.md` and `.kiro/steering/*.md` against the real library and source generator, checks the documentation for banned (removed) API patterns, and checks internal links. See [tools/docs-validate/README.md](../../tools/docs-validate/README.md) for the full reference.

```bash
dotnet run --project tools/docs-validate -c Release -- all
```

The run takes about 40 seconds. It MUST pass before a change is merged when the change touches:

- `docs/**`, `README.md` or `.kiro/steering/**`
- the public API, or generator output, that the documentation shows

### Fence Flags

A `csharp` fence compiles against the standard harness by default. Two flags change that:

````markdown skip
```csharp skip
// Not compiled
```
```csharp fixture=computed-keys
// Compiled against tools/docs-validate/Fixtures/computed-keys
```
````

- `skip` is legitimate for deliberately wrong (❌) examples, abridged generated listings and pseudo-code.
- `skip` is not a way to hide a snippet that is meant to be valid. Fix that snippet.
- `fixture=<name>` selects a shared harness from `tools/docs-validate/Fixtures`.

### Allowlists

Known failures are recorded in `tools/docs-validate/allowlist/*.json`, and only new failures fail the run.

- Never edit the allowlist files by hand. Regenerate them with `--update-allowlist`, as described in the tool README.
- Allowlists never grow. A pull request MUST NOT add allowlist keys.
- If a snippet fails because of a library bug, do not rewrite it to work around the bug. File a GitHub issue, leave the snippet on the allowlist, and mention the issue number in the pull request.

### Writing Examples

- Follow the API Style Priority above: lambda expression first, then format string, then manual.
- Do not add a sentence saying that a setting or API does not exist, except in troubleshooting entries and migration pages.
- A snippet that shows at least one `using` line is a complete sample and shows every `using` it needs. `docs-validate` compiles it a second time with only its own usings and reports the missing lines (cause `missing-using`). Fragments and entity-only snippets without `using` lines are not held to this.
- Do not invent helper classes only to wrap a trivial call.
- The concept-level changelog policy in "Documentation Changelog Requirements" applies to these changes.
- New public API or changed behavior also needs the documentation, `fluentdynamodb.md` and `ApiConsistencyTests` updates described in "Steering Document Synchronization" below.

## Agent Hook Decision

### Decision: Manual Documentation Updates (No Automatic Hooks)

**Rationale**: After evaluation, automatic agent hooks for documentation updates are NOT implemented for the following reasons:

1. **Change Frequency**: Public API changes are infrequent enough that manual review is practical
2. **Quality Control**: Documentation requires human judgment for clarity and completeness
3. **Context Sensitivity**: Determining what documentation needs updating requires understanding the change's impact
4. **False Positives**: Automatic triggers would fire on internal changes that don't affect documentation

### Manual Review Process
Instead of automatic hooks, follow this manual process:
1. When making API changes, add documentation updates to the same PR
2. Use PR checklists to verify documentation is updated
3. Conduct periodic documentation audits (quarterly recommended)
4. Address user-reported documentation issues promptly

### Future Consideration
If the project grows significantly or API changes become more frequent, reconsider implementing:
- Hook on changes to `Attributes/` folder for new attribute documentation
- Hook on changes to `Requests/` folder for builder documentation
- Hook on changes to public interfaces for API reference updates


## Steering Document Synchronization (fluentdynamodb.md)

The `.kiro/steering/fluentdynamodb.md` file is a compact API reference designed for AI assistants in consuming projects. It must stay synchronized with the actual API surface.

### When to Update fluentdynamodb.md

The steering document MUST be updated when:

1. **New CRUD Operations**: Adding new operation types (Get, Put, Update, Delete, Query, Scan)
2. **New Expression Styles**: Adding or modifying Lambda, Format String, or Manual expression patterns
3. **Builder Method Changes**: Adding, renaming, or removing builder methods
4. **Terminal Method Changes**: Changes to terminal methods (GetItemAsync, PutAsync, UpdateAsync, DeleteAsync, ToListAsync, ExecuteAsync)
5. **Convenience Method Changes**: Adding or modifying direct async methods (GetAsync, PutAsync, DeleteAsync)
6. **Index Operation Changes**: Modifications to GSI/LSI query patterns via DynamoDbIndex
7. **Batch Operation Changes**: Changes to DynamoDbBatch.Get, DynamoDbBatch.Write, or DynamoDbBatch.PartiQL patterns
8. **Transaction Changes**: Modifications to DynamoDbTransactions.Get or DynamoDbTransactions.Write patterns
9. **PartiQL Changes**: Updates to ExecutePartiQL methods or batch PartiQL operations
10. **Raw SDK Access Changes**: Modifications to methods accepting pre-built SDK request objects
11. **New Attributes**: Adding attributes that affect entity definition or operation behavior

### API Change Checklist

When making API changes, use this checklist to ensure fluentdynamodb.md stays current:

- [ ] **Operation Added/Modified**: Is this a new or changed CRUD operation?
  - Update the corresponding section (Get, Put, Update, Delete, Query, Scan)
  - Show all three expression styles if applicable
  - Include both builder pattern and convenience method examples

- [ ] **Builder Method Changed**: Did you add/modify a builder method?
  - Update the relevant operation section with the new method
  - Ensure method chaining examples are accurate

- [ ] **Terminal Method Changed**: Did you change how operations are executed?
  - Update the Terminal Methods Reference table
  - Update all affected code examples

- [ ] **Index Operations Changed**: Did you modify GSI/LSI query patterns?
  - Update the Index Operations section
  - Verify DynamoDbIndex usage examples

- [ ] **Batch/Transaction Changed**: Did you modify batch or transaction APIs?
  - Update Batch Operations or Transactions section
  - Verify result access patterns are documented

- [ ] **New Attribute Added**: Did you add a new entity attribute?
  - Update Entity Definition section if it affects entity structure
  - Add usage example if the attribute changes operation behavior

- [ ] **Line Count Check**: Is the document still under 500 lines?
  - Run `wc -l .kiro/steering/fluentdynamodb.md`
  - If over 500 lines, consolidate or remove less critical examples

### Validation with ApiConsistencyTests

Every pattern documented in fluentdynamodb.md should have a corresponding compile-time test in the `Oproto.FluentDynamoDb.ApiConsistencyTests` project:

| Steering Doc Section | Test File Location |
|---------------------|-------------------|
| Get Operations | `SingleEntityTables/GetApiSurface.cs` |
| Put Operations | `SingleEntityTables/PutApiSurface.cs` |
| Update Operations | `SingleEntityTables/UpdateApiSurface.cs` |
| Delete Operations | `SingleEntityTables/DeleteApiSurface.cs` |
| Query Operations | `SingleEntityTables/QueryApiSurface.cs` |
| Scan Operations | `SingleEntityTables/ScanApiSurface.cs` |
| Index Operations | `Indexes/IndexQueryApiSurface.cs` |
| Batch Operations | `Batch/BatchGetApiSurface.cs`, `BatchWriteApiSurface.cs`, `BatchPartiQLApiSurface.cs` |
| Transactions | `Transactions/TransactionGetApiSurface.cs`, `TransactionWriteApiSurface.cs` |
| PartiQL | `SingleEntityTables/PartiQLApiSurface.cs` |
| Raw SDK Access | `SingleEntityTables/RawSdkApiSurface.cs` |

**Validation Process**:
1. After updating fluentdynamodb.md, ensure corresponding tests exist in ApiConsistencyTests
2. Build the ApiConsistencyTests project to verify all documented patterns compile
3. If a pattern doesn't compile, either fix the documentation or implement the missing API

### Synchronization Workflow

1. **Before API Changes**: Review fluentdynamodb.md to understand current documented patterns
2. **During Development**: Note which sections will need updates
3. **After Implementation**: Update fluentdynamodb.md with new/changed patterns
4. **Validation**: Build ApiConsistencyTests to verify documentation accuracy
5. **PR Review**: Include fluentdynamodb.md changes in the same PR as API changes
