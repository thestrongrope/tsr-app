# A class's MCQ list

Owner domain: `assessment` · Status: live

## 1. Purpose
A member who manages a class's MCQs sees all of them, newest first, and finds one by searching, however many the class has.

## 2. Actors and scope
- **Actors:** the class teacher, a current class admin student, a super admin.
- **In scope:** the MCQ Management screen and `GET /classes/{class_id}/mcq/manage`.
- **Out of scope:** searching across classes; the standard MCQ library and the copy picker.

## 3. Requirements (current behaviour)
Tests: **App** = `hosts/app/test/features/mcq_manage/mcq_manage_list_paging_test.dart`; **Unit** = `api/features/manage-list/ManageList.Tests.cs`; **DB** = `db/tests/TestQuizwritesTests.cs` `TC_MCQLIST_R3_01`; **Hurl** = `spec/tests/manage-list-new-api.hurl`.

| ID | Requirement (EARS) | Rationale | Priority | Verification |
|---|---|---|---|---|
| MCQLIST-R1 | WHEN the end of the loaded list comes into reach and more MCQs exist THEN the app SHALL load the next page, also when a page does not fill the window | every MCQ is reachable | Must | Test: App |
| MCQLIST-R2 | IF a further page cannot be loaded THEN the app SHALL keep what it shows and offer Retry, without asking again by itself | no silent failure, no loop | Must | Test: App |
| MCQLIST-R3 | WHEN a search text is given THEN the system SHALL list the class's MCQs whose name or topic contains it, without regard to case, with every character read as itself | find one among many | Must | Test: Unit, DB, Hurl |
| MCQLIST-R4 | WHEN the search text is the class's own code THEN the system SHALL list all the class's MCQs | every MCQ here is that class's | Should | Test: Unit, DB, Hurl |
| MCQLIST-R5 | WHEN the search text changes THEN the app SHALL start again at the first page and SHALL drop answers that belong to the earlier text | the list matches the field | Must | Test: App |
| MCQLIST-R6 | A search SHALL page and count only what it finds and SHALL NOT change who may see the list | same reach | Must | Test: DB, Hurl |

## 4. Interfaces
- **Screen:** MCQ Management (`hosts/app/lib/features/mcq_manage`); the search waits 350 ms after typing.
- **API:** `GET /classes/{class_id}/mcq/manage`, optional `q` (`spec/api.yaml`).

## 5. Data
Reads `assessment.spot_quizzes`; nothing is written.
