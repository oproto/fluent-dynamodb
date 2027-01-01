#!/usr/bin/env bash
# Checks the curated release notes section of CHANGELOG.md. The section is named by the second argument or SECTION
# (default 1.2.1, "## [1.2.1] - 2027-01-01"; "Unreleased" also works for a draft of the notes). The 1.2.0 notes have
# their own checks (the per-PR log of the 1.2 work is the reference): pass 1.2.0 to run them. Any other section, for
# example 1.2.1, is checked by the general checks and by a comparison with the entries it was curated from (see 2b).
#
# It fails unless:
#   1. the section has between MIN_LINES and MAX_LINES lines and fewer than MAX_BYTES bytes
#      (the GitHub release body limit is 125,000 characters; bytes are an upper bound of characters),
#   2. 1.2.0 only: every BREAKING and SECURITY label of the old per-pull-request log appears in the section, verbatim
#      (the label is the bold heading of the old entry, up to the issue numbers; the old log is read with
#      `git show $OLD_REV:CHANGELOG.md`),
#   2b. any other section with an OLD_REV (1.2.1: fb5eb462, the "## [Unreleased]" entries before they were curated):
#      every issue or pull request number of the old "## [Unreleased]" section appears in the section, so no entry is dropped,
#   3. every issue or pull request reference (#123) is a plausible number and no issue is linked by URL,
#   4. the section has the expected headings, each `###` heading once, no curation marker is left, and every relative
#      `docs/` link and every internal `#anchor` link of the section resolves. 1.2.0 needs Security, Before you upgrade,
#      Added, Changed, Removed, Fixed and Known limitations. Any other section needs at least one of the Keep a Changelog
#      headings (Added, Changed, Deprecated, Removed, Fixed, Security) and keeps them in that order,
#   5. the usual section links of the file are still there (an empty "## [Unreleased]" section for later work above it,
#      the [Unreleased] and [1.2.0] link references, the 1.1.1 section, the Keep a Changelog and Semantic Versioning links),
#      and a section other than Unreleased has a dated heading ("## [1.2.1] - 2027-01-01") and its own
#      "[1.2.1]: https://github.com/oproto/fluent-dynamodb/compare/v1.2.0...v1.2.1" link reference.
#
# Usage: tools/check-changelog-notes.sh [path/to/CHANGELOG.md] [section]      (section default: 1.2.1; use 1.2.0 for the 1.2.0 notes)
# Environment: OLD_REV (default 7a9b4a3a for 1.2.0, fb5eb462 for 1.2.1), MIN_LINES (300 for 1.2.0, 10 otherwise),
# MAX_LINES (600), MAX_BYTES (100000), MAX_REF (999).
# Needs bash, git, awk, sed, grep and wc; works with the BSD tools of macOS and the GNU tools of Linux.
set -u

ROOT="$(git rev-parse --show-toplevel 2>/dev/null || pwd)"
FILE="${1:-$ROOT/CHANGELOG.md}"
SECTION="${2:-${SECTION:-1.2.1}}"
case "$SECTION" in
  1.2.0) DEFAULT_OLD_REV=7a9b4a3a; DEFAULT_MIN_LINES=300 ;;
  1.2.1) DEFAULT_OLD_REV=fb5eb462; DEFAULT_MIN_LINES=10 ;;
  *) DEFAULT_OLD_REV=; DEFAULT_MIN_LINES=10 ;;
esac
OLD_REV="${OLD_REV:-$DEFAULT_OLD_REV}"
MIN_LINES="${MIN_LINES:-$DEFAULT_MIN_LINES}"
MAX_LINES="${MAX_LINES:-600}"
MAX_BYTES="${MAX_BYTES:-100000}"
MAX_REF="${MAX_REF:-999}"

fail=0
err() { echo "FAIL: $*"; fail=1; }
ok() { echo "ok:   $*"; }

[ -f "$FILE" ] || { echo "FAIL: $FILE not found"; exit 2; }

TMP="$(mktemp -d "${TMPDIR:-/tmp}/check-changelog-notes.XXXXXX")"
trap 'rm -rf "$TMP"' EXIT

