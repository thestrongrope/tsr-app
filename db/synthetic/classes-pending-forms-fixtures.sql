/*
 * The fixtures of domains/classes/spec/tests/me-pending-forms-new-api.hurl (GET /me/pending-forms, issue 329), for the new API's synthetic database only (PHP has no route). Loaded by tools/classes-contract.sh
 * before every run; resets every row it owns. Synthetic only: tokens 903601 to 903606 (emails pf.<token>@example.invalid), classes 9841 to 9843, quizzes 984101 to 984105. Dates are relative to today (UTC), so the file never goes stale:
 * every class meets every day of the week, so each of the 28 days before today is one expected form; a held record also covers the other days of its ISO week (issue 381).
 *
 *   903601 teacher of 9841 (no record: 28 pending) and of 9843 (a record on each of the 28 days: nothing pending)   903602 attends 9842 as class admin (MCQ flag); 9842 has a record on each of the 3 days before today: the weeks of those days are covered
 *   903603 and 903606 plain students of 9841   903604 teaches nothing and attends nothing   903605 teacher of 9842
 * MCQs of 9841: 984101 published 2 days ago, 903603 attempted (1 not attempted); 984102 yesterday, nobody attempted (2); 984103 8 days ago (outside the window); 984104 2 days ago, both attempted;
 * 984105 3 days ago, deactivated.
 */
DELETE FROM assessment.spot_quiz_submissions WHERE spot_quiz_id BETWEEN 984101 AND 984109;
DELETE FROM assessment.spot_quizzes WHERE id BETWEEN 984101 AND 984109;
DELETE FROM classes.class_sessions WHERE class_id BETWEEN 9841 AND 9849;
DELETE FROM classes.class_schedules WHERE class_id BETWEEN 9841 AND 9849;
DELETE FROM classes.class_students WHERE class_id BETWEEN 9841 AND 9849;
DELETE FROM classes.classes WHERE id BETWEEN 9841 AND 9849;

INSERT INTO identity.users (token, email)
SELECT v.token, 'pf.' || v.token || '@example.invalid' FROM (VALUES (903601), (903602), (903603), (903604), (903605), (903606)) AS v (token)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile)
SELECT u.id, 'Pf Member ' || v.token, '1', '+91000036' || right(v.token::text, 4) FROM (VALUES (903601), (903602), (903603), (903604), (903605), (903606)) AS v (token)
JOIN identity.users u ON u.token = v.token
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile;

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by) VALUES
  (9841, 'PF-G-841', 9, 'pflnk9841', 'Pf Class One', 3, DATE '2025-01-06', 903601, 1, 'Offline', 'Pfville', 'India', 'Pf Hall', 'A', 900315),
  (9842, 'PF-G-842', 9, 'pflnk9842', 'Pf Class Two', 3, DATE '2025-01-06', 903605, 1, 'Offline', 'Pfville', 'India', 'Pf Hall', 'A', 900315),
  (9843, 'PF-G-843', 9, 'pflnk9843', 'Pf Class Three', 3, DATE '2025-01-06', 903601, 1, 'Offline', 'Pfville', 'India', 'Pf Hall', 'A', 900315);

INSERT INTO classes.class_schedules (class_id, day, hour, minute, timezone, created_by)
SELECT c.id, d, 18, 0, 'Asia/Kolkata', 900315 FROM classes.classes c CROSS JOIN generate_series(1, 7) AS d WHERE c.id BETWEEN 9841 AND 9849;

INSERT INTO classes.class_students (class_id, token_no, joined_on, mcq_admin, status) VALUES
  (9841, 903603, DATE '2025-02-01', 0, 'A'), (9842, 903602, DATE '2025-02-01', 1, 'A'), (9841, 903606, DATE '2025-02-01', 0, 'A');

INSERT INTO classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by)
SELECT 9842, 903605, (now() AT TIME ZONE 'utc')::date - d, 1, 903605 FROM generate_series(1, 3) AS d;
INSERT INTO classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by)
SELECT 9843, 903601, (now() AT TIME ZONE 'utc')::date - d, 1, 903601 FROM generate_series(1, 28) AS d;

INSERT INTO assessment.spot_quizzes (id, code, language_id, level_id, name, class_id, restrict_to_class, published_at, published_by, deactivated_at, created_by, created_at) VALUES
  (984101, 'PFQ984101', 9, 3, 'Pf MCQ Two Days', 9841, 1, now() - interval '2 days', 903601, NULL, 903601, now() - interval '3 days'),
  (984102, 'PFQ984102', 9, 3, 'Pf MCQ Yesterday', 9841, 1, now() - interval '1 day', 903601, NULL, 903601, now() - interval '3 days'),
  (984103, 'PFQ984103', 9, 3, 'Pf MCQ Old', 9841, 1, now() - interval '9 days', 903601, NULL, 903601, now() - interval '10 days'),
  (984104, 'PFQ984104', 9, 3, 'Pf MCQ All Done', 9841, 1, now() - interval '2 days', 903601, NULL, 903601, now() - interval '3 days'),
  (984105, 'PFQ984105', 9, 3, 'Pf MCQ Deactivated', 9841, 1, now() - interval '3 days', 903601, now() - interval '1 day', 903601, now() - interval '4 days');

INSERT INTO assessment.spot_quiz_submissions (spot_quiz_id, token) VALUES (984101, 903603), (984104, 903603), (984104, 903606);
