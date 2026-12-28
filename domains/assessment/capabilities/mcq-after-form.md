# A standard MCQ right after the class form

Owner domain: `assessment` (the form itself is `classes`) · Status: live

## 1. Purpose
A teacher who has just recorded a class adds a standard MCQ on what was taught, without looking for it in other screens.

## 2. Actors and scope
- **Actors:** a member who fills the class form and holds `mcqs:manage` on the class: its teacher, a current class admin student, a super admin.
- **In scope:** the offer after a saved form, and the standard MCQ list in the order that suits the lesson.
- **Out of scope:** choosing the MCQ from the typed topic; publishing (the editor and the MCQ list do that).

## 3. Requirements (current behaviour)
Tests, under `hosts/app/test/features/`: **Offer** = `classes/conduction_form_offer_test.dart`; **Order** = `mcq_manage/standard_for_lesson_test.dart`; **List** = `mcq_manage/mcq_standard_for_lesson_test.dart`. **Unit** = `api/domain/FormSubjects.Tests.cs`; **DB** = `db/tests/StandardMcqListTests.cs`; **Hurl** = `spec/tests/manage-standard-new-api.hurl`; **Patrol** = `hosts/app/integration_test/personas/persona_ladies_teacher_mcq_after_form_test.dart`.

| ID | Requirement (EARS) | Rationale | Priority | Verification |
|---|---|---|---|---|
| MCQFORM-R1 | WHEN a new class form that says the class was held is saved THEN the app SHALL offer to add a standard MCQ for that class | the moment the teacher knows what was taught | Must | Test: Offer, Patrol |
| MCQFORM-R2 | The app SHALL make the offer only after the form is saved, and SHALL confirm that it is saved whatever the teacher does with the offer | the form comes first | Must | Test: Offer |
| MCQFORM-R3 | The offer SHALL be skippable in one tap, and closing it SHALL leave the teacher where saving a form leaves them | nothing is lost by not using it | Must | Test: Offer |
| MCQFORM-R4 | IF the member may not manage the class's MCQs, or the class has no standard MCQ left to add THEN the app SHALL NOT make the offer | no dead end | Must | Test: Offer |
| MCQFORM-R5 | IF the form is waiting on the device to be sent, or the list cannot be loaded, or takes more than 3 seconds longer than the save THEN the app SHALL NOT make the offer, and SHALL show no error about it | the form was the task | Must | Test: Offer |
| MCQFORM-R6 | The app SHALL NOT make the offer when a form is edited, or says the class was not held | nothing new was taught | Must | Test: Offer |
| MCQFORM-R7 | WHEN the offer is accepted THEN the app SHALL list the standard MCQs of the subjects ticked on the form first, in the form's order, with Quran right after Arabic, then the others | less to look through | Must | Test: Order, Unit, DB, Hurl |
| MCQFORM-R8 | The list SHALL put the book the class last added a standard MCQ from first within its subject | a class works through one book | Should | Test: Order, DB |
| MCQFORM-R9 | The list SHALL leave out the standard MCQs the class has, and SHALL let the teacher show all of them and search | no doubles, nothing hidden for good | Must | Test: List, Order |
| MCQFORM-R10 | WHEN the teacher picks an MCQ THEN the system SHALL add it to the class and open it in the editor | one tap | Must | Test: List, Patrol |
| MCQFORM-R11 | The system SHALL NOT publish the MCQ, or tell the students of it, until the teacher publishes it | publishing notifies the whole class | Must | Test: Hurl (`manage-standard-copy.hurl`: a copy is a draft) |
| MCQFORM-R12 | IF adding the MCQ fails THEN the app SHALL say so and keep the list open | the teacher can try again | Must | Test: List |
| MCQFORM-R13 | IF the teacher taps an MCQ twice THEN the system SHALL add it once | no doubles | Must | Test: List |

## 4. Interfaces
- **Screens:** the class form (`hosts/app/lib/features/classes/screens/conduction_form_screen.dart`), the offer and the list (`hosts/app/lib/features/mcq_manage`); the list takes the ticked subjects as `?taught=arabic,aqaed`.
- **API:** `GET /classes/{class_id}/mcq/standard` (`formSubject` of each topic, `lastBook`) and the copy route (`spec/api.yaml`).

## 5. Data
Reads `assessment.standard_mcqs` and `assessment.spot_quizzes`; a copy writes a draft quiz. A topic's form subject comes from a list of names (`api/domain/FormSubjects.cs`): a new topic name has to be added there, until then its MCQs come after the ticked subjects.

## 6. Decisions
- **MCQFORM-D1:** the offer is made after every held form; "Don't ask again for this class" is added only if teachers ask for it (owner, 27 Dec 2026).
- **MCQFORM-D2:** the typed topic does not choose the MCQ: it names the lesson too seldom.
