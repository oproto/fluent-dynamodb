#!/usr/bin/env bash
# Checks that docs/reference/Changelog-1.2-Detail.md still holds every line of the
# `## [Unreleased]` section of CHANGELOG.md at a base commit, in order, byte for byte.
# The base commit is a fixed old revision, where the 1.2 log was still headed `## [Unreleased]`; since
# the 1.2.0 release the curated notes of CHANGELOG.md are under `## [1.2.0]`, and this script does not read them.
#
# Usage: tools/check-changelog-detail.sh [base-commit]      (default 7a9b4a3a)
#
# Allowed differences, each listed in a versioned, tab-separated file:
#   tools/changelog-detail-corrections.tsv   old line -> new text
#       columns: old line (absolute line number in CHANGELOG.md at the base commit, or
#                sha256:<hex> of that line's text), new text, reason, PR/issue, category
#       category is one of: factual, link-rebase, fence-skip, factual+link-rebase.
#       factual: a statement the 1.2 work made untrue. link-rebase: a link rewritten
#       because the page moved from the repository root to docs/reference/. fence-skip:
#       a fence flag (`skip`) added to an opening code fence so docs-validate can pass.
#       The page body is identical to the old section except for the rows of this file.
#   tools/changelog-detail-additions.tsv     lines added later
#       columns: after (absolute old line number after which the line goes; 0 = before the
#                first old line), text, reason, PR/issue
# Lines that start with # and empty lines in these files are ignored.
#
# Exit 0 when every old line is present, in order, with nothing unexplained in between.
# Exit 1 with the first differing lines otherwise. Works with bash 3.2 (macOS) and Linux.
set -u
export LC_ALL=C

BASE="${1:-7a9b4a3a}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PAGE="$ROOT/docs/reference/Changelog-1.2-Detail.md"
CORR="$ROOT/tools/changelog-detail-corrections.tsv"
ADDS="$ROOT/tools/changelog-detail-additions.tsv"

if command -v sha256sum >/dev/null 2>&1; then
  sha() { sha256sum | cut -d' ' -f1; }
else
  sha() { shasum -a 256 | cut -d' ' -f1; }
fi

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

fail() { echo "FAIL: $*" >&2; exit 1; }

[ -f "$PAGE" ] || fail "missing $PAGE"
[ -f "$CORR" ] || { : > "$TMP/corr"; CORR="$TMP/corr"; }
[ -f "$ADDS" ] || { : > "$TMP/adds"; ADDS="$TMP/adds"; }

git -C "$ROOT" show "$BASE:CHANGELOG.md" > "$TMP/old_full" 2>/dev/null \
  || fail "cannot read CHANGELOG.md at $BASE"

# Old section: the lines after the '## [Unreleased]' heading up to the next '## [' heading.
# Each line is kept as it is; the absolute line number is kept in a side file.
awk -v out="$TMP/old" -v meta="$TMP/old_meta" '
  /^## \[Unreleased\]/ && !seen { seen = 1; inside = 1; start = NR; next }
  inside && /^## \[/ { inside = 0; stop = NR - 1; next }
  inside { print $0 > out; n++ }
  END {
    if (!seen) { print "no [Unreleased] section" > "/dev/stderr"; exit 2 }
    if (inside) stop = NR
    printf "%d %d %d\n", start, stop, n > meta
  }' "$TMP/old_full" || fail "no ## [Unreleased] section in CHANGELOG.md at $BASE"
read -r OLD_START OLD_STOP OLD_COUNT < "$TMP/old_meta"
FIRST_OLD=$((OLD_START + 1))

# New body: the lines between the two marker lines of the detail page.
BEGIN_N="$(grep -c '^<!-- changelog-detail:begin -->$' "$PAGE")"
END_N="$(grep -c '^<!-- changelog-detail:end -->$' "$PAGE")"
[ "$BEGIN_N" = 1 ] && [ "$END_N" = 1 ] || fail "the page must have exactly one begin and one end marker (found $BEGIN_N and $END_N)"
awk '/^<!-- changelog-detail:end -->$/ { inside = 0 }
     inside { print $0 }
     /^<!-- changelog-detail:begin -->$/ { inside = 1 }' "$PAGE" > "$TMP/new"
BEGIN_L="$(grep -n '^<!-- changelog-detail:begin -->$' "$PAGE" | cut -d: -f1)"
END_L="$(grep -n '^<!-- changelog-detail:end -->$' "$PAGE" | cut -d: -f1)"
[ "$BEGIN_L" -lt "$END_L" ] || fail "the end marker is before the begin marker"

# Hashes of old lines, only when a correction names its line by hash.
: > "$TMP/hashes"
if grep -q '^sha256:' "$CORR"; then
  n=$FIRST_OLD
  while IFS= read -r l || [ -n "$l" ]; do
    printf '%s\t%s\n' "$(printf '%s' "$l" | sha)" "$n" >> "$TMP/hashes"
    n=$((n + 1))
  done < "$TMP/old"
fi

