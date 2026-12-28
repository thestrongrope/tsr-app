# Figures open their rows

Owner domain: `classes` · Status: partial (Student performance, Student Matrix, Class summary and Conduction report; issue 416)

## 1. Purpose
A person who sees a figure on the student performance report, the Student Matrix or the Conduction report taps it and sees the rows it counts, over a stated period. A student's name there, and a button on the student's card, open the same page.

## 2. Actors and scope
- **Actors:** a member holding `reports:read` (all four reports); anyone who teaches (the Student Matrix of their own students: `student-matrix.md`).
- **In scope:** one student's sessions, MCQs, recitation and sessions taught in one class; one class's sessions, dates without a form and weeks; who was present at a session.
- **Out of scope:** figures of the other reports and pages (the Pending report included), editing a row, downloading the rows.

## 3. Requirements (current behaviour)
Student figures (FIG-R4 and FIG-R5 are about these; FIG-R1 to R3 hold for every figure).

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

The student's card and names. Tests: **Card rows** = `db/tests/StudentCardRowsTests.cs`; **App** = `hosts/app/test/features/reports/` and `features/members/entity_cards_test.dart`; **Patrol** = `persona_teaching_coordinator_students_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| FIG-R20 | WHEN a student's card is read THEN each class SHALL say which rows route opens the student there: `own` when the caller holds `student-matrix:read` on the class, else `report` (with the class's gender) when the performance report would open the class to them; the app SHALL offer "Sessions and MCQs" on such a class, opening that route's page over the last 365 days | Must | Test: Card rows `TC_FIG_R20_01` (calls the named route); App `entity_cards_test.dart`; Patrol |
| FIG-R21 | WHEN a person taps a student's name in Student performance or a Student Matrix THEN the system SHALL open the student's sessions for the report's days | Must | Test: App `student_performance_screen_test.dart`, `student_matrix_screen_test.dart`; Patrol |
| FIG-R22 | IF neither the caller's own matrix nor the performance report would open the class to the caller (no permission, a class of the other gender, without a gender, without a level, or the demo class AYD1), or an answer carries no `rows` or `classId`, THEN nothing SHALL be offered to tap | Must | Test: Card rows `TC_FIG_R22_01`; App as FIG-R20 and R21 |

Class figures (Class summary and Conduction report).

Tests: **DB** = `db/tests/ClassRowsTests.cs` (summary) and `ConductionRowsTests.cs` (Conduction); **Hurl** = `report-summary-rows-new-api.hurl`, `report-class-sessions-rows-new-api.hurl` and `report-conduction-rows-new-api.hurl`; **App** = `hosts/app/test/features/reports/`; **Patrol** = `persona_gents_admin_report_rows_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| FIG-R8 | WHEN the address of a class's sessions gives a period and what to show THEN the system SHALL list the sessions of those days that count for it, and each list SHALL count what the figure counts | Must | Test: DB `TC_FIG_R1_10`, `_13`; Hurl (class sessions, summary); App `class_session_history_period_test.dart`. The old Class summary opened it; that report is now the saved Class summary, whose figures open their own rows (REP-R46), and its old address leads there |
| FIG-R9 | WHEN the person opens a class's "not filled" figure THEN the system SHALL list the class dates no session covers: a form covers the class date it is filled on, and one filled on another day covers the nearest uncovered class date, the earlier on a tie; as many dates remain as the figure | Must | Test: `UnfilledSlots.Tests.cs`; DB `TC_FIG_R1_11`, `_12`, `_19`, `TC_FIG_R9_01`; App `class_session_history_period_test.dart` (`not filled lists the dates and says how they are worked out`); Patrol |
| FIG-R10 | WHEN a person taps an overall figure of a class on the Conduction report THEN the system SHALL show that class's weeks of the window, narrowed to what the figure counts, with the days counted and a chip with a count for each status | Must | Test: DB `TC_FIG_R1_15`, `_16`, `_17`; Hurl (Conduction); App `conduction_report_figures_test.dart` (`"$figure" opens the rows it counts`, `each chip states its count and shows those rows`); Patrol |
| FIG-R11 | WHEN a person taps "N present" of a week on the Conduction report THEN the system SHALL show that session's students, on Present; IF the person may not open the session's names (`sessions:update` on the class), or the names marked present do not number the stored figure (a linked student can lose a mark), THEN the figure SHALL be plain text | Must | Test: DB `TC_FIG_R7_11`, `TC_FIG_R1_18`; App `conduction_report_figures_test.dart` (`"N present" …`), `conduction_detail_sheet_test.dart` |
| FIG-R12 | WHILE a class's sessions are shown for a period the page SHALL state the days, offer a chip with a count for each list, keep period and chip in its address, take other dates, and SHALL NOT offer Share (the download has no dates) | Must | Test: App `class_session_history_period_test.dart`, `class_session_history_router_test.dart` |
| FIG-R13 | IF the class is out of the person's reach THEN its sessions of a period SHALL be answered as those of a class that does not exist (none); IF only one day of the period is sent, or the first is after the last, THEN the system SHALL answer 422 | Must | Test: DB `TC_FIG_R6_10`, `_11`; Hurl (class sessions) |

A percentage opens the rows of what it counts: Attendance the present sessions, MCQs attempted the answered MCQs, MCQ score all MCQs, Conduction the sessions taught that were held. The chips on the page show the rest.

On the class reports, Conduction and Attendance open the conducted sessions, average students the same, average minutes those with a duration above 0, and a subject the held sessions that taught it. A figure of 0 or below is plain text, as is the Class summary's "of expected" (the figures beside it make it up); on the Conduction report "of expected" opens every week. A server that sends none of the days or rows leaves the figures plain (test: App `an old server sends no rows, so every figure is plain`, `every figure is plain with the period $from to $to`, `an old server ignoring the dates claims no period`).

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement | Priority | Verification |
|---|---|---|---|---|
| FIG-Q1 | Reliability | IF a list has more than 1000 rows THEN the system SHALL refuse with 422 "There are more than 1000 rows. Choose a shorter period", never cut it | Must | Test: DB `TC_FIG_R1_03`, `_06` |

## 5. Rules and permissions
- Each student route has its report's guard and reach: the performance report's scope (gender included), and the Matrix's (`student-matrix.md`).
- A class's sessions need `reports:read` on the class, as before; the class reports keep their gender and reach.
- The Class summary counts whole weeks: its months are widened to the Sunday before and the Saturday after, and it states those days. A period of class sessions has no length limit, as the summary allows 24 months.
- The card's `rows` follows the same two guards (`domains/membership/api/features/student-card/StudentCard.cs`); it opens nothing by itself.
- Sessions taught (Matrix) and recitation (performance) count sessions in any class, so they are listed only when every one is in a class of the caller's `reports:read` reach. A teacher without `reports:read`, and anyone with `students=own`, never gets the sessions taught.
- On the student routes `class_id` must be a class and the range at most a year on the Matrix and ten on the performance report (422); the Matrix page defaults to the last 365 days and the performance page to the last 30 when no dates are sent. Test: DB `TC_FIG_R6_02`, `_04`.

## 6. Interfaces
- **Screens:** "Sessions and MCQs" (`hosts/app/lib/features/reports/screens/student_rows_screen.dart`), a child page of each report, also reached from the student's card (`features/members/screens/student_card_screen.dart`). Period and filter are in the address, so a reload keeps them.
- **Class screens:** the class's session history (`class_sessions_screen.dart`, the same page as from Class sessions, with `from`, `to` and `show` in the address); on the Conduction report a sheet of the class's weeks, and the session sheet shared with Class Conduction (`features/classes/widgets/conduction_detail_sheet.dart`).
- **API:** `GET /reports/students/{token}/rows?class_id&gender&from&to` and `GET /reports/student-matrix/{token}/rows?class_id&from&to&students` (`spec/api.yaml`); `rows` and `gender` on `GET /students/{token}` (`domains/membership/spec/api.yaml`). The two reports' rows carry `classId` and `recitationOpens` or `conductionOpens`. `GET /reports/class-sessions/{class_id}` takes optional `from` and `to`, and each session says its `duration`, `present`, `marked` and `subjects`; with dates it also gives the days and `notFilled`. `GET /reports/summary` gives `periodFrom` and `periodTo`; `GET /reports/conduction` gives them, and `rows` (every week behind the class figures, with `attendanceSessionId` where the names may be opened).
- **Events:** none (a read).

## 7. Data
Reads only; no table or PII added. Retention as the tables it reads.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| FIG-D1 | Each report's page counts as its report does: performance counts attendance marks, deleted sessions included; the Matrix counts held, not deleted sessions from the joining day | rows must equal the figure |
| FIG-D2 | A row query sits beside its count query, with the same conditions | the two cannot share one predicate |
| FIG-D3 | A member number two accounts hold is named on the page with both names | the reports list both |
| FIG-D4 | A class's rows are its session history over the report's days, not a new page | the history already lists a class's sessions |
| FIG-D5 | "Not filled" dates are the schedule's class dates matched to sessions, nearest first; the missing-conduction reminder's rule is not used | the figure is class dates minus sessions, and the list must hold as many |
| FIG-D6 | The Conduction report's weeks come in its own answer, grouped by class code as its figures are | they are the rows the figures were summed from |

## 9. Known limitations, gaps and open questions
- Student performance does not count an MCQ published after 00:00 UTC on the last day, so the stated period is slightly generous there.
- Recitation counts only the first 1000 ranked rows of the leaderboard, so it can be 0, and plain, for a student with marks.
- A class with two schedule slots on one day can list that day twice as not filled: there is one entry for each slot.
- Two classes that share a code are one card on the Conduction report, and its sheet holds the weeks of both, each beside the student count of the first.
- Not-filled dates depend on the days chosen: a week cut by the first or last day counts by its days in range, and a session just inside the range can cover a slot whose own session is outside it. So other days can add or drop a date; the days the figure opens always match it.
- Once days are chosen on a class's session history, the page has no way back to all sessions but to open the class again.
- **Not built yet** (issue 416): the Pending report and the later steps.
