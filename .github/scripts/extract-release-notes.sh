#!/bin/sh
# Extract the GitHub release notes for a tag from CHANGELOG.md.
#
# Usage: extract-release-notes.sh <tag> <changelog-path> <output-path>
#
# Which section is used:
#   1. "## [<version>]" (the tag without a leading "v"), with or without a
#      " - <date>" suffix after the closing bracket;
#   2. otherwise "## [Unreleased]".
# The section ends at the next "## [" heading. The heading line itself is not
# part of the notes (the release page already shows the title). Lines inside
# fenced code blocks are never taken for headings. CRLF line endings are
# accepted and written back as LF. Blank lines at the start and end of the
# section are dropped, blank lines inside it are kept.
#
# The script fails (exit 1, message on stderr, no output file) when the chosen
# section is missing or empty. A section that exists but is empty does not
# fall back to [Unreleased].
#
# Length: GitHub rejects a release body above 125,000 characters. The notes are
# kept at or below RELEASE_NOTES_MAX_CHARS (default 100000) characters, the
# link footer included. A longer section is cut before a "### " heading, or,
# when no such cut leaves any text, before a top-level list entry, and a
# footer with a link to CHANGELOG.md at the tag is appended.
# Characters are counted with wc -m in a UTF-8 locale. When the runner has no
# UTF-8 locale, wc -c (bytes) is used, which is never smaller than the
# character count, so the limit still holds.
#
# The content is only ever read and written through files, never expanded by
# the shell.
#
# Environment (optional):
#   RELEASE_NOTES_MAX_CHARS    limit in characters, default 100000
#   RELEASE_NOTES_REPOSITORY   owner/name for the footer link, default
#                              $GITHUB_REPOSITORY, else oproto/fluent-dynamodb

set -eu
LC_ALL=C
export LC_ALL

die() {
  printf 'extract-release-notes: error: %s\n' "$*" >&2
  exit 1
}

if [ "$#" -ne 3 ]; then
  printf 'usage: %s <tag> <changelog-path> <output-path>\n' "$0" >&2
  exit 2
fi

tag=${1#refs/tags/}
changelog=$2
output=$3
version=${tag#v}

max_chars=${RELEASE_NOTES_MAX_CHARS:-100000}
repository=${RELEASE_NOTES_REPOSITORY:-${GITHUB_REPOSITORY:-oproto/fluent-dynamodb}}

case $version in
  '' | [!0-9]* | *[!0-9A-Za-z.+-]*) die "tag '$tag' is not a version tag (expected vMAJOR.MINOR.PATCH[-prerelease])" ;;
esac
case $max_chars in
  '' | *[!0-9]*) die "RELEASE_NOTES_MAX_CHARS must be a number, got '$max_chars'" ;;
