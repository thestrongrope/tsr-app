# Token number beside a student's name

Owner domain: `classes` (the MCQ scores list is `assessment`'s route, read by the same app screens) · Status: live

## 1. Purpose
A teacher with two students of the same name can tell them apart in every list of students. The class's student list, the attendance sheet and the Student Matrix already show the token number; the MCQ scores list and the class's student figures now do too. Issue 384.

## 2. Actors and scope
- **Actors:** a member who may manage the MCQs of a class (`mcqs:manage` on it).
- **In scope:** the app's MCQ scores list; the three tabs (Attendance, MCQ, Recitation) of the class's student figures.
- **Out of scope:** the lists that already show the token; any permission or API change (both routes already carry `token` on every row and key rows by it).

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| NAMES-R1 | The MCQ scores list SHALL show each student's token number with their name | The gap | Must | Test: `hosts/app/test/features/mcq_manage/mcq_scores_screen_test.dart` `two students of one name are two rows, each with its token` |
| NAMES-R2 | The class's student figures SHALL show each student's token number with their name on every tab | The gap | Must | Test: `hosts/app/test/features/classes/class_student_figures_test.dart` `every tab shows each student with the token; same names stay two rows` |
| NAMES-R3 | IF two students of a class have the same name THEN the system SHALL keep them as two rows, each with its own token number | They are two people | Must | Test: the same two tests; API rows are keyed by token (`MCQS-R2`, `ClassStudentsPerformance`) |

## 5. Rules and permissions
Unchanged: `mcqs:manage` on the class. The token is already shown to this member in the class's student list.

## 6. Interfaces
- **Screens:** `hosts/app/lib/features/mcq_manage/screens/mcq_scores_screen.dart`, `hosts/app/lib/features/classes/screens/class_student_figures_screen.dart`. The token is a second line "Token N" under the name, as in the attendance sheet.
- **API:** `GET /mcq/manage/{q}/scores`, `GET /classes/{c}/students/performance`; no change.

## 9. Known limitations, gaps and open questions
- A scores row from an older API copy has no token and shows the name alone.
- Whether some members' names are stored as a first name alone is a data question (issue 384), not handled here.
