#!/usr/bin/env bash
# Looks for secrets in the whole git history and fails on any that .gitleaksignore does not name. It never prints a value.
# A finding that is no secret (a made-up test value, a public key) is added to .gitleaksignore by its fingerprint, with the reason. A real one is
# revoked first: the repository is public, so removing it from the history does not take it back.
set -euo pipefail
GITLEAKS=ghcr.io/gitleaks/gitleaks@sha256:c00b6bd0aeb3071cbcb79009cb16a60dd9e0a7c60e2be9ab65d25e6bc8abbb7f # 8.30.1
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
# The real git folder: in a worktree it is elsewhere, so both are mounted at their own paths.
git_folder="$(cd "$(git rev-parse --git-common-dir)" && pwd)"
docker run --rm -v "$PWD:$PWD:ro" -v "$git_folder:$git_folder:ro" -w "$PWD" \
  -e GIT_CONFIG_COUNT=1 -e GIT_CONFIG_KEY_0=safe.directory -e GIT_CONFIG_VALUE_0='*' \
  "$GITLEAKS" git . --redact --no-banner --verbose
