#!/usr/bin/env bash
# Runs the Patrol journeys of hosts/app against the NEW API on a lane stack: the reviewer journeys
# (hosts/app/integration_test/journeys) or, with the -personas commands, the persona journeys (hosts/app/integration_test/personas).
# Usage: TSR_STACK=n tools/patrol-lane.sh up | reset | run [journey files, relative to hosts/app]
#        TSR_STACK=n tools/patrol-lane.sh up-personas | reset-personas | run-personas [persona journey files...]
#   up     starts lane n (tools/test-stack.sh up), gives its API the real app-version catalog (domains/platform/app_versions.json) (the synthetic
#          contract catalog demands a build the app does not have, so the app would show its update gate), and builds
#          the cohort source.
#          TSR_PATROL_CATALOG=<file, relative to the repo root> at up gives the lane another catalog: the update prompt
#          journeys need db/synthetic/patrol-app-versions.json (an update always waits). Run only those two on such a lane.
#   reset  puts the lane's database back to the reviewer demo cohort and nothing else, and makes sure the reviewer can
#          sign in at the lane's Auth emulator. The runner calls it before every journey.
#   run    calls tools/patrol/run.sh, pointed at the lane (it resets before each journey).
#   The -personas commands do the same for the six personas: the reset adds the persona fixture
#   (persona-cohort-teardown.sql, the reviewer cohort, persona-cohort.sql, all in db/synthetic/cohort-source) and the run calls
#   tools/patrol/run.sh personas. Use a lane of their own (lane 4 by convention), so a persona run and a reviewer run never
#   reset each other; they also have a scratch database each, so both can run at once.
#   The persona lane also runs its own Elasticsearch with the search-feed worker (TSR_LANE_WORKERS=search-feed: the search
#   journeys need an index; no sending worker), and its reset loads the place rows the location journey reads
#   (db/synthetic/patrol-geo.sql) and has the worker rebuild the index from the rows just seeded. It also loads the quiz
#   fixtures: patrol-quiz-stats.sql (a scoreboard) and patrol-quiz-winners.sql (a Mega quiz that can be drawn, nothing drawn),
#   patrol-competition.sql (quizzes of our own for the competition journeys),
#   patrol-matrix-sessions.sql (sessions behind a Student Matrix figure) and patrol-report-rows.sql (a class whose Class summary
#   and Conduction report figures open their rows), patrol-notification-history.sql (sent messages for the send history),
#   patrol-teach-coordinator.sql (a coordinator who also teaches, with a taught and an assigned class),
#   patrol-mcq-after-form.sql (two standard MCQs for the offer after the class form) and, for its journey only,
#   patrol-standard-mcqs.sql (a lesson of the MCQ page in three languages, and one assigned to a reviewer).
#
# The cohort is defined ONCE, in db/synthetic/cohort-source/reviewer-demo-cohort.sql (MariaDB SQL, brought from tsr-account). It is applied to a
# scratch database in the synthetic parity MariaDB (`tsr_patrol`, or `tsr_patrol_personas` for the persona commands; schema
# and reference tables copied from `tsr_synth_s2`), and tools/data-load moves it into the lane's PostgreSQL. Never apply the
# cohort file to `tsr_synth`: it deletes every @demo.invalid member, which is nearly all of the generated data there.
#
# A lane only (TSR_STACK=1..8): the reset TRUNCATES the target, so the default test stack (the Hurl fixtures) and dev are refused.
# Needs: the parity stack's db up with `tsr_synth_s2` built (tools/parity-php/README.md, tools/parity-php/s2-source.sh),
# docker, curl, jq; `run` also needs adb and patrol_cli.
# Sign-in goes through the lane's Auth emulator with a local placeholder password (the reviewer: the one of
# tools/dev-auth/mint-token.sh; the personas: PERSONA_PASSWORD below, on accounts created with the fixed synthetic ids the
# fixture rows carry as firebase_uid): no real Firebase account and no secret is used. Prints no secret and no row value.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
case "${TSR_STACK:-}" in [1-8]) ;; *) echo "patrol-lane: set TSR_STACK to a lane, an integer from 1 to 8" >&2; exit 1 ;; esac
# shellcheck disable=SC1091
. tools/stack-env.sh

