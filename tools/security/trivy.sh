#!/usr/bin/env bash
# Runs Trivy and fails when it finds a high or critical fault that has a fix. Used by .github/workflows/images.yml and security.yml, and by hand.
# Usage: tools/security/trivy.sh <folder> <trivy arguments>
#   The folder is what Trivy may read, as /scan:  tools/security/trivy.sh "$PWD" fs /scan
#   A published image needs no folder of ours:    tools/security/trivy.sh "$(mktemp -d)" image --image-src remote --platform linux/amd64 <image>
# The scanner is a container named by its digest, with nothing but that folder: Trivy's own releases were taken over once (March 2026), and a moved tag
# must not change what runs here. To move to a newer version, change the digest and the version beside it together.
# A fault we accept for now goes in .trivyignore at the repository's root; one in an image of others in outside.trivyignore, beside this file.
set -euo pipefail
TRIVY=aquasec/trivy@sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36 # 0.77.0
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
folder="${1:?usage: trivy.sh <folder> <trivy arguments>}"
shift
command="${1:?usage: trivy.sh <folder> <trivy arguments>}"
shift
docker run --rm -v "$folder:/scan:ro" -v "$ROOT/.trivyignore:/.trivyignore:ro" "$TRIVY" "$command" \
  --quiet --scanners vuln --severity HIGH,CRITICAL --ignore-unfixed --ignorefile /.trivyignore --exit-code 1 --timeout 10m "$@"
