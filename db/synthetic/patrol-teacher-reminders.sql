/*
 * A class with pending forms, a recent MCQ some students have not attempted and two students, for the Patrol journeys
 * persona_gents_admin_home_reminders_test.dart and persona_gents_admin_attendance_token_test.dart: ONE gents class, code PFC1,
 * level 4, taught by the invented "Persona Gents Admin" (who also manages AYD1 and AYD2 by role). It meets every day of the
 * week and has no conduction record, so the 28 days before today are 28 pending forms. Its quiz "Patrol reminder quiz" was
 * published yesterday; the invented "Pending Student One" answered it and "Pending Student Two" did not, so Home reminds
 * "PFC1: Patrol reminder quiz: 1 student has not attempted". The two students are tokens 905101 and 905102 (emails on
 * .invalid). Dates are relative to today, so the file never goes stale. The code does not match AY[DP]n, so the runner's probe
 * of each persona's demo classes is unaffected. Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL,
 * after the persona load and BEFORE patrol-mcq-answers.sql and patrol-teacher-class.sql (Home lists taught classes by level, then
 * number and code, and the Home classes journey expects HTC1 first); re-runnable: it replaces only what it owns.
 */
DELETE FROM assessment.spot_quiz_responses WHERE spot_quiz_id IN (SELECT id FROM assessment.spot_quizzes WHERE code = 'patrol-reminder-quiz');
DELETE FROM assessment.spot_quiz_submissions WHERE spot_quiz_id IN (SELECT id FROM assessment.spot_quizzes WHERE code = 'patrol-reminder-quiz');
DELETE FROM assessment.spot_quiz_questions WHERE spot_quiz_id IN (SELECT id FROM assessment.spot_quizzes WHERE code = 'patrol-reminder-quiz');
DELETE FROM assessment.spot_quizzes WHERE code = 'patrol-reminder-quiz';
DELETE FROM classes.class_sessions WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'PFC1');
DELETE FROM classes.class_schedules WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'PFC1');
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'PFC1');
DELETE FROM classes.classes WHERE code = 'PFC1';

INSERT INTO identity.users (token, email)
SELECT v.token, 'pfc1.' || v.token || '@demo.invalid' FROM (VALUES (905101), (905102)) AS v (token)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile)
SELECT u.id, v.name, '1', '+91000051' || right(v.token::text, 4)
FROM (VALUES (905101, 'Pending Student One'), (905102, 'Pending Student Two')) AS v (token, name)
JOIN identity.users u ON u.token = v.token
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile;

INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) + 1 FROM classes.classes), 'PFC1', 1, 'PENDING REMINDERS DEMO', 4, current_date - 90,
       (SELECT token FROM identity.users WHERE email = 'persona.gentsadmin@demo.invalid'),
       1, 'Offline', 'Mumbai', 'India', 'Demo Hall', 'A';
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));

INSERT INTO classes.class_schedules (class_id, day, hour, minute, timezone, created_by)
SELECT c.id, d, 18, 0, 'Asia/Kolkata', c.teacher FROM classes.classes c CROSS JOIN generate_series(1, 7) AS d WHERE c.code = 'PFC1';

INSERT INTO classes.class_students (class_id, token_no, joined_on, mcq_admin, status)
SELECT c.id, v.token, current_date - 60, 0, 'A' FROM classes.classes c, (VALUES (905101), (905102)) AS v (token) WHERE c.code = 'PFC1';

INSERT INTO assessment.spot_quizzes (code, language_id, level_id, name, class_id, topic, restrict_to_class, published_at, published_by, created_by)
SELECT 'patrol-reminder-quiz', 1, 4, 'Patrol reminder quiz', c.id, 'Patrol reminder topic', 1, now() - interval '1 day', c.teacher, c.teacher
FROM classes.classes c WHERE c.code = 'PFC1';

INSERT INTO assessment.spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer)
SELECT q.id, false, 'Patrol reminder question?', 'Right', 'Wrong b', 'Wrong c', 'Wrong d', 1
FROM assessment.spot_quizzes q WHERE q.code = 'patrol-reminder-quiz';

INSERT INTO assessment.spot_quiz_submissions (spot_quiz_id, token)
SELECT q.id, 905101 FROM assessment.spot_quizzes q WHERE q.code = 'patrol-reminder-quiz';

INSERT INTO assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct)
SELECT q.id, qq.id, 905101, qq.option1, qq.option1, 1
FROM assessment.spot_quizzes q JOIN assessment.spot_quiz_questions qq ON qq.spot_quiz_id = q.id
WHERE q.code = 'patrol-reminder-quiz';
