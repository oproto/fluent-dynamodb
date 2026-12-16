#!/bin/sh
# Tests for .github/scripts/extract-release-notes.sh.
#
# Usage: scripts/test-release-notes-extraction.sh
# Runs in a few seconds, needs only a POSIX shell and awk. Exit status 0 when
# every case passes.

set -u
unset RELEASE_NOTES_MAX_CHARS RELEASE_NOTES_REPOSITORY

root=$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd)
shell_under_test=${SHELL_UNDER_TEST:-sh}
script="$root/.github/scripts/extract-release-notes.sh"
real_changelog="$root/CHANGELOG.md"
workflow="$root/.github/workflows/release.yml"

work=$(mktemp -d "${TMPDIR:-/tmp}/release-notes-test.XXXXXX") || exit 1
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

# A UTF-8 locale for counting characters in the assertions; empty when none.
utf8_locale=
for candidate in C.UTF-8 en_US.UTF-8 UTF-8; do
  if [ "$(LC_ALL=$candidate locale charmap 2>/dev/null || true)" = "UTF-8" ]; then
    utf8_locale=$candidate
    break
  fi
done

chars() {
  if [ -n "$utf8_locale" ]; then
    LC_ALL=$utf8_locale wc -m <"$1"
  else
    wc -c <"$1"
  fi | tr -d ' \t\r\n'
}

# run <tag> <changelog> -> sets $out (file) and $status; log in $work/log
run() {
  out="$work/out.md"
  rm -f "$out"
  "$shell_under_test" "$script" "$1" "$2" "$out" >"$work/log" 2>&1
  status=$?
}

# run_max <max-chars> <tag> <changelog>: like run with a lower limit.
run_max() {
  out="$work/out.md"
  rm -f "$out"
  RELEASE_NOTES_MAX_CHARS=$1 "$shell_under_test" "$script" "$2" "$3" "$out" >"$work/log" 2>&1
  status=$?
}

# expect_equal <name> <expected-file>
expect_equal() {
  if [ "$status" -ne 0 ]; then
    fail "$1" "script failed: $(cat "$work/log")"
  elif cmp -s "$out" "$2"; then
    pass "$1"
  else
    fail "$1" "output differs from expected ($(diff "$2" "$out" | head -5 | tr '\n' '|'))"
  fi
}

# expect_failure <name> <message-fragment>
expect_failure() {
  if [ "$status" -eq 0 ]; then
    fail "$1" "expected failure, got success"
  elif [ -e "$out" ]; then
    fail "$1" "failed but left an output file"
  elif grep -q -- "$2" "$work/log"; then
    pass "$1"
  else
    fail "$1" "message lacks '$2': $(cat "$work/log")"
  fi
}

# ---------------------------------------------------------------------------
# Fixture: a small changelog with the usual shapes.
cat >"$work/basic.md" <<'EOF'
# Changelog

## [Unreleased]

### Added

- unreleased entry

## [1.2.0-beta.3] - 2026-12-01

### Added

- beta three entry

## [1.2.0] - 2026-12-20

### Added

- **Bold** entry with `backticks`, "quotes", 'single', $HOME, $(date), 100% and a \ backslash

### Fixed

- fixed entry

## [1.1.1]

### Fixed

- one one one

## [1x2y0]

- a regex lookalike of 1.2.0
EOF

printf '### Added\n\n- unreleased entry\n' >"$work/exp-unreleased.md"
printf '### Added\n\n- beta three entry\n' >"$work/exp-beta3.md"
cat >"$work/exp-120.md" <<'EOF'
### Added

- **Bold** entry with `backticks`, "quotes", 'single', $HOME, $(date), 100% and a \ backslash

### Fixed

- fixed entry
EOF
printf '### Fixed\n\n- one one one\n' >"$work/exp-111.md"

run v1.2.0 "$work/basic.md"
expect_equal "v1.2.0 uses '## [1.2.0] - date', heading stripped, shell characters kept" "$work/exp-120.md"