# --- the release notes section: from its heading up to the next "## [" heading -------------------------------
awk -v h="## [$SECTION]" 'index($0, h) == 1 { f = 1; print; next } /^## \[/ { f = 0 } f { print }' "$FILE" > "$TMP/new.md"
if [ ! -s "$TMP/new.md" ]; then
  echo "FAIL: no '## [$SECTION]' section in $FILE"
  exit 1
fi

# 1. size ------------------------------------------------------------------------------------------------
lines=$(wc -l < "$TMP/new.md" | tr -d ' ')
bytes=$(wc -c < "$TMP/new.md" | tr -d ' ')
if [ "$lines" -lt "$MIN_LINES" ] || [ "$lines" -gt "$MAX_LINES" ]; then
  err "the [$SECTION] section has $lines lines (allowed: $MIN_LINES to $MAX_LINES)"
else
  ok "the [$SECTION] section has $lines lines (allowed: $MIN_LINES to $MAX_LINES)"
fi
if [ "$bytes" -ge "$MAX_BYTES" ]; then
  err "the [$SECTION] section has $bytes bytes (limit: under $MAX_BYTES)"
else
  ok "the [$SECTION] section has $bytes bytes (limit: under $MAX_BYTES)"
fi

# 2. BREAKING and SECURITY labels of the old log (1.2.0), or the numbers of the old [Unreleased] entries (other sections)
if [ "$SECTION" = "1.2.0" ]; then
  if ! git -C "$ROOT" cat-file -e "$OLD_REV:CHANGELOG.md" 2>/dev/null; then
    err "cannot read CHANGELOG.md at $OLD_REV (is the history fetched? set OLD_REV)"
  else
    # The old log is read at OLD_REV, where its section was still headed "## [Unreleased]".
    git -C "$ROOT" show "$OLD_REV:CHANGELOG.md" \
      | awk '/^## \[Unreleased\]/ { f = 1; next } /^## \[/ { f = 0 } f { print }' \
      | grep -E '^- \*\*(BREAKING|SECURITY)' > "$TMP/old-entries.txt"
    # The label is the bold heading ("- **BREAKING (build): Title** ([#1](url))"). Three entries have a bare
    # "- **BREAKING:** Title ([#1](url))": their label is "BREAKING: Title".
    awk '
      {
        line = $0
        if (match(line, /^- \*\*(BREAKING|SECURITY)[^*]*:\*\* /)) {
          head = substr(line, 5, RLENGTH - 4 - 3)          # "BREAKING:" without the closing **
          rest = substr(line, RLENGTH + 1)
          e = index(rest, " ([#")
          if (e == 0) e = index(rest, " (")
          title = (e > 0) ? substr(rest, 1, e - 1) : rest
          print head " " title
        } else {
          rest = substr(line, 5)
          e = index(rest, "** ([#")
          if (e == 0) e = index(rest, "**")
          print (e > 0) ? substr(rest, 1, e - 1) : rest
        }
      }' "$TMP/old-entries.txt" > "$TMP/old-labels.txt"
    total=$(wc -l < "$TMP/old-labels.txt" | tr -d ' ')
    missing=0
    while IFS= read -r label; do
      [ -n "$label" ] || continue
      if ! grep -qF -- "$label" "$TMP/new.md"; then
        echo "  missing label: $label"
        missing=$((missing + 1))
      fi
    done < "$TMP/old-labels.txt"
    if [ "$total" -eq 0 ]; then
      err "found no BREAKING or SECURITY label in the old log at $OLD_REV"
    elif [ "$missing" -gt 0 ]; then
      err "$missing of $total BREAKING and SECURITY labels of the old log are missing from the [$SECTION] section"
    else
      ok "all $total BREAKING and SECURITY labels of the old log appear in the [$SECTION] section"
    fi
  fi

