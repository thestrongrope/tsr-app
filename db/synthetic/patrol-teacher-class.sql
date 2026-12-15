/*
 * A class taught by the persona gents admin, for the Patrol journey persona_gents_admin_home_classes_test.dart: ONE gents class,
 * code HTC1, level 4 (Ammar, which tools/patrol-lane.sh gives a placeholder guide), no students and no sessions. Its teacher is the
 * invented "Persona Gents Admin", who also manages AYD1 and AYD2 by role, so Home lists HTC1 first. The code does not match AY[DP]n,
 * so the runner's probe of each persona's demo classes is unaffected. Loaded by tools/patrol-lane.sh reset-personas into a Patrol
 * lane's PostgreSQL, after the persona load; re-runnable: it replaces only the class with this code.
 */
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'HTC1');
DELETE FROM classes.classes WHERE code = 'HTC1';
INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) + 1 FROM classes.classes), 'HTC1', 1, 'HOME TEACHER DEMO', 4, current_date - 90,
       (SELECT token FROM identity.users WHERE email = 'persona.gentsadmin@demo.invalid'),
       1, 'Offline', 'Mumbai', 'India', 'Demo Hall', 'A';

SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));
