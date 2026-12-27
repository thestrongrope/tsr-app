# Copy student details from a class's student list

Owner domain: `classes` (app only; the API is unchanged) · Status: live

## 1. Purpose
A coordinator or teacher copies one student's details, or every student's, from a class's student list in one tap, to paste into a message or a spreadsheet. The old website allowed this by selecting text. Issue 399.

## 2. Actors and scope
- **Actors:** whoever opens a class's student list: a teacher or coordinator on the roster (`class-students:read`), a class's manager on the Students tab.
- **In scope:** the two lists of a class's current students: the roster (`ClassRosterScreen`) and the Students tab, Active view (`ManageStudentsTab`).
- **Out of scope:** the Removed, Quiz takers and Transfers views; a file download; showing contact details to anyone who does not see them today. The other lists that show students (attendance sheet, MCQ scores, student figures, Student Matrix) hold no contact details and are not covered.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| COPY-R1 | Each row of the two lists SHALL offer a copy action (key `copy-student-<token>`) that puts that student's name, token number, mobile and email on the clipboard | The request | Must | Test: `hosts/app/test/features/classes/copy_student_details_test.dart` `a row copies its own student and says so` |
| COPY-R2 | Each list SHALL offer one "Copy all" action (key `copy-all-students`) that puts every listed student on the clipboard, one student per line, in the order shown; a search that narrows the list does not narrow what is copied | The request | Must | Test: the same file, `Copy all copies every student in order and counts them` |
| COPY-R3 | The copied text SHALL hold only the fields the screen already shows; a field that is null or empty is an empty column (dropped when it is last), and nothing is fetched | No new exposure of contact details | Must | Test: `hosts/app/test/features/classes/student_copy_text_test.dart`; `a row without contact copies name and token only` |
| COPY-R4 | WHEN a copy is done THE app SHALL say "Copied 1 student" or "Copied N students" | Feedback | Should | Test: `copy_student_details_test.dart` (both snackbars); Patrol `integration_test/personas/persona_ladies_teacher_copy_students_test.dart` |
| COPY-R5 | The feature SHALL need no change to the API | The app already holds the data it shows | Must | Inspection: no `.cs` file changed |

## 4. Copied format
One line per student, fields separated by a tab (so a paste into a spreadsheet gives columns), lines separated by a newline, no header and no trailing newline:

`name<TAB>token<TAB>mobile<TAB>email`

The four columns keep their places, so a paste into a spreadsheet stays aligned. The roster shows name and token only, so it copies those two even when the API sent contact details (a caller with `classes:update`); the Students tab shows mobile and email and copies all four. A missing field in the middle is an empty column (email but no mobile: `name<TAB>token<TAB><TAB>email`); empty columns at the end are dropped, so the roster gives `name<TAB>token` with no trailing tab.

## 5. Rules and permissions
Unchanged. The copy reads the list already on screen; whoever sees a contact detail can copy it, nobody else gets more.

## 6. Interfaces
- **Code:** `hosts/app/lib/features/classes/utils/student_copy_text.dart` (`studentCopyLine`, `studentsCopyText`, `copyStudents`); the roster's app bar and rows in `screens/class_manage_screen.dart`; the Students tab in `widgets/manage_students_tab.dart`.
- **API:** none.

## 9. Known limitations, gaps and open questions
- Contact details are copied from the Students tab only; the roster never copies them.
