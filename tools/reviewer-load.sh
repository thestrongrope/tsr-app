#!/usr/bin/env bash
# Puts the store reviewer's data set (tsr-account's reviewer demo cohort: one invented teacher, ten invented students, classes
# AYD1 and AYD2, all @demo.invalid) into a PostgreSQL that holds the migrated schemas and no members, so a reviewer can sign in
# to the app and walk it. Cut-over check 10 (docs/specs/cutover/plan.md). It TRUNCATES the target's load tables first
# (tools/data-load/load.sh --truncate), so every guard below runs before anything is written.
#
# Usage (from the repository root; the synthetic parity stack's db must be up, as for tools/patrol-lane.sh):
#   TSR_DST_CLIENT="<psql client command: host, user and database inside it>" \
#   TSR_REVIEWER_LOAD_CONFIRM=<the target's database name> \
#   TSR_REVIEWER_FIREBASE_UID=<the uid of the reviewer's real Firebase account> \
#   PGPASSWORD=... tools/reviewer-load.sh
# The target is given the way tools/data-load/load.sh takes it: a psql client COMMAND. For a database in a container on a server:
#   TSR_DST_CLIENT="ssh <server> docker exec -i <postgres container> psql -U <user> -d <database>"   (or a local `docker exec -i ...`, or `psql -h ... -U ... -d ...`)
# Pass a password as a variable NAME that the client reads (PGPASSWORD; with docker exec: `-e PGPASSWORD`), never as an argument.
#
# Refuses (exit 1, nothing written) when: a setting is missing; TSR_REVIEWER_LOAD_CONFIRM is not the target's database name;
# the target is not migrated; or it holds any identity.users row whose email does not end in @demo.invalid (a count is printed, never a value).
# The reviewer's real Firebase uid is written to the one row of appreview@demo.invalid after the load; it is read from the environment
# only: not printed, not written to a file. Re-runnable: a second run empties the load tables and loads the same cohort again.
# Needs: docker (the parity MariaDB), a tsr-account checkout (TSR_ACCOUNT_DIR, default ~/Projects/tsr-account), and psql or its container.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

die() { echo "reviewer-load: $*" >&2; exit 1; }

[ -n "${TSR_DST_CLIENT:-}" ] || die "set TSR_DST_CLIENT (the psql client command of the target); there is no default"
[ -n "${TSR_REVIEWER_LOAD_CONFIRM:-}" ] || die "set TSR_REVIEWER_LOAD_CONFIRM to the target's database name: the load empties the target's tables first"
[ -n "${TSR_REVIEWER_FIREBASE_UID:-}" ] || die "set TSR_REVIEWER_FIREBASE_UID (the uid of the reviewer's Firebase account)"
[[ "$TSR_REVIEWER_FIREBASE_UID" =~ ^[A-Za-z0-9_-]{1,128}$ ]] || die "TSR_REVIEWER_FIREBASE_UID is not a Firebase uid (1 to 128 letters, digits, - or _)"

ACCOUNT_DIR="${TSR_ACCOUNT_DIR:-$HOME/Projects/tsr-account}"
COHORT="$ACCOUNT_DIR/migrations/2026_09_06_reviewer_demo_cohort.sql"
[ -f "$COHORT" ] || die "cohort file not found: $COHORT (set TSR_ACCOUNT_DIR)"
SOURCE_DB=tsr_reviewer_load
REVIEWER=appreview@demo.invalid

dst() { # SQL on stdin; the client command is split into words on purpose
  # shellcheck disable=SC2086
  PGCONNECT_TIMEOUT=20 $TSR_DST_CLIENT -X -q -At -v ON_ERROR_STOP=1 -f -
}

# --- Guards: read-only, before anything is written.
DB="$(echo "select current_database()" | dst)" || die "cannot run the target client (is psql there, and PGPASSWORD set?)"
[ "$DB" = "$TSR_REVIEWER_LOAD_CONFIRM" ] || die "TSR_REVIEWER_LOAD_CONFIRM is not the target's database name; refusing"
[ "$(echo "select to_regclass('identity.users') is not null" | dst)" = "t" ] || die "the target has no identity.users table: run the API's --migrate first; refusing"
OTHERS="$(echo "select count(*) from identity.users where email is null or email not ilike '%@demo.invalid'" | dst)"
[[ "$OTHERS" =~ ^[0-9]+$ ]] || die "unexpected answer from the target; refusing"
[ "$OTHERS" = "0" ] || die "the target holds $OTHERS member row(s) whose email is not @demo.invalid; the load would empty them. Refusing, nothing changed."

# --- The cohort, built in the scratch MariaDB as the Patrol lane does.
# shellcheck disable=SC1091
. tools/cohort-source.sh
echo "--- building the cohort in the scratch source $SOURCE_DB"
build_source
maria "$SOURCE_DB" < "$COHORT" > /dev/null

# --- The load (it analyses the target when it is done; the report is under build/data-load).
echo "--- loading into database $DB"
export TSR_SRC_CLIENT="docker exec -i -e MYSQL_PWD tsr-parity-db-1 mariadb -uroot $SOURCE_DB"
export TSR_DST_CLIENT
tools/data-load/load.sh --truncate --yes-truncate "$DB" | grep '^RESULT'

# --- The reviewer signs in through the real Firebase account: its uid goes on the reviewer's row (and nowhere else).
UPDATED="$(printf "with u as (update identity.users set firebase_uid = '%s' where email = '%s' returning 1) select count(*) from u" \
  "$TSR_REVIEWER_FIREBASE_UID" "$REVIEWER" | dst)" || die "could not set the reviewer's Firebase uid (is it already on another row?)"
[ "$UPDATED" = "1" ] || die "expected one reviewer row, found $UPDATED"

# --- Summary: counts only.
echo "--- summary (counts only)"
dst <<'SQL'
select format('%-14s tables %3s  with rows %3s  rows %8s', s, count(*), count(*) filter (where n > 0), sum(n))
from (select schemaname as s, (xpath('/row/c/text()', query_to_xml(format('select count(*) as c from %I.%I', schemaname, tablename), false, true, '')))[1]::text::bigint as n
      from pg_tables where schemaname in ('identity','access','membership','platform','content','classes','assessment','notifications')
        and tablename not like '\_\_%') t
group by s order by s;
select format('reviewer rows %s, with a Firebase uid %s; demo classes %s; demo members %s',
  (select count(*) from identity.users where email = 'appreview@demo.invalid'),
  (select count(*) from identity.users where email = 'appreview@demo.invalid' and firebase_uid is not null),
  (select count(*) from classes.classes where code like 'AYD%'),
  (select count(*) from identity.users where email like '%@demo.invalid'));
SQL
echo "reviewer-load: done. The reviewer signs in as $REVIEWER; the Firebase account must carry that address."
