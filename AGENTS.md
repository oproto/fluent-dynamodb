# AGENTS.md

Guidance for AI coding agents working in Oproto.FluentDynamoDb. Human contributors: see [CONTRIBUTING.md](CONTRIBUTING.md).

## Authoritative rules

The rules live in `.kiro/steering/*.md`. Read the relevant file before changing the area it covers.

| File | Covers |
|------|--------|
| [documentation.md](.kiro/steering/documentation.md) | Documentation standards, changelogs, documentation validation, sync with `fluentdynamodb.md` |
| [entity-patterns.md](.kiro/steering/entity-patterns.md) | How to define entities, keys and indexes for the source generator |
| [fluentdynamodb.md](.kiro/steering/fluentdynamodb.md) | Compact API reference, validated against the library |
| [tech.md](.kiro/steering/tech.md) | Frameworks, dependencies, commands, async conventions |
| [structure.md](.kiro/steering/structure.md) | Solution layout and architectural patterns |
| [product.md](.kiro/steering/product.md) | What the library is and who it is for |

## Rules that matter most

1. Run `dotnet run --project tools/docs-validate -c Release -- all` when you change `docs/**`, `README.md`, `.kiro/steering/**`, or the public API or generator output that the docs show.
2. Never hand-edit or grow `tools/docs-validate/allowlist/*.json`. Regenerate them with the tool (see [tools/docs-validate/README.md](tools/docs-validate/README.md)), and do not add keys.
3. Do not work around a library bug in a documentation snippet. File a GitHub issue, leave the snippet on the allowlist and mention the issue number in the PR.
4. Update `CHANGELOG.md` for code changes. Add a concept-level entry to `docs/DOCUMENTATION_CHANGELOG.md` when a documented method, type or behavior is removed, renamed or corrected (see `documentation.md`).
5. Use `.ConfigureAwait(false)` on every `await` in library projects. This does not apply to test projects, example projects or the source generator (see `tech.md`).

## Build and test

```bash
dotnet restore
dotnet build
dotnet test
dotnet pack
```

Concurrent integration test runs need one DynamoDB Local each: set `DYNAMODB_LOCAL_PORT` (default 8000) to a different port per run, for example `DYNAMODB_LOCAL_PORT=8123 dotnet test Oproto.FluentDynamoDb.IntegrationTests`. Never stop an instance you did not start.

The source generator is cached in memory by the build server. After changing it, run `dotnet build-server shutdown` before building again.
