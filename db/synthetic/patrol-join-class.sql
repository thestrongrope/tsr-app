/*
 * The open class a join link names, for the Patrol journey persona_member_join_class_test.dart: ONE dedicated gents class,
 * code JIN1, link jn1patrol (classes.link holds 10 characters at most), level 1, no students and no sessions, taught by the
 * invented "Persona Ladies Teacher" (who signs in to nothing). The persona member (gents, enrolled only in AYD1) is not in it,
 * so joining through the link adds it to their list. Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's
 * PostgreSQL, after the persona load; re-runnable: it replaces only the class with this code.
 */
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'JIN1');
DELETE FROM classes.classes WHERE code = 'JIN1';
INSERT INTO classes.classes
  (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) + 1 FROM classes.classes), 'JIN1', 1, 'jn1patrol', 'JOIN LINK DEMO', 1, current_date - 90,
       (SELECT token FROM identity.users WHERE email = 'persona.ladiesteacher@demo.invalid'),
       1, 'Offline', 'Mumbai', 'India', 'Demo Hall', 'A';

SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));
