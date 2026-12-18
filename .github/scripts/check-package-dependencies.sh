#!/bin/sh
# Check that the packages which depend on Oproto.FluentDynamoDb depend on the
# version being released.
#
# Usage: check-package-dependencies.sh <packages-dir> <version>
#
# For each of BlobStorage.S3, Encryption.Kms, FluentResults and
# Logging.Extensions whose <packages-dir>/Oproto.FluentDynamoDb.<name>.<version>.nupkg
# exists, the script reads the nuspec inside it and collects the version of
# EVERY <dependency id="Oproto.FluentDynamoDb" ...> element. A package has one
# dependency group per target framework (net8.0 and net10.0), so there are
# normally two elements, and any other number is accepted. All of them must be
# equal to <version>; the first one that differs fails the script (exit 1).
# A nuspec without a dependency on Oproto.FluentDynamoDb is skipped. Other
# packages whose id starts with Oproto.FluentDynamoDb. (Geospatial, ...) are
# not matched: the id must be exactly Oproto.FluentDynamoDb.
#
# NuGet writes a plain version for a project reference. The exact range
# "[1.2.0]" and the minimum range "[1.2.0, )" are read as "1.2.0"; any other
# range is compared as written and so fails.
set -eu

if [ "$#" -ne 2 ]; then
  echo "Usage: $0 <packages-dir> <version>" >&2
  exit 2
fi
packages_dir=$1
VERSION=$2

work=$(mktemp -d "${TMPDIR:-/tmp}/check-package-dependencies.XXXXXX")
trap 'rm -rf "$work"' EXIT HUP INT TERM

# Prints the version of every dependency on Oproto.FluentDynamoDb in a nuspec,
# one per line. Newlines are turned into spaces first, so an element that
# spans lines is found too.
dependency_versions() {
  tr '\r\n' '  ' < "$1" \
    | grep -o '<dependency [^>]*>' \
    | grep ' id="Oproto\.FluentDynamoDb"' \
    | sed -n 's/.* version="\([^"]*\)".*/\1/p' \
    | sed -e 's/ //g' -e 's/^\[\([^],]*\)\]$/\1/' -e 's/^\[\([^],]*\),)$/\1/' \
    || true
}

echo "📦 Validating package dependencies for version: $VERSION"

# Check packages with dependencies on Oproto.FluentDynamoDb
for pkg in BlobStorage.S3 Encryption.Kms FluentResults Logging.Extensions; do
  package_file="$packages_dir/Oproto.FluentDynamoDb.${pkg}.${VERSION}.nupkg"
  if [ ! -f "$package_file" ]; then
    continue
  fi
  echo "Checking $pkg package..."

  nuspec_name="Oproto.FluentDynamoDb.${pkg}.nuspec"
  rm -rf "${work:?}/${pkg}"
  mkdir -p "$work/$pkg"
  unzip -q -o "$package_file" "$nuspec_name" -d "$work/$pkg" || true
  nuspec_file="$work/$pkg/$nuspec_name"
  if [ ! -f "$nuspec_file" ]; then
    echo "  ⚠  Warning: $nuspec_name not found in $(basename "$package_file")"
    continue
  fi

  versions=$(dependency_versions "$nuspec_file")
  if [ -z "$versions" ]; then
    echo "  No dependency on Oproto.FluentDynamoDb (not-found)"
    continue
  fi

  # One line per dependency element; no word splitting on the version text.
  printf '%s\n' "$versions" | while IFS= read -r dep_version; do
    echo "  Found dependency: Oproto.FluentDynamoDb version $dep_version"
  done
  printf '%s\n' "$versions" > "$work/$pkg/versions.txt"
  while IFS= read -r dep_version; do
    if [ "$dep_version" != "$VERSION" ]; then
      echo "  ❌ ERROR: Dependency version mismatch! Expected $VERSION but got $dep_version"
      exit 1
    fi
  done < "$work/$pkg/versions.txt"
  echo "  ✅ Dependency version matches: $VERSION"
done

echo "✅ All package dependencies validated"