run v1.2.0-beta.3 "$work/basic.md"
expect_equal "v1.2.0-beta.3 uses its own section, not [1.2.0] or [Unreleased]" "$work/exp-beta3.md"

run v1.1.1 "$work/basic.md"
expect_equal "v1.1.1 uses a heading without a date" "$work/exp-111.md"

run v1.2.1 "$work/basic.md"
expect_equal "v1.2.1 has no section and falls back to [Unreleased]" "$work/exp-unreleased.md"

run v1.2.0-beta.4 "$work/basic.md"
expect_equal "v1.2.0-beta.4 has no section and falls back to [Unreleased], not [1.2.0]" "$work/exp-unreleased.md"

run 1.2.0 "$work/basic.md"
expect_equal "a tag without the v prefix works" "$work/exp-120.md"

run refs/tags/v1.2.0 "$work/basic.md"
expect_equal "a refs/tags/ prefix is accepted" "$work/exp-120.md"

# ---------------------------------------------------------------------------
# Failures
cat >"$work/empty.md" <<'EOF'
# Changelog

## [Unreleased]

### Added

- unreleased entry

## [1.2.0] - 2026-12-20

   

## [1.1.1]

- x
EOF
run v1.2.0 "$work/empty.md"
expect_failure "an empty version section fails and does not fall back" "is empty"

cat >"$work/empty-unreleased.md" <<'EOF'
## [Unreleased]

## [1.1.1]

- x
EOF
run v1.2.1 "$work/empty-unreleased.md"
expect_failure "an empty [Unreleased] fallback fails" "is empty"

printf '# Changelog\n\n## [1.1.1]\n\n- x\n' >"$work/no-unreleased.md"
run v1.2.1 "$work/no-unreleased.md"
expect_failure "no version section and no [Unreleased] fails" "neither"

run v1.2.1 "$work/does-not-exist.md"
expect_failure "a missing CHANGELOG file fails" "not found"

run 'v1.2.0;rm' "$work/basic.md"
expect_failure "a tag with shell characters is rejected" "not a version tag"

run main "$work/basic.md"
expect_failure "a non-version tag is rejected" "not a version tag"

# ---------------------------------------------------------------------------
# CRLF
sed 's/$/\r/' "$work/basic.md" >"$work/crlf.md"
run v1.2.0 "$work/crlf.md"
expect_equal "CRLF changelog gives the same notes as LF" "$work/exp-120.md"
if grep -q "$(printf '\r')" "$out" 2>/dev/null; then
  fail "CRLF output has no carriage return" "found \\r"
else
  pass "CRLF output has no carriage return"
fi
run v1.2.1 "$work/crlf.md"
expect_equal "CRLF changelog falls back to [Unreleased]" "$work/exp-unreleased.md"

# ---------------------------------------------------------------------------
# A "## [" line inside a fenced block does not end the section; a "### " line
# inside a fence is not a cut point.
cat >"$work/fence.md" <<'EOF'
## [Unreleased]

### Added

- before

```markdown
## [9.9.9]
### not a heading
```

- after

## [1.0.0]

- old
EOF
run v1.2.1 "$work/fence.md"
if [ "$status" -eq 0 ] && grep -q '^- after$' "$out" && grep -q '^## \[9.9.9\]$' "$out" && ! grep -q 'old' "$out"; then
  pass "a '## [' line inside a code fence stays in the section"
else
  fail "a '## [' line inside a code fence stays in the section" "$(cat "$work/log")"
fi

# ---------------------------------------------------------------------------
# Truncation. Sections of 20,000 characters each, limit lowered via the
# environment for the small cases, default limit for the large one.
make_long() { # <file> <sections> <bullets-per-section> <bullet-text>
  {
    printf '## [Unreleased]\n\n'
    s=1
    while [ "$s" -le "$2" ]; do
      printf '### Section %s\n\n' "$s"
      b=1
      while [ "$b" -le "$3" ]; do
        printf -- '- entry %s.%s %s\n' "$s" "$b" "$4"
        b=$((b + 1))
      done
      printf '\n'
      s=$((s + 1))
    done
    printf '## [1.0.0]\n\n- old\n'
  } >"$1"
}

