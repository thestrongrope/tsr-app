/*
 * Quizzes of our own for the Patrol journeys persona_*_competition_*_test.dart, one set for each journey, chosen by the psql variable "journey" (the journey file's
 * name). Loaded by tools/patrol-lane.sh reset-personas after patrol-quiz-winners.sql, which deletes all quizzes of our own. Every time is relative to now.
 * Each quiz has three questions whose correct options are 1, 2 and 3. Entries of many members are the persona cohort's members, never typed by a journey.
 * Invented data only.
 */
CREATE FUNCTION pg_temp.quiz(quiz int, title text, state text, start interval, finish interval, prizes text, excluded text[], recent int)
RETURNS void LANGUAGE plpgsql AS $$
DECLARE episode int;
BEGIN
  INSERT INTO assessment.competitions (id, kind, title, series, registration_at, ends_at, leaves_home_at, passing_percent, prizes, excluded_countries,
      recent_winner_episodes, rules_text, state, version, created_at, created_by, updated_at, updated_by, announced_at)
  OVERRIDING SYSTEM VALUE
  VALUES (quiz, 'grand', title, 'Patrol', now() - interval '3 days', now() + finish, now() + finish + interval '2 days', 60, prizes::jsonb, excluded,
      recent, '', state, 1, now(), 900000, now(), 900000, now());
  INSERT INTO assessment.competition_episodes (competition_id, number, starts_at) VALUES (quiz, 1, now() + start) RETURNING id INTO episode;
  INSERT INTO assessment.competition_questions (episode_id, position, text, options, correct_option)
  SELECT episode, n, 'Synthetic question ' || n || '?', jsonb_build_array('Answer A', 'Answer B', 'Answer C'), n FROM generate_series(1, 3) AS n;
END $$;

-- An entry of one member with the first "correct" questions right and the rest wrong.
CREATE FUNCTION pg_temp.entry(quiz int, member int, correct int) RETURNS void LANGUAGE sql AS $$
  INSERT INTO assessment.competition_entries (episode_id, token, answers, correct, questions, entered_at)
  SELECT p.id, member, jsonb_object_agg(q.id, CASE WHEN q.position <= correct THEN q.correct_option ELSE q.correct_option % 3 + 1 END), correct, 3, now()
  FROM assessment.competition_episodes p JOIN assessment.competition_questions q ON q.episode_id = p.id
  WHERE p.competition_id = quiz GROUP BY p.id
$$;

-- Invented members to enter in numbers, numbered; the persona cohort has too few.
INSERT INTO identity.users (token, email)
SELECT 931000 + n, 'patrol.entrant' || n || '@example.invalid' FROM generate_series(1, 30) AS n
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = 931000 + n);
INSERT INTO membership.member_profiles (user_id, name, gender, mobile, city, country)
SELECT u.id, 'Entrant ' || (u.token - 931000), '1', '+91' || u.token, 'Pune', 'India' FROM identity.users u WHERE u.token BETWEEN 931001 AND 931030
ON CONFLICT (user_id) DO NOTHING;
CREATE TEMP VIEW others AS
  SELECT u.token, u.token - 931000 AS n FROM identity.users u WHERE u.token BETWEEN 931001 AND 931030;

CREATE TEMP VIEW member AS SELECT token FROM identity.users WHERE email = 'persona.member@demo.invalid';

SELECT :'journey' = 'persona_super_admin_competition_whole_quiz_test.dart' AS whole,
       :'journey' = 'persona_super_admin_competition_draw_test.dart' AS draw,
       :'journey' = 'persona_member_competition_answer_change_test.dart' AS changed,
       :'journey' = 'persona_member_competition_cannot_win_test.dart' AS cannot,
       :'journey' = 'persona_member_competition_closed_and_resend_test.dart' AS resend,
       :'journey' = 'persona_super_admin_competition_banner_test.dart' AS banner
\gset

