#!/bin/sh
# Tests for .github/scripts/check-package-dependencies.sh.
#
# Usage: scripts/test-package-dependency-check.sh [--pack | <packages-dir>]
#
# Without an argument the synthetic cases run (a few seconds, needs a POSIX
# shell, zip and unzip) and the real-package case is skipped. With
# <packages-dir>, the real-package case runs against the .nupkg files in it
# (they must have been packed with a single version, found from the file
# names). With --pack the script builds and packs the four packages that the
# check reads, as release.yml does with -p:Version=1.2.0-local.1, into a
# folder outside the repository (takes a few minutes). Exit status 0 when
# every case passes.
set -u
root=$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd)
script="$root/.github/scripts/check-package-dependencies.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/package-dependency-test.XXXXXX") || exit 1
trap 'rm -rf "$work"' EXIT HUP INT TERM
passed=0
failed=0
pass() {
  passed=$((passed + 1))
  printf 'ok   %s\n' "$1"
}
fail() {
  failed=$((failed + 1))
  printf 'FAIL %s: %s\n' "$1" "$2"
}

# Writes a package <dir>/Oproto.FluentDynamoDb.<pkg>.<version>.nupkg whose
# nuspec has the dependency lines given in $4 (the text between the
# <dependencies> tags).
make_package() { # dir pkg version dependency-xml
  dir=$1 pkg=$2 version=$3 deps=$4
  mkdir -p "$dir" "$work/nuspec"
  nuspec="$work/nuspec/Oproto.FluentDynamoDb.$pkg.nuspec"
  cat > "$nuspec" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>Oproto.FluentDynamoDb.$pkg</id>
    <version>$version</version>
    <dependencies>
$deps
    </dependencies>
  </metadata>
</package>
EOF
  rm -f "$dir/Oproto.FluentDynamoDb.$pkg.$version.nupkg"
  (cd "$work/nuspec" && zip -q "$dir/Oproto.FluentDynamoDb.$pkg.$version.nupkg" "Oproto.FluentDynamoDb.$pkg.nuspec")
  rm -f "$nuspec"
}

group() { # target-framework dependency-lines...
  tfm=$1
  shift
  printf '      <group targetFramework="%s">\n' "$tfm"
  for line in "$@"; do
    printf '        %s\n' "$line"
  done
  printf '      </group>\n'
}

# run_case <name> <expected-exit> <packages-dir> <version> [<expected-output-text>]
run_case() {
  name=$1 expected=$2 dir=$3 version=$4 text=${5:-}
  out=$(sh "$script" "$dir" "$version" 2>&1)
  code=$?
  if [ "$code" -ne "$expected" ]; then
    fail "$name" "exit $code, expected $expected"
    printf '%s\n' "$out" | sed 's/^/     | /'
    return
  fi
  if [ -n "$text" ] && ! printf '%s\n' "$out" | grep -qF -- "$text"; then
    fail "$name" "output does not contain: $text"
    printf '%s\n' "$out" | sed 's/^/     | /'
    return
  fi
  pass "$name"
  printf '%s\n' "$out" | sed 's/^/     | /'
}

main='<dependency id="Oproto.FluentDynamoDb" version="1.2.0-beta.4" exclude="Build,Analyzers" />'
other='<dependency id="AWSSDK.S3" version="4.0.0" />'
geo='<dependency id="Oproto.FluentDynamoDb.Geospatial" version="9.9.9" include="All" />'

# (a) a real pack
real_dir=
case "${1:-}" in
  --pack)
    real_dir="$work/real/packages"
    real_version=1.2.0-local.1
    mkdir -p "$real_dir"
    echo "Packing the four dependent packages as $real_version into $real_dir ..."
    for project in BlobStorage.S3 Encryption.Kms FluentResults Logging.Extensions; do
      p="Oproto.FluentDynamoDb.$project"
      (cd "$root" \
        && dotnet build "$p/$p.csproj" --configuration Release /maxcpucount:1 -p:Version=$real_version >"$work/build-$project.log" 2>&1 \
        && dotnet pack "$p/$p.csproj" --configuration Release --output "$real_dir" -p:Version=$real_version >>"$work/build-$project.log" 2>&1) \
        || { fail "(a) pack $project" "see $work/build-$project.log"; tail -20 "$work/build-$project.log"; }
    done
    ;;
  "") ;;
  *) real_dir=$1 ;;
