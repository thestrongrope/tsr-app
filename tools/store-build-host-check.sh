#!/usr/bin/env bash
# Fails a store build whose compiled app would call the wrong API host (cut-over plan, check 11).
# A release build with no --dart-define=TSR_API_BASE_URL silently calls the PHP host (app_constants.dart), so the
# build is checked, not the command line.
# Usage: tools/store-build-host-check.sh <compiled Dart code> <expected base address>
#   Android: lib/arm64-v8a/libapp.so taken out of the APK or the AAB (base/lib/arm64-v8a/libapp.so)
#   iOS:     Runner.app/Frameworks/App.framework/App of the archive
# Needs: strings, grep. Reads one local file; prints counts only.
set -euo pipefail

OLD_HOST="mobile-api.thestrongrope.com"
die() { echo "store-build-host-check: $*" >&2; exit 1; }

[ $# -eq 2 ] || die "usage: $0 <compiled Dart code> <expected base address>"
BINARY="$1"; EXPECTED="$2"
[ -s "$BINARY" ] || die "no file, or an empty one: $BINARY"
[[ "$EXPECTED" =~ ^https://[a-z0-9.-]+$ ]] || die "the expected base address must look like https://host: $EXPECTED"

TEXT="$(strings "$BINARY")"
count() { grep -c -F -- "$1" <<< "$TEXT" || true; }

expected_count="$(count "$EXPECTED")"
old_count="$(count "$OLD_HOST")"
echo "$EXPECTED: $expected_count, $OLD_HOST: $old_count"
[ "$expected_count" != "0" ] || die "the build does not contain $EXPECTED (was --dart-define=TSR_API_BASE_URL given?)"
[ "$old_count" = "0" ] || die "the build still contains $OLD_HOST"
echo "HOST CHECK OK"
