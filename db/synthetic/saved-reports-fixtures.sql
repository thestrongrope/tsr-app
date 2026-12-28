/*
 * Fixtures of the weekly check's saved reports (domains/reporting/spec/tests/report-weekly.hurl and report-message.hurl). New API only. Loaded by tools/contract-reports2.sh after reports2-fixtures.sql, and reset on every run. Synthetic only.
 * Callers: 921009 coordinator "r2_week" (role 5; gents classes of city R2week). Teachers: 921014 (gents), 921015 (a ladies member teaching a gents class, so that the coordinator may not see the number).
 * Classes 98111 to 98116 (MIQDAD, language 72 with no standard MCQ, a new city, so r2_coord's counts do not change); week 0 is the last completed week, Sunday to Saturday, of today (UTC):
 *   98111 no form in week 0, meets Mondays (also in the pending report)   98112 not held in weeks 0 to 2   98113 Arabic not taught in weeks 0 and 1   98114 1 of 3 present in week 0, and a form of week 1 filled 3 days after
 *   98115 forms of weeks 1 and 2 filled 5 days after   98116 (teacher 921015) no form in week 0.
 * Session ids 9710610 to 9710699 (the range reports2 clears attendance for), attendance ids 9710750 to 9710759, access rule 9710006.
 */
INSERT INTO identity.users (token, email)
SELECT v.token, 'r2.' || v.token || '@example.invalid' FROM (VALUES (921009), (921014), (921015)) AS v (token)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile)
SELECT u.id, 'R2 Member ' || v.token, v.gender, '+91000092' || right(v.token::text, 4) FROM (VALUES (921009, '1'), (921014, '1'), (921015, '2')) AS v (token, gender)
JOIN identity.users u ON u.token = v.token
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile;

DELETE FROM access.user_roles WHERE user_id IN (SELECT id FROM identity.users WHERE token = 921009);
INSERT INTO access.user_roles (user_id, roleid) SELECT u.id, 5 FROM identity.users u WHERE u.token = 921009;

DELETE FROM access.class_access_rule_conditions WHERE rule_id = 9710006;
DELETE FROM access.class_access_rules WHERE id = 9710006;
INSERT INTO access.class_access_rules (id, token, gender, note, created_at) VALUES (9710006, 921009, 1, 'R2 week R2week', now());
INSERT INTO access.class_access_rule_conditions (rule_id, field, negate, value) VALUES (9710006, 'city', false, 'R2week');

-- Reports made by a run of report-make.hurl that stopped half way.
DELETE FROM platform.made_reports WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 921001 AND 921999);

DELETE FROM platform.report_messages WHERE class_id BETWEEN 98111 AND 98116 OR user_id IN (SELECT id FROM identity.users WHERE token = 921009);

DELETE FROM classes.class_attendance WHERE session_id BETWEEN 9710610 AND 9710699;
DELETE FROM classes.class_sessions WHERE id BETWEEN 9710610 AND 9710699 OR class_id BETWEEN 98111 AND 98116;
DELETE FROM classes.class_schedules WHERE class_id BETWEEN 98111 AND 98116;
DELETE FROM classes.classes WHERE id BETWEEN 98111 AND 98116;

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by)
SELECT v.id, 'R2W-' || (v.id - 98000), 72, 'r2lnk' || v.id, 'R2 Week Class', 3, DATE '2019-01-07', v.teacher, 1, 'Offline', 'R2week', 'India', 'R2 Hall', 'A', 900315
FROM (VALUES (98111, 921014), (98112, 921014), (98113, 921014), (98114, 921014), (98115, 921014), (98116, 921015)) AS v (id, teacher);

INSERT INTO classes.class_schedules (id, class_id, day, hour, minute, timezone, created_by) VALUES (9710011, 98111, 1, 18, 0, 'Asia/Kolkata', 900315);

-- A form on the Monday of each week 0 to 8; "after" is the days from the class to the filling of its form.
WITH week0 AS (
  SELECT d - extract(dow FROM d)::int AS sunday FROM (SELECT (now() AT TIME ZONE 'UTC')::date - 7 AS d) AS seven_days_ago
), forms AS (
  SELECT c.id AS class_id, c.teacher, w.week, week0.sunday - 7 * w.week + 1 AS conducted_on,
         NOT (c.id = 98112 AND w.week <= 2) AS held,
         CASE WHEN c.id = 98113 AND w.week <= 1 THEN 'N' ELSE 'Y' END AS arabic,
         CASE WHEN c.id = 98115 AND w.week IN (1, 2) THEN 5 WHEN c.id = 98114 AND w.week = 1 THEN 3 ELSE 0 END AS after
  FROM classes.classes c CROSS JOIN generate_series(0, 8) AS w (week) CROSS JOIN week0
  WHERE c.id BETWEEN 98111 AND 98116 AND NOT (c.id IN (98111, 98116) AND w.week = 0)
)
INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted, non_conduction_reason, arabic_conducted, aqaed_conducted, ahkam_conducted, akhlaq_conducted, created_by, created_at)
SELECT 9710609 + row_number() OVER (ORDER BY class_id, week), class_id, teacher, conducted_on, held::int, CASE WHEN held THEN NULL ELSE 'R2 holiday' END,
       CASE WHEN held THEN arabic ELSE 'N' END, CASE WHEN held THEN 'Y' ELSE 'N' END, CASE WHEN held THEN 'Y' ELSE 'N' END, CASE WHEN held THEN 'Y' ELSE 'N' END,
       teacher, (conducted_on + after) + TIME '12:00' AT TIME ZONE 'UTC'
FROM forms;

INSERT INTO classes.class_attendance (id, session_id, token, name, extra_student, present, recitation)
SELECT 9710749 + g, s.id, 921020 + g, NULL, 0, (g = 1)::int, 0
FROM generate_series(1, 3) AS g
CROSS JOIN (SELECT id FROM classes.class_sessions WHERE class_id = 98114 ORDER BY conducted_on DESC LIMIT 1) AS s;
