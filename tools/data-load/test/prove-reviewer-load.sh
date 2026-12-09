#!/usr/bin/env bash
# Proof of tools/reviewer-load.sh on SYNTHETIC data only. It starts its OWN throwaway postgres:18 container
# (tsr-reviewer-rehearsal, own network, no published port), migrates it with the API's migrate image built from this
# checkout, and removes container, network and volume when it ends. It never touches another database.
# Needs: docker, the parity stack's db up (tools/parity-php/README.md), a tsr-account checkout (TSR_ACCOUNT_DIR),
# and the migrate image: docker build -f hosts/api/Dockerfile --target migrate -t tsr-reviewer-rehearsal-migrate .
# Proves: (a) a target holding one member that is not @demo.invalid is refused and nothing changes; (b) a missing or wrong
# confirmation is refused and nothing changes; (c) a good run loads the cohort with the supplied uid on the reviewer;
# (d) a second run gives the same counts. Prints counts only; the uid is an invented placeholder and is never printed.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cd "$ROOT"

NAME=tsr-reviewer-rehearsal
NET=$NAME-net
IMAGE="${TSR_REHEARSAL_MIGRATE_IMAGE:-tsr-reviewer-rehearsal-migrate}"
UID_VALUE="rehearsal-uid-0001"
export PGPASSWORD=local-only   # the throwaway container's own placeholder
export TSR_DST_CLIENT="docker exec -i -e PGPASSWORD $NAME psql -U tsr -d tsr"
export TSR_REVIEWER_FIREBASE_UID="$UID_VALUE"
LOG="$ROOT/build/reviewer-load-proof.log"
mkdir -p "$ROOT/build"; : > "$LOG"

fail() { echo "PROOF FAILED: $*" >&2; exit 1; }
dst() { $TSR_DST_CLIENT -X -q -At -v ON_ERROR_STOP=1 -f -; }
cleanup() {
  docker rm -f -v "$NAME" > /dev/null 2>&1 || true
  docker network rm "$NET" > /dev/null 2>&1 || true
}
trap cleanup EXIT

# Total rows over the eight domain schemas: a fingerprint that must not change when a run is refused.
total_rows() {
  dst <<'SQL'
select coalesce(sum((xpath('/row/c/text()', query_to_xml(format('select count(*) as c from %I.%I', schemaname, tablename), false, true, '')))[1]::text::bigint), 0)
from pg_tables where schemaname in ('identity','access','membership','platform','content','classes','assessment','notifications') and tablename not like '\_\_%'
SQL
}
# Runs the script; exit code in RC, output (stdout and stderr) in OUT and appended to the log. Arguments: VAR=value pairs added to the environment.
run() {
  RC=0; OUT="$(env "$@" tools/reviewer-load.sh 2>&1)" || RC=$?
  printf '%s\n' "$OUT" >> "$LOG"
}
CONFIRM=tsr

cleanup
echo "--- throwaway PostgreSQL 18 ($NAME), migrated"
docker image inspect "$IMAGE" > /dev/null 2>&1 || fail "image $IMAGE is missing (see the header for the build command)"
docker network create "$NET" > /dev/null
docker run -d --name "$NAME" --network "$NET" -e POSTGRES_DB=tsr -e POSTGRES_USER=tsr -e POSTGRES_PASSWORD=local-only \
  -v "$ROOT/db/init:/docker-entrypoint-initdb.d:ro" postgres:18 > /dev/null
for _ in $(seq 1 60); do
  docker exec "$NAME" pg_isready -U tsr -d tsr > /dev/null 2>&1 && echo "select 1" | dst > /dev/null 2>&1 && break
  sleep 1
done
echo "select 1" | dst > /dev/null || fail "the throwaway database did not start"
docker run --rm --network "$NET" -e ASPNETCORE_ENVIRONMENT=Production \
  -e "TSR_DB=Host=$NAME;Port=5432;Database=tsr;Username=tsr;Password=local-only" "$IMAGE" --migrate > "$LOG.migrate" 2>&1 \
  || fail "the migration failed (see $LOG.migrate)"
[ "$(echo "select count(*) from identity.users" | dst)" = "0" ] || fail "the migrated target holds members"
BASE="$(total_rows)"

echo "--- (a) one member that is not @demo.invalid: refused, nothing changed"
echo "insert into identity.users (token, email) values (777001, 'not.a.demo@example.invalid')" | dst
BEFORE="$(total_rows)"
run TSR_REVIEWER_LOAD_CONFIRM="$CONFIRM"
[ "$RC" != 0 ] || fail "(a) the load ran into a target holding a non-demo member"
grep -q "not @demo.invalid" <<< "$OUT" || fail "(a) refused for another reason"
[ "$(total_rows)" = "$BEFORE" ] || fail "(a) the refused run changed the target"
echo "PASS (a): refused (exit $RC), rows before and after: $BEFORE"
echo "delete from identity.users where token = 777001" | dst
[ "$(total_rows)" = "$BASE" ] || fail "(a) cleanup did not restore the migrated state"

