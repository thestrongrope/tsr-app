# Figures open their rows

Owner domain: `classes` · Status: partial (Student performance and Student Matrix; issue 416)

## 1. Purpose
A person who sees a student's figure on the student performance report or the Student Matrix taps it and sees the rows it counts, over a stated period that they can change.

## 2. Actors and scope
- **Actors:** a member holding `reports:read` (both reports); a teacher without it (the Student Matrix, own classes: `student-matrix.md`).
- **In scope:** one student's sessions, MCQs, recitation and sessions taught in one class.
- **Out of scope:** figures of the other reports and pages, editing a row, downloading the rows.

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/StudentRowsTests.cs` (performance) and `StudentMatrixRowsTests.cs` (Matrix); **Hurl** = `domains/classes/spec/tests/report-students-rows-new-api.hurl` and `report-student-matrix-rows-new-api.hurl`; **App** = `hosts/app/test/features/reports/`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| FIG-R1 | WHEN a person taps a figure THEN the system SHALL show the rows counted in it | Must | Test: DB `TC_FIG_R1_01`, `_02`, `_04`, `_05`; App `student_performance_screen_test.dart` and `student_matrix_screen_test.dart` (`figures open their rows`); Patrol `persona_ladies_teacher_student_matrix_test.dart` |
| FIG-R2 | WHERE a figure has no rows behind it, or is calculated from other figures (recitation per session, TSR score), the app SHALL show it as plain text | Must | Test: App `figure_link_test.dart`, `figures with no rows, TSR score and per session are plain`, `zero figures are plain` |
| FIG-R3 | Each report and the page of rows SHALL state the first and last day counted and, for a student who joined the class later (Matrix), the day the class's sessions and MCQs are counted from, on those two lists only | Must | Test: App `student_rows_screen_test.dart` (`states the days the server counted`, `the later joining day on …`); `student_matrix_screen_test.dart` (`opens on 12 months and states the period`), `student_performance_screen_test.dart` (`opens on the last thirty days`); Patrol as above |
| FIG-R4 | WHEN the person chooses other dates on the page THEN the system SHALL show the rows of those dates | Must | Test: App `student_rows_screen_test.dart` (`a new date range sends a new request and changes the rows`) |
| FIG-R5 | WHEN a figure opens its rows THEN the system SHALL use the report's days, and on the performance report its gender, counting both edge days as the figure does | Must | Test: Hurl; DB `TC_FIG_R1_01`, `_04`; App, the `opens show=` tests |
| FIG-R6 | The system SHALL open the rows only to who may see the report, for a student of a class in their reach; a student out of reach, a missing one and, on the performance report, one with no attendance mark in the period (whom the report leaves out) SHALL get the same 404 "No record of this student in this class for these dates" | Must | Test: Hurl; DB `TC_FIG_R6_01`, `_03`, `_05` |
| FIG-R7 | IF any row behind recitation or sessions taught is in a class whose session history the person may not open THEN the app SHALL show that figure as plain text and the API SHALL give no such list; a list with no row SHALL be answered the same way (null, never empty) | Must | Test: DB `TC_FIG_R7_01`, `_02`, `_03`, `_04`; App `recitation out of reach is plain`, `conduction out of reach is plain` |

A percentage opens the rows of what it counts: Attendance the present sessions, MCQs attempted the answered MCQs, MCQ score all MCQs, Conduction the sessions taught that were held. The chips on the page show the rest.

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement | Priority | Verification |
|---|---|---|---|---|
| FIG-Q1 | Reliability | IF a list has more than 1000 rows THEN the system SHALL refuse with 422 "Choose a shorter period", never cut it | Must | Test: DB `TC_FIG_R1_03`, `_06` |

## 5. Rules and permissions
- Each route has its report's guard and reach: the performance report's scope (gender included), and the Matrix's (`student-matrix.md`).
- Sessions taught (Matrix) and recitation (performance) count sessions in any class, so they are listed only when every one is in a class of the caller's `reports:read` reach. A teacher without `reports:read` never gets the sessions taught.
- `class_id` must be a class and the range at most a year (422); the Matrix page defaults to the last 365 days and the performance page to the last 30 when no dates are sent. Test: DB `TC_FIG_R6_02`, `_04`.

## 6. Interfaces
- **Screens:** "Sessions and MCQs" (`hosts/app/lib/features/reports/screens/student_rows_screen.dart`), a child page of each report. Period and filter are in the address, so a reload keeps them.
- **API:** `GET /reports/students/{token}/rows?class_id&gender&from&to` and `GET /reports/student-matrix/{token}/rows?class_id&from&to` (`spec/api.yaml`). The two reports' rows carry `classId` and `recitationOpens` or `conductionOpens`.
- **Events:** none (a read).

## 7. Data
Reads only; no table or PII added. Retention as the tables it reads.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| FIG-D1 | Each report's page counts as its report does: performance counts attendance marks, deleted sessions included; the Matrix counts held, not deleted sessions from the joining day | rows must equal the figure |
| FIG-D2 | A row query sits beside its count query, with the same conditions | the two cannot share one predicate |
| FIG-D3 | A member number two accounts hold is named on the page with both names | the reports list both |

## 9. Known limitations, gaps and open questions
- Student performance does not count an MCQ published after 00:00 UTC on the last day, so the stated period is slightly generous there.
- Recitation counts only the first 1000 ranked rows of the leaderboard, so it can be 0, and plain, for a student with marks.
- **Not built yet** (issue 416): the Conduction report, Class summary, Pending report and the later steps.