filler="xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx"
make_long "$work/long.md" 12 100 "$filler" # 12 sections of about 10,000 characters = about 120,000

run v1.2.1 "$work/long.md"
if [ "$status" -ne 0 ]; then
  fail "a long section is truncated" "$(cat "$work/log")"
else
  n=$(chars "$out")
  if [ "$n" -le 100000 ] && [ "$n" -gt 80000 ]; then
    pass "long section: $n characters, within 100,000 and close to it"
  else
    fail "long section length" "$n characters"
  fi
  if tail -n 1 "$out" | grep -q 'https://github.com/oproto/fluent-dynamodb/blob/v1.2.1/CHANGELOG.md)'; then
    pass "long section: ends with the CHANGELOG link at the tag"
  else
    fail "long section link" "$(tail -n 2 "$out")"
  fi
  last=$(grep '^### Section' "$out" | tail -n 1 | sed 's/### Section //')
  total_in_out=$(grep -c '^- entry' "$out")
  if [ "$total_in_out" -eq $((last * 100)) ] && ! grep -q "^### Section $((last + 1))\$" "$out"; then
    pass "long section: cut at a '### ' boundary (sections 1 to $last complete, none partial)"
  else
    fail "long section boundary" "last=$last entries=$total_in_out"
  fi
  if grep -q '^- old' "$out"; then fail "long section stops at the next version" "found 1.0.0 text"; else pass "long section stops at the next version"; fi
fi

# Limit by environment: tiny limit that fits two sections.
run_max 25000 v1.2.1 "$work/long.md"
if [ "$status" -eq 0 ] && [ "$(chars "$out")" -le 25000 ] && grep -q '^### Section 2$' "$out" && ! grep -q '^### Section 3$' "$out"; then
  pass "RELEASE_NOTES_MAX_CHARS=25000 keeps two complete sections"
else
  fail "RELEASE_NOTES_MAX_CHARS" "status=$status chars=$(chars "$out" 2>/dev/null) $(cat "$work/log")"
fi

# No '### ' headings that fit: cut before a list entry.
{
  printf '## [Unreleased]\n\n### Added\n\n'
  i=1
  while [ "$i" -le 400 ]; do
    printf -- '- entry %s %s\n' "$i" "$filler"
    i=$((i + 1))
  done
  printf '\n### Fixed\n\n- fixed\n'
} >"$work/entries.md"
run_max 5000 v1.2.1 "$work/entries.md"
if [ "$status" -eq 0 ] && [ "$(chars "$out")" -le 5000 ] && grep -q '^- entry 1 ' "$out" && grep -q 'CHANGELOG.md)' "$out" && ! grep -q '^### Fixed' "$out"; then
  last=$(grep -c '^- entry' "$out")
  if [ "$last" -gt 20 ] && grep -q "^- entry $last " "$out" && [ "$(grep '^- entry' "$out" | tail -n 1 | wc -c)" -gt 90 ]; then
    pass "when the first '### ' section is too long the cut is before a list entry ($last whole entries)"
  else
    fail "entry-level cut" "last=$last"
  fi
else
  fail "entry-level cut" "status=$status $(cat "$work/log")"
fi

# Nothing fits at all.
run_max 300 v1.2.1 "$work/entries.md"
if [ "$status" -ne 0 ] && [ ! -e "$out" ]; then
  pass "a limit smaller than the first entry fails instead of writing nothing useful"
else
  fail "nothing fits" "status=$status"
fi

# A fenced '### ' line is not a cut point.
{
  printf '## [Unreleased]\n\n### Added\n\n- intro\n- intro two\n\n```\n'
  i=1
  while [ "$i" -le 60 ]; do
    printf '### inside fence %s %s\n' "$i" "$filler"
    i=$((i + 1))
  done
  printf '```\n\n### Fixed\n\n- fixed\n'
} >"$work/fenced-cut.md"
run_max 2500 v1.2.1 "$work/fenced-cut.md"
if [ "$status" -eq 0 ] && grep -q '^- intro$' "$out" && ! grep -q 'inside fence' "$out" && [ "$(grep -c '^```' "$out")" -eq 0 ]; then
  pass "a '### ' line inside a code fence is not a cut point (cut falls back to an entry boundary, no open fence)"