echo "--- (b) no confirmation, a wrong one, and no uid: refused, nothing changed"
run TSR_REVIEWER_LOAD_CONFIRM=
[ "$RC" != 0 ] || fail "(b) it ran with no confirmation"
run TSR_REVIEWER_LOAD_CONFIRM=not-this-database
[ "$RC" != 0 ] || fail "(b) it ran with a wrong confirmation"
grep -q "not the target's database name" <<< "$OUT" || fail "(b) a wrong confirmation was refused for another reason"
run TSR_REVIEWER_LOAD_CONFIRM="$CONFIRM" TSR_REVIEWER_FIREBASE_UID=
[ "$RC" != 0 ] || fail "(b) it ran with no uid"
[ "$(total_rows)" = "$BASE" ] || fail "(b) a refused run changed the target"
echo "PASS (b): three refusals, rows unchanged at $BASE"

echo "--- (c) a good run"
run TSR_REVIEWER_LOAD_CONFIRM="$CONFIRM"
[ "$RC" = 0 ] || { printf '%s\n' "$OUT" >&2; fail "(c) the load failed (exit $RC)"; }
grep -q "$UID_VALUE" <<< "$OUT" && fail "(c) the uid was printed"
grep -q '^RESULT: every exported row was loaded' <<< "$OUT" || fail "(c) the load did not report a complete load"
src() { docker exec -i -e MYSQL_PWD tsr-parity-db-1 mariadb -uroot --batch --skip-column-names tsr_reviewer_load; }
MYSQL_PWD="$(sed -n 's/^PARITY_DB_ROOT_PASSWORD=//p' tools/parity-php/parity.env)"; export MYSQL_PWD
check() { # label, source count SQL (MariaDB), target count SQL (PostgreSQL)
  local want got
  want="$(echo "$2" | src)"; got="$(echo "$3" | dst)"
  printf '  %-34s source %5s  target %5s\n' "$1" "$want" "$got"
  [ "$want" = "$got" ] || fail "(c) $1 differs"
  [ "$want" != 0 ] || fail "(c) $1 is empty on both sides"
}
check "demo members" "select count(*) from users where email like '%@demo.invalid'" "select count(*) from identity.users where email like '%@demo.invalid'"
check "classes AYD1/AYD2" "select count(*) from classes where code in ('AYD1','AYD2')" "select count(*) from classes.classes where code in ('AYD1','AYD2')"
check "class students" "select count(*) from class_students" "select count(*) from classes.class_students"
check "sessions" "select count(*) from class_sessions" "select count(*) from classes.class_sessions"
check "attendance" "select count(*) from class_attendance" "select count(*) from classes.class_attendance"
check "spot quizzes" "select count(*) from spot_quizzes" "select count(*) from assessment.spot_quizzes"
check "spot quiz responses" "select count(*) from spot_quiz_responses" "select count(*) from assessment.spot_quiz_responses"
[ "$(echo "select count(*) from identity.users where email = 'appreview@demo.invalid' and firebase_uid = '$UID_VALUE'" | dst)" = "1" ] \
  || fail "(c) the reviewer's row does not carry the supplied uid"
[ "$(echo "select count(*) from identity.users where firebase_uid is not null" | dst)" = "1" ] || fail "(c) another row carries a uid"
[ "$(echo "select count(*) from identity.users where email like '%@demo.invalid'" | dst)" = "11" ] || fail "(c) expected one teacher and ten students"
echo "PASS (c): cohort loaded, reviewer row carries the supplied uid, counts equal the source"
AFTER_FIRST="$(total_rows)"

echo "--- (d) a second run gives the same counts"
run TSR_REVIEWER_LOAD_CONFIRM="$CONFIRM"
[ "$RC" = 0 ] || { printf '%s\n' "$OUT" >&2; fail "(d) the second run failed (exit $RC)"; }
[ "$(total_rows)" = "$AFTER_FIRST" ] || fail "(d) the totals differ between runs"
[ "$(echo "select count(*) from identity.users where email = 'appreview@demo.invalid' and firebase_uid = '$UID_VALUE'" | dst)" = "1" ] \
  || fail "(d) the reviewer's row does not carry the supplied uid after the second run"
echo "PASS (d): total rows $AFTER_FIRST on both runs"
echo "PROOF OK"
