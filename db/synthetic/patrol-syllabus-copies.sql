/*
 * Fixture for the Patrol journey of syllabus hard copies (issue 400, persona_ladies_teacher_hard_copies_test.dart), loaded by tools/patrol-lane.sh for that journey only, because it gives a persona a right.
 * One syllabus item of level 3 (MIQDAD), for the class RTM1 (patrol-dec-21-pieces.sql, one active student), and the invented "Persona Finance" as the handler: the named grant and a rule for
 * every gents class. Synthetic only; re-runnable: it replaces only the rows it owns.
 */
DELETE FROM classes.syllabus_copy_requests WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'RTM1');
DELETE FROM classes.syllabus WHERE subject_name = 'Patrol Hard Copy Reader';
DELETE FROM access.class_access_rules WHERE note = 'patrol hard copies';
DELETE FROM access.user_permissions WHERE reason = 'patrol hard copies';

INSERT INTO classes.syllabus (id, level_id, subject_name, link_type, url, sort_order, is_active, created_by)
SELECT (SELECT coalesce(max(id), 0) FROM classes.syllabus) + 1, 3, 'Patrol Hard Copy Reader', 'pdf', 'https://example.invalid/reader.pdf', 1, 1, c.teacher
FROM classes.classes c WHERE c.code = 'RTM1';

INSERT INTO access.user_permissions (user_id, permission, reason)
SELECT id, 'syllabus-copies:manage:assigned', 'patrol hard copies' FROM identity.users WHERE email = 'persona.finance@demo.invalid';
INSERT INTO access.class_access_rules (id, token, gender, note, created_at)
SELECT (SELECT coalesce(max(id), 0) FROM access.class_access_rules) + 1, token, 1, 'patrol hard copies', now() FROM identity.users WHERE email = 'persona.finance@demo.invalid';
