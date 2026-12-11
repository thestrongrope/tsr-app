#!/usr/bin/env bash
# Fails a store build that was started from the wrong place (codemagic.yaml, the release workflows).
# A build is started in one of two ways:
#   by a tag  app-v<version>  (CM_TAG is set): the tag must name the version in the pubspec, and the tagged
#             commit must be on main;
#   by hand   (CM_TAG is unset): the branch (CM_BRANCH) must be main.
# Usage: tools/store-build-ref-check.sh <pubspec.yaml>      (run inside the checkout being built)
# Reads: CM_TAG, CM_BRANCH; TSR_MAIN_REMOTE (default origin), the remote that holds main.
# Needs: git, sed. A tag build is cloned with one commit, so main is fetched here to answer "is it on main".
set -euo pipefail

TAG_PREFIX="app-v"
MAIN_DEPTH=500
REMOTE="${TSR_MAIN_REMOTE:-origin}"
die() { echo "store-build-ref-check: $*" >&2; exit 1; }

[ $# -eq 1 ] || die "usage: $0 <pubspec.yaml>"
PUBSPEC="$1"
[ -s "$PUBSPEC" ] || die "no file, or an empty one: $PUBSPEC"

TAG="${CM_TAG:-}"
BRANCH="${CM_BRANCH:-}"

if [ -z "$TAG" ]; then
  [ "$BRANCH" = "main" ] || die "a build started by hand is made from main only, not ${BRANCH:-unknown}"
  echo "REF CHECK OK (by hand, branch main)"
  exit 0
fi

version="$(sed -n 's/^version:[[:space:]]*//p' "$PUBSPEC" | tr -d '[:space:]')"
[ -n "$version" ] || die "no version line in $PUBSPEC"
expected="${TAG_PREFIX}${version}"
[ "$TAG" = "$expected" ] || die "the tag is $TAG, but $PUBSPEC says $version (the tag must be $expected)"

# The full name of the branch, into a ref of this script's own: "main" alone can also name a tag.
MAIN_REF="refs/store-build-ref-check/main"
git fetch --quiet --no-tags --depth="$MAIN_DEPTH" "$REMOTE" "+refs/heads/main:$MAIN_REF" \
  || die "could not fetch main from $REMOTE"
if ! git merge-base --is-ancestor HEAD "$MAIN_REF"; then
  die "the commit of $TAG is not on main (within its newest $MAIN_DEPTH commits)"
fi
echo "REF CHECK OK (tag $TAG, on main)"
