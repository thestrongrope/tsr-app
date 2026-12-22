# Extra student's year of birth

Owner domain: `classes` (the year is stored by `membership`) · Status: built (API and app)

## 1. Purpose
An extra student is added to a class by someone else, so nothing else records how old they are. Whoever manages the class's students can record a year of birth for them (issue 410).

## 2. Actors and scope
- **Actors:** whoever may update the class (`classes:update`: administrators, coordinators of the class); for bulk add, whoever may enrol in it (`students:enrol`).
- **In scope:** the year on the student edit form and the Students tab of Manage class, and as an optional item of a bulk add line.
- **Out of scope:** a full date of birth; a member's own year (the class request form, `membership`'s `capabilities/class-request.md`); reports, downloads and the copied student details; placing by age.

## 3. Requirements (current behaviour)
Tests: **Unit** = `domains/classes/api/domain/BirthYear.Tests.cs`, `BulkLines.Tests.cs`; **DB** = `db/tests/StudentBirthYearTests.cs`, `BulkAddTests.cs`, `TestDeletionTests.cs`, `LinkMoveTests.cs`; **Hurl** = `domains/classes/spec/tests/class-student-edit-new-api.hurl` (new API only: PHP has no such field); **Flutter** = `hosts/app/test/features/classes/extra_student_birth_year_test.dart`; **Patrol** = `hosts/app/integration_test/personas/persona_coordinator_claim_link_test.dart` (the year steps are written, not yet run).

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| BIRTH-R1 | WHEN a person who may update the class saves a year of birth for an extra student THEN the system SHALL store it and show it, with the approximate age, on that student's line | Must | Test: DB `An_extra_students_year_is_stored_...`; Flutter `an extra student is offered the field, ...`, `the list shows the year and age ...`; Patrol |
| BIRTH-R2 | The year of birth SHALL be optional, and an edit that sends it empty SHALL clear it | Must | Test: DB `Null_or_empty_text_clears_the_year`; Flutter `an emptied field clears the year`; Hurl |
| BIRTH-R3 | IF the year is not a whole number from 1900 to the current year, or the student of a non-empty year is not an extra student, THEN the system SHALL refuse the edit (422), say why and save nothing | Must | Test: Unit `BirthYearTests`; DB `Anything_else_is_refused_...`, `A_year_for_a_student_who_is_not_an_extra_student_is_refused_...`; Flutter `a bad year keeps the dialog open ...`; Hurl |
| BIRTH-R4 | WHEN students are added in bulk THEN the system SHALL accept an optional year of birth as the third item of a line (`name, mobile, year` or `name,, year`), reject a line with a bad year with a reason, and read a line without one as before; a line that enrols an existing member SHALL NOT change that member's year | Should | Test: Unit `BulkLinesTests`; DB `A_line_with_a_year_...`, `A_line_that_enrols_an_existing_member_...`; Flutter `the bulk dialog says a year may follow`; Hurl |
| BIRTH-R5 | The system SHALL answer the year only to a caller who may update the class, and only for an extra student | Must | Test: DB `A_caller_without_classes_update_sees_no_year_and_cannot_write_one`, `A_members_own_profile_answer_does_not_carry_the_year`; Hurl |
| BIRTH-R6 | Recording a year of birth SHALL NOT put the student on the list of people waiting for a class | Must | Test: DB `An_extra_students_year_is_stored_...` |
| BIRTH-R7 | WHEN an edit does not send the year THEN the system SHALL keep the stored one; the app SHALL send it only when the year was changed in the dialog | Must | Test: DB `An_edit_without_the_key_keeps_the_stored_year`; Flutter `an untouched year is not sent, ...`; Hurl |
| BIRTH-R8 | WHEN the account is deleted THEN the system SHALL erase the year | Must | Test: DB `A_completion_erases_what_PHP_erases_...` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement | Priority | Verification |
|---|---|---|---|---|
| BIRTH-Q1 | Security | The year SHALL NOT appear in an outbox event or a log | Must | Test: DB (the outbox); Inspection (logs) |

## 5. Rules and permissions
Who is an extra student: `api/domain/ExtraStudent.cs`, for every account of the token. The year's range and form: `api/domain/BirthYear.cs`.

## 6. Interfaces
- **Screens:** Manage class, Students tab: the edit form's "Year of birth (optional)" field (only when the server answers `birthYear`), the student line "Born 2014 (about 12)", the bulk add dialog.
- **API:** `birthYear` on `PUT /classes/{id}/students/{token}`, on each student of the roster answers, and the third item of `POST /classes/{id}/students/bulk` (`spec/api.yaml`).
- **Events:** none carry it.

## 7. Data
`membership.member_profiles.birth_year`, published as `membership.v_member_birth_years`. Personal data, often of a child. Erased with the account; removed with the profile when an extra student is linked to a member (the member's own details stand; test: DB `The_extra_students_year_of_birth_is_not_carried_to_the_member_and_is_not_kept`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| BIRTH-D1 | A year, not an age or a full date | An age goes out of date; a date is more personal data than the need shows |
| BIRTH-D2 | Kept on the profile, not on a class request | A class request puts a person on the waiting list |

## 9. Known limitations, gaps and open questions
- A student who gets their own email address or signs in stops being an extra student: the year stays stored, is no longer answered, and cannot be seen or cleared in the app. Deleting the account clears it.
- A coordinator who adds another class's extra student by number sees their year, as they already see their mobile and email.
- The age is the current year less the year of birth, so it can be one high.
