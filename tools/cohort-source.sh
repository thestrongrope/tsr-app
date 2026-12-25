#!/usr/bin/env bash
# Sourced, not run: the scratch MariaDB source of the reviewer demo cohort, shared by tools/patrol-lane.sh and tools/reviewer-load.sh.
# The cohort is defined ONCE, in db/synthetic/cohort-source/reviewer-demo-cohort.sql (MariaDB SQL, brought from tsr-account). It is applied to a scratch database in
# the synthetic parity MariaDB (schema and reference tables copied from `tsr_synth_s2`), never to `tsr_synth` itself.
# The caller sets SOURCE_DB and runs from the repository root. Prints nothing and holds no secret: the password
# is the throwaway parity stack's local-only one.

# Tables with no member data that the cohort and the app's screens read (levels, syllabus, standard MCQs, lookups).
REFERENCE_TABLES="class_levels genders languages lookups permissions role_permissions interest_options syllabus topics subjects standard_mcqs standard_mcq_questions guides holy_quran tags age_ranges book_chapters"
COHORT_DIR="db/synthetic/cohort-source"
# These migrations are newer than the synthetic copy.
PERSONA_SCHEMA_MIGRATIONS="2026_11_20_token_aliases.sql 2026_11_25_students_link_gender_permissions.sql 2026_11_29_student_claims.sql"

MYSQL_PWD="$(sed -n 's/^PARITY_DB_ROOT_PASSWORD=//p' tools/parity-php/parity.env)"; export MYSQL_PWD
maria() { docker exec -i -e MYSQL_PWD tsr-parity-db-1 mariadb -uroot --init-command="SET max_statement_time=600" "$@"; }
maria_dump() { docker exec -i -e MYSQL_PWD tsr-parity-db-1 mariadb-dump -uroot --single-transaction --skip-comments "$@"; }

build_source() {
  echo "drop database if exists $SOURCE_DB; create database $SOURCE_DB character set utf8mb4 collate utf8mb4_unicode_520_ci;" | maria
  # The copied triggers run as the PHP user, which needs rights on the new database.
  echo "grant all privileges on \`$SOURCE_DB\`.* to 'tsr_user'@'%';" | maria
  maria_dump --no-data tsr_synth_s2 | maria "$SOURCE_DB"
  # tools/data-load needs token_aliases in either mode; the persona fixture also needs the students:link permissions it grants and the claims table it fills.
  local migration
  for migration in $PERSONA_SCHEMA_MIGRATIONS; do maria "$SOURCE_DB" < "$COHORT_DIR/$migration" > /dev/null; done
  # --insert-ignore: a row a migration above already added (a permission the synthetic copy now has too) is not an error.
  # shellcheck disable=SC2086
  maria_dump --no-create-info --insert-ignore tsr_synth_s2 $REFERENCE_TABLES | maria "$SOURCE_DB"
}
