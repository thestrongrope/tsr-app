/*
 * Fixture for the Patrol journey of the Classes with missing details list (issue 389). One active gents class, code MDC1 (not matching AY[DP]n, so the
 * runner's probe of each persona's demo classes is unaffected), taught by the invented "Persona Ladies Teacher", with a language but no start date and no city.
 * Synthetic only. Loaded by tools/patrol-lane.sh reset-personas after the persona load; re-runnable: it replaces only the row it owns.
 */
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'MDC1');
DELETE FROM classes.classes WHERE code = 'MDC1';

INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) FROM classes.classes) + 1, 'MDC1', 1, 'PIECES MISSING DETAILS DEMO', 3, NULL,
       (SELECT token FROM identity.users WHERE email = 'persona.ladiesteacher@demo.invalid'),
       1, 'Offline', NULL, 'India', 'Demo Hall', 'A';
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));