else
  if [ -z "$OLD_REV" ]; then
    echo "skip: no OLD_REV for the [$SECTION] section, the entries it was curated from are not compared"
  elif ! git -C "$ROOT" cat-file -e "$OLD_REV:CHANGELOG.md" 2>/dev/null; then
    err "cannot read CHANGELOG.md at $OLD_REV (is the history fetched? set OLD_REV)"
  else
    git -C "$ROOT" show "$OLD_REV:CHANGELOG.md" \
      | awk '/^## \[Unreleased\]/ { f = 1; next } /^## \[/ { f = 0 } f { print }' > "$TMP/old-unreleased.md"
    grep -oE '(^|[^A-Za-z0-9_#/&.-])#[0-9]+' "$TMP/old-unreleased.md" | sed -E 's/^[^#]*#//' | sort -un > "$TMP/old-refs.txt"
    grep -oE '(^|[^A-Za-z0-9_#/&.-])#[0-9]+' "$TMP/new.md" | sed -E 's/^[^#]*#//' | sort -un > "$TMP/new-refs.txt"
    total=$(wc -l < "$TMP/old-refs.txt" | tr -d ' ')
    missing=0
    while IFS= read -r n; do
      [ -n "$n" ] || continue
      if ! grep -qxF -- "$n" "$TMP/new-refs.txt"; then echo "  missing reference: #$n"; missing=$((missing + 1)); fi
    done < "$TMP/old-refs.txt"
    if [ "$total" -eq 0 ]; then
      err "found no #123 reference in the old [Unreleased] section at $OLD_REV"
    elif [ "$missing" -gt 0 ]; then
      err "$missing of $total issue and pull request numbers of the old [Unreleased] section at $OLD_REV are missing from the [$SECTION] section"
    else
      ok "all $total issue and pull request numbers of the old [Unreleased] section at $OLD_REV appear in the [$SECTION] section"
    fi
  fi
fi
# 3. issue and pull request references -------------------------------------------------------------------
# A reference is #<digits> that does not follow a letter, digit, "#", "/", "&", "." or "-" (so EMPLOYEE#42,
# SEQ#0007 and file.md#3-anchor are not references).
refs=$(grep -oE '(^|[^A-Za-z0-9_#/&.-])#[0-9]+' "$TMP/new.md" | sed -E 's/^[^#]*#//' | sort -un)
badref=0
for n in $refs; do
  case "$n" in 0*) echo "  implausible reference: #$n (leading zero)"; badref=1; continue ;; esac
  if [ "${#n}" -gt "${#MAX_REF}" ] || { [ "${#n}" -eq "${#MAX_REF}" ] && [ "$n" -gt "$MAX_REF" ]; }; then
    echo "  implausible reference: #$n (above $MAX_REF)"; badref=1
  fi
done
grep -nE 'github\.com/oproto/fluent-dynamodb/(issues|pull)/[0-9]+' "$TMP/new.md" > "$TMP/bad1.txt" || true
grep -nE '\[#[0-9]+\]\(' "$TMP/new.md" > "$TMP/bad2.txt" || true
grep -nE 'PR #?[0-9]+' "$TMP/new.md" > "$TMP/bad3.txt" || true
for f in bad1 bad2 bad3; do
  if [ -s "$TMP/$f.txt" ]; then
    case "$f" in bad1) why="URL form of an issue or pull request" ;; bad2) why="linked reference, use plain #123" ;; *) why="\"PR NNN\" form, use #123" ;; esac
    sed "s/^/  $why: line /" "$TMP/$f.txt" | cut -c1-160
    badref=1
  fi
done
count=$(printf '%s\n' $refs | grep -c . || true)
if [ "$badref" -ne 0 ]; then
  err "issue and pull request references are not all in the plain #123 form with a plausible number"
else
  ok "$count distinct #123 references, all plausible (1 to $MAX_REF), none as URL"
fi

# 4. headings, marker, links -----------------------------------------------------------------------------
if [ "$SECTION" = "1.2.0" ]; then
  for h in '### Security' '### Before you upgrade' '### Added' '### Changed' '### Removed' '### Fixed' '### Known limitations'; do
    grep -qxF "$h" "$TMP/new.md" || err "heading missing in the [$SECTION] section: $h"
  done
else
  # Keep a Changelog headings: at least one, in the order Added, Changed, Deprecated, Removed, Fixed, Security
  grep -E '^### (Added|Changed|Deprecated|Removed|Fixed|Security)$' "$TMP/new.md" > "$TMP/kac-headings.txt" || true
  if [ ! -s "$TMP/kac-headings.txt" ]; then
    err "the [$SECTION] section has none of the headings Added, Changed, Deprecated, Removed, Fixed, Security"
  elif ! awk 'BEGIN { r["### Added"] = 1; r["### Changed"] = 2; r["### Deprecated"] = 3; r["### Removed"] = 4; r["### Fixed"] = 5; r["### Security"] = 6 }
              { if (r[$0] < last) bad = 1; last = r[$0] } END { exit bad }' "$TMP/kac-headings.txt"; then
    err "the headings of the [$SECTION] section are not in the order Added, Changed, Deprecated, Removed, Fixed, Security"
  fi
