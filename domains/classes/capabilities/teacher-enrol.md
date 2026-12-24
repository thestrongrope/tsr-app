# Teacher adds and removes students

Owner domain: `classes` · Status: built (API and app)

## 1. Purpose
A teacher of an active MIQDAD, AMMAR or BILAL class adds one student to it and removes one without waiting for a coordinator (issue 390, the owner's decision of 20 Dec 2026). Salman and Abuzar classes, and any other or future level, stay with the holders of `students:enrol`.

## 2. Actors and scope
- **Actors:** the teacher of the class (holds `class-students:enrol` on it through access's taught set); a holder of `students:enrol` on the class (administrator, coordinator), unchanged.
- **In scope:** `POST /classes/{class_id}/students` (add one) and `POST /classes/{class_id}/students/{token}/remove` (remove one); the flag `canChangeStudents` on `GET /classes/{class_id}/students`; the remove control on the teacher's class-students screen.
- **Out of scope:** restore, transfer, bulk add, placing a member from the waiting list and enrol by token (all `students:enrol` only); a member search for a teacher to add (TADD-D3).

## 3. Requirements (current behaviour)
Tests: **Unit** = `domains/classes/api/domain/TeacherEnrolRules.Tests.cs`, `domains/access/api/domain/AccessEngine.Tests.cs`, `PermissionSets.Tests.cs`; **DB** = `db/tests/TeacherEnrolTests.cs`, `AccessTests.cs`; **Hurl** = `domains/classes/spec/tests/class-student-add-new-api.hurl`, `class-student-remove-new-api.hurl` (new API only: PHP has no such rule), and the teacher refusals of `class-student-add.hurl` and `class-student-remove.hurl` (a SALMAN class, both sides); **Flutter** = `hosts/app/test/features/classes/class_view_screens_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| TADD-R1 | WHEN a teacher adds a member to an active class they teach whose level is MIQDAD, AMMAR or BILAL THEN the system SHALL enrol the member under the same checks as for a coordinator (a registered member, a matching gender) | Must | Test: DB `A_teacher_adds_and_removes_a_student_of_an_open_level_class`; Hurl-new add file |
| TADD-R2 | IF a teacher who holds no `students:enrol` tries to add a member to, or remove a student from, a SALMAN or ABUZAR class THEN the system SHALL refuse with 403 and change nothing | Must | Test: DB `A_teacher_of_a_closed_level_class_is_refused_both_ways_and_nothing_changes`; Hurl `class-student-add.hurl`, `class-student-remove.hurl`, Hurl-new |
| TADD-R3 | IF a teacher tries to add a member to, or remove a student from, a class they do not teach THEN the system SHALL refuse with 403 | Must | Test: DB `A_teacher_of_another_class_is_refused_even_on_an_open_level`; Hurl-new; Unit `Enrolling_in_a_class_is_held_through_teaching_that_class_only` |
| TADD-R4 | The system SHALL decide the rule from the class's level, and SHALL tell the app with `canChangeStudents` on the class's student list; the app SHALL show the remove control only where it is true, and none when the field is absent | Must | Test: DB `The_roster_says_whether_the_caller_may_add_and_remove`; Hurl-new; Flutter `no remove control unless the server says the caller may`, `where the server allows it, a reason removes the student` |
| TADD-R5 | WHERE a class's level is not MIQDAD, AMMAR or BILAL (a new level included) the system SHALL NOT let a teacher add or remove students | Must | Test: Unit `Only_Miqdad_Ammar_and_Bilal_are_open_levels`; DB (level 6) |
| TADD-R6 | The rights of administrators and coordinators to add and remove students SHALL stay as they are, and SHALL run no extra check | Must | Test: DB `A_coordinator_still_changes_students_of_every_level`; Hurl (the existing add and remove files) |
| TADD-R7 | WHEN a teacher removes a student from an active class they teach whose level is MIQDAD, AMMAR or BILAL THEN the system SHALL remove the student as it does for a coordinator | Must | Test: DB (as TADD-R1); Hurl-new remove file |
| TADD-R8 | The system SHALL keep restore, transfer and bulk add `students:enrol` only, whatever the level | Must | Test: DB `A_teacher_is_still_refused_restore_transfer_and_bulk_add_on_an_open_level_class`; Hurl-new |
| TADD-R9 | IF a teacher who holds no `students:enrol` on the class makes more than 30 adds within an hour, across their classes, THEN the system SHALL refuse the add with 429 `Too many students added. Please wait a while and try again.` and write nothing; a holder of `students:enrol` is not limited | Must | Test: DB `TeacherEnrolTests` `A_teacher_is_refused_the_31st_add_within_an_hour_and_a_coordinator_is_not_limited` |

## 5. Rules and permissions
The guard (`domain/StudentChangeGuard.cs`) asks `students:enrol` on the class first; only when that is refused does it ask `class-students:enrol` on the class (held through the taught set, so only for a class the member teaches and that is active) and then the rule of `domain/TeacherEnrolRules.cs`. Each slice keeps its order of checks and its 403 text ("You do not have permission to change this class's students").

## 6. Interfaces
- **API:** the two routes above and `GET /classes/{class_id}/students` (`spec/api.yaml`). The add and remove answers are the roster payload; a teacher gets it with contact details blanked (they may not update the class), and it also lists `removedStudents` (reason, who removed) and `mcqStudents`.
- **Permission:** `class-students:enrol:taught`, catalog migration `TeacherEnrolTaughtPermission` in access (`domains/access/capabilities/permissions.md`, PERM-R3).
- **Events:** unchanged (`classes.student_enrolled`, `classes.student_removed`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| TADD-D1 | The open levels are matched by `class_levels.id` 3 (MIQDAD), 4 (AMMAR) and 5 (BILAL); any other id is closed | The Student Matrix matches SALMAN and ABUZAR by id too; closed by default (TADD-R5) |
| TADD-D2 | `canChangeStudents` is on `GET /classes/{id}/students`, not on the manage payload, and `can.enrol` of the manage payload is left as it is | A plain teacher cannot open the manage payload (`classes:update`), and `can.enrol` also governs restore, bulk add and quiz takers (TADD-R8) |
| TADD-D3 | The app's add control takes a token number typed in, since a teacher has no member search | No other permission is widened to make it work; the default put to the owner before the build, 20 Dec 2026 |
| TADD-D4 | A teacher's adds are limited to 30 an hour (TADD-R9); the count is kept in memory per member, as the enrol-by-token route's is | Adding a token shows that member's name, so tokens must not be run through in bulk (security review of the change; owner, 20 Dec 2026) |