# Compare, in order, with a single pass.
awk -F'\t' -v first="$FIRST_OLD" -v nold="$OLD_COUNT" -v BEGIN_OFFSET="$BEGIN_L" '
  function show(s) { return (length(s) > 200) ? substr(s, 1, 200) "..." : s }
  FILENAME == ARGV[1] { hl[$1] = hl[$1] " " $2; hc[$1]++; next }
  FILENAME == ARGV[2] { old[FNR] = $0; next }
  FILENAME == ARGV[3] { nw[FNR] = $0; nnew = FNR; next }
  FILENAME == ARGV[4] {
    if ($0 == "" || substr($0, 1, 1) == "#") next
    if (NF != 5) { bad = bad "corrections line " FNR ": expected 5 tab-separated columns, found " NF "\n"; next }
    if ($5 != "factual" && $5 != "link-rebase" && $5 != "fence-skip" && $5 != "factual+link-rebase") { bad = bad "corrections line " FNR ": category must be factual, link-rebase, fence-skip or factual+link-rebase, found " $5 "\n"; next }
    key = $1
    if (key ~ /^sha256:/) {
      h = substr(key, 8)
      if (hc[h] != 1) { bad = bad "corrections line " FNR ": hash matches " (hc[h] + 0) " old lines, need exactly 1\n"; next }
      key = hl[h]; sub(/^ /, "", key)
    }
    if (key !~ /^[0-9]+$/ || key + 0 < first || key + 0 >= first + nold) { bad = bad "corrections line " FNR ": old line " key " is not in the old section\n"; next }
    k = key - first + 1
    if (k in corr) { bad = bad "corrections line " FNR ": old line " key " is listed twice\n"; next }
    corr[k] = $2; corr_cat[k] = $5; corr_row[k] = FNR; ncorr_listed++
    next
  }
  FILENAME == ARGV[5] {
    if ($0 == "" || substr($0, 1, 1) == "#") next
    if (NF != 4) { bad = bad "additions line " FNR ": expected 4 tab-separated columns, found " NF "\n"; next }
    if ($1 !~ /^[0-9]+$/ || ($1 + 0 != 0 && ($1 + 0 < first || $1 + 0 >= first + nold))) { bad = bad "additions line " FNR ": after-line " $1 " is not 0 or in the old section\n"; next }
    a = ($1 + 0 == 0) ? 0 : $1 - first + 1
    nadd[a]++; addtext[a, nadd[a]] = $2; addused[a, nadd[a]] = 0; nadd_listed++
    next
  }
  END {
    if (bad != "") { printf "%s", bad > "/dev/stderr"; exit 1 }
    o = 1; n = 1; identical = 0; corrected = 0; added = 0; last = 0
    while (n <= nnew) {
      want_ok = 0
      if (o <= nold) {
        want = (o in corr) ? corr[o] : old[o]
        if (nw[n] == want) {
          if (o in corr) { corrected++; corr_used[o] = 1; ncat[corr_cat[o]]++ } else identical++
          o++; n++; last = o - 1; continue
        }
      }
      # an allowed addition at this position (after old line `last`)
      hit = 0
      for (j = 1; j <= nadd[last]; j++) {
        if (!addused[last, j] && nw[n] == addtext[last, j]) { addused[last, j] = 1; added++; hit = 1; break }
      }
      if (hit) { n++; continue }
      printf "FAIL: first difference at page body line %d (page line %d), expected old line %d\n", n, n + BEGIN_OFFSET, first + o - 1 > "/dev/stderr"
      if (o <= nold) printf "  expected: %s\n", show(want) > "/dev/stderr"
      else printf "  expected: (end of section; nothing more is allowed)\n" > "/dev/stderr"
      printf "  found:    %s\n", show(nw[n]) > "/dev/stderr"
      for (c = 1; c <= 2 && n + c <= nnew; c++) printf "  next %d:   %s\n", c, show(nw[n + c]) > "/dev/stderr"
      printf "old lines %d, identical %d, corrected %d, missing %d (stopped at the first difference)\n", nold, identical, corrected, nold - (o - 1) > "/dev/stderr"
      exit 1
    }
    missing = nold - (o - 1)
    if (missing > 0) {
      printf "FAIL: %d old lines are missing at the end of the page body; first missing is old line %d:\n  %s\n", missing, first + o - 1, show(old[o]) > "/dev/stderr"
      printf "old lines %d, identical %d, corrected %d, missing %d\n", nold, identical, corrected, missing > "/dev/stderr"
      exit 1
    }
    for (k in corr) if (!(k in corr_used)) { printf "FAIL: correction for old line %d is listed but not applied\n", first + k - 1 > "/dev/stderr"; unused = 1 }
    if (added != nadd_listed + 0) { printf "FAIL: %d of %d listed additions are not on the page\n", nadd_listed - added, nadd_listed > "/dev/stderr"; unused = 1 }
    if (unused) exit 1
    printf "old lines %d, identical %d, corrected %d, missing 0\n", nold, identical, corrected
    printf "page body lines %d = identical %d + corrected %d + added %d\n", nnew, identical, corrected, added
    printf "corrected by category: factual %d, factual+link-rebase %d, link-rebase %d, fence-skip %d\n", ncat["factual"] + 0, ncat["factual+link-rebase"] + 0, ncat["link-rebase"] + 0, ncat["fence-skip"] + 0
  }
' "$TMP/hashes" "$TMP/old" "$TMP/new" "$CORR" "$ADDS" || exit 1
