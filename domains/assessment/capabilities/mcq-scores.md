# MCQ scores and one student's answers

Owner domain: `assessment` · Status: built (API and app screens)

## 1. Purpose
A teacher or class admin sees, for one MCQ of their class, each student who answered with the score, and opens one student's answers beside the correct answers, so they can help that student. Issue 325.

## 2. Actors and scope
- **Actors:** a member who holds `mcqs:manage` on the MCQ's class (its teacher, a current class admin student, a super admin).
- **In scope:** the scores list; one student's answers.
- **Out of scope:** the option number the student chose (only the chosen text is stored); what a student sees of their own result (`GET /mcq/quizzes/{q}/my-score`); MCQ figures in reports.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| MCQS-R1 | WHEN a member who may manage the MCQs of a class opens the scores of one of its MCQs THEN the system SHALL list each student who answered, with the time of the answer, the count of correct answers and the count of questions answered | The list | Must | Test: Hurl `manage-scores-new-api.hurl`; `db/tests/TestQuizwritesTests.cs` `The_scores_and_the_offline_screen_reach_only_a_manager_of_the_class_and_a_refusal_carries_nothing` |
| MCQS-R2 | The system SHALL show one row per student in the scores, and SHALL NOT merge students who have the same name; each row SHALL carry the student's token | Two same-named students were one row with summed answers | Must | Test: `TestQuizwritesTests` `Two_students_with_one_name_are_two_rows_each_with_its_token`; Hurl `manage-scores-new-api.hurl`; app `mcq_student_answers_test.dart` (token parsing) |
| MCQS-R3 | WHEN a member who may manage the MCQs of a class opens one student's answers to one of its MCQs THEN the system SHALL show the student's name and token, the totals, and for each question the question, the student's answer, the correct answer and whether the student was right | The teacher sees where the student went wrong | Must | Test: `TestQuizwritesTests` `One_students_answers_come_with_the_key_the_name_and_no_contact_and_no_attempt_is_a_404`; Hurl `manage-score-answers-new-api.hurl`; app `mcq_student_answers_test.dart` |
| MCQS-R4 | IF the member may not manage the MCQs of that class THEN the system SHALL refuse (403) and SHALL show no answer | Answers and the key are for the class's managers | Must | Test: `TestQuizwritesTests` (the refusal test covers the route); Hurl `manage-score-answers-new-api.hurl` |
| MCQS-R5 | IF the student gave no answer to that MCQ THEN the system SHALL answer 404 "No attempt found" | No empty page | Must | Test: `TestQuizwritesTests` (same test as R3); Hurl `manage-score-answers-new-api.hurl` |
| MCQS-R6 | The system SHALL NOT show the student's mobile number or email on this page | The roster hides contacts from a teacher | Must | Test: `TestQuizwritesTests` (R3 test, body holds no `@`, `mobile` or `email`); Hurl `manage-score-answers-new-api.hurl` |
| MCQS-R7 | WHEN a member taps a student in the scores list in the app THEN the app SHALL open that student's answers | The request | Must | Test: app `mcq_student_answers_test.dart` `tapping a student in the scores opens that student by token` |

## 4. Quality requirements (ISO/IEC 25010)
None beyond the project's. The lists are capped (scores 5000 rows, answers 5000).

## 5. Rules and permissions
`mcqs:manage` on the MCQ's class (`ManageAccess.CanAsync`). Order on both routes: 401, quiz 404, class 404, 403, then the read.

## 6. Interfaces
- **API:** `GET /mcq/manage/{quiz_id}/scores` (items carry `token`), `GET /mcq/manage/{quiz_id}/scores/{token}` (`spec/api.yaml`; slices `features/manage-scores`, `features/manage-score-answers`). The answers' shape is the student's own result (`domain/QuizResult.cs`, read by `domain/QuizAnswers.cs`) plus `quiz` and `student {token, name}`.
- **Screens:** `hosts/app/lib/features/mcq_manage/screens/mcq_scores_screen.dart` (rows are tappable when the API sends a token), `mcq_student_answers_screen.dart`. The right/wrong mark is an icon and a word, not colour alone.

## 7. Data
Reads `assessment.spot_quiz_responses`, `assessment.spot_quiz_questions`, `assessment.spot_quizzes` and, through views, `membership.v_members` (name), `classes.v_classes`. Writes nothing.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| MCQS-D1 | Rows are grouped by token, not name (PHP grouped by name) | MCQS-R2 |
| MCQS-D2 | A token with answers but no member row is "No attempt found", as the scores list leaves such a row out | Same rule on both routes |

## 9. Known limitations, gaps and open questions
- The chosen option's number is not stored, so `selected` is always 0; only the text is shown.
- The PHP route list has no per-student route; the scores file runs on the new API only, because PHP merged same-named students.
