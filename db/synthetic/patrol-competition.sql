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

-- A Mega quiz of one episode for each start; the first "asked" episodes have three questions, the others none.
CREATE FUNCTION pg_temp.mega(quiz int, title text, state text, starts interval[], asked int, minimum int) RETURNS void LANGUAGE plpgsql AS $$
DECLARE episode int;
BEGIN
  INSERT INTO assessment.competitions (id, kind, title, series, registration_at, ends_at, leaves_home_at, passing_percent, prizes, excluded_countries,
      minimum_episodes, recent_winner_episodes, rules_text, state, version, created_at, created_by, updated_at, updated_by, announced_at)
  OVERRIDING SYSTEM VALUE
  VALUES (quiz, 'mega', title, 'Patrol', now() - interval '3 days', now() + interval '2 days', now() + interval '4 days', 60,
      '[{"label":"Daily","winners":1}]', '{}', minimum, 0, '', state, 1, now(), 900000, now(), 900000, now());
  FOR number IN 1..cardinality(starts) LOOP
    INSERT INTO assessment.competition_episodes (competition_id, number, starts_at) VALUES (quiz, number, now() + starts[number]) RETURNING id INTO episode;
    INSERT INTO assessment.competition_questions (episode_id, position, text, options, correct_option)
    SELECT episode, n, 'Synthetic question ' || n || '?', jsonb_build_array('Answer A', 'Answer B', 'Answer C'), n
    FROM generate_series(1, 3) AS n WHERE number <= asked;
  END LOOP;
END $$;

-- An entry of one member to one episode, all three answers right.
CREATE FUNCTION pg_temp.passed(quiz int, episode int, member int) RETURNS void LANGUAGE sql AS $$
  INSERT INTO assessment.competition_entries (episode_id, token, answers, correct, questions, entered_at)
  SELECT p.id, member, jsonb_object_agg(q.id, q.correct_option), 3, 3, now()
  FROM assessment.competition_episodes p JOIN assessment.competition_questions q ON q.episode_id = p.id
  WHERE p.competition_id = quiz AND p.number = episode GROUP BY p.id
$$;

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
-- Entrants 1 to 5 are TSR students: enrolled in an invented class.
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'PQZ1');
DELETE FROM classes.classes WHERE code = 'PQZ1';
INSERT INTO classes.classes (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) + 1 FROM classes.classes), 'PQZ1', 1, 'QUIZ DEMO', 4, current_date - 90, 900000, 1, 'Online', 'Nashik', 'India', 'Demo Hall', 'A';
INSERT INTO classes.class_students (class_id, token_no, joined_on, status)
SELECT c.id, 931000 + n, current_date - 30, 'A' FROM classes.classes c, generate_series(1, 5) AS n WHERE c.code = 'PQZ1';
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), (SELECT max(id) FROM classes.classes));
DROP TRIGGER IF EXISTS patrol_mega_entrants ON assessment.competitions;
CREATE TEMP VIEW others AS
  SELECT u.token, u.token - 931000 AS n FROM identity.users u WHERE u.token BETWEEN 931001 AND 931030;

CREATE TEMP VIEW member AS SELECT token FROM identity.users WHERE email = 'persona.member@demo.invalid';

SELECT :'journey' = 'persona_super_admin_competition_whole_quiz_test.dart' AS whole,
       :'journey' = 'persona_super_admin_competition_draw_test.dart' AS draw,
       :'journey' = 'persona_member_competition_answer_change_test.dart' AS changed,
       :'journey' = 'persona_member_competition_cannot_win_test.dart' AS cannot,
       :'journey' = 'persona_member_competition_closed_and_resend_test.dart' AS resend,
       :'journey' = 'persona_super_admin_competition_banner_test.dart' AS banner,
       :'journey' = 'persona_super_admin_competition_mega_quiz_test.dart' AS mega,
       :'journey' = 'persona_super_admin_competition_mega_draw_test.dart' AS megadraw,
       :'journey' = 'persona_member_competition_mega_catch_up_test.dart' AS catchup,
       :'journey' = 'persona_super_admin_competition_close_entries_test.dart' AS closing,
       :'journey' = 'persona_super_admin_competition_themes_test.dart' AS themes,
       :'journey' = 'persona_super_admin_competition_publish_test.dart' AS publishing,
       :'journey' = 'persona_super_admin_competition_sandbox_test.dart' AS sandbox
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

