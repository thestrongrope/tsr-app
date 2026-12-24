/*
 * Fixtures of domains/membership/spec/tests/student-card-new-api.hurl (the year of birth on GET /students/{token}, issue 410): new API only, PHP has no such key, so there is no parity copy.
 * Loaded by tools/membership-contract.sh dev|test after the other membership fixtures; resets every row it owns. Synthetic only: tokens 901201 to 901203, emails on .invalid, class 99301.
 *   901201 the class's teacher, a plain member   901202 a classmate   901203 the student (year of birth 2018 on the profile)
 */
INSERT INTO identity.users (token, email)
SELECT v.token, 'card.' || v.token || '@example.invalid' FROM generate_series(901201, 901203) AS v (token)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile, birth_year)
SELECT u.id, 'Card Member ' || u.token, '1', '', CASE u.token WHEN 901203 THEN 2018 END
FROM identity.users u WHERE u.token BETWEEN 901201 AND 901203
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile, birth_year = excluded.birth_year;

DELETE FROM classes.class_students WHERE class_id = 99301;
DELETE FROM classes.classes WHERE id = 99301;
INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by)
VALUES (99301, 'CARD-G-01', 1, 'cardlk9301', 'Card Year Class', 3, current_date, 901201, 1, 'Offline', 'Pune', 'India', 'Card Hall', 'A', 901201);
INSERT INTO classes.class_students (id, class_id, token_no, joined_on, mcq_admin, status) VALUES
  (951601, 99301, 901202, current_date, 0, 'A'),
  (951602, 99301, 901203, current_date, 0, 'A');
