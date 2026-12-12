#!/usr/bin/env bash
# Proves hosts/app/web-build-version.sh on throwaway folders shaped like `flutter build web` output: it renames
# main.dart.js after its content and names the new file in index.html and flutter_bootstrap.js; it refuses a build
# with no main.dart.js, a page that does not name the script exactly once, and a build with deferred parts.
# Touches nothing outside its temporary folder. Needs: sha256sum or shasum.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
STEP="$ROOT/hosts/app/web-build-version.sh"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
CONFIG='_flutter.buildConfig = {"builds":[{"compileTarget":"dart2js","renderer":"canvaskit","mainJsPath":"main.dart.js"}]};'
CASE=0

# build <name>: a folder with the three files a release build writes.
build() {
  local dir="$WORK/$1"
  mkdir -p "$dir"
  printf 'console.log("app %s");\n' "$1" > "$dir/main.dart.js"
  printf '<html><body><script>%s</script></body></html>\n' "$CONFIG" > "$dir/index.html"
  printf '%s\n_flutter.loader.load();\n' "$CONFIG" > "$dir/flutter_bootstrap.js"
  echo "$dir"
}

fail() { echo "FAIL: case $CASE: $1" >&2; exit 1; }

refuses() {
  CASE=$((CASE + 1))
  if "$STEP" "$1" > /dev/null 2>&1; then fail "$2: the step passed, expected a refusal"; fi
}

# 1. The good build: one versioned script, named in both files, the plain name gone.
CASE=$((CASE + 1))
dir="$(build good)"
"$STEP" "$dir" > /dev/null || fail "the step refused a good build"
[ ! -e "$dir/main.dart.js" ] || fail "main.dart.js is still there"
versioned="$(cd "$dir" && ls main.dart.*.js)"
[[ "$versioned" =~ ^main\.dart\.[0-9a-f]{16}\.js$ ]] || fail "unexpected file name: $versioned"
grep -q "\"mainJsPath\":\"$versioned\"" "$dir/index.html" || fail "index.html does not name $versioned"
grep -q "\"mainJsPath\":\"$versioned\"" "$dir/flutter_bootstrap.js" || fail "flutter_bootstrap.js does not name $versioned"
grep -q 'console.log("app good")' "$dir/$versioned" || fail "the script's content changed"

# 2. Another content gives another name.
CASE=$((CASE + 1))
other="$(build other)"
"$STEP" "$other" > /dev/null || fail "the step refused a second good build"
[ "$(cd "$other" && ls main.dart.*.js)" != "$versioned" ] || fail "two contents got one name"

# 3 to 6. The refusals.
dir="$(build no-script)"; rm "$dir/main.dart.js"
refuses "$dir" "no main.dart.js"
dir="$(build page-without-config)"; echo '<html></html>' > "$dir/index.html"
refuses "$dir" "index.html does not name the script"
dir="$(build page-names-it-twice)"; printf '%s\n' "$CONFIG" >> "$dir/index.html"
refuses "$dir" "index.html names the script twice"
dir="$(build deferred)"; echo '//part' > "$dir/main.dart.js_1.part.js"
refuses "$dir" "deferred parts"
echo "web build version ok: $CASE cases"
