# The source of a class MCQ

Owner domain: `assessment` · Status: live

## 1. Purpose
The server records where a class MCQ came from, so the app's `mcq_published` analytics event names the source on any device (issue 373).

## 2. Actors and scope
- **Actors:** a member who manages a class's MCQs (the class teacher, a class admin student, a super admin); a member who may copy MCQs between classes.
- **In scope:** `POST /mcq/manage/{quiz_id}/copy` (records the original), `GET /classes/{class_id}/mcq/manage` (gives `source`), the app's MCQ list screen and its publish.
- **Out of scope:** showing the source on a screen or in a report; MCQs copied between classes before the column existed (they are "own").

Words: *standard* (the MCQ carries a standard MCQ's code); *copied* (made by a copy from another class's MCQ); *own* (anything else).

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/TestQuizwritesTests.cs`; **Hurl** = `domains/assessment/spec/tests/class-mcq-source-new-api.hurl`; **Flutter** = `hosts/app/test/features/mcq_manage/mcq_publish_source_test.dart`, `mcq_manage_list_screen_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| MCQSRC-R1 | WHEN a member copies an MCQ to another class THEN the system SHALL record which MCQ the copy was made from | Must | Test: DB `TC_MCQSRC_R1_01` |
| MCQSRC-R2 | The list of a class's MCQs for the member who manages them SHALL give each MCQ's source: "standard", "copied" or "own" | Must | Test: DB `TC_MCQSRC_R1_01`; Hurl `TC-MCQSRC-R2-02` |
| MCQSRC-R3 | WHERE an MCQ is both taken from a standard MCQ and recorded as a copy, the source SHALL be "standard" | Should | Test: DB `TC_MCQSRC_R1_01` |
| MCQSRC-R4 | The system SHALL NOT treat a copy between classes as a standard MCQ in any report | Must | Test: DB `TC_MCQSRC_R1_01` (no code, not in `v_class_mcq_copies`) |
| MCQSRC-R5 | WHEN a member publishes an MCQ from the list THEN the app SHALL send `mcq_published` with the source the server gave | Must | Test: Flutter `TC-MCQSRC-R5-01`, `-02`, `-03` |
| MCQSRC-R6 | IF the server gives no source or one the app does not know THEN the app SHALL send "unknown" and still publish | Must | Test: Flutter `TC-MCQSRC-R6-01`, `-02` |
| MCQSRC-R7 | The app SHALL keep no record of an MCQ's source on the device | Must | Inspection: no `McqSourceStore` in `hosts/app` |
| MCQSRC-R8 | The system SHALL keep every existing field of the list as it is; `source` is added last | Must | Test: Hurl `manage-list.hurl` |

## 4. Data
`assessment.spot_quizzes.copied_from` (integer, null; migration `QuizCopiedFrom`): the id of the original quiz. Not a foreign key: the original may be deleted. Written only by `domain/NewQuiz.cs`.

## 5. Decisions in force
| ID | Decision | Why |
|---|---|---|
| MCQSRC-D1 | The source is computed when the list is read, not stored as a word | one fact per column; `mcq_code` already marks a standard copy |
| MCQSRC-D2 | A copy of a standard copy into another class is "copied": the standard code is not carried over | the copy reports and adherence must not count it (PHP's rule) |
| MCQSRC-D3 | A leftover `mcqSource.<id>` key of app 2.0.2 and earlier stays in the device's settings box | harmless, never read again; clearing it needs code that outlives its use |
