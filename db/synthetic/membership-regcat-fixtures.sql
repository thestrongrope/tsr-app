/*
 * The fixtures of the Registrations page's categories (issue 391): what report-registrations-{new,removed}{,-download}-new-api.hurl read. New API only (PHP has no such route), so there is no parity copy.
 * Loaded by tools/membership-contract.sh after the B5D fixtures; resets every row it owns by token and explicit id. Synthetic only: tokens 906101 to 906199, emails regcat.<token>@example.invalid (or exactly
 * <token>@thestrongrope.com for the placeholder form), classes 9891 to 9893, registrations 954101 and up, access rule 954101.
 *
 *   STAFF   906101 super administrator (role 1)  906102 gents administrator (role 3)  906103 ladies administrator (role 4)  906104 coordinator of the gents' level 3 (role 5)  906105 teacher  906106 plain member
 *   CLASSES 9891 gents, active  9892 gents, deactivated  9893 ladies, active
 *   PEOPLE  906111 gents, never placed  906112 ladies, never placed  906113 gents, removed from 9891 in March and from 9892 (deactivation) in June  906114 ladies, removed from 9893
 *           906115 gents, removed from 9892 and active in 9891 (in neither list)  906116 gents, removed, placeholder email (hidden)
 */
INSERT INTO identity.users (token, email)
SELECT v.token, 'regcat.' || v.token || '@example.invalid' FROM generate_series(906101, 906199) AS v (token)
WHERE v.token IN (906101, 906102, 906103, 906104, 906105, 906106, 906111, 906112, 906113, 906114, 906115, 906116)
  AND NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = v.token);
UPDATE identity.users SET email = 'regcat.' || token || '@example.invalid' WHERE token BETWEEN 906101 AND 906199 AND email <> 'regcat.' || token || '@example.invalid';
UPDATE identity.users SET email = '906116@thestrongrope.com' WHERE token = 906116;

INSERT INTO membership.member_profiles (user_id, name, gender, mobile, city, state, country, zip)
SELECT u.id, 'Regcat Member ' || u.token, CASE WHEN u.token IN (906103, 906112, 906114) THEN '2' ELSE '1' END, '+91000061' || right(u.token::text, 4), 'Pune', 'MH', 'India', '411001'
FROM identity.users u WHERE u.token BETWEEN 906101 AND 906199
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender, mobile = excluded.mobile, city = excluded.city, state = excluded.state, country = excluded.country, zip = excluded.zip;

DELETE FROM access.user_roles WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 906101 AND 906199);
INSERT INTO access.user_roles (user_id, roleid)
SELECT u.id, CASE u.token WHEN 906101 THEN 1 WHEN 906102 THEN 3 WHEN 906103 THEN 4 ELSE 5 END FROM identity.users u WHERE u.token IN (906101, 906102, 906103, 906104);
DELETE FROM access.class_access_rule_conditions WHERE rule_id = 954101;
DELETE FROM access.class_access_rules WHERE id = 954101;
INSERT INTO access.class_access_rules (id, token, gender, note, created_at) VALUES (954101, 906104, 1, 'Regcat level 3', now());
INSERT INTO access.class_access_rule_conditions (rule_id, field, negate, level_id) VALUES (954101, 'level', false, 3);

DELETE FROM membership.class_registrations WHERE token BETWEEN 906101 AND 906199;
DELETE FROM classes.class_students WHERE token_no BETWEEN 906101 AND 906199;

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by) VALUES
  (9891, 'RGC-G-91', 1, 'rgclnk9891', 'Regcat Gents', 3, DATE '2025-09-01', 906105, 1, 'Offline', 'Pune', 'India', 'Regcat Hall', 'A', 906101),
  (9892, 'RGC-G-92', 1, 'rgclnk9892', 'Regcat Closed', 3, DATE '2025-09-01', 906105, 1, 'Offline', 'Pune', 'India', 'Regcat Hall', 'I', 906101),
  (9893, 'RGC-L-93', 1, 'rgclnk9893', 'Regcat Ladies', 3, DATE '2025-09-01', 906105, 2, 'Offline', 'Pune', 'India', 'Regcat Hall', 'A', 906101)
ON CONFLICT (id) DO UPDATE SET code = excluded.code, teacher = excluded.teacher, gender = excluded.gender, status = excluded.status;

INSERT INTO membership.class_registrations (id, token, for_classid, preferred_location, status, created_at) VALUES
  (954101, 906111, 9891, 'Regcat Camp', 'Pending', TIMESTAMPTZ '2025-04-01 10:00:00+00'),
  (954102, 906112, NULL, NULL, 'Pending', TIMESTAMPTZ '2025-04-02 10:00:00+00'),
  (954103, 906113, 9891, NULL, 'Accepted', TIMESTAMPTZ '2025-01-05 10:00:00+00');

INSERT INTO classes.class_students (class_id, token_no, joined_on, status, removed_at, removed_reason) VALUES
  (9891, 906113, DATE '2025-01-10', 'I', TIMESTAMPTZ '2025-03-10 10:00:00+00', 'Regcat moved away'),
  (9892, 906113, DATE '2025-04-01', 'I', TIMESTAMPTZ '2025-06-11 10:00:00+00', 'Class deactivated: regcat'),
  (9893, 906114, NULL, 'I', TIMESTAMPTZ '2025-05-01 10:00:00+00', 'Regcat ladies left'),
  (9892, 906115, DATE '2025-01-10', 'I', TIMESTAMPTZ '2025-03-10 10:00:00+00', 'Regcat moved on'),
  (9891, 906115, DATE '2025-03-11', 'A', NULL, NULL),
  (9891, 906116, DATE '2025-01-10', 'I', TIMESTAMPTZ '2025-03-10 10:00:00+00', 'Regcat placeholder');
