/*
 * Two standard MCQs for the Patrol journey persona_ladies_teacher_mcq_after_form_test.dart: level 4 (the class AYP1's), English.
 * Their codes sort after every other one, so without the form's subject they stand last in the list; the topic of the second, Urdu,
 * is the class form's "Other". Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL; re-runnable: it
 * replaces only the MCQs with these codes.
 */
DELETE FROM assessment.standard_mcq_questions WHERE mcq_code IN ('ZZ-PATROL-1', 'ZZ-PATROL-2');
DELETE FROM assessment.standard_mcqs WHERE code IN ('ZZ-PATROL-1', 'ZZ-PATROL-2');

INSERT INTO assessment.standard_mcqs (id, code, language_id, level_id, topic, subject, lesson, name, sort_order) VALUES
  (9730101, 'ZZ-PATROL-1', 1, 4, 'Aqaed', 'Patrol beliefs book', 'Patrol beliefs', 'One', 1),
  (9730102, 'ZZ-PATROL-2', 1, 4, 'ઉર્દુ', 'Patrol Urdu book', 'Patrol Urdu', 'One', 2);

INSERT INTO assessment.standard_mcq_questions (id, mcq_code, question, answer, option1) VALUES
  (9730101, 'ZZ-PATROL-1', 'Patrol beliefs question?', 'Right', 'Wrong'),
  (9730102, 'ZZ-PATROL-2', 'Patrol Urdu question?', 'Right', 'Wrong');
