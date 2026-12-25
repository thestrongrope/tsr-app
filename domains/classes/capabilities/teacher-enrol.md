# Teacher adds and removes students

Owner domain: `classes` · Status: **switched off since 25 Dec 2026**, until the owner has discussed it more widely

## 1. Purpose
Only a holder of `students:enrol` on a class (administrator, coordinator) adds a student to it or removes one. The right of a teacher to do so in their MIQDAD, AMMAR and BILAL classes (issue 390, 20 Dec 2026) is switched off.

## 2. Actors and scope
- **In scope:** `POST /classes/{class_id}/students` (add one), `POST /classes/{class_id}/students/{token}/remove` (remove one), and the flag `canChangeStudents` on `GET /classes/{class_id}/students`.
- **Unchanged:** restore, transfer, bulk add, placing a member from the waiting list and enrol by token (all `students:enrol`); a member joining by the class link; a teacher's other rights on their class.

## 3. Requirements (current behaviour)
Tests: **Unit** = `domains/access/api/domain/AccessEngine.Tests.cs`, `PermissionSets.Tests.cs`, `domains/classes/api/domain/TeacherEnrolRules.Tests.cs`; **DB** = `db/tests/TeacherEnrolTests.cs`; **Hurl** = `domains/classes/spec/tests/class-student-add-new-api.hurl`, `class-student-remove-new-api.hurl`, and `class-student-add.hurl`, `class-student-remove.hurl`; **Flutter** = `hosts/app/test/features/classes/class_view_screens_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| TADD-R10 | IF a teacher who holds no `students:enrol` on a class tries to add a member to it or remove a student from it THEN the system SHALL refuse with 403 and change nothing, whatever the class's level | Must | Test: DB `A_teacher_is_refused_both_ways_on_every_level_and_nothing_changes`; Unit `Teaching_a_class_does_not_give_the_right_to_change_its_students`; both new-api Hurl files |
| TADD-R3 | IF a teacher tries to add a member to, or remove a student from, a class they do not teach THEN the system SHALL refuse with 403 | Must | Test: DB `A_teacher_of_another_class_is_refused`; Hurl |
| TADD-R4 | The system SHALL tell the app with `canChangeStudents` on the class's student list whether the caller may add and remove; the app SHALL show those controls only where it is true, and none when the field is absent | Must | Test: DB `The_roster_says_whether_the_caller_may_add_and_remove`; Hurl; Flutter `no remove control unless the server says the caller may`, `where the server allows it, a reason removes the student` |
| TADD-R6 | The rights of administrators and coordinators to add and remove students SHALL stay as they are, and SHALL run no extra check | Must | Test: DB `A_coordinator_still_changes_students_of_every_level`; Hurl |
| TADD-R8 | The system SHALL keep restore, transfer and bulk add `students:enrol` only, whatever the level | Must | Test: DB `A_teacher_is_still_refused_restore_transfer_and_bulk_add`; Hurl |

Retired while it is off: TADD-R1, R2, R5, R7, R9 (the open levels, and the limit of 30 adds an hour).

## 5. Rules and permissions
`domain/StudentChangeGuard.cs` asks `students:enrol` on the class, then `class-students:enrol`, which access now gives to nobody. The rule of the open levels and the hourly limit stay in the code, unused.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| TADD-D5 | The right is taken out of access's taught set (`PermissionSets.cs`); the catalog entry, the guard and the level rule stay | The owner, 25 Dec 2026: the option needs a broader discussion. Back on: put `class-students:enrol:taught` back in the taught set and restore the tests and requirements of this commit. If it is dropped for good, remove the unused code |