USAGE="usage: TSR_STACK=n tools/patrol-lane.sh up|reset|run [journey] (or up-personas|reset-personas|run-personas [journeys])"
COMMAND="${1:?$USAGE}"
COHORT="db/synthetic/cohort-source/reviewer-demo-cohort.sql"
CATALOG="$ROOT/${TSR_PATROL_CATALOG:-domains/platform/app_versions.json}"
PERSONA_TEARDOWN="db/synthetic/cohort-source/persona-cohort-teardown.sql"
PERSONA_SEED="db/synthetic/cohort-source/persona-cohort.sql"
REVIEWER=appreview@demo.invalid
# The eight personas that sign in: persona.<name>@demo.invalid, emulator account id (and firebase_uid) patrol-persona-<name>.
PERSONAS="member coord gentsadmin ladiesadmin superadmin finance ladiesteacher teachcoord"
# Local-only placeholder; it guards accounts of an in-memory emulator on 127.0.0.1.
PERSONA_PASSWORD="patrol-persona-local-only"
EMULATOR="http://127.0.0.1:$TSR_TEST_EMULATOR_PORT/identitytoolkit.googleapis.com/v1"
# The persona commands have a scratch database of their own, so they never collide with a reviewer run on another lane.
PERSONA_MODE=0
SOURCE_DB=tsr_patrol
case "$COMMAND" in *-personas|enrol-token|link-token) PERSONA_MODE=1; SOURCE_DB=tsr_patrol_personas ;; esac
VARS="$TSR_TEST_VARS_DIR/patrol-reviewer.vars"
PATROL_GEO="db/synthetic/patrol-geo.sql"
PATROL_PARENT_LINKS="db/synthetic/patrol-parent-links.sql"
PATROL_QUIZ_STATS="db/synthetic/patrol-quiz-stats.sql"
PATROL_QUIZ_WINNERS="db/synthetic/patrol-quiz-winners.sql"
PATROL_COMPETITION="db/synthetic/patrol-competition.sql"
PATROL_EXTRA_STUDENTS="db/synthetic/patrol-extra-students.sql"
PATROL_JOIN_CLASS="db/synthetic/patrol-join-class.sql"
PATROL_TEACHER_CLASS="db/synthetic/patrol-teacher-class.sql"
PATROL_DEC21_PIECES="db/synthetic/patrol-dec-21-pieces.sql"
PATROL_MISSING_DETAILS="db/synthetic/patrol-missing-details.sql"
PATROL_SYLLABUS_COPIES="db/synthetic/patrol-syllabus-copies.sql"
PATROL_MCQ_ANSWERS="db/synthetic/patrol-mcq-answers.sql"
PATROL_TEACHER_REMINDERS="db/synthetic/patrol-teacher-reminders.sql"
PATROL_EVENT_CALENDAR="db/synthetic/patrol-event-calendar.sql"
PATROL_MATRIX_SESSIONS="db/synthetic/patrol-matrix-sessions.sql"
PATROL_REPORT_ROWS="db/synthetic/patrol-report-rows.sql"
PATROL_NOTIFICATION_HISTORY="db/synthetic/patrol-notification-history.sql"
PATROL_TEACH_COORDINATOR="db/synthetic/patrol-teach-coordinator.sql"
PATROL_MCQ_AFTER_FORM="db/synthetic/patrol-mcq-after-form.sql"
PATROL_STANDARD_MCQS="db/synthetic/patrol-standard-mcqs.sql"
PATROL_TEAMS="db/synthetic/patrol-teams.sql"
FEED_WAIT_SECONDS=90

# shellcheck disable=SC1091
. tools/cohort-source.sh   # MYSQL_PWD, maria, maria_dump, build_source (shared with tools/reviewer-load.sh)

require_files() {
  [ -f "$COHORT" ] || { echo "patrol-lane: cohort file not found: $COHORT" >&2; exit 1; }
  [ -f "$CATALOG" ] || { echo "patrol-lane: app-version catalog not found: $CATALOG" >&2; exit 1; }
  [ "$PERSONA_MODE" = 0 ] && return
  [ -f "$PERSONA_TEARDOWN" ] || { echo "patrol-lane: persona teardown not found: $PERSONA_TEARDOWN" >&2; exit 1; }
  [ -f "$PERSONA_SEED" ] || { echo "patrol-lane: persona fixture not found: $PERSONA_SEED" >&2; exit 1; }
}

