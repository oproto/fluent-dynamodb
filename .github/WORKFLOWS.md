# GitHub Workflows and Configuration

This directory contains the CI/CD workflows and configuration for the Oproto.FluentDynamoDb project.

## Workflows

### Automated Workflows

- **`build.yml`** - Build validation across multiple platforms (Linux, Windows, macOS)
- **`test.yml`** - Unit and integration tests with code coverage
- **`release.yml`** - Automated package building and GitHub release creation
- **`pr-validation.yml`** - Comprehensive PR validation including changelog checks
- **`failure-notification.yml`** - Automatic issue creation for workflow failures
- **`docs-validation.yml`** - Compiles the C# snippets in the documentation, checks for banned API patterns and checks internal links

### Manual Configuration Required

⚠️ **Branch Protection Rules** must be configured manually through GitHub's web interface.

See [BRANCH_PROTECTION_SETUP.md](./BRANCH_PROTECTION_SETUP.md) for detailed setup instructions.

Quick link: Navigate to **Settings → Branches** in your repository.

## Setup Checklist

- [x] Build workflow configured
- [x] Test workflow configured
- [x] Release workflow configured
- [x] PR validation workflow configured
- [x] Failure notification workflow configured
- [ ] **Branch protection rules configured** (requires manual setup)
- [ ] Dependabot configured (optional)
- [ ] Status badges added to README (optional)

## Documentation

- [BRANCH_PROTECTION_SETUP.md](./BRANCH_PROTECTION_SETUP.md) - Step-by-step guide for configuring branch protection
- [MANUAL_SETUP_REQUIRED.md](./MANUAL_SETUP_REQUIRED.md) - Overview of manual configuration steps

## Workflow Triggers

### Build Workflow
- Push to `main` or `develop`
- Pull requests to `main` or `develop`
- Manual dispatch

### Test Workflow
- Push to `main` or `develop`
- Pull requests to `main` or `develop`
- Called by PR validation workflow
- Manual dispatch

### Release Workflow
- Push of version tags matching `v*.*.*` (e.g., `v1.0.0`, `v1.2.3-beta.1`)

### PR Validation Workflow
- Pull request opened, synchronized, or reopened
- Targets `main` or `develop`

### Docs Validation Workflow
- Pull requests to `main`, `develop`, `release/**` or `hotfix/**` that change `docs/**`, `README.md`, `.kiro/steering/**`, `tools/docs-validate/**`, this workflow, `Directory.Build.props`, `Directory.Packages.props` or any library project folder (not the `*.UnitTests` projects)
- Manual dispatch
- Not called by the PR validation workflow

### Failure Notification Workflow
- Any workflow failure on `main` or `develop` branches

## Status Checks

The following status checks are configured in the workflows:

**Build:**
- `build (ubuntu-latest)`
- `build (windows-latest)`
- `build (macos-latest)`

**Unit Tests:**
- `unit-tests (ubuntu-latest)`
- `unit-tests (windows-latest)`
- `unit-tests (macos-latest)`

**Integration Tests:**
- `integration-tests (ubuntu-latest)`
- `integration-tests (windows-latest)`
- `integration-tests (macos-latest)`

**PR Validation:**
- `validate-pr`

These status check names must be added to branch protection rules for enforcement.

## Unit Tests

The `unit-tests` job in `test.yml` runs on `ubuntu-latest`, `windows-latest` and `macos-latest`. It builds the solution in Release and then runs `dotnet test --no-build` once per test project.

- **Selection:** every project of `Oproto.FluentDynamoDb.sln` whose file name ends in `Tests.csproj`, except `Oproto.FluentDynamoDb.IntegrationTests` (own job, needs DynamoDB Local), `examples/Examples.Tests` (22 of its tests need DynamoDB Local on `localhost:8000`, so it is not part of the unit-test job) and `Oproto.FluentDynamoDb.AotTests` (console app, not a test host). A new test project is picked up automatically. There is no `Category` filter.
- **Exception:** `Oproto.FluentDynamoDb.SourceGenerator.UnitTests` takes about 3.5 minutes. It runs in full on Linux. On Windows and macOS it keeps `--filter "Category=Unit"`.
- **Results:** one trx file per project (`<project name>.trx`) in the `unit-test-results-<os>` artifact. The step runs every project even if one fails, then fails at the end. `test-summary` adds up all trx files.
- **Coverage:** every project runs with `--collect:"XPlat Code Coverage" --settings coverlet.runsettings`. The settings write `json` and `cobertura` reports and use `SingleHit`, because the `lcov` and `opencover` reporters do not support deterministic reports and a run that lists them writes no report ([#273](https://github.com/oproto/fluent-dynamodb/issues/273)). The `unit-coverage-<os>` artifact holds one `coverage.cobertura.xml` per project. `Oproto.FluentDynamoDb.ConsumerCompilationTests` has no `coverlet.collector` package, so it logs a warning and writes no coverage.

## Docs Validation

`docs-validation.yml` runs `tools/docs-validate` on one `ubuntu-latest` job. See [tools/docs-validate/README.md](../tools/docs-validate/README.md).

- **Checks:** `snippets` (every `csharp` fence is compiled against the repository's current library and source generator, `json` fences are syntax-checked), `banned` (removed or incorrect API patterns in fences) and `links` (internal files and anchors, with lychee).
- **Ratchet:** failures that exist today are listed in `tools/docs-validate/allowlist/*.json`. Only a new failure fails the run. CI never writes those files; they are regenerated locally with `--update-allowlist`.
- **External links:** a separate step with `continue-on-error: true` reports broken URLs without failing the run.
- **Artifact:** `docs-validation-results` holds the JSON results of the run (`tools/docs-validate/out/`).
- **Status check:** the job is named `docs-validation`. Do not add it to the branch protection rules as a required check. The workflow is path-filtered, and GitHub leaves a required check pending forever on pull requests that do not touch those paths.

## Release Process

1. Update CHANGELOG.md with version changes
2. Commit changelog updates
3. Create and push version tag: `git tag v1.0.0 && git push origin v1.0.0`
4. Release workflow automatically:
   - Validates tag format
   - Builds NuGet packages
   - Creates GitHub Release
   - Attaches packages to release
5. Manually publish packages to NuGet.org (future: automate)

## Troubleshooting

### Workflows Not Running

- Check that workflows are enabled in repository settings
- Verify trigger conditions match your branch/tag names
- Check workflow run history for errors

### Status Checks Not Appearing

- Workflows must run at least once before status checks appear
- Create a test PR to trigger workflows
- Wait for completion, then check branch protection settings

### Test Failures

- Review workflow logs for detailed error messages
- Check DynamoDB Local logs for integration test failures
- Verify all dependencies are properly installed

## Support

For issues with workflows or CI/CD setup:

1. Check the troubleshooting sections in workflow documentation
2. Review GitHub Actions logs for detailed error messages
3. Create an issue in the repository with workflow run links
