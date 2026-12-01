#!/usr/bin/env bash
# Proves that a change to the source generator does not change the code it generates.
#
# Usage:
#   scripts/generated-output-diff.sh <output-dir>             write the generated files of the sample set
#   scripts/generated-output-diff.sh --compare <dir-a> <dir-b>  compare two such trees
#
# Procedure for a refactor: run it once on the base commit (a detached worktree of the
# base is fine) into /tmp/gen-base, once on the branch into /tmp/gen-after, then compare.
# Run it twice on the unchanged base first to show that the comparison itself is stable.
#
# The repository is copied to a temporary directory and built there, so no bin/obj and no
# generated files appear in your checkout. The build forces EmitCompilerGeneratedFiles and a
# per-project output path, because some csproj files set their own path and referenced
# projects would otherwise write into the same directory.
#
# The comparison ignores exactly the two lines that embed the generation time, and fails
# on any other difference or any other timestamp-looking text:
#   // Generated: yyyy-MM-dd HH:mm:ss UTC                    (FileHeaderGenerator, every file)
#   /// <para>Generated on: yyyy-MM-dd HH:mm:ss UTC</para>   (FieldsGenerator, Fields classes)
set -euo pipefail

TS='[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}'
SED_HEADER="s#^// Generated: ${TS} UTC\$#// Generated: <TIMESTAMP>#"
SED_FIELDS="s#^( *///( <para>)? ?Generated on: )${TS} UTC(</para>)?\$#\\1<TIMESTAMP> UTC\\3#"

# Projects that make up the sample set (relative to the repository root): entities with encrypted,
# blob, JSON blob, geospatial, computed-key, related-entity, discriminated, multi-entity,
# formatted and dynamic-field properties, every projection and every typed index.
PROJECTS=(
  Oproto.FluentDynamoDb/Oproto.FluentDynamoDb.csproj
  Oproto.FluentDynamoDb.IntegrationTests/Oproto.FluentDynamoDb.IntegrationTests.csproj
  Oproto.FluentDynamoDb.ApiConsistencyTests/Oproto.FluentDynamoDb.ApiConsistencyTests.csproj
  Oproto.FluentDynamoDb.UnitTests/Oproto.FluentDynamoDb.UnitTests.csproj
  Oproto.FluentDynamoDb.ConsumerCompilationTests/Oproto.FluentDynamoDb.ConsumerCompilationTests.csproj
  examples/DynamicFieldsDemo/DynamicFieldsDemo.csproj
  examples/EncryptionDemo/EncryptionDemo.csproj
  examples/InvoiceManager/InvoiceManager.csproj
  examples/JsonBlobDemo/JsonBlobDemo.csproj
  examples/OperationSamples/OperationSamples.csproj
  examples/S3BlobDemo/S3BlobDemo.csproj
  examples/StoreLocator/StoreLocator.csproj
  examples/TodoList/TodoList.csproj
  examples/TransactionDemo/TransactionDemo.csproj
)
# GEN_DIFF_PROJECTS="a.csproj b.csproj" restricts the run (debugging only).
if [ -n "${GEN_DIFF_PROJECTS:-}" ]; then read -r -a PROJECTS <<< "$GEN_DIFF_PROJECTS"; fi

REPO="$(cd "$(dirname "$0")/.." && pwd)"

normalize() { # <srcdir> <dstdir>
  local src="$1" dst="$2" f
  mkdir -p "$dst"
  while IFS= read -r f; do
    mkdir -p "$dst/$(dirname "$f")"
    sed -E -e "$SED_HEADER" -e "$SED_FIELDS" "$src/$f" > "$dst/$f"
  done < <(cd "$src" && find . -type f | sed 's#^\./##' | LC_ALL=C sort)
}

compare() { # <dir-a> <dir-b>
  local a="$1" b="$2" tmp files status=0
  [ -d "$a" ] && [ -d "$b" ] || { echo "both arguments must be directories" >&2; return 2; }
  tmp="$(mktemp -d)"
  trap 'rm -rf "$tmp"' RETURN
  normalize "$a" "$tmp/a"
  normalize "$b" "$tmp/b"
  files="$(find "$a" -type f | wc -l | tr -d ' ')"
  [ "$files" -gt 0 ] || { echo "first tree is empty" >&2; return 1; }
  # Any timestamp-looking text left after normalization is an unknown timestamp source.
  if grep -rnE "${TS}" "$tmp/a" "$tmp/b" | grep -v '<TIMESTAMP>' | head -5 | grep . >&2; then
    echo "Unnormalized timestamp-like text remains (see above)" >&2
    status=1
  fi
  if diff -r -u "$tmp/a" "$tmp/b" > "$tmp/diff.txt"; then
    [ "$status" = 0 ] || return 1
    echo "IDENTICAL: no differences ($files files)"
  else
    echo "DIFFERENCES FOUND:" >&2
    head -200 "$tmp/diff.txt" >&2
    return 1
  fi
}

generate() { # <output-dir>
  local out="$1" work entry name raw src
  mkdir -p "$out"
  out="$(cd "$out" && pwd)"
  if [ -n "$(ls -A "$out")" ]; then echo "output directory $out is not empty" >&2; return 2; fi
  work="$(mktemp -d)"
  trap 'rm -rf "$work"' RETURN
  mkdir -p "$work/repo"
  rsync -a --exclude '.git' --exclude 'bin/' --exclude 'obj/' --exclude 'TestResults/' "$REPO/" "$work/repo/"
  cat > "$work/repo/Directory.Build.targets" <<'XML'
<Project>
  <PropertyGroup>
    <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
    <CompilerGeneratedFilesOutputPath>$(GenOutRoot)/$(MSBuildProjectName)</CompilerGeneratedFilesOutputPath>
  </PropertyGroup>
</Project>
XML
  # The build server caches the generator in memory: always start from a clean one.
  dotnet build-server shutdown > /dev/null 2>&1 || true
  cd "$work/repo"
  for entry in "${PROJECTS[@]}"; do
    name="$(basename "$entry" .csproj)"
    raw="$work/raw-$name"
    mkdir -p "$raw"
    echo "== build $name"
    dotnet build "$entry" -c Release --no-incremental -nodeReuse:false -v:q -nologo -m:1 \
      -p:GenOutRoot="$raw" -p:Version=0.0.0-dev -p:UseSharedCompilation=false -p:GeneratePackageOnBuild=false \
      > "$work/build-$name.log" 2>&1 || {
        grep -E " error " "$work/build-$name.log" | sort -u | head -40
        echo "BUILD FAILED: $name" >&2
        return 1
      }
    src="$raw/$name/Oproto.FluentDynamoDb.SourceGenerator"
    if [ -d "$src" ]; then
      mkdir -p "$out/$name"
      cp -R "$src/." "$out/$name/"
    fi
  done
  dotnet build-server shutdown > /dev/null 2>&1 || true
  echo "== done: $(find "$out" -type f | wc -l | tr -d ' ') files in $out"
}

case "${1:-}" in
  --compare) [ $# -eq 3 ] || { echo "usage: $0 --compare <dir-a> <dir-b>" >&2; exit 2; }; compare "$2" "$3" ;;
  ""|-h|--help) sed -n '2,19p' "$0" | sed 's/^# \{0,1\}//'; [ -n "${1:-}" ] || exit 2 ;;
  *) [ $# -eq 1 ] || { echo "usage: $0 <output-dir>" >&2; exit 2; }; generate "$1" ;;
esac