# The persona fixture, in the order PHP's own runner applied it: its teardown first (the cohort reset
# deletes @demo.invalid users but not the persona classes or rule), then the cohort, then the personas with their uids.
seed_personas() {
  local name
  maria "$SOURCE_DB" < "$PERSONA_TEARDOWN" > /dev/null
  maria "$SOURCE_DB" < "$COHORT" > /dev/null
  {
    for name in $PERSONAS; do printf "SET @uid_%s := 'patrol-persona-%s';\n" "$name" "$name"; done
    # The fixture numbers its invented members from MAX(token) of the copy (about 1000). The load guard accepts a
    # <token>@thestrongrope.com placeholder only from token 900000 up, so start the numbering there.
    sed 's/^SET @base := (SELECT MAX(token) FROM users);$/SET @base := (SELECT GREATEST(MAX(token), 899990) FROM users);/' "$PERSONA_SEED"
  } | maria "$SOURCE_DB" > /dev/null
  # The fixture gives the ladies teacher (a plain member who teaches AYP1, holds no reports:read) no sign-in; give her the fixed id.
  echo "UPDATE users SET firebase_uid = 'patrol-persona-ladiesteacher' WHERE email = 'persona.ladiesteacher@demo.invalid'" | maria "$SOURCE_DB" > /dev/null
}

# tools/data-load does not move student_claims yet (classes/capabilities/claim-link.md), so the fixture's claim rows are
# copied from the scratch source into the lane's table. Codes are 32 hex and ids are numbers: nothing else reaches the SQL.
load_claims() {
  local code extra by status expires created
  echo "delete from classes.student_claims" | $TSR_DST_CLIENT -X -q -v ON_ERROR_STOP=1 > /dev/null
  echo "select code, extra_token, created_by, status, unix_timestamp(expires_at), unix_timestamp(created_at) from student_claims" \
    | maria -N -B "$SOURCE_DB" | while IFS=$'\t' read -r code extra by status expires created; do
      echo "insert into classes.student_claims (code, extra_token, created_by, status, expires_at, created_at, updated_at)
            values ('$code', $extra, $by, '$status', to_timestamp($expires), to_timestamp($created), to_timestamp($created))" \
        | $TSR_DST_CLIENT -X -q -v ON_ERROR_STOP=1 > /dev/null
    done
}

# The demo class AYD1 is an Ammar class (level 4) and the synthetic copy has no English guide for that level, so the guide
# journey would find no guide and no Translate button. A fixed placeholder, added only when the level has none.
load_patrol_guide() {
  echo "insert into classes.guides (level_id, language_id, guide) values (4, 1, '<p>Patrol placeholder guide for Ammar.</p>') on conflict (level_id, language_id) do nothing" \
    | docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr > /dev/null
}

# The fixture has one ladies class (AYP1). With one class the app opens its dashboard directly, and the ladies-admin journey
# waits for the grouped list ("Managing"), which needs two. A copy of AYP1 as AYX3 (the runner's probe pins the AYD and AYP codes each persona sees), with no join link and no students.
load_patrol_ladies_class() {
  echo "insert into classes.classes (code, name, language_id, class_level_id, started_on, teacher, gender, format, city, country, status, created_by)
        select 'AYX3', 'AMMAR LADIES DISPOSABLE', language_id, class_level_id, started_on, teacher, gender, format, city, country, status, created_by
        from classes.classes where code = 'AYP1' and not exists (select 1 from classes.classes where code = 'AYX3')" \
    | docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr > /dev/null
}

# Emulator accounts live in memory: this creates each persona's when it is missing, with the id its row carries, and
# proves the sign-in answers that id (an account left with another id would sign in as nobody).
ensure_persona_accounts() {
  local name body got
  for name in $PERSONAS; do
    body="$(jq -n --arg id "patrol-persona-$name" --arg e "persona.$name@demo.invalid" --arg p "$PERSONA_PASSWORD" \
      '{localId:$id,email:$e,password:$p,emailVerified:true,returnSecureToken:true}')"
    # An existing account answers 400, which is fine: the sign-in below is the check.
    printf '%s' "$body" | curl -sS --max-time 10 -o /dev/null -X POST "$EMULATOR/projects/demo-tsr-app/accounts" \
      -H 'Authorization: Bearer owner' -H 'Content-Type: application/json' --data-binary @-
    got="$(printf '%s' "$body" | jq 'del(.localId)' | curl -sS --max-time 10 -X POST "$EMULATOR/accounts:signInWithPassword?key=local" \
      -H 'Content-Type: application/json' --data-binary @- | jq -r '.localId // empty')"
    [ "$got" = "patrol-persona-$name" ] \
      || { echo "patrol-lane: persona $name cannot sign in at the lane's Auth emulator with its fixed id" >&2; exit 1; }
  done
}

