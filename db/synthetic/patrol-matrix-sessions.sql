/*
 * Three sessions of AYP1 (the persona fixture: the ladies class of the "Persona Ladies Teacher"), for the Patrol journey
 * persona_ladies_teacher_student_matrix_test.dart: held 10, 6 and 3 days ago, after its one student, "Persona Teach Ladies", joined
 * (14 days ago). She attended the first two, so the Student Matrix shows her 67% attendance and the page behind it 2 present of 3.
 * Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL, after the persona load; re-runnable: it replaces
 * only the sessions of AYP1.
 */
DELETE FROM classes.class_attendance WHERE session_id IN
  (SELECT s.id FROM classes.class_sessions s JOIN classes.classes c ON c.id = s.class_id WHERE c.code = 'AYP1');
DELETE FROM classes.class_sessions WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'AYP1');

INSERT INTO classes.class_sessions (id, class_id, teacher, conducted_on, conducted)
SELECT (SELECT coalesce(max(id), 0) FROM classes.class_sessions) + v.n, c.id, c.teacher, current_date - v.ago, 1
FROM (VALUES (1, 10), (2, 6), (3, 3)) AS v (n, ago)
JOIN classes.classes c ON c.code = 'AYP1';
SELECT setval(pg_get_serial_sequence('classes.class_sessions', 'id'), (SELECT max(id) FROM classes.class_sessions));

INSERT INTO classes.class_attendance (id, session_id, token, present, recitation)
SELECT (SELECT coalesce(max(id), 0) FROM classes.class_attendance) + row_number() OVER (ORDER BY s.conducted_on), s.id,
       (SELECT token FROM identity.users WHERE email = 'persona-teach.ladies@demo.invalid'),
       CASE WHEN s.conducted_on = current_date - 3 THEN 0 ELSE 1 END, 0
FROM classes.class_sessions s JOIN classes.classes c ON c.id = s.class_id WHERE c.code = 'AYP1';
SELECT setval(pg_get_serial_sequence('classes.class_attendance', 'id'), (SELECT max(id) FROM classes.class_attendance));