fi
grep -E '^### ' "$TMP/new.md" | sort | uniq -d > "$TMP/dup-headings.txt"
if [ -s "$TMP/dup-headings.txt" ]; then
  sed 's/^/  heading more than once: /' "$TMP/dup-headings.txt"
  err "a ### heading appears more than once in the [$SECTION] section"
fi
if grep -q 'CURATED-PART' "$TMP/new.md"; then err "a curation marker is left in the [$SECTION] section"; fi

# relative docs/ links
badlink=0
grep -oE '\]\((docs|tools|Oproto\.FluentDynamoDb[A-Za-z.]*)/[^)#]*' "$TMP/new.md" | sed -E 's/^\]\(//' | sort -u > "$TMP/links.txt"
while IFS= read -r p; do
  [ -n "$p" ] || continue
  if [ ! -e "$ROOT/$p" ]; then echo "  broken link: $p"; badlink=1; fi
done < "$TMP/links.txt"
# internal #anchor links
slug() { printf '%s' "$1" | tr '[:upper:]' '[:lower:]' | sed -E 's/[^a-z0-9 _-]//g; s/ /-/g'; }
grep -E '^#{1,6} ' "$TMP/new.md" | sed -E 's/^#+ //' | while IFS= read -r t; do slug "$t"; echo; done > "$TMP/slugs.txt"
grep -oE '\]\(#[a-z0-9_-]+\)' "$TMP/new.md" | sed -E 's/^\]\(#//; s/\)$//' | sort -u > "$TMP/anchors.txt"
while IFS= read -r a; do
  [ -n "$a" ] || continue
  if ! grep -qxF -- "$a" "$TMP/slugs.txt"; then echo "  broken anchor: #$a"; badlink=1; fi
done < "$TMP/anchors.txt"
if [ "$badlink" -ne 0 ]; then err "links of the [$SECTION] section do not resolve"; else ok "relative docs links ($(wc -l < "$TMP/links.txt" | tr -d ' ')) and internal anchors ($(wc -l < "$TMP/anchors.txt" | tr -d ' ')) resolve"; fi

# 5. the usual section links of the file -----------------------------------------------------------------
grep -qE '^## \[Unreleased\]' "$FILE" || err "the '## [Unreleased]' section (for later changes) is missing"
grep -qE '^\[Unreleased\]: https://github\.com/oproto/fluent-dynamodb/compare/' "$FILE" || err "link reference '[Unreleased]: https://github.com/oproto/fluent-dynamodb/compare/...' is missing"
grep -qE '^\[1\.2\.0\]: https://github\.com/oproto/fluent-dynamodb/compare/v1\.1\.1\.\.\.v1\.2\.0$' "$FILE" || err "link reference '[1.2.0]: https://github.com/oproto/fluent-dynamodb/compare/v1.1.1...v1.2.0' is missing"
if [ "$SECTION" != "Unreleased" ]; then
  esc="$(printf '%s' "$SECTION" | sed 's/\./\\./g')"
  grep -qE "^## \[$esc\] - [0-9]{4}-[0-9]{2}-[0-9]{2}$" "$FILE" || err "the heading '## [$SECTION] - YYYY-MM-DD' (with a date) is missing"
  grep -qE "^\[$esc\]: https://github\.com/oproto/fluent-dynamodb/compare/v[0-9A-Za-z.-]+\.\.\.v$esc$" "$FILE" || err "link reference '[$SECTION]: https://github.com/oproto/fluent-dynamodb/compare/v<previous>...v$SECTION' is missing"
fi
grep -qE '^## \[1\.1\.1\] - ' "$FILE" || err "the '## [1.1.1] - date' section is missing"
grep -qF 'https://keepachangelog.com/' "$FILE" || err "the Keep a Changelog link is missing"
grep -qF 'https://semver.org/' "$FILE" || err "the Semantic Versioning link is missing"
[ "$fail" -eq 0 ] && ok "the usual section links of the file are present"

if [ "$fail" -ne 0 ]; then
  echo "check-changelog-notes: FAILED"
  exit 1
fi
echo "check-changelog-notes: passed ($lines lines, $bytes bytes)"