# India and the three postal codes the location journey types; the load leaves the geo tables alone, so they keep the seed's rows too.
load_patrol_geo() {
  { echo "set search_path = platform, public;"; cat "$PATROL_GEO"; } \
    | docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr > /dev/null
}

# Two parent links of one invented child (an active one to revoke, a revoked one) for the staff parent links journey.
load_patrol_parent_links() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_PARENT_LINKS" > /dev/null
}

# A scoreboard of three invented members of one city (and no winners), for the quiz statistics journey.
load_patrol_quiz_stats() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_QUIZ_STATS" > /dev/null
}

# A drawable quiz with nothing drawn (after the stats load: it sets quiz_day).
load_patrol_quiz_winners() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_QUIZ_WINNERS" > /dev/null
  # Only the quiz sign-in journey starts signed out, and a UAT quiz is hidden from a guest.
  if [ "${TSR_PATROL_JOURNEY:-}" = persona_member_quiz_sign_in_test.dart ]; then
    echo "update assessment.quiz_state set document = jsonb_set(document, '{mode}', '\"Live\"') where name = 'settings'" \
      | docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr > /dev/null
  fi
}

# Quizzes of our own for the competition journey about to run (none for another), after the winners load, which deletes them all.
load_patrol_competition() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -v journey="${TSR_PATROL_JOURNEY:-none}" -U tsr -d tsr < "$PATROL_COMPETITION" > /dev/null
}

# One dedicated class holding legacy extra-student text (code XST1), for the extra-students migration journey.
load_patrol_extra_students() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_EXTRA_STUDENTS" > /dev/null
}

# One dedicated open gents class with a join link (code JIN1), for the join-in-the-app journey.
load_patrol_join_class() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_JOIN_CLASS" > /dev/null
}

# One dedicated gents class (code PFC1) taught by the persona gents admin: pending forms, an MCQ two students have not all attempted.
load_patrol_teacher_reminders() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_TEACHER_REMINDERS" > /dev/null
}

# One dedicated gents class (code MSC1) taught by the persona gents admin, with a published MCQ the persona member answered.
load_patrol_mcq_answers() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_MCQ_ANSWERS" > /dev/null
}

# Three gents classes (RTM1, RTS1, RDC1) taught by the persona ladies teacher, for the journeys of the app pieces of 19 to 21 Dec 2026.
load_patrol_dec21_pieces() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_DEC21_PIECES" > /dev/null
}

# One gents class (MDC1) with no start date and no city, for the Classes with missing details journey (issue 389).
load_patrol_missing_details() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_MISSING_DETAILS" > /dev/null
}

# A syllabus item and a handler of hard copy requests, for the hard copies journey only: it gives a persona a right (issue 400).
load_patrol_syllabus_copies() {
  [ "${TSR_PATROL_JOURNEY:-}" = persona_ladies_teacher_hard_copies_test.dart ] || return 0
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_SYLLABUS_COPIES" > /dev/null
}

# Two invented teams and a group of them, for the My teams, meetings and meetings report journeys only (issue 200): the persona member is in them, and stands in for one coordinator.
load_patrol_teams() {
  case "${TSR_PATROL_JOURNEY:-}" in persona_member_my_teams_test.dart | persona_coordinator_meetings_test.dart | persona_super_admin_meetings_report_test.dart) ;; *) return 0 ;; esac
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_TEAMS" > /dev/null
}

# The invented event calendar, for the event calendar journey (issue 407).
load_patrol_event_calendar() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_EVENT_CALENDAR" > /dev/null
}

# One dedicated gents class (code HTC1) taught by the persona gents admin, for the Home classes journey.
load_patrol_teacher_class() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_TEACHER_CLASS" > /dev/null
}

# Sessions of AYP1 with its student's attendance, for the teacher's Student Matrix journey (issue 416).
load_patrol_matrix_sessions() {
  # The MCQ journey saves AYP1's form for its last class day, which one of these sessions fills on some days of the week.
  [ "${TSR_PATROL_JOURNEY:-}" != persona_ladies_teacher_mcq_after_form_test.dart ] || return 0
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_MATRIX_SESSIONS" > /dev/null
}

