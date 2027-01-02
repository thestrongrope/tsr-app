/*
 * The MCQ page's Patrol journey persona_super_admin_standard_mcqs_test.dart (issue 648): one lesson of level 4 in three languages
 * (code tail ZZ-PAGE-01; English and Roman Urdu in use, Gujarati a draft) and a gents class of that level (code PMS1, id 9740001) to
 * offer a standard MCQ to. The journey itself writes the lesson ZZ-PAGE-NEW. Also for persona_reviewer_mcqs_test.dart: the persona
 * Finance may review, has the Gujarati draft above assigned to it, and its subject has its Gujarati name. Loaded by
 * tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL, for those two journeys only; re-runnable: it replaces only the
 * lessons with these codes, that class, that name, and the persona's grant and assignments.
 */
DELETE FROM assessment.standard_mcq_questions WHERE mcq_code LIKE '%-ZZ-PAGE-%';
DELETE FROM assessment.standard_mcqs WHERE code LIKE '%-ZZ-PAGE-%';
DELETE FROM assessment.mcq_sets WHERE code_tail LIKE 'ZZ-PAGE-%';
DELETE FROM classes.classes WHERE id = 9740001 OR code = 'PMS1';

INSERT INTO classes.classes
  (id, code, language_id, name, class_level_id, started_on, teacher, gender, format, city, country, location, status)
SELECT 9740001, 'PMS1', 1, 'MCQ PAGE DEMO', 4, current_date - 30,
       (SELECT token FROM identity.users WHERE email = 'persona.gentsadmin@demo.invalid'),
       1, 'Offline', 'Mumbai', 'India', 'Demo Hall', 'A';

INSERT INTO assessment.mcq_sets (id, code_tail, levels, sort_order) OVERRIDING SYSTEM VALUE VALUES (9740001, 'ZZ-PAGE-01', '{4}', 1);

INSERT INTO assessment.mcq_texts (set_id, language, code, topic, subject, lesson, name, questions, state, version, by_ai) VALUES
  (9740001, 'en', 'EN-ZZ-PAGE-01', 'Aqaed', 'Patrol page book', 'Patrol page lesson', 'One',
   '[{"question": "Patrol English question?", "answer": "Patrol English right", "option1": "Patrol English other"}]', 'in_use', 1, false),
  (9740001, 'ur', 'UR-ZZ-PAGE-01', 'Aqaed', 'Patrol page kitab', 'Patrol page sabaq', 'Ek',
   '[{"question": "Patrol Urdu sawal?", "answer": "Patrol Urdu sahih", "option1": "Patrol Urdu dusra"}]', 'in_use', 1, false),
  (9740001, 'gu', 'GU-ZZ-PAGE-01', 'Aqaed', 'Patrol page pustak', 'Patrol page path', 'Ek',
   '[{"question": "Patrol Gujarati prashn?", "answer": "Patrol Gujarati sachu", "option1": "Patrol Gujarati biju"}]', 'draft', 1, false);

INSERT INTO assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order) VALUES
  ('EN-ZZ-PAGE-01', 1, 4, 'Aqaed', 'Patrol page book', 'Patrol page lesson', 'One', 1),
  ('UR-ZZ-PAGE-01', 2, 4, 'Aqaed', 'Patrol page kitab', 'Patrol page sabaq', 'Ek', 1);
INSERT INTO assessment.standard_mcq_questions (mcq_code, question, answer, option1, sort_order) VALUES
  ('EN-ZZ-PAGE-01', 'Patrol English question?', 'Patrol English right', 'Patrol English other', 1),
  ('UR-ZZ-PAGE-01', 'Patrol Urdu sawal?', 'Patrol Urdu sahih', 'Patrol Urdu dusra', 1);

DELETE FROM access.user_permissions WHERE reason = 'patrol mcq review';
INSERT INTO access.user_permissions (user_id, permission, reason)
SELECT id, 'standard-mcqs:review:all', 'patrol mcq review' FROM identity.users WHERE email = 'persona.finance@demo.invalid';

DELETE FROM assessment.mcq_assignments WHERE token = (SELECT token FROM identity.users WHERE email = 'persona.finance@demo.invalid');
INSERT INTO assessment.mcq_assignments (set_id, language, token, assigned_by, assigned_at)
SELECT 9740001, 'gu', token, token, now() FROM identity.users WHERE email = 'persona.finance@demo.invalid';

DELETE FROM assessment.mcq_terms WHERE english = 'Patrol page book';
INSERT INTO assessment.mcq_terms (language, kind, english, text, changed_by, changed_at)
SELECT 'gu', 'subject', 'Patrol page book', 'Patrol page pustak', token, now() FROM identity.users WHERE email = 'persona.finance@demo.invalid';