esac
if [ -n "$real_dir" ]; then
  real_version=
  for candidate in "$real_dir"/Oproto.FluentDynamoDb.FluentResults.*.nupkg; do
    [ -f "$candidate" ] || continue
    real_version=${candidate##*/Oproto.FluentDynamoDb.FluentResults.}
    real_version=${real_version%.nupkg}
  done
  if [ -z "$real_version" ]; then
    fail "(a) real pack" "no dependent package found in $real_dir"
  else
    echo "real packages: $(ls "$real_dir"/*.nupkg | wc -l | tr -d ' ') nupkg files, version $real_version"
    for package in "$real_dir"/Oproto.FluentDynamoDb.*."$real_version".nupkg; do
      count=$(unzip -p "$package" '*.nuspec' | grep -c ' id="Oproto.FluentDynamoDb" ')
      echo "     $(basename "$package"): $count dependency element(s) on Oproto.FluentDynamoDb"
    done
    run_case "(a) real local pack, version $real_version" 0 "$real_dir" "$real_version" "All package dependencies validated"
  fi
else
  echo "SKIP (a) real local pack: pass --pack or a packages directory"
fi

# (b) one dependency group
d="$work/b"
make_package "$d" BlobStorage.S3 1.2.0-beta.4 "$(group net8.0 "$main" "$other")"
run_case "(b) one group" 0 "$d" 1.2.0-beta.4 "Dependency version matches"

# (c) two groups, equal versions (the nuspec that failed the Release workflow)
d="$work/c"
make_package "$d" BlobStorage.S3 1.2.0-beta.4 "$(group net8.0 "$main" "$other")
$(group net10.0 "$main" "$other")"
make_package "$d" FluentResults 1.2.0-beta.4 "$(group net8.0 "$geo" "$main")
$(group net10.0 "$geo" "$main")"
run_case "(c) two groups, equal versions" 0 "$d" 1.2.0-beta.4 "Dependency version matches"

# (d) two groups, one differs: both orders, and three groups with the last one
d="$work/d1"
make_package "$d" Encryption.Kms 1.2.0-beta.4 "$(group net8.0 "$main")
$(group net10.0 '<dependency id="Oproto.FluentDynamoDb" version="1.2.0-beta.3" />')"
run_case "(d) two groups, net10.0 differs (must fail)" 1 "$d" 1.2.0-beta.4 "Expected 1.2.0-beta.4 but got 1.2.0-beta.3"
d="$work/d2"
make_package "$d" Encryption.Kms 1.2.0-beta.4 "$(group net8.0 '<dependency id="Oproto.FluentDynamoDb" version="1.1.0" />')
$(group net10.0 "$main")"
run_case "(d) two groups, net8.0 differs (must fail)" 1 "$d" 1.2.0-beta.4 "Expected 1.2.0-beta.4 but got 1.1.0"
d="$work/d3"
make_package "$d" Logging.Extensions 1.2.0-beta.4 "$(group net8.0 "$main")
$(group net9.0 "$main")
$(group net10.0 '<dependency id="Oproto.FluentDynamoDb" version="1.2.0-beta.5" />')"
run_case "(d) three groups, the last differs (must fail)" 1 "$d" 1.2.0-beta.4 "but got 1.2.0-beta.5"
# A mismatch in a later package fails even when an earlier one is fine
d="$work/d4"
make_package "$d" BlobStorage.S3 1.2.0-beta.4 "$(group net8.0 "$main")
$(group net10.0 "$main")"
make_package "$d" Logging.Extensions 1.2.0-beta.4 "$(group net8.0 "$main")
$(group net10.0 '<dependency id="Oproto.FluentDynamoDb" version="0.0.1" />')"
run_case "(d) mismatch in the second package (must fail)" 1 "$d" 1.2.0-beta.4 "but got 0.0.1"

# (e) a package without the dependency passes; a similar id is not the main package
d="$work/e1"
make_package "$d" Logging.Extensions 1.2.0-beta.4 "$(group net8.0 "$other")
$(group net10.0 "$other")"
run_case "(e) no dependency on the main package" 0 "$d" 1.2.0-beta.4 "not-found"
d="$work/e2"
make_package "$d" FluentResults 1.2.0-beta.4 "$(group net8.0 "$geo" "$other")
$(group net10.0 "$geo" "$other")"
run_case "(e) only Oproto.FluentDynamoDb.Geospatial (another id) is not read" 0 "$d" 1.2.0-beta.4 "not-found"
d="$work/e3"
mkdir -p "$d"
run_case "(e) no package of the list in the folder" 0 "$d" 1.2.0-beta.4 "All package dependencies validated"

# Other forms of the same element
d="$work/f1"
make_package "$d" BlobStorage.S3 1.2.0-beta.4 "$(group net8.0 '<dependency version="1.2.0-beta.4" id="Oproto.FluentDynamoDb" />')
$(group net10.0 '<dependency
          id="Oproto.FluentDynamoDb"
          version="1.2.0-beta.4" />')"
run_case "(f) attributes in another order and split over lines" 0 "$d" 1.2.0-beta.4 "Dependency version matches"
d="$work/f2"
make_package "$d" BlobStorage.S3 1.2.0-beta.4 "$(group net8.0 '<dependency id="Oproto.FluentDynamoDb" version="[1.2.0-beta.4]" />')
$(group net10.0 '<dependency id="Oproto.FluentDynamoDb" version="[1.2.0-beta.4, )" />')"
run_case "(f) exact and minimum range notation" 0 "$d" 1.2.0-beta.4 "Dependency version matches"
d="$work/f3"
make_package "$d" BlobStorage.S3 1.2.0-beta.4 "$(group net8.0 '<dependency id="Oproto.FluentDynamoDb" version="[1.0.0, 2.0.0)" />')"
run_case "(f) another range is a mismatch (must fail)" 1 "$d" 1.2.0-beta.4 "but got [1.0.0,2.0.0)"

# The old step logic, to show that the cases above exercise the failure
old_check() { # nuspec-dir-based copy of the removed grep/sed line
  d=$1
  (cd "$work/nuspec-old" 2>/dev/null || mkdir -p "$work/nuspec-old"; cd "$work/nuspec-old" && unzip -q -o "$d/Oproto.FluentDynamoDb.BlobStorage.S3.1.2.0-beta.4.nupkg" \
    && grep 'id="Oproto.FluentDynamoDb"' Oproto.FluentDynamoDb.BlobStorage.S3.nuspec | sed 's/.*version="\([^"]*\)".*/\1/')
}
old=$(old_check "$work/c")
if [ "$(printf '%s\n' "$old" | wc -l | tr -d ' ')" -eq 2 ] && [ "$old" != "1.2.0-beta.4" ]; then
  pass "(g) the old grep/sed line returns two lines for two groups (the cause of the Release failure)"
else
  fail "(g) old line" "expected two lines, got: $old"
fi

echo
echo "passed: $passed, failed: $failed"
[ "$failed" -eq 0 ]
