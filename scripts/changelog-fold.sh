#!/usr/bin/env bash
# Fold changelog.d/ fragments into CHANGELOG.md under a new version heading.
#
# Usage: scripts/changelog-fold.sh X.Y.Z ["summary sentence"]
#
# Each pull request adds one fragment file to changelog.d/, named
# <issue-or-PR#>-short-slug.md, holding its changelog bullet(s). On a
# release/X.Y.Z branch, run this script to:
#   1. insert "## vX.Y.Z (in release PR)" right below the Unreleased section,
#   2. move the fragments, followed by anything left under Unreleased, into it,
#   3. delete the consumed fragment files (changelog.d/README.md stays).
# Runs on macOS with bash 3.2 or zsh-launched bash, and on Linux.
set -euo pipefail

if [ $# -lt 1 ] || [ $# -gt 2 ]; then
  echo "Usage: $0 X.Y.Z [\"summary sentence\"]" >&2
  exit 1
fi

VERSION="${1#v}"
if ! printf '%s' "$VERSION" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$'; then
  echo "ERROR: version must look like X.Y.Z (got '$1')" >&2
  exit 1
fi
SUMMARY="${2:-}"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CHANGELOG="$ROOT/CHANGELOG.md"
FRAGDIR="$ROOT/changelog.d"

[ -f "$CHANGELOG" ] || { echo "ERROR: $CHANGELOG not found" >&2; exit 1; }
[ -d "$FRAGDIR" ] || { echo "ERROR: $FRAGDIR not found" >&2; exit 1; }

if grep -Eq "^## v?${VERSION//./\.}([ ,]|$)" "$CHANGELOG"; then
  echo "ERROR: CHANGELOG.md already has a heading for v$VERSION" >&2
  exit 1
fi

FRAGMENTS=()
while IFS= read -r f; do
  [ -n "$f" ] && FRAGMENTS+=("$f")
done < <(find "$FRAGDIR" -maxdepth 1 -type f -name '*.md' ! -name 'README.md' | LC_ALL=C sort)

if [ ${#FRAGMENTS[@]} -eq 0 ]; then
  echo "Note: no fragment files in changelog.d/; folding any existing Unreleased bullets."
fi

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

: > "$TMP/fragments.md"
for f in ${FRAGMENTS[@]+"${FRAGMENTS[@]}"}; do
  cat "$f" >> "$TMP/fragments.md"
  printf '\n' >> "$TMP/fragments.md"
done

ENGINE="$(sed -n 's/.*const string Version = "\([^"]*\)".*/\1/p' "$ROOT/GameEngine/src/GameEngine.cs" | head -1)"

{
  printf '## v%s (in release PR)\n\n' "$VERSION"
  if [ -n "$ENGINE" ]; then
    printf 'App `bundleVersion` %s, GameEngine `%s`.' "$VERSION" "$ENGINE"
  else
    printf 'App `bundleVersion` %s.' "$VERSION"
  fi
  if [ -n "$SUMMARY" ]; then
    printf ' %s' "$SUMMARY"
  fi
  printf '\n\n'
} > "$TMP/heading.md"

awk -v frags="$TMP/fragments.md" -v heading="$TMP/heading.md" '
  function flush_unreleased(   i, last) {
    last = n
    while (last > 0 && body[last] ~ /^[[:space:]]*$/) last--
    for (i = 1; i <= last; i++) print body[i]
    if (last > 0) print ""
  }
  BEGIN { state = 0 }
  {
    if (state == 0) {
      print
      if ($0 ~ /^## Unreleased[[:space:]]*$/) { state = 1; print "" }
      next
    }
    if (state == 1) {
      if ($0 ~ /^## /) {
        while ((getline line < heading) > 0) print line
        while ((getline line < frags) > 0) print line
        flush_unreleased()
        state = 2
        print
        next
      }
      body[++n] = $0
      next
    }
    print
  }
  END {
    if (state == 1) {
      while ((getline line < heading) > 0) print line
      while ((getline line < frags) > 0) print line
      flush_unreleased()
    }
    if (state == 0) exit 3
  }
' "$CHANGELOG" > "$TMP/CHANGELOG.md" || { echo "ERROR: CHANGELOG.md has no '## Unreleased' heading" >&2; exit 1; }

awk 'NF { blank = 0; print; next } { blank++; if (blank == 1) print }' "$TMP/CHANGELOG.md" > "$TMP/CHANGELOG.clean.md"
mv "$TMP/CHANGELOG.clean.md" "$CHANGELOG"

for f in ${FRAGMENTS[@]+"${FRAGMENTS[@]}"}; do
  rm -f "$f"
done

echo "Folded ${#FRAGMENTS[@]} fragment(s) into CHANGELOG.md under v$VERSION."
