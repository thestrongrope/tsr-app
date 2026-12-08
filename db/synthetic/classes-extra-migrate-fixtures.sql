/*
 * The classes EXTRA-STUDENT MIGRATION fixtures for the new API's database: what domains/classes/spec/tests/class-extra-students-migrate-new-api.hurl changes. PHP serves this only as a web page, so there is no
 * parity copy. Loaded by tools/classes-contract.sh after classes-extra-migrate-cleanup.sql, before every run. Synthetic only: tokens 902701 to 902703, emails em.<token>@example.invalid, classes 9831 to 9833,
 * sessions 983101 and 983102, attendance rows 983101 and up.
 *
 *   902701 gents admin (role 3)    902702 a member with no role    902703 teacher of the classes
 *   9831 gents, extra_students "Ali Khan, +910000000011", an empty line, "Sara Noor": both sessions hold an attendance row for position 1 and for position 2 (extra_student = 1)
 *   9832 gents, no extra students    9833 ladies, extra students "Out Of Reach" (the gents admin cannot manage it)
 */

INSERT INTO identity.users (token, email)
SELECT v.token, 'em.' || v.token || '@example.invalid' FROM (VALUES (902701), (902702), (902703)) AS v (token)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile)
SELECT u.id, v.name, '1', v.mobile FROM (VALUES
  (902701, 'Migrate Admin', '+910000270101'), (902702, 'Migrate Plain', '+910000270102'), (902703, 'Migrate Teacher', '+910000270103')
) AS v (token, name, mobile)
JOIN identity.users u ON u.token = v.token
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile;

DELETE FROM access.user_roles WHERE user_id IN (SELECT id FROM identity.users WHERE token = 902701);
INSERT INTO access.user_roles (user_id, roleid) SELECT id, 3 FROM identity.users WHERE token = 902701;

DELETE FROM classes.class_attendance WHERE session_id BETWEEN 983101 AND 983199;
DELETE FROM classes.class_sessions WHERE class_id BETWEEN 9831 AND 9839;
DELETE FROM membership.class_registrations WHERE for_classid BETWEEN 9831 AND 9839;
DELETE FROM classes.class_students WHERE class_id BETWEEN 9831 AND 9839;
DELETE FROM classes.classes WHERE id BETWEEN 9831 AND 9839;

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by, extra_students) VALUES
  (9831, 'EM-G-031', 1, 'emlnk9831', 'Em Gents Class', 3, DATE '2025-09-01', 902703, 1, 'Offline', 'Mumbai', 'India', 'Em Hall', 'A', 900331, E'Ali Khan, +910000000011\n\nSara Noor'),
  (9832, 'EM-G-032', 1, 'emlnk9832', 'Em Empty Class', 3, DATE '2025-09-01', 902703, 1, 'Offline', 'Mumbai', 'India', 'Em Hall', 'A', 900331, NULL),
  (9833, 'EM-L-033', 1, 'emlnk9833', 'Em Ladies Class', 3, DATE '2025-09-01', 902703, 2, 'Offline', 'Mumbai', 'India', 'Em Hall', 'A', 900331, 'Out Of Reach');

INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted, created_by) VALUES
  (983101, 9831, 902703, DATE '2025-09-06', 1, 902703), (983102, 9831, 902703, DATE '2025-09-13', 1, 902703);
INSERT INTO classes.class_attendance (id, session_id, token, name, extra_student, present) VALUES
  (983101, 983101, 1, 'Ali Khan', 1, 1), (983102, 983101, 2, 'Sara Noor', 1, 0), (983103, 983102, 1, 'Ali Khan', 1, 0), (983104, 983102, 2, 'Sara Noor', 1, 1);

SELECT setval(pg_get_serial_sequence('classes.class_sessions', 'id'), greatest((SELECT max(id) FROM classes.class_sessions), 1));
SELECT setval(pg_get_serial_sequence('classes.class_attendance', 'id'), greatest((SELECT max(id) FROM classes.class_attendance), 1));
