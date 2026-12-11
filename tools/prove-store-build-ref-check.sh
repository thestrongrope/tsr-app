#!/usr/bin/env bash
# Proves tools/store-build-ref-check.sh on a throwaway repository: it passes a build started by hand on main and a
# tag app-v<version> on a commit of main, and refuses another branch, a tag that names another version, and a
# rightly named tag on a commit that is not on main. Touches nothing outside its temporary folder.
# Needs: git.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CHECK="$ROOT/tools/store-build-ref-check.sh"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

g() { git -c user.name=prove -c user.email=prove@example.invalid -c commit.gpgsign=false "$@"; }

# "origin" holds main with version 2.0.0+27, a side branch that is not merged, and a tag that is named main.
g init -q -b main "$WORK/origin"
cd "$WORK/origin"
printf 'name: app\nversion: 2.0.0+27\n' > pubspec.yaml
g add pubspec.yaml
g commit -q -m "on main"
g checkout -q -b side
g commit -q --allow-empty -m "not on main"
g checkout -q main
# A tag named main on the unmerged commit: "main" alone would then mean the tag, not the branch.
g tag main side

# expect <pass|refuse> <branch of origin> <CM_TAG> <CM_BRANCH>: a one-commit clone of its tip, as a tag build is cloned.
CASE=0
expect() {
  CASE=$((CASE + 1))
  local dir="$WORK/build-$CASE"
  g init -q "$dir"
  cd "$dir"
  g remote add origin "$WORK/origin"
  g fetch -q --depth=1 origin "refs/heads/$2"
  g checkout -q FETCH_HEAD
  if CM_TAG="$3" CM_BRANCH="$4" "$CHECK" pubspec.yaml > /dev/null 2>&1; then answer=pass; else answer=refuse; fi
  [ "$answer" = "$1" ] || { echo "FAIL: case $CASE (tag '$3', branch '$4') did $answer, expected $1" >&2; exit 1; }
}

expect pass   main ""               main
expect refuse main ""               develop
expect refuse main ""               ""
expect pass   main "app-v2.0.0+27"  ""
expect refuse main "app-v2.0.0+28"  ""
expect refuse main "v2.0.0+27"      main
expect refuse side "app-v2.0.0+27"  ""
echo "ref check ok: $CASE cases"