\if :mega
  -- Ready and in testing: the admin tries it, clears the test entry, sets the later starts and makes it live. No other
  -- member can enter for the journey, so five invented students have passed every episode the moment it goes live.
  SELECT pg_temp.mega(9020, 'Patrol Mega quiz', 'testing', ARRAY['-1 hour', '1 day', '1 day 1 hour']::interval[], 3, 2);
  UPDATE assessment.competitions SET announced_at = NULL WHERE id = 9020;
  CREATE OR REPLACE FUNCTION public.patrol_mega_entrants() RETURNS trigger LANGUAGE plpgsql AS $f$
  BEGIN
    INSERT INTO assessment.competition_entries (episode_id, token, answers, correct, questions, entered_at)
    SELECT p.id, 931000 + n, jsonb_object_agg(q.id, q.correct_option), 3, 3, now()
    FROM assessment.competition_episodes p JOIN assessment.competition_questions q ON q.episode_id = p.id, generate_series(1, 5) AS n
    WHERE p.competition_id = NEW.id GROUP BY p.id, n;
    RETURN NEW;
  END $f$;
  CREATE TRIGGER patrol_mega_entrants AFTER UPDATE OF state ON assessment.competitions FOR EACH ROW
    WHEN (NEW.id = 9020 AND NEW.state = 'live' AND OLD.state <> 'live') EXECUTE FUNCTION public.patrol_mega_entrants();
\endif

\if :megadraw
  -- Three started episodes with entries and no winner: enough different students for every prize.
  SELECT pg_temp.mega(9023, 'Patrol Mega draw quiz', 'live', ARRAY['-3 days', '-2 days', '-1 day']::interval[], 3, 2);
  SELECT pg_temp.passed(9023, episode, token) FROM others, generate_series(1, 3) AS episode WHERE n <= 8;
\endif

\if :catchup
  -- The member passed episode 1, missed episode 2, and episode 3 has no questions.
  SELECT pg_temp.mega(9022, 'Patrol Mega catch-up quiz', 'live', ARRAY['-3 days', '-2 days', '-1 hour']::interval[], 2, 2);
  SELECT pg_temp.passed(9022, 1, token) FROM member;
\endif

\if :closing
  SELECT pg_temp.quiz(9024, 'Patrol closing entries quiz', 'live', '-1 hour', '1 day', '[{"label":"First","winners":1}]', '{}', 0);
  SELECT pg_temp.entry(9024, token, 3) FROM others WHERE n <= 3;
\endif

\if :themes
  -- Open, with no banner, frame or rules text; the journey makes the themes, so none is left from a run before. Three members have entered, for the draw.
  DELETE FROM assessment.competition_themes;
  SELECT pg_temp.quiz(9030, 'Patrol themed quiz', 'live', '-1 hour', '1 day', '[{"label":"First","winners":1}]', '{}', 0);
  SELECT pg_temp.entry(9030, token, 3) FROM others WHERE n <= 3;
\endif

\if :publishing
  -- An ended Grand quiz and a Mega quiz with three started episodes, neither drawn: the journey draws and publishes.
  SELECT pg_temp.quiz(9040, 'Patrol publish Grand quiz', 'live', '-3 hours', '-1 hour', '[{"label":"First","winners":1},{"label":"Second","winners":1}]', '{}', 0);
  SELECT pg_temp.entry(9040, token, 3) FROM others WHERE n <= 6;
  SELECT pg_temp.mega(9041, 'Patrol publish Mega quiz', 'live', ARRAY['-3 days', '-2 days', '-1 day']::interval[], 3, 2);
  SELECT pg_temp.passed(9041, episode, token) FROM others, generate_series(1, 3) AS episode WHERE n <= 8;
\endif

\if :sandbox
  -- A Mega quiz in testing, all three episodes started, nobody invited yet: the journey invites the member and the coordinator.
  -- Five invented students have passed every episode. The coordinator won an earlier quiz, which has left Home, so cannot win.
  SELECT pg_temp.mega(9050, 'Patrol sandbox quiz', 'testing', ARRAY['-2 days', '-1 day', '-1 hour']::interval[], 3, 2);
  UPDATE assessment.competitions SET recent_winner_episodes = 2 WHERE id = 9050;
  SELECT pg_temp.passed(9050, episode, token) FROM others, generate_series(1, 3) AS episode WHERE n <= 5;
  SELECT pg_temp.quiz(9051, 'Patrol earlier quiz', 'live', '-9 days', '-8 days', '[{"label":"First","winners":1}]', '{}', 0);
  UPDATE assessment.competitions SET leaves_home_at = now() - interval '7 days' WHERE id = 9051;
  INSERT INTO assessment.competition_winners (competition_id, episode_id, prize, place, token, name, city, drawn_at, drawn_by)
  SELECT 9051, p.id, 1, 1, u.token, 'Persona Coordinator', 'Pune, India', now() - interval '8 days', 900000
  FROM assessment.competition_episodes p, identity.users u WHERE p.competition_id = 9051 AND u.email = 'persona.coord@demo.invalid';
\endif
