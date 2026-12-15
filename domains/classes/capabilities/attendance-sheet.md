# Attendance sheet

Owner domain: `classes` · Status: live

## 1. Purpose
The attendance list of the conduction form. A teacher marks each student present or absent, and tells same-named students apart by token.

## 2. Actors and scope
- **Actors:** a teacher or class admin filling in a conduction.
- **In scope:** the student rows of the add and edit forms in the app.
- **Out of scope:** a details page for a student; the roster screen.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| ATT-R1 | WHEN a member opens the attendance sheet of a conduction form THEN the app SHALL show each student's token beside the name | same-named students are told apart | Must | Test: `hosts/app/test/features/classes/conduction_attendance_token_test.dart`, Patrol `persona_gents_admin_attendance_token_test.dart` |
| ATT-R2 | The app SHALL NOT show a student's mobile number or email on the attendance sheet | contacts stay hidden from a teacher, as on the roster | Must | Inspection: the API answer carries no contact; the row shows name and token only |
| ATT-R3 | WHEN the member taps a student's row THEN the app SHALL mark the student present or absent | the token must not change how attendance is marked | Must | Test: `conduction_attendance_token_test.dart` |

## 6. Interfaces
- **Screen:** `hosts/app/lib/features/classes/widgets/conduction_attendance_sheet.dart`.
- **API:** `GET /classes/{class_id}/conduction/new` and `GET /classes/{class_id}/conduction/{id}` already return `token` and `name` per student; no change.
