#!/bin/sh
# Run by hosts/app/Dockerfile on the output of `flutter build web` (usage: web-build-version.sh <build/web>).
# Flutter 3.47 writes the compiled app as main.dart.js, the same name in every build, so a browser has to ask the
# server on every load whether it changed: one round trip for a file of several megabytes that did not. This renames
# it after its own content (main.dart.<16 hex of its SHA-256>.js) and names the new file where the loader reads it,
# the build configuration inlined in index.html and the copy in flutter_bootstrap.js. The server can then let a
# browser keep the file for a year (hosts/app/nginx.conf); a new build has another name.
# It fails the build when a file it expects is missing or names the script more or less than once, and when the
# build has deferred parts (main.dart.js_N.part.js), which are fetched by the old name and are not handled here.
# Proved by tools/prove-web-build-version.sh.
set -eu
DIR="${1:?usage: web-build-version.sh <build/web>}"
OLD='"mainJsPath":"main.dart.js"'
die() { echo "web-build-version: $1" >&2; exit 1; }

[ -f "$DIR/main.dart.js" ] || die "no main.dart.js in $DIR"
for part in "$DIR"/main.dart.js_*.part.js; do
  [ ! -e "$part" ] || die "the build has deferred parts; they are not versioned by this step"
done
for file in index.html flutter_bootstrap.js; do
  [ -f "$DIR/$file" ] || die "no $file in $DIR"
  count="$(grep -o "$OLD" "$DIR/$file" | wc -l | tr -d ' ')"
  [ "$count" = 1 ] || die "$file names the script $count times, expected once"
done

if command -v sha256sum > /dev/null 2>&1; then
  sum="$(sha256sum "$DIR/main.dart.js")"
else
  sum="$(shasum -a 256 "$DIR/main.dart.js")"
fi
name="main.dart.$(printf '%s' "$sum" | cut -c1-16).js"

mv "$DIR/main.dart.js" "$DIR/$name"
for file in index.html flutter_bootstrap.js; do
  sed "s/$OLD/\"mainJsPath\":\"$name\"/" "$DIR/$file" > "$DIR/$file.versioned"
  mv "$DIR/$file.versioned" "$DIR/$file"
done
echo "web-build-version: the app is $name"
