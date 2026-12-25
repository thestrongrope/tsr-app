/*
 * Fixtures for the Patrol journeys of the app pieces merged 19 to 21 Dec 2026 (teachers add and remove students, the last recitation line,
 * "Token N" under a student's name, the Deactivated classes details). Three gents classes, none matching AY[DP]n (so the runner's probe of
 * each persona's demo classes is unaffected), all taught by the invented "Persona Ladies Teacher", a plain member with no role (the
 * persona fixture gives her no sign-in rights beyond her own classes):
 *   RTM1  level 3 (MIQDAD), active: student 906001, a published quiz that 906001 answered, and two conducted sessions
 *         (the newer records surah 2, verse 5; the older surah 1), then a newer session that was not conducted
 *   RTS1  level 1 (SALMAN), active: student 906003 (a Salman teacher may neither add nor remove students)
 *   RDC1  level 4 (AMMAR), deactivated (status I, with its audit row by the persona super admin)
 * 906001 is born 2015 (the card the teacher opens from the roster shows it).
 * 906002 is a free gents member, to be added to RTM1 by token. Synthetic only: tokens 906001 to 906003, emails on .invalid.
 * Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL, after the persona load; re-runnable: it replaces
 * only the rows it owns.
 */
DELETE FROM assessment.spot_quiz_responses WHERE spot_quiz_id IN (SELECT id FROM assessment.spot_quizzes WHERE code = 'patrol-dec21-quiz');
DELETE FROM assessment.spot_quiz_questions WHERE spot_quiz_id IN (SELECT id FROM assessment.spot_quizzes WHERE code = 'patrol-dec21-quiz');
DELETE FROM assessment.spot_quizzes WHERE code = 'patrol-dec21-quiz';
DELETE FROM classes.class_sessions WHERE class_id IN (SELECT id FROM classes.classes WHERE code IN ('RTM1', 'RTS1', 'RDC1'));
DELETE FROM classes.class_audit_log WHERE class_id IN (SELECT id FROM classes.classes WHERE code IN ('RTM1', 'RTS1', 'RDC1'));
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code IN ('RTM1', 'RTS1', 'RDC1')) OR token_no IN (906001, 906002, 906003);
DELETE FROM classes.classes WHERE code IN ('RTM1', 'RTS1', 'RDC1');

INSERT INTO identity.users (token, email)
SELECT v.token, 'pd.' || v.token || '@example.invalid' FROM (VALUES (906001), (906002), (906003)) AS v (token)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile, birth_year)
SELECT u.id, v.name, '1', '+91000006' || right(v.token::text, 4), CASE v.token WHEN 906001 THEN 2015 END
FROM (VALUES (906001, 'Patrol Roster Student'), (906002, 'Patrol Free Student'), (906003, 'Patrol Salman Student')) AS v (token, name)
JOIN identity.users u ON u.token = v.token
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile, birth_year = excluded.birth_year;

INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) FROM classes.classes) + v.n, v.code, 1, v.name, v.level, current_date - 90,
       (SELECT token FROM identity.users WHERE email = 'persona.ladiesteacher@demo.invalid'),
       1, 'Offline', 'Mumbai', 'India', 'Demo Hall', v.status
FROM (VALUES (1, 'RTM1', 'PIECES MIQDAD DEMO', 3, 'A'), (2, 'RTS1', 'PIECES SALMAN DEMO', 1, 'A'), (3, 'RDC1', 'PIECES DEACTIVATED DEMO', 4, 'I'))
     AS v (n, code, name, level, status);
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));

INSERT INTO classes.class_students (id, class_id, token_no, joined_on, status)
SELECT (SELECT coalesce(max(id), 0) FROM classes.class_students) + v.n, c.id, v.token, current_date - 60, 'A'
FROM (VALUES (1, 'RTM1', 906001), (2, 'RTS1', 906003)) AS v (n, code, token)
JOIN classes.classes c ON c.code = v.code;

INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted, non_conduction_reason, quran_recitation_surah, quran_recitation_verse, created_by)
SELECT (SELECT coalesce(max(id), 0) FROM classes.class_sessions) + v.n, c.id, c.teacher, current_date - v.ago, v.conducted, v.reason, v.surah, v.verse, c.teacher
FROM (VALUES (1, 21, 1, NULL, 1, 7), (2, 14, 1, NULL, 2, 5), (3, 7, 0, 'Patrol: not held', NULL, NULL)) AS v (n, ago, conducted, reason, surah, verse)
JOIN classes.classes c ON c.code = 'RTM1';

-- 22 older records of RTM1, the two oldest not held, from before its student joined: 25 in all, more than the first page of Class Conduction holds
-- (persona_ladies_teacher_conduction_totals_test.dart, issue 402).
INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted, non_conduction_reason, created_by)
SELECT (SELECT coalesce(max(id), 0) FROM classes.class_sessions) + n, c.id, c.teacher, current_date - (63 + 7 * n), CASE WHEN n > 20 THEN 0 ELSE 1 END,
       CASE WHEN n > 20 THEN 'Patrol: not held' END, c.teacher
FROM generate_series(1, 22) AS n
JOIN classes.classes c ON c.code = 'RTM1';

INSERT INTO classes.class_audit_log (id, class_id, action, details, performed_by)
SELECT (SELECT coalesce(max(id), 0) FROM classes.class_audit_log) + 1, c.id, 'deactivated', '{"reason": "Patrol fixture"}',
       (SELECT token FROM identity.users WHERE email = 'persona.superadmin@demo.invalid')
FROM classes.classes c WHERE c.code = 'RDC1';

-- The rows above carry explicit ids: move each table's sequence past them, or the API's next insert collides.
SELECT setval(pg_get_serial_sequence('classes.class_students', 'id'), (SELECT max(id) FROM classes.class_students));
SELECT setval(pg_get_serial_sequence('classes.class_sessions', 'id'), (SELECT max(id) FROM classes.class_sessions));
SELECT setval(pg_get_serial_sequence('classes.class_audit_log', 'id'), (SELECT max(id) FROM classes.class_audit_log));

INSERT INTO assessment.spot_quizzes (code, language_id, level_id, name, class_id, topic, restrict_to_class, published_at, created_by)
SELECT 'patrol-dec21-quiz', 1, 3, 'Patrol pieces quiz', c.id, 'Patrol pieces topic', 1, now() - interval '1 day', c.teacher
FROM classes.classes c WHERE c.code = 'RTM1';

INSERT INTO assessment.spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer)
SELECT q.id, false, 'Patrol pieces question?', 'Right', 'b', 'c', 'd', 1 FROM assessment.spot_quizzes q WHERE q.code = 'patrol-dec21-quiz';

INSERT INTO assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct)
SELECT q.id, qq.id, 906001, 'Right', 'Right', 1
FROM assessment.spot_quizzes q JOIN assessment.spot_quiz_questions qq ON qq.spot_quiz_id = q.id WHERE q.code = 'patrol-dec21-quiz';
