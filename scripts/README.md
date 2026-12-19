# Documentation Validation Scripts

This directory contains scripts for validating and maintaining the Oproto.FluentDynamoDb documentation.

## Scripts

### validate-links.sh

Validates all internal markdown links in the documentation.

**Usage:**
```bash
./scripts/validate-links.sh
```

**What it checks:**
- All markdown links in README.md and docs/ directory
- Resolves relative paths correctly
- Skips external links (http://, https://, mailto:)
- Reports broken links with file locations

**Exit codes:**
- 0: All links valid
- 1: Broken links found

---

### check-terminology.sh

Checks for consistent terminology usage across documentation.

**Usage:**
```bash
./scripts/check-terminology.sh
```

**What it checks:**
- Consistent capitalization (DynamoDB, AWS, NuGet, AOT, etc.)
- Proper spacing in compound terms
- Common terminology mistakes

**Output:**
- Warnings for inconsistent terms
- Glossary of preferred terms
- Always exits with code 0 (informational only)

---

### check-code-examples.sh

Reviews code examples for consistency and completeness.

**Usage:**
```bash
./scripts/check-code-examples.sh
```

**What it checks:**
- Code blocks have language identifiers
- C# examples follow best practices
- Entity classes use 'partial' keyword
- Manual patterns include notes about recommended approach

**Output:**
- Warnings for missing language identifiers
- Best practices checklist
- Always exits with code 0 (informational only)

---

### review-hierarchy.sh

Verifies the documentation structure and organization.

**Usage:**
```bash
./scripts/review-hierarchy.sh
```

**What it checks:**
- All expected directories exist
- All required files are present
- Navigation structure is complete
- Breadcrumb navigation exists
- Identifies orphaned or legacy files

**Output:**
- Directory structure validation
- File presence validation
- Navigation completeness
- Always exits with code 0 (informational only)

---

### generated-output-diff.sh

Proves that a source generator change does not change the generated code. It is not a documentation check and is not part of "Running All Validations".

```bash
scripts/generated-output-diff.sh /tmp/gen-base            # write the generated files of the sample set
scripts/generated-output-diff.sh --compare /tmp/gen-base /tmp/gen-after
```

Run it on the base commit and on the branch (a detached worktree of the base works), then compare. The sample set is the generator output of the IntegrationTests (including `TestEntities/GeneratorSamples`, which holds the entities that cover the enum, `DateOnly`/`TimeOnly`, complex and compound discriminator, default and lazy blob provider, constant key and stream conversion branches), ApiConsistencyTests, UnitTests and ConsumerCompilationTests projects and the examples. Add an entity there when a generator branch has no sample entry. The comparison ignores only the two lines that embed the generation time (`// Generated: ...` in every file and `Generated on: ...` in Fields classes) and fails on any other difference. Run it twice on the unchanged base first to show that two runs compare as identical. The repository is built in a temporary copy, so your checkout gets no `bin`, `obj` or generated files. A full run takes about 3 minutes and needs `rsync`.

## Running All Validations

To run all validation scripts at once:

```bash
for script in scripts/*.sh; do
    echo "Running $script..."
    $script
    echo ""
done
```

## Integration with CI/CD

These scripts can be integrated into your CI/CD pipeline:

```yaml
# Example GitHub Actions workflow
- name: Validate Documentation
  run: |
    chmod +x scripts/*.sh
    ./scripts/validate-links.sh
    ./scripts/review-hierarchy.sh
```

## Maintenance

- Run these scripts before committing documentation changes
- Run periodically to catch drift in terminology or structure
- Update scripts as documentation structure evolves

## Requirements

- Bash 3.2+ (macOS default)
- Standard Unix tools (grep, find, sed)
- No external dependencies required
