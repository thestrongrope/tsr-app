/*
 * The quiz scoreboard tsr-account's persona fixture does not have, for the Patrol journey persona_super_admin_quiz_stats_test.dart:
 * what a download of the episodes would have left in assessment.quiz_state, so the quiz admin's statistics show a city with members.
 * Two episodes; three invented members (Persona Member, Persona Coordinator, Persona Gents Admin) all of "Mumbai, India",
 * so the stats show one city row "01. Mumbai, India" with 3 members, and opening it lists those three.
 * No winners are seeded. patrol-quiz-winners.sql, loaded after this file, adds the settings, sets quiz day 1 and removes drawn winners.
 * Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL, after the persona load. Invented members only,
 * found by their @demo.invalid email; re-runnable: it replaces only the four documents it names.
 */
WITH m AS (
  SELECT row_number() OVER (ORDER BY email) AS n, token, email
  FROM identity.users
  WHERE email IN ('persona.member@demo.invalid', 'persona.coord@demo.invalid', 'persona.gentsadmin@demo.invalid')
),
docs AS (
  SELECT 'quiz_day' AS name, '2'::jsonb AS document
  UNION ALL
  SELECT 'timestamps', jsonb_build_object('scoreboard_downloaded_at', to_char(now(), 'YYYY-MM-DD HH24:MI:SS'))
  UNION ALL
  SELECT 'scoreboard', jsonb_agg(jsonb_build_array(n, token, 'Persona ' || n, 'Mumbai, India', '10 / 10', '') ORDER BY n) FROM m
  UNION ALL
  SELECT 'participants', jsonb_build_object('1', jsonb_agg(jsonb_build_object('token', token, 'score', '10 / 10') ORDER BY n), '2', '[]'::jsonb) FROM m
)
INSERT INTO assessment.quiz_state (name, document)
SELECT name, document FROM docs WHERE document IS NOT NULL
ON CONFLICT (name) DO UPDATE SET document = excluded.document;
