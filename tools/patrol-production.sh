#!/usr/bin/env bash
# Runs READ-ONLY reviewer journeys of hosts/app against PRODUCTION (https://api.thestrongrope.com, real Firebase sign-in), to
# prove that the store reviewer's account works on the data production holds. Cut-over check 10 (docs/specs/cutover/plan.md).
# Usage: tools/patrol-production.sh [journey names, e.g. reviewer_class_roster_test]     (none: every allowed journey)
#        TSR_PATROL_PLATFORM=ios tools/patrol-production.sh ...
#
# Only the journeys in ALLOWED run, and a journey is added there only after reading that it saves nothing: the other reviewer
# journeys write (account deletion, conduction, feedback, reminders) and must never run on production. Signing in does write a
# little there (the app registers its device); the sending workers are off on production.
# Nothing is reset and no data is loaded: the reviewer cohort must already be on production.
#
# The reviewer's Firebase password is read from a private file outside every repository (TSR_REVIEWER_CREDENTIALS, default
# ~/Projects/tsr-account-keep/files/.secrets/reviewer-credentials.env, setting TSR_REVIEWER_PASSWORD). It is handed to the test build on this machine, which types
# it into the app's login screen; it is never printed, and nothing is set on production or in Firebase.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

die() { echo "patrol-production: $*" >&2; exit 1; }

# Read on 10 Dec 2026, each saves nothing: a class's roster, the read-only student list, the conduction form opened and not
# saved (twice), and moving between tabs.
ALLOWED="reviewer_class_roster_test reviewer_class_students_test reviewer_student_roster_test reviewer_syllabus_topics_test reviewer_tab_memory_test"

is_allowed() {
  local name
  for name in $ALLOWED; do [ "$name" = "$1" ] && return 0; done
  return 1
}

TARGETS=()
if [ $# -eq 0 ]; then
  for name in $ALLOWED; do TARGETS+=("integration_test/journeys/$name.dart"); done
else
  for arg in "$@"; do
    name="$(basename "$arg" .dart)"
    is_allowed "$name" || die "$name is not on the read-only list (allowed: $ALLOWED)"
    TARGETS+=("integration_test/journeys/$name.dart")
  done
fi
for target in "${TARGETS[@]}"; do [ -f "hosts/app/$target" ] || die "no such journey: hosts/app/$target"; done

CREDS="${TSR_REVIEWER_CREDENTIALS:-$HOME/Projects/tsr-account-keep/files/.secrets/reviewer-credentials.env}"
[ -f "$CREDS" ] || die "no reviewer credentials file at $CREDS"
TSR_REVIEWER_PASSWORD="$(sed -n 's/^TSR_REVIEWER_PASSWORD=//p' "$CREDS" | head -1)"
[ -n "$TSR_REVIEWER_PASSWORD" ] || die "TSR_REVIEWER_PASSWORD is not set in $CREDS"
export TSR_REVIEWER_PASSWORD

export TSR_PATROL_PRODUCTION=1
export TSR_PATROL_API_URL="https://api.thestrongrope.com"
echo "patrol-production: ${#TARGETS[@]} read-only journey(s) against $TSR_PATROL_API_URL"
exec tools/patrol/run.sh journeys "${TARGETS[@]}"
