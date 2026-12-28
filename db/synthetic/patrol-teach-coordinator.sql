/*
 * A coordinator who also teaches, for the Patrol journey persona_teaching_coordinator_students_test.dart (issue 542): the persona
 * "Persona Teaching Coordinator" (role 5, token 905301, persona.teachcoord@demo.invalid), assigned the gents classes of Nagpur.
 * CTC1 (Mumbai) is the class they teach, with "Patrol Own Student" (905302), who attended 2 of its 3 sessions; CTC2 (Nagpur) is
 * assigned to them and not taught, with "Patrol Other Student" (905303). The other coordinator journeys need their persona to
 * manage exactly one class and teach none, so this is a persona of its own. Neither city is in that coordinator's rule, and the
 * codes do not match AY[DP]n. Dates are relative to today. Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's
 * PostgreSQL, after the persona load and BEFORE patrol-teacher-class.sql (Home lists classes newest id first); re-runnable: it
 * replaces only what it owns.
 */
DELETE FROM classes.class_attendance WHERE session_id IN
  (SELECT s.id FROM classes.class_sessions s JOIN classes.classes c ON c.id = s.class_id WHERE c.code IN ('CTC1', 'CTC2'));
DELETE FROM classes.class_sessions WHERE class_id IN (SELECT id FROM classes.classes WHERE code IN ('CTC1', 'CTC2'));
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code IN ('CTC1', 'CTC2'));
DELETE FROM classes.classes WHERE code IN ('CTC1', 'CTC2');
DELETE FROM access.class_access_rule_conditions WHERE rule_id IN (SELECT id FROM access.class_access_rules WHERE token = 905301);
DELETE FROM access.class_access_rules WHERE token = 905301;

INSERT INTO identity.users (token, email)
SELECT v.token, v.email
FROM (VALUES (905301, 'persona.teachcoord@demo.invalid'), (905302, 'persona-own.student@demo.invalid'),
             (905303, 'persona-other.student@demo.invalid')) AS v (token, email)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);
UPDATE identity.users SET firebase_uid = 'patrol-persona-teachcoord' WHERE token = 905301;

-- Full profile columns, or the app routes to Complete Your Profile.
INSERT INTO membership.member_profiles
  (user_id, name, gender, age_range, mobile, country, state, city, zip, language)
SELECT u.id, v.name, '1', '3', v.mobile, 'India', 'Maharashtra', 'Mumbai', '400001', 1
FROM (VALUES (905301, 'Persona Teaching Coordinator', '+910000530001'), (905302, 'Patrol Own Student', '+910000530002'),
             (905303, 'Patrol Other Student', '+910000530003')) AS v (token, name, mobile)
JOIN identity.users u ON u.token = v.token
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, age_range = excluded.age_range,
  mobile = excluded.mobile, country = excluded.country, state = excluded.state, city = excluded.city, zip = excluded.zip,
  language = excluded.language;

INSERT INTO access.user_roles (user_id, roleid)
SELECT u.id, 5 FROM identity.users u
WHERE u.token = 905301 AND NOT EXISTS (SELECT 1 FROM access.user_roles r WHERE r.user_id = u.id);
INSERT INTO access.class_access_rules (id, token, gender, note)
SELECT coalesce(max(id), 0) + 1, 905301, 1, 'Patrol teaching coordinator' FROM access.class_access_rules;
INSERT INTO access.class_access_rule_conditions (rule_id, field, negate, value)
SELECT id, 'city', false, 'Nagpur' FROM access.class_access_rules WHERE token = 905301;
SELECT setval(pg_get_serial_sequence('access.class_access_rules', 'id'), (SELECT max(id) FROM access.class_access_rules));

INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT coalesce(max(id), 0) FROM classes.classes) + v.n, v.code, 1, v.name, 1, current_date - 90, v.teacher, 1,
       'Offline', v.city, 'India', 'Demo Hall', 'A'
FROM (VALUES (1, 'CTC1', 'TEACHING COORDINATOR DEMO', 905301, 'Mumbai'), (2, 'CTC2', 'ASSIGNED CLASS DEMO', NULL::int, 'Nagpur'))
     AS v (n, code, name, teacher, city);
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), (SELECT max(id) FROM classes.classes));

INSERT INTO classes.class_students (class_id, token_no, joined_on)
SELECT c.id, v.token, current_date - 14
FROM (VALUES ('CTC1', 905302), ('CTC2', 905303)) AS v (code, token)
JOIN classes.classes c ON c.code = v.code;

INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted)
SELECT (SELECT coalesce(max(id), 0) FROM classes.class_sessions) + v.n, c.id, 905301, current_date - v.ago, 1
FROM (VALUES (1, 10), (2, 6), (3, 3)) AS v (n, ago)
JOIN classes.classes c ON c.code = 'CTC1';
SELECT setval(pg_get_serial_sequence('classes.class_sessions', 'id'), (SELECT max(id) FROM classes.class_sessions));

INSERT INTO classes.class_attendance (session_id, token, present, recitation)
SELECT s.id, 905302, CASE WHEN s.conducted_on = current_date - 3 THEN 0 ELSE 1 END, 0
FROM classes.class_sessions s JOIN classes.classes c ON c.id = s.class_id WHERE c.code = 'CTC1';
