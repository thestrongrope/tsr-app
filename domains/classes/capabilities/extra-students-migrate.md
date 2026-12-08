# Turn a class's legacy extra students into members

Owner domain: `classes` · Status: live (API only; no app screen yet; the manage read carries the text)

## 1. Purpose
Old classes hold their stand-in students as free text (`classes.extra_students`, one "name" or "name, mobile" per line), with attendance recorded under each name's position. A class manager turns the text into real members, enrolled in the class, with that attendance moved to them, so the class has no legacy text left. PHP offers this only as a button on the class editor page (`web/edit_class.php`).

## 2. Actors and scope
- **Actors:** a class manager (holds `classes:update` on the class: super admin, gender admin, coordinator, the class's teacher as `access` decides).
- **In scope:** the migration of one class.
- **Out of scope:** an app screen (the button is missing); linking a stand-in to an existing member (`extra-student-link.md`); the roster's bulk add.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| XMIG-R1 | WHEN a manager migrates a class that holds extra-student text THEN the system SHALL, in one transaction, make one member per name (placeholder address, the class's gender, the mobile of the line), enrol each in the class, move the attendance recorded under that name's position (`extra_student = 1`, the class's sessions) to the member (`extra_student = 0`) and clear the text, and answer `{success: true, message, data: {success, errors, students, attendance_migrated}}` | the cut-over cannot leave the legacy text on the site only | Must | Test: `db/tests/ExtraStudentsMigrateTests.cs` `A_manager_turns_the_names_into_enrolled_members_and_moves_their_attendance`; `class-extra-students-migrate-new-api.hurl` |
| XMIG-R2 | IF the class holds no text, or only lines with empty names, THEN the system SHALL answer 200 `{success: false, message: "No students migrated: ..."}` and change nothing; a second call, even a simultaneous one, SHALL be that answer | PHP's answer; the class row is locked | Must | Test: `ExtraStudentsMigrateTests` `A_second_call_finds_no_text_and_changes_nothing`, `A_class_with_no_text_...`, `Two_calls_at_once_migrate_once` |
| XMIG-R3 | IF the caller does not hold `classes:update` on the class THEN the system SHALL answer 403 and change nothing; IF the class does not exist THEN 404 (any status) | PHP's page guard | Must | Test: `ExtraStudentsMigrateTests` `A_caller_without_permission_...`, `A_class_that_does_not_exist_is_a_404` |
| XMIG-R4 | IF any step fails THEN the system SHALL answer 500 "Nothing was migrated. Please try again." and leave members, enrolments, attendance and the text as they were | all or nothing | Must | Test: `ExtraStudentsMigrateTests` `A_failure_part_way_leaves_everything_as_it_was` |
| XMIG-R5 | IF the text holds more than 200 lines THEN the system SHALL answer 422 and change nothing | bounded work; PHP has no cap | Must | Test: `ExtraStudentLines.Tests.cs` (parse); the 422 branch has no test yet (section 9) |
| XMIG-R6 | The system SHALL read the text as PHP does: lines trimmed, a blank line or "0" dropped, a line is "name, mobile", and a line's position counts every kept line, including one skipped for an empty name ("Empty name skipped") | attendance is keyed by position | Must | Test: `ExtraStudentLines.Tests.cs` |
| XMIG-R7 | WHEN a manager reads a class's manage payload THEN the system SHALL give the class's stored legacy text as `class.extraStudents`, and null when the text is null or only white space | the app can show a manager what a migration would turn into members | Should | Test: `db/tests/ClassReadFieldsTests.cs` `The_manage_read_carries_the_legacy_text_...`, `..._still_refuses_a_caller_without_permission_...`; `class-manage-new-api.hurl` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| XMIG-Q1 | Reliability | At most 200 members are made per call, in one transaction | bounded work | Must | Inspection: `ExtraStudentLines.MaxLines` |

## 5. Rules and permissions
`Permissions.CanAsync(caller, "classes:update", class)`, the check of PHP's page. No admin audit row (PHP writes none here).

## 6. Interfaces
- **Screens:** none yet.
- **API:** `POST /classes/{class_id}/extra-students/migrate` (`spec/api.yaml`; slice `features/class-extra-students-migrate/`). The text a manager would migrate is read from `GET /classes/{class_id}/manage` as `class.extraStudents` (the stored text, null when none or only white space; PHP's manage read sends no such key), under that route's own `classes:update` check (XMIG-R7).
- **Events:** `classes.student_enrolled` (source `extra_students`) per member; `classes.extra_students_migrated` (classId, students, attendanceMoved, migratedBy); `identity.member_created` and `membership.member_created` per member.

## 7. Data
`classes.classes.extra_students` (cleared), `classes.class_attendance` (token and `extra_student` rewritten), `classes.class_students`; members through identity's `CreateMemberAsync` and membership's `CreateProfileAsync`. Synthetic data only in tests.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| XMIG-D1 | All or nothing, where PHP lets one name fail and commits the rest | PostgreSQL cannot continue after a failed statement; half-moved attendance is worse than a retry |
| XMIG-D2 | The position rule is PHP's, including its count of empty-name lines | the oracle decides; see section 9 |

## 9. Known limitations, gaps and open questions
- **PHP quirk kept:** conduction numbers extra students by non-empty names only, but the migration counts a line with an empty name ("`, 0123`") in the position, so attendance after such a line moves to the wrong person. Rare; reported, not fixed.
- **Test gaps:** the 422 over 200 lines has no test.
- **Missing:** the app button.