# One dedicated gents class (code RRW1) with sessions, for the class figures journey (issue 416).
load_patrol_report_rows() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_REPORT_ROWS" > /dev/null
}

# Two sent notifications that once stopped the send history from loading, for the send history journey.
load_patrol_notification_history() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_NOTIFICATION_HISTORY" > /dev/null
}

# The two standard MCQs the class form's offer journey picks from.
load_patrol_mcq_after_form() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_MCQ_AFTER_FORM" > /dev/null
}

# A lesson in three languages, a class to offer it to and a reviewer of one language, for the two MCQ page journeys only (issue 648).
load_patrol_standard_mcqs() {
  case "${TSR_PATROL_JOURNEY:-}" in
    persona_super_admin_standard_mcqs_test.dart | persona_reviewer_mcqs_test.dart) ;;
    *) return 0 ;;
  esac
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_STANDARD_MCQS" > /dev/null
}

# The persona coordinator who also teaches, with one taught and one assigned class (issue 542).
load_patrol_teach_coordinator() {
  docker exec -i "$TSR_TEST_PROJECT-db-1" psql -X -q -v ON_ERROR_STOP=1 -U tsr -d tsr < "$PATROL_TEACH_COORDINATOR" > /dev/null
}

# The search-feed worker reconciles the whole index when it starts (then every 10 minutes): start it again and wait for its line,
# so the index holds exactly the rows just seeded (as tools/contract-edge.sh does on the default test stack).
refresh_search_index() {
  local workers="$TSR_TEST_PROJECT-workers-1" since fed=0
  docker inspect "$workers" > /dev/null 2>&1 \
    || { echo "patrol-lane: lane $TSR_STACK has no workers container; run: TSR_STACK=$TSR_STACK tools/patrol-lane.sh up-personas" >&2; exit 1; }
  since="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  docker restart "$workers" > /dev/null
  for _ in $(seq 1 "$FEED_WAIT_SECONDS"); do
    if docker logs --since "$since" "$workers" 2>&1 | grep -q "Search feed: upserted"; then fed=1; break; fi
    sleep 1
  done
  [ "$fed" = 1 ] || { echo "patrol-lane: the search-feed worker did not rebuild the index within $FEED_WAIT_SECONDS seconds" >&2; exit 1; }
}

case "$COMMAND" in
  up|up-personas)
    require_files
    # Only the persona lane gets Elasticsearch and the search-feed worker (its four search journeys need an index).
    if [ "$PERSONA_MODE" = 1 ]; then TSR_LANE_WORKERS=search-feed tools/test-stack.sh up; else tools/test-stack.sh up; fi
    PATROL_OVERRIDE="$TSR_TEST_VARS_DIR/patrol.override.yml"
    cat > "$PATROL_OVERRIDE" <<YML
# Generated by tools/patrol-lane.sh: the Patrol lane reads the real app-version catalog, not the synthetic contract one.
services:
  api:
    # A public web base, so the links the API builds from it exist (a class's joinUrl: without it the app hides Share Join Link).
    environment:
      TSR_PUBLIC_WEB_BASE: https://patrol.example.invalid
    volumes: !override
      - $CATALOG:/etc/tsr/app_versions.json:ro