esac
case $repository in
  '' | */*/* | *[!0-9A-Za-z._/-]*) die "repository '$repository' is not owner/name" ;;
esac
[ -f "$changelog" ] || die "CHANGELOG file not found: $changelog"

work=$(mktemp -d "${TMPDIR:-/tmp}/release-notes.XXXXXX") || die "cannot create a temporary directory"
trap 'rm -rf "$work"' EXIT HUP INT TERM

# A UTF-8 locale for counting characters; empty when none exists.
utf8_locale=
for candidate in C.UTF-8 en_US.UTF-8 UTF-8; do
  if [ "$(LC_ALL=$candidate locale charmap 2>/dev/null || true)" = "UTF-8" ]; then
    utf8_locale=$candidate
    break
  fi
done

# count_chars <file>: characters (bytes when no UTF-8 locale), digits only.
count_chars() {
  if [ -n "$utf8_locale" ]; then
    LC_ALL=$utf8_locale wc -m <"$1"
  else
    wc -c <"$1"
  fi | tr -d ' \t\r\n'
}

# extract_section <name> <out-file>
# Writes the body of "## [<name>]" without its heading. Exit status: 0 found,
# 3 not found.
extract_section() {
  WANT=$1 awk '
    BEGIN {
      prefix = "## [" ENVIRON["WANT"] "]"
      plen = length(prefix)
      infence = 0; inside = 0; found = 0; started = 0; blanks = 0
    }
    {
      line = $0
      sub(/\r$/, "", line)
      isfence = (line ~ /^ *(```|~~~)/)
      if (!infence && substr(line, 1, 4) == "## [") {
        if (inside) exit
        rest = substr(line, plen + 1)
        if (substr(line, 1, plen) == prefix && (rest == "" || rest ~ /^[ \t]/)) {
          inside = 1; found = 1
        }
        next
      }
      if (isfence) infence = !infence
      if (!inside) next
      if (line ~ /^[ \t]*$/) {
        if (started) blanks++
        next
      }
      for (; blanks > 0; blanks--) print ""
      print line
      started = 1
    }
    END { exit (found ? 0 : 3) }
  ' "$changelog" >"$2"
}

# trim_blank_lines <in> <out>: drop blank lines at the end of the file.
trim_blank_lines() {
  awk '
    /^[ \t]*$/ { blanks++; next }
    { for (; blanks > 0; blanks--) print ""; print }
  ' "$1" >"$2"
}

# cut_candidates <class> <file>: line numbers (greater than 1) before which the
# file may be cut. Class "h3": "### " headings. Class "entry": "### " headings
# and top-level list items. Lines inside fenced code blocks never qualify.
cut_candidates() {
  CLASS=$1 awk '
    BEGIN { infence = 0; class = ENVIRON["CLASS"] }
    {
      line = $0
      if (line ~ /^ *(```|~~~)/) { infence = !infence; next }
      if (infence || NR < 2) next
      if (line ~ /^### /) { print NR; next }
      if (class == "entry" && line ~ /^[-*] /) print NR
    }
  ' "$2"
}

# best_cut <class> <budget>: prints the line before which to cut, or nothing.
best_cut() {
  best=
  for line_no in $(cut_candidates "$1" "$work/section.md"); do
    head -n "$((line_no - 1))" "$work/section.md" >"$work/probe.md"
    if [ "$(count_chars "$work/probe.md")" -le "$2" ]; then
      best=$line_no
    else
      break
    fi
  done
  if [ -n "$best" ]; then
    head -n "$((best - 1))" "$work/section.md" >"$work/probe.md"
    # The cut must keep some text that is not a heading.
    grep -q '^[^#[:space:]]' "$work/probe.md" || best=
  fi
  printf '%s' "$best"
}

# 1. Choose the section.
used=$version
rc=0
extract_section "$version" "$work/section.md" || rc=$?
if [ "$rc" -eq 3 ]; then
  used=Unreleased
  rc=0
  extract_section Unreleased "$work/section.md" || rc=$?
  [ "$rc" -eq 3 ] && die "$changelog has neither a '## [$version]' nor a '## [Unreleased]' section"
fi
[ "$rc" -eq 0 ] || die "cannot read $changelog (awk exit status $rc)"
[ -s "$work/section.md" ] || die "the '## [$used]' section of $changelog is empty"

# 2. Fit the limit.
total=$(count_chars "$work/section.md")
cut_at=
if [ "$total" -le "$max_chars" ]; then
  cp "$work/section.md" "$work/notes.md"
else
  link="https://github.com/$repository/blob/$tag/CHANGELOG.md"
  {
    printf '\n---\n\n'
    printf '_These release notes are shortened to fit the GitHub release body limit. The complete notes are in [CHANGELOG.md](%s)._\n' "$link"
  } >"$work/footer.md"
  budget=$((max_chars - $(count_chars "$work/footer.md")))
  [ "$budget" -gt 0 ] || die "RELEASE_NOTES_MAX_CHARS=$max_chars is smaller than the truncation footer"
  cut_at=$(best_cut h3 "$budget")
  [ -n "$cut_at" ] || cut_at=$(best_cut entry "$budget")
  [ -n "$cut_at" ] || die "the '## [$used]' section is $total characters and no '### ' heading or list entry boundary fits in $budget characters"
  head -n "$((cut_at - 1))" "$work/section.md" >"$work/probe.md"
  trim_blank_lines "$work/probe.md" "$work/head.md"
  cat "$work/head.md" "$work/footer.md" >"$work/notes.md"
fi

final=$(count_chars "$work/notes.md")
[ "$final" -le "$max_chars" ] || die "internal error: notes are $final characters, limit $max_chars"
[ -s "$work/notes.md" ] || die "internal error: notes are empty"

cat "$work/notes.md" >"$output"
if [ -n "$cut_at" ]; then
  printf 'release-notes: tag %s, section [%s] (%s characters) cut before line %s, %s characters written to %s\n' "$tag" "$used" "$total" "$cut_at" "$final" "$output"
else
  printf 'release-notes: tag %s, section [%s], %s characters written to %s\n' "$tag" "$used" "$final" "$output"
fi
