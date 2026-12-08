#!/usr/bin/env bash
# Run the Hurl contract file of GET /reports/missing-conduction (domains/classes/spec/tests/report-missing-conduction.hurl) against the new API.
# Usage: tools/contract-missing-conduction.sh test [--prepare] [extra hurl args]
#   test       the new API on the synthetic TEST stack (TSR_STACK=n: tools/test-stack.sh up); never the dev stack (real data)
#   --prepare  load the fixtures and stop
# New API only: PHP's synthetic copy has no report key, so there is no parity side. Loads db/synthetic/missing-conduction-fixtures.sql (tokens 935011 and 935012, classes 99201 to 99203), reset on every run.
# The key is the synthetic value of TSR_REPORT_API_KEY in docker-compose.test.yml (read from there, so there is one copy). Only the tsr-app-test-<n> projects are touched. Needs docker and hurl. Prints no secret.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SIDE="${1:?usage: contract-missing-conduction.sh test [--prepare] [hurl args]}"
shift || true
cd "$ROOT"
# shellcheck disable=SC1091
. tools/stack-env.sh

[ "$SIDE" = "test" ] || { echo "side must be test (the new API only)" >&2; exit 1; }

PREPARE_ONLY=0
if [ "${1:-}" = "--prepare" ]; then
  PREPARE_ONLY=1
  shift
fi

KEY="$(sed -n 's/^ *TSR_REPORT_API_KEY: *//p' docker-compose.test.yml | head -1)"
[ -n "$KEY" ] || { echo "TSR_REPORT_API_KEY is not set in docker-compose.test.yml" >&2; exit 1; }

"$ROOT/tools/require-synthetic-stack.sh" "$TSR_TEST_PROJECT"
docker compose -p "$TSR_TEST_PROJECT" -f docker-compose.dev.yml exec -T db psql -v ON_ERROR_STOP=1 -q -t -A -U tsr -d tsr > /dev/null < db/synthetic/missing-conduction-fixtures.sql
echo "missing-conduction fixtures loaded on $TSR_TEST_PROJECT"

if [ "$PREPARE_ONLY" = 1 ]; then
  exit 0
fi

hurl --test --variable "base_url=$TSR_TEST_BASE_URL" --variable "report_key=$KEY" "$@" domains/classes/spec/tests/report-missing-conduction.hurl
