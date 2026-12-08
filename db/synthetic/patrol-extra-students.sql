/*
 * The class with legacy extra-student text that tsr-account's persona fixture does not have, for the Patrol journey
 * persona_super_admin_extra_students_test.dart: ONE dedicated gents class, code XST1, level 1 (no other journey's class
 * or level count changes), no students and no sessions, taught by the invented "Persona Ladies Teacher" (who signs in to nothing).
 * Its extra_students holds two invented names, so migrating makes two members enrolled in it (active count 0 to 2).
 * Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL, after the persona load; re-runnable: it
 * replaces only the class with this code.
 */
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'XST1');
DELETE FROM classes.classes WHERE code = 'XST1';
INSERT INTO classes.classes
  (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, extra_students)
SELECT (SELECT max(id) + 1 FROM classes.classes), 'XST1', 1, 'xst1patrol', 'EXTRA STUDENTS DEMO', 1, current_date - 90,
       (SELECT token FROM identity.users WHERE email = 'persona.ladiesteacher@demo.invalid'),
       1, 'Offline', 'Mumbai', 'India', 'Demo Hall', 'A', E'Extra One\nExtra Two, 0000000000';

SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));