YML
    docker compose -p "$TSR_TEST_PROJECT" -f docker-compose.dev.yml -f "$TSR_TEST_VARS_DIR/compose.override.yml" -f "$PATROL_OVERRIDE" up -d --no-deps api
    # nginx keeps the address of the API container it started with.
    docker compose -p "$TSR_TEST_PROJECT" -f docker-compose.dev.yml -f "$TSR_TEST_VARS_DIR/compose.override.yml" restart gateway > /dev/null
    build_source
    echo "patrol lane $TSR_STACK is up on $TSR_TEST_BASE_URL; next: TSR_STACK=$TSR_STACK tools/patrol-lane.sh ${COMMAND/up/run}"
    ;;
  reset|reset-personas)
    require_files
    echo "select 1 from information_schema.schemata where schema_name = '$SOURCE_DB'" | maria -N -B | grep -q 1 \
      || { echo "patrol-lane: scratch source $SOURCE_DB is missing; run: TSR_STACK=$TSR_STACK tools/patrol-lane.sh ${COMMAND/reset/up}" >&2; exit 1; }
    # Re-runnable by design: it drops the cohort and rebuilds it (its dates are relative to today).
    if [ "$PERSONA_MODE" = 1 ]; then seed_personas; else maria "$SOURCE_DB" < "$COHORT" > /dev/null; fi
    export TSR_SRC_CLIENT="docker exec -i -e MYSQL_PWD tsr-parity-db-1 mariadb -uroot $SOURCE_DB"
    # docker exec, not "docker compose exec": the load calls the client some hundreds of times, and compose adds about a second to each.
    export TSR_DST_CLIENT="docker exec -i $TSR_TEST_PROJECT-db-1 psql -U tsr -d tsr"
    tools/data-load/test/require-synthetic.sh
    # A run that was interrupted leaves the staging schema behind, and the next load refuses to start while it exists.
    echo "set client_min_messages = warning; drop schema if exists staging cascade" | $TSR_DST_CLIENT -X -q -v ON_ERROR_STOP=1 > /dev/null
    tools/data-load/load.sh --truncate --yes-truncate tsr | grep '^RESULT'
    # Emulator accounts live in memory: this creates the reviewer's when it is missing, and proves the sign-in works.
    TSR_EMULATOR_PORT="$TSR_TEST_EMULATOR_PORT" tools/dev-auth/mint-token.sh "$REVIEWER" "$VARS" > /dev/null
    if [ "$PERSONA_MODE" = 0 ]; then echo "patrol lane $TSR_STACK reset to the demo cohort"; exit 0; fi
    load_claims
    load_patrol_guide
    load_patrol_ladies_class
    load_patrol_geo
    load_patrol_parent_links
    load_patrol_quiz_stats
    load_patrol_quiz_winners
    load_patrol_competition
    load_patrol_extra_students
    load_patrol_join_class
    # Home lists taught classes newest id first, and the Home classes journey expects HTC1 first: load HTC1 last.
    load_patrol_teacher_reminders
    load_patrol_mcq_answers
    load_patrol_dec21_pieces
    load_patrol_missing_details
    load_patrol_syllabus_copies
    load_patrol_teams
    load_patrol_report_rows
    load_patrol_notification_history
    load_patrol_teach_coordinator
    load_patrol_mcq_after_form
    load_patrol_standard_mcqs
    load_patrol_teacher_class
    load_patrol_event_calendar
    load_patrol_matrix_sessions
    refresh_search_index
    ensure_persona_accounts
    echo "patrol lane $TSR_STACK reset to the demo cohort and the personas"
    ;;
  run)
    require_files
    [ -f "$VARS" ] || "$0" reset
    TSR_REVIEWER_PASSWORD="$(sed -n 's/^emulator_password=//p' "$VARS")"; export TSR_REVIEWER_PASSWORD
    export TSR_PATROL_API_URL="http://127.0.0.1:$TSR_TEST_GATEWAY_PORT"
    export TSR_PATROL_AUTH_EMULATOR_PORT="$TSR_TEST_EMULATOR_PORT"
    export TSR_PATROL_RESET_CMD="$ROOT/tools/patrol-lane.sh reset"
    shift
    exec tools/patrol/run.sh journeys "$@"
    ;;
  run-personas)
    require_files
    export TSR_PERSONA_PASSWORD="$PERSONA_PASSWORD"
    export TSR_PATROL_API_URL="http://127.0.0.1:$TSR_TEST_GATEWAY_PORT"
    export TSR_PATROL_AUTH_EMULATOR_PORT="$TSR_TEST_EMULATOR_PORT"
    # The whole per-journey setup: teardown, cohort, personas, load into the lane, emulator accounts.
    export TSR_PATROL_RESET_CMD="$ROOT/tools/patrol-lane.sh reset-personas"
    export TSR_PATROL_ENROL_TOKEN_CMD="$ROOT/tools/patrol-lane.sh enrol-token"
    export TSR_PATROL_LINK_TOKEN_CMD="$ROOT/tools/patrol-lane.sh link-token"
    shift
    exec tools/patrol/run.sh personas "$@"
    ;;
  enrol-token)
    # For tools/patrol/run.sh only (it hands the number to the enrol-by-token journey): the invented registrant's token.
    echo "select token from users where email = 'persona-reg.gentsplace@demo.invalid'" | maria -N -B "$SOURCE_DB"
    ;;
  link-token)
    # For tools/patrol/run.sh only: the token of the member the link-student journey links to; nothing when the fixture has none.
    echo "select token from users where email = 'persona-link.member@demo.invalid'" | maria -N -B "$SOURCE_DB"
    ;;
  *) echo "$USAGE" >&2; exit 1 ;;
esac
