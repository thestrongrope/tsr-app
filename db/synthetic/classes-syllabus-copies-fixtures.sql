/*
 * The fixtures of domains/classes/spec/tests/syllabus-copies-new-api.hurl (syllabus hard copies, issue 400), for the new API's synthetic database only (PHP has no such routes). Loaded by
 * tools/classes-contract.sh before every run; resets every row it owns, requests included. Synthetic only: tokens 903701 to 903706 (emails hc.<token>@example.invalid), classes 9861 and 9862, access rule 986101.
 * Both classes are of level 3, whose active items are 9301 and 9302 (classes-fixtures.sql); 9303 is hidden.
 *
 *   903701 teacher of the gents class 9861   903702 teacher of the ladies class 9862   903703 handles hard copies for the gents classes of Hcville (a named grant and a class access rule)
 *   903704, 903705 students of 9861   903706 left 9861
 */
DELETE FROM classes.syllabus_copy_requests WHERE class_id BETWEEN 9861 AND 9869;
DELETE FROM classes.class_audit_log WHERE class_id BETWEEN 9861 AND 9869;
DELETE FROM classes.class_students WHERE class_id BETWEEN 9861 AND 9869;
DELETE FROM classes.classes WHERE id BETWEEN 9861 AND 9869;
DELETE FROM access.class_access_rule_conditions WHERE rule_id = 986101;
DELETE FROM access.class_access_rules WHERE id = 986101;
DELETE FROM access.user_permissions WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 903701 AND 903709);

INSERT INTO identity.users (token, email)
SELECT t, 'hc.' || t || '@example.invalid' FROM generate_series(903701, 903706) AS t
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = t);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile)
SELECT u.id, 'Hc Member ' || u.token, '1', '+91000037' || right(u.token::text, 4) FROM identity.users u WHERE u.token BETWEEN 903701 AND 903706
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile;

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by) VALUES
  (9861, 'HC-G-861', 9, 'hclnk9861', 'Hc Gents Class', 3, DATE '2025-01-06', 903701, 1, 'Offline', 'Hcville', 'India', 'Hc Hall', 'A', 900315),
  (9862, 'HC-L-862', 9, 'hclnk9862', 'Hc Ladies Class', 3, DATE '2025-01-06', 903702, 2, 'Offline', 'Hcville', 'India', 'Hc Hall', 'A', 900315);

INSERT INTO classes.class_students (class_id, token_no, joined_on, status, removed_at) VALUES
  (9861, 903704, DATE '2025-02-01', 'A', NULL), (9861, 903705, DATE '2025-02-01', 'A', NULL), (9861, 903706, DATE '2025-02-01', 'I', now());

INSERT INTO access.user_permissions (user_id, permission, reason)
SELECT id, 'syllabus-copies:manage:assigned', 'Hc fixture' FROM identity.users WHERE token = 903703;
INSERT INTO access.class_access_rules (id, token, gender, note, created_at) VALUES (986101, 903703, 1, 'Hc gents classes of Hcville', now());
INSERT INTO access.class_access_rule_conditions (rule_id, field, negate, value) VALUES (986101, 'city', false, 'Hcville');
