/*
 * A class with a published MCQ and one student's answers, for the Patrol journey persona_gents_admin_mcq_student_answers_test.dart:
 * ONE gents class, code MSC1, level 4, taught by the invented "Persona Gents Admin" (who also manages AYD1 and AYD2 by role). Its quiz
 * "Patrol answers quiz" is published and has two questions; the invented "Persona Member" answered both (the first right, the second
 * wrong), so the quiz's scores list one student and that student's answers show a right and a wrong question. The code does not match
 * AY[DP]n, so the runner's probe of each persona's demo classes is unaffected. Loaded by tools/patrol-lane.sh reset-personas into a
 * Patrol lane's PostgreSQL, after the persona load; re-runnable: it replaces only the class and quizzes with these codes.
 * Below it the class has 24 older drafts, more than one page of its MCQ list, for persona_gents_admin_mcq_list_test.dart.
 */
DELETE FROM assessment.spot_quiz_responses WHERE spot_quiz_id IN (SELECT id FROM assessment.spot_quizzes WHERE code = 'patrol-answers-quiz');
DELETE FROM assessment.spot_quiz_questions WHERE spot_quiz_id IN (SELECT id FROM assessment.spot_quizzes WHERE code = 'patrol-answers-quiz');
DELETE FROM assessment.spot_quizzes WHERE code = 'patrol-answers-quiz' OR code LIKE 'patrol-older-%';
DELETE FROM classes.class_students WHERE class_id IN (SELECT id FROM classes.classes WHERE code = 'MSC1');
DELETE FROM classes.classes WHERE code = 'MSC1';

INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT (SELECT max(id) + 1 FROM classes.classes), 'MSC1', 1, 'MCQ ANSWERS DEMO', 4, current_date - 90,
       (SELECT token FROM identity.users WHERE email = 'persona.gentsadmin@demo.invalid'),
       1, 'Offline', 'Mumbai', 'India', 'Demo Hall', 'A';
SELECT setval(pg_get_serial_sequence('classes.classes', 'id'), greatest((SELECT max(id) FROM classes.classes), 1));

-- First, so that their ids are lower and the published quiz stays on top.
INSERT INTO assessment.spot_quizzes (code, language_id, level_id, name, class_id, topic, restrict_to_class, created_by)
SELECT 'patrol-older-' || n, 1, 4, 'Patrol older quiz ' || n, c.id, 'Patrol older topic', 1, c.teacher
FROM classes.classes c, generate_series(1, 24) AS n WHERE c.code = 'MSC1' ORDER BY n;

INSERT INTO assessment.spot_quizzes (code, language_id, level_id, name, class_id, topic, restrict_to_class, published_at, created_by)
SELECT 'patrol-answers-quiz', 1, 4, 'Patrol answers quiz', c.id, 'Patrol answers topic', 1, now() - interval '1 day', c.teacher
FROM classes.classes c WHERE c.code = 'MSC1';

INSERT INTO assessment.spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer)
SELECT q.id, false, v.question, v.o1, v.o2, v.o3, v.o4, v.answer
FROM assessment.spot_quizzes q,
     (VALUES ('Patrol question one?', 'Alpha right', 'Alpha b', 'Alpha c', 'Alpha d', 1),
             ('Patrol question two?', 'Beta a', 'Beta right', 'Beta c', 'Beta d', 2)) AS v(question, o1, o2, o3, o4, answer)
WHERE q.code = 'patrol-answers-quiz';

INSERT INTO assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct)
SELECT q.id, qq.id, u.token,
       CASE qq.answer WHEN 1 THEN qq.option1 ELSE qq.option3 END,
       CASE qq.answer WHEN 1 THEN qq.option1 ELSE qq.option2 END,
       CASE qq.answer WHEN 1 THEN 1 ELSE 0 END
FROM assessment.spot_quizzes q
JOIN assessment.spot_quiz_questions qq ON qq.spot_quiz_id = q.id
JOIN identity.users u ON u.email = 'persona.member@demo.invalid'
WHERE q.code = 'patrol-answers-quiz';