else
  fail "fence cut" "status=$status $(cat "$work/log")"
fi

# Characters, not bytes: 60,000 two-byte characters (120,000 bytes) fit under
# 100,000 characters and must not be truncated.
if [ -n "$utf8_locale" ]; then
  {
    printf '## [Unreleased]\n\n### Added\n\n'
    i=1
    while [ "$i" -le 600 ]; do
      printf -- '- entry %s ' "$i"
      j=1
      while [ "$j" -le 10 ]; do printf 'éééééééééé'; j=$((j + 1)); done
      printf '\n'
      i=$((i + 1))
    done
  } >"$work/multibyte.md"
  bytes_in=$(wc -c <"$work/multibyte.md" | tr -d ' ')
  run v1.2.1 "$work/multibyte.md"
  n=$(chars "$out")
  if [ "$status" -eq 0 ] && [ "$bytes_in" -gt 100000 ] && [ "$n" -le 100000 ] && ! grep -q 'CHANGELOG.md)' "$out"; then
    pass "limit counts characters: $bytes_in bytes in the file, $n characters, not truncated"
  else
    fail "characters not bytes" "bytes_in=$bytes_in chars=$n status=$status $(cat "$work/log")"
  fi
else
  printf 'skip characters-not-bytes case: no UTF-8 locale on this machine\n'
fi

# ---------------------------------------------------------------------------
# The real CHANGELOG.md of this checkout.
if [ -f "$real_changelog" ]; then
  for tag in v1.2.0-beta.3 v1.2.0 v1.2.1; do
    run "$tag" "$real_changelog"
    if [ "$status" -ne 0 ]; then
      if grep -q 'is empty\|neither' "$work/log"; then
        printf 'note %s: real CHANGELOG.md has no notes for this tag (%s); acceptable between releases\n' "$tag" "$(cat "$work/log")"
        pass "real CHANGELOG.md, $tag: failure is the documented 'no notes' message"
      else
        fail "real CHANGELOG.md, $tag" "$(cat "$work/log")"
      fi
      continue
    fi
    n=$(chars "$out")
    if [ "$n" -gt 0 ] && [ "$n" -le 100000 ]; then
      pass "real CHANGELOG.md, $tag: $n characters ($(cat "$work/log" | sed 's/.*release-notes: //' | cut -c1-110))"
    else
      fail "real CHANGELOG.md, $tag" "$n characters"
    fi
    if [ "$n" -gt 0 ] && grep -q 'blob/'"$tag"'/CHANGELOG.md' "$out"; then
      pass "real CHANGELOG.md, $tag: truncated, ends with the link at the tag"
    fi
  done
else
  printf 'skip real CHANGELOG.md cases: %s not found\n' "$real_changelog"
fi

# ---------------------------------------------------------------------------
# release.yml wiring (text checks only).
if [ -f "$workflow" ]; then
  if grep -q 'extract-release-notes.sh' "$workflow"; then pass "release.yml runs extract-release-notes.sh"; else fail "release.yml wiring" "script not referenced"; fi
  if grep -q 'body_path:' "$workflow"; then pass "release.yml passes the notes file with body_path"; else fail "release.yml wiring" "no body_path"; fi
  if grep -Eq 'echo[^#]*release-notes' "$workflow"; then fail "release.yml wiring" "notes are echoed"; else pass "release.yml does not echo the notes"; fi
  if grep -Eq '^ *body:' "$workflow"; then fail "release.yml wiring" "inline body input present"; else pass "release.yml has no inline body input"; fi
fi

printf '\n%s passed, %s failed\n' "$passed" "$failed"
[ "$failed" -eq 0 ]