\if :whole
  -- Ready and in testing: the admin tries it, clears the test entry and makes it live. The second lacks its registration day and questions.
  SELECT pg_temp.quiz(9001, 'Patrol Grand quiz', 'testing', '-1 hour', '1 day', '[{"label":"First","winners":1},{"label":"Second","winners":1}]', '{}', 2);
  INSERT INTO assessment.competitions (id, kind, title, series, ends_at, passing_percent, prizes, excluded_countries, recent_winner_episodes, rules_text,
      state, version, created_at, created_by, updated_at, updated_by)
  OVERRIDING SYSTEM VALUE
  VALUES (9010, 'grand', 'Patrol unfinished quiz', 'Patrol', now() + interval '2 days', 60, '[{"label":"First","winners":1}]', '{}', 2, '', 'testing', 1, now(), 900000, now(), 900000);
  INSERT INTO assessment.competition_episodes (competition_id, number, starts_at) VALUES (9010, 1, now() + interval '1 day');
  UPDATE assessment.competitions SET announced_at = NULL WHERE id = 9001;
\endif

\if :draw
  -- Ended yesterday's way: 30 members entered, and a second quiz where only two passed for five prizes.
  SELECT pg_temp.quiz(9002, 'Patrol ended quiz', 'live', '-3 hours', '-1 hour', '[{"label":"First","winners":1},{"label":"Second","winners":3},{"label":"Third","winners":5}]', '{}', 0);
  SELECT pg_temp.entry(9002, token, CASE WHEN n % 4 = 0 THEN 1 ELSE 3 END) FROM others WHERE n <= 30;
  SELECT pg_temp.quiz(9003, 'Patrol few winners quiz', 'live', '-3 hours', '-1 hour', '[{"label":"First","winners":5}]', '{}', 0);
  SELECT pg_temp.entry(9003, token, CASE WHEN n <= 2 THEN 3 ELSE 0 END) FROM others WHERE n <= 4;
\endif

\if :changed
  SELECT pg_temp.quiz(9004, 'Patrol open quiz', 'live', '-1 hour', '1 day', '[{"label":"First","winners":1}]', '{}', 2);
  SELECT pg_temp.entry(9004, token, 1) FROM member;
\endif

\if :cannot
  -- The member won an earlier quiz, which has left Home; one open quiz leaves recent winners out, one excludes the member's country.
  SELECT pg_temp.quiz(9005, 'Patrol earlier quiz', 'live', '-9 days', '-8 days', '[{"label":"First","winners":1}]', '{}', 0);
  UPDATE assessment.competitions SET leaves_home_at = now() - interval '7 days' WHERE id = 9005;
  INSERT INTO assessment.competition_winners (competition_id, episode_id, prize, place, token, name, city, drawn_at, drawn_by)
  SELECT 9005, p.id, 1, 1, m.token, 'Persona Member', 'Pune, India', now() - interval '8 days', 900000
  FROM assessment.competition_episodes p, member m WHERE p.competition_id = 9005;
  SELECT pg_temp.quiz(9006, 'Patrol recent winner quiz', 'live', '-1 hour', '1 day', '[{"label":"First","winners":3}]', '{}', 2);
  SELECT pg_temp.entry(9006, token, 3) FROM others WHERE n <= 5;
  SELECT pg_temp.quiz(9007, 'Patrol excluded country quiz', 'live', '-1 hour', '2 days', '[{"label":"First","winners":1}]', '{India}', 0);
\endif

\if :resend
  SELECT pg_temp.quiz(9008, 'Patrol closing quiz', 'live', '-1 hour', '1 day', '[{"label":"First","winners":1}]', '{}', 0);
  SELECT pg_temp.quiz(9009, 'Patrol resend quiz', 'live', '-1 hour', '2 days', '[{"label":"First","winners":1}]', '{}', 0);
\endif

\if :banner
  -- Open and without a banner: the admin gives it one, the member takes it.
  SELECT pg_temp.quiz(9011, 'Patrol banner quiz', 'live', '-1 hour', '1 day', '[{"label":"First","winners":1}]', '{}', 2);
\endif
