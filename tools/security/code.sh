#!/usr/bin/env bash
# Runs Semgrep over the code (its errors only: the warnings are mostly false here) and zizmor over the GitHub workflows, and writes
# semgrep.sarif and zizmor.sarif into the given folder. Findings do not fail it; a scanner that did not run does.
# Usage: tools/security/code.sh <output folder>
set -euo pipefail
SEMGREP=semgrep/semgrep@sha256:7addb2e70ff1a67e571b3b5ace219c6148b3cb0ba533008a6e1cf5d6ef164402 # 1.190.0
ZIZMOR=ghcr.io/zizmorcore/zizmor@sha256:7f345fd799c6c70a228d2e32e36cd5cf679fd622bc4431bc9cd8a8c02cda27c3 # 1.34.0
out="${1:?usage: code.sh <output folder>}"
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
# The committed files only: a working folder also holds build output.
source="$(mktemp -d)"
trap 'rm -rf "$source"' EXIT
git archive HEAD | tar -x -C "$source"
docker run --rm -v "$source:/src:ro" -w /src "$SEMGREP" \
  semgrep scan --config p/default --severity ERROR --metrics=off --quiet --sarif . > "$out/semgrep.sarif"
docker run --rm -v "$source:/src:ro" -w /src "$ZIZMOR" --offline --no-exit-codes --format sarif .github/workflows > "$out/zizmor.sarif"
for name in semgrep zizmor; do
  echo "$name: $(jq '[.runs[].results | length] | add' "$out/$name.sarif") findings"
done
