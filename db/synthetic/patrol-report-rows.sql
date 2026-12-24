/*
 * A class with known sessions for the Patrol journey persona_gents_admin_report_rows_test.dart (issue 416): ONE gents class, code RRW1,
 * level 4, taught by the invented "Rows Fixture Teacher" (token 905201, email on .invalid; never signs in, so nobody's Home or
 * reminders change), started six Sundays ago, meeting on Wednesdays, no students. Of the six finished weeks' Wednesdays, three
 * have a held session of 60 minutes (the last week's among them, so the Conduction report's window always holds one), one has a
 * session not conducted and two have no form, so the Class summary shows Conducted 3 and at least 2 not filled. Mumbai, so it is
 * outside the persona coordinator's rule; the code does not match AY[DP]n, so the runner's probe is unaffected. Dates are relative
 * to today. Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL, after the persona load and BEFORE
 * patrol-teacher-class.sql (Home lists classes newest id first); re-runnable: it replaces only what it owns.
 */
DELETE FROM classes.class_sessions WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'RRW1');
DELETE FROM classes.class_schedules WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'RRW1');
DELETE FROM classes.classes WHERE code = 'RRW1';

INSERT INTO identity.users (token, email)
SELECT 905201, 'rrw1.teacher@demo.invalid' WHERE NOT EXISTS (SELECT 1 FROM identity.users WHERE token = 905201);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile)
SELECT u.id, 'Rows Fixture Teacher', '1', '+910000520001' FROM identity.users u WHERE u.token = 905201
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile;

INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) + 1 FROM classes.classes), 'RRW1', 1, 'REPORT ROWS DEMO', 4,
       current_date - extract(dow from current_date)::int - 42, 905201, 1, 'Offline', 'Mumbai', 'India', 'Demo Hall', 'A';
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));

-- Day 4 is Wednesday (1 is Sunday).
INSERT INTO classes.class_schedules (class_id, day, hour, minute, timezone, created_by)
SELECT c.id, 4, 18, 0, 'Asia/Kolkata', c.teacher FROM classes.classes c WHERE c.code = 'RRW1';

-- "ago" counts back from this week's Sunday: 4 is last week's Wednesday, 32 the one five weeks ago.
INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted, non_conduction_reason, duration)
SELECT (SELECT coalesce(max(id), 0) FROM classes.class_sessions) + v.n, c.id, c.teacher,
       current_date - extract(dow from current_date)::int - v.ago, v.conducted, v.reason, v.duration
FROM (VALUES (1, 32, 1, NULL, 60), (2, 25, 0, 'Patrol holiday', NULL), (3, 18, 1, NULL, 60), (4, 4, 1, NULL, 60))
     AS v (n, ago, conducted, reason, duration)
JOIN classes.classes c ON c.code = 'RRW1';
SELECT setval(pg_get_serial_sequence('classes.class_sessions', 'id'), (SELECT max(id) FROM classes.class_sessions));
