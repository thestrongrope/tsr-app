# A student's year of birth

Owner domain: `classes` (the year is stored by `membership`) · Status: built (API and app)

## 1. Purpose
Age guides which class suits a student. An extra student is added to a class by someone else, so nothing else records how old they are: whoever manages the class's students can record a year of birth for them. The class's teacher, its coordinators and administrators see a student's year on the student's card (issue 410).

## 2. Actors and scope
- **Actors:** writing: whoever may update the class (`classes:update`: administrators, coordinators of the class); for bulk add, whoever may enrol in it (`students:enrol`). Reading the card: the class's teacher as well (`class-students:update`).
- **In scope:** the year on the student edit form and the Students tab of Manage class, as an optional item of a bulk add line, and on the student's card.
- **Out of scope:** a full date of birth; recording a member's own year (the class request form, `membership`'s `capabilities/class-request.md`; the card only shows it); the year on any other list, in reports, downloads and the copied student details; placing by age.

## 3. Requirements (current behaviour)
Tests: **Unit** = `domains/classes/api/domain/BirthYear.Tests.cs`, `BulkLines.Tests.cs`; **DB** = `db/tests/StudentBirthYearTests.cs`, `BulkAddTests.cs`, `TestDeletionTests.cs`, `LinkMoveTests.cs`; **Hurl** = `domains/classes/spec/tests/class-student-edit-new-api.hurl`, for the card `domains/membership/spec/tests/student-card-new-api.hurl` (new API only: PHP has no such field); **Flutter** = `hosts/app/test/features/classes/extra_student_birth_year_test.dart`; **Patrol** = `hosts/app/integration_test/personas/persona_coordinator_claim_link_test.dart` and `persona_ladies_teacher_copy_students_test.dart` (run on 23 Dec 2026, iPhone simulator). Card: **Card DB** = `db/tests/StudentCardBirthYearTests.cs`; **Card Flutter** = `hosts/app/test/features/members/entity_cards_test.dart`, `features/classes/open_student_details_test.dart`, `features/admin/student_transfers_screen_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| BIRTH-R1 | WHEN a person who may update the class saves a year of birth for an extra student THEN the system SHALL store it and show it, with the approximate age, on that student's line | Must | Test: DB `An_extra_students_year_is_stored_...`; Flutter `an extra student is offered the field, ...`, `the list shows the year and age ...`; Patrol |
| BIRTH-R2 | The year of birth SHALL be optional, and an edit that sends it empty SHALL clear it | Must | Test: DB `Null_or_empty_text_clears_the_year`; Flutter `an emptied field clears the year`; Hurl |
| BIRTH-R3 | IF the year is not a whole number from 1900 to the current year, or the student of a non-empty year is not an extra student, THEN the system SHALL refuse the edit (422), say why and save nothing | Must | Test: Unit `BirthYearTests`; DB `Anything_else_is_refused_...`, `A_year_for_a_student_who_is_not_an_extra_student_is_refused_...`; Flutter `a bad year keeps the dialog open ...`; Hurl |
| BIRTH-R4 | WHEN students are added in bulk THEN the system SHALL accept an optional year of birth as the third item of a line (`name, mobile, year` or `name,, year`), reject a line with a bad year with a reason, and read a line without one as before; a line that enrols an existing member SHALL NOT change that member's year | Should | Test: Unit `BulkLinesTests`; DB `A_line_with_a_year_...`, `A_line_that_enrols_an_existing_member_...`; Flutter `the bulk dialog says a year may follow`; Hurl |
| BIRTH-R5 | On the class roster answers the system SHALL answer the year only to a caller who may update the class, and only for an extra student | Must | Test: DB `A_caller_without_classes_update_sees_no_year_and_cannot_write_one`, `A_members_own_profile_answer_does_not_carry_the_year`; Hurl |
| BIRTH-R6 | Recording a year of birth SHALL NOT put the student on the list of people waiting for a class | Must | Test: DB `An_extra_students_year_is_stored_...` |
| BIRTH-R7 | WHEN an edit does not send the year THEN the system SHALL keep the stored one; the app SHALL send it only when the year was changed in the dialog | Must | Test: DB `An_edit_without_the_key_keeps_the_stored_year`; Flutter `an untouched year is not sent, ...`; Hurl |
| BIRTH-R8 | WHEN the account is deleted THEN the system SHALL erase the year | Must | Test: DB `A_completion_erases_what_PHP_erases_...` |
| BIRTH-R9 | WHEN a student's card is read by someone who may update, or set the class-admin flag in, one of the student's current active classes THEN the system SHALL answer the year, or that none is recorded | Must | Test: Card DB `The_teacher_a_coordinator_and_an_administrator_see_the_year`, `With_neither_the_key_is_there_and_null`; Hurl; Card Flutter `student card year of birth` |
| BIRTH-R10 | IF anyone else reads the card, a classmate and a quiz-flagged student included, THEN the system SHALL NOT answer the year | Must | Test: Card DB `A_classmate_a_quiz_flagged_student_...`, `A_caller_who_may_read_the_class_but_not_change_it_...`; Hurl |
| BIRTH-R11 | The year on the card SHALL be the one from the student's latest class request that has a plausible one (1900 to the current year), else the one recorded by staff | Must | Test: Card DB `The_latest_registration_wins_over_the_profile`, `An_implausible_registration_year_is_ignored`, `The_profile_year_is_used_...` |
| BIRTH-R12 | WHEN a student is tapped on Class students or on Manage class, Students, or their details button is pressed on Student transfers, THEN the app SHALL open their card, and Back SHALL return to the list | Must | Test: Card Flutter `open_student_details_test.dart`, `Student details opens the card without ticking the student`; Patrol |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement | Priority | Verification |
|---|---|---|---|---|
| BIRTH-Q1 | Security | The year SHALL NOT appear in an outbox event or a log | Must | Test: DB (the outbox); Inspection (logs) |

## 5. Rules and permissions
Who is an extra student: `api/domain/ExtraStudent.cs`, for every account of the token. The year's range and form: `api/domain/BirthYear.cs`. The card is membership's (`domains/membership/api/features/student-card/StudentCard.cs`): it opens for whoever `classes:read` reaches, as before, and for the class's teacher, who is shown only the classes they teach. Its "Sessions and MCQs" button: `figures-open-rows.md` (FIG-R20).

## 6. Interfaces
- **Screens:** Manage class, Students tab: the edit form's "Year of birth (optional)" field (only when the server answers `birthYear`), the student line "Born 2014 (about 12)", the bulk add dialog. The student card: "Born 2014 (about 12)" or "Year of birth not recorded", and nothing when the server sends no key. It opens from a row of Class students and of Manage class, Students (only for those who may see the year), from the details button of Student transfers (not for students of a deactivated class) and from search.
- **API:** `birthYear` on `PUT /classes/{id}/students/{token}`, on each student of the roster answers and on `GET /students/{token}` (`domains/membership/spec/api.yaml`), and the third item of `POST /classes/{id}/students/bulk` (`spec/api.yaml`).
- **Events:** none carry it.

## 7. Data
`membership.member_profiles.birth_year`, published as `membership.v_member_birth_years`; the card also reads `membership.class_registrations.birth_year`. Personal data, often of a child. Erased with the account; removed with the profile when an extra student is linked to a member (the member's own details stand; test: DB `The_extra_students_year_of_birth_is_not_carried_to_the_member_and_is_not_kept`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| BIRTH-D1 | A year, not an age or a full date | An age goes out of date; a date is more personal data than the need shows |
| BIRTH-D2 | Kept on the profile, not on a class request | A class request puts a person on the waiting list |
| BIRTH-D3 | The card reuses `classes:update` and `class-students:update`, no permission of its own | Together they are exactly the class's teacher, coordinators and administrators; classmates and quiz-flagged students hold neither |
| BIRTH-D4 | A member's own request wins over the profile's year | The profile's year is only ever written by staff, for an extra student |

## 9. Known limitations, gaps and open questions
- A student who gets their own email address or signs in stops being an extra student: the stored year stays and is shown on the card, but the roster no longer answers it and it cannot be changed or cleared in the app. Deleting the account clears it.
- A coordinator who adds another class's extra student by number sees their year, as they already see their mobile and email.
- The age is the current year less the year of birth, so it can be one high.
