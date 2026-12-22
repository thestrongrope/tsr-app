/*
 * The parent links tsr-account's persona fixture does not have, for the Patrol journey persona_super_admin_parent_links_test.dart:
 * two links of the invented child "Persona Ladies Teacher" (gents; a persona that signs in to nothing), so filtering the staff list
 * by that child's token shows exactly these two next to nothing else:
 *   959101  active   father   parent Persona Finance       the one the journey revokes
 *   959102  revoked  mother   parent Persona Coordinator   revoked by Persona Super Admin
 * Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL, after the persona load. Invented members only,
 * found by their @demo.invalid email; re-runnable: it replaces only its own two rows.
 */
DELETE FROM membership.user_guardians WHERE id IN (959101, 959102);
INSERT INTO membership.user_guardians
  (id, parent_token, child_token, relationship, status, source, created_by, created_at, activated_at, revoked_by, revoked_at)
SELECT v.id,
       (SELECT token FROM identity.users WHERE email = v.parent_email),
       (SELECT token FROM identity.users WHERE email = 'persona.ladiesteacher@demo.invalid'),
       v.relationship, v.status, 'token_entry',
       (SELECT id FROM identity.users WHERE email = 'persona.superadmin@demo.invalid'),
       now() - interval '3 days', now() - interval '3 days',
       CASE v.status WHEN 'revoked' THEN (SELECT id FROM identity.users WHERE email = 'persona.superadmin@demo.invalid') END,
       CASE v.status WHEN 'revoked' THEN now() - interval '1 day' END
FROM (VALUES
  (959101, 'persona.finance@demo.invalid', 'father', 'active'),
  (959102, 'persona.coord@demo.invalid', 'mother', 'revoked')
) AS v (id, parent_email, relationship, status);

/*
 * One class of the invented child "Patrolchild" (tsr-account's persona fixture, section 8), for the end of the journey
 * persona_member_parent_invite_test.dart, where the new parent opens the child's figures: the gents class PCH1 of the same
 * "Persona Ladies Teacher", with one conducted session a week ago that the child attended, reciting 5 paras.
 * Re-runnable: it replaces only the class with this code.
 */
DELETE FROM classes.class_attendance WHERE session_id IN
  (SELECT s.id FROM classes.class_sessions s JOIN classes.classes c ON c.id = s.class_id WHERE c.code = 'PCH1');
DELETE FROM classes.class_sessions WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'PCH1');
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'PCH1');
DELETE FROM classes.classes WHERE code = 'PCH1';
INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) + 1 FROM classes.classes), 'PCH1', 1, 'PARENT CHILD DEMO', 4, current_date - 90,
       (SELECT token FROM identity.users WHERE email = 'persona.ladiesteacher@demo.invalid'),
       1, 'Offline', 'Mumbai', 'India', 'Demo Hall', 'A';
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), (SELECT max(id) FROM classes.classes));

INSERT INTO classes.class_students (id, class_id, token_no, status, created_at)
SELECT (SELECT coalesce(max(id), 0) + 1 FROM classes.class_students), c.id,
       (SELECT token FROM identity.users WHERE email = 'persona-child.one@demo.invalid'), 'A', now() - interval '60 days'
FROM classes.classes c WHERE c.code = 'PCH1';
SELECT setval(pg_get_serial_sequence('classes.class_students', 'id'), (SELECT max(id) FROM classes.class_students));

INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on)
SELECT (SELECT coalesce(max(id), 0) + 1 FROM classes.class_sessions), c.id, c.teacher, current_date - 7
FROM classes.classes c WHERE c.code = 'PCH1';
SELECT setval(pg_get_serial_sequence('classes.class_sessions', 'id'), (SELECT max(id) FROM classes.class_sessions));

INSERT INTO classes.class_attendance (id, session_id, token, present, recitation)
SELECT (SELECT coalesce(max(id), 0) + 1 FROM classes.class_attendance), s.id,
       (SELECT token FROM identity.users WHERE email = 'persona-child.one@demo.invalid'), 1, 5
FROM classes.class_sessions s JOIN classes.classes c ON c.id = s.class_id WHERE c.code = 'PCH1';
SELECT setval(pg_get_serial_sequence('classes.class_attendance', 'id'), (SELECT max(id) FROM classes.class_attendance));
