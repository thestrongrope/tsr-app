/*
 * The fixtures of domains/classes/spec/tests/report-missing-conduction.hurl (GET /reports/missing-conduction), for the new API's synthetic database only: the route is the notifier's, PHP's synthetic copy has no key to ask it with.
 * Loaded by tools/contract-missing-conduction.sh before every run; resets every row it owns. Synthetic only. Tokens 935011 and 935012 (emails mc.<token>@example.invalid), classes 99201 to 99203, city McHurl
 * (no other fixture uses it), every session in March 2019 and the file asks for 2019-03-04 (a Monday) to 2019-03-17 (a Sunday) explicitly. Every class meets on Mondays: 4 and 11 March are expected.
 *
 * 99201 gents MIQDAD, teacher 935011 (mobile 9000093501, India): no record, both Mondays missing.
 * 99202 gents MIQDAD, teacher 935012 (mobile 12345, too short to dial): a conducted record on Wednesday the 6th and a reason on Thursday the 14th cover both Mondays.
 * 99203 LADIES MIQDAD, teacher 935012: no record, both Mondays missing (shown only with gender=ladies).
 */
DELETE FROM classes.class_sessions WHERE class_id BETWEEN 99201 AND 99299;
DELETE FROM classes.class_schedules WHERE class_id BETWEEN 99201 AND 99299;
DELETE FROM classes.classes WHERE id BETWEEN 99201 AND 99299;

INSERT INTO identity.users (token, email)
SELECT v.token, 'mc.' || v.token || '@example.invalid' FROM (VALUES (935011), (935012)) AS v (token)
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);

INSERT INTO membership.member_profiles (user_id, name, gender, mobile, country)
SELECT u.id, 'Mc Hurl Teacher ' || v.token, '1', v.mobile, 'India' FROM (VALUES (935011, '9000093501'), (935012, '12345')) AS v (token, mobile)
JOIN identity.users u ON u.token = v.token
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile, country = excluded.country;

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by) VALUES
  (99201, 'MC-H-201', 71, 'mclnk99201', 'Mc Hurl One', 3, DATE '2019-01-07', 935011, 1, 'Offline', 'McHurl', 'India', 'Mc Hall', 'A', 900315),
  (99202, 'MC-H-202', 71, 'mclnk99202', 'Mc Hurl Two', 3, DATE '2019-01-07', 935012, 1, 'Offline', 'McHurl', 'India', 'Mc Hall', 'A', 900315),
  (99203, 'MC-L-203', 71, 'mclnk99203', 'Mc Hurl Ladies', 3, DATE '2019-01-07', 935012, 2, 'Offline', 'McHurl', 'India', 'Mc Hall', 'A', 900315);

INSERT INTO classes.class_schedules (class_id, day, hour, minute, timezone, created_by)
SELECT id, 1, 18, 0, 'Asia/Kolkata', 900315 FROM classes.classes WHERE id BETWEEN 99201 AND 99203;

INSERT INTO classes.class_sessions (class_id, teacher, conducted_on, conducted, non_conduction_reason, created_by) VALUES
  (99202, 935012, DATE '2019-03-06', 1, NULL, 935012),
  (99202, 935012, DATE '2019-03-14', 0, 'Eid', 935012);
