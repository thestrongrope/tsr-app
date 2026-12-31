# Saved reports

Owner domain: `reporting` · Status: live on the server and in the web app since 0.15.39; on phones with app 2.1.0, not yet released; saved questions and the history of runs are not yet released; a member's own AI app reads them through the [connector](connector.md)

## 1. Purpose
An administrator or coordinator opens a report that is described once, always asks the same question and shows only what they may see. Six reports are the weekly class check: which classes need attention, what is behind each figure, and a WhatsApp message to the class's teacher from the row. The others are Class summary, Conduction, MCQ adherence, the Weekly report, Class sessions, Subjects taught and Active teachers.

## 2. Actors and scope
- **Actors:** holders of `reports:read` (super admin, gender administrators, coordinators).
- **In scope:** running a report, the rows behind a figure, Excel and PDF, the run log, the message to one teacher and the record of its opening.
- **In scope:** making a report of any figures, saving it under a short name, changing, copying and deleting it, for everyone who may open reports; sharing it, for those who may share; the person's own history of runs, to open and run again; the latest questions asked through an AI app ([connector.md](connector.md)).
- **Out of scope:** the figures as they were on the day of a run (Excel and PDF keep a copy); the words typed to an AI app and its reply, which TSR does not receive; lookups of people, classes and MCQs, which have no report page; an assistant inside TSR (a member's own AI app: [connector.md](connector.md)); showing earlier versions; sharing with chosen people only; sending without a person, free text or several teachers at once; reports that name students; named regions.

The reports, in the order of the weekly check. All start Class, Level, Teacher, except Active teachers, whose row is a teacher; all are version 1.

| Key | Lists | Behind the figure | Order | Period |
|---|---|---|---|---|
| `forms-not-filled` | "Form not submitted" | does not open | class order | last completed week |
| `forms-late` | Filled late (count) | class date, filled on, days | most first, then class order | last 28 days, choosable |
| `classes-not-held` | "No class for 3 weeks" | from and to of each week | longest streak, then class id | last completed week |
| `subjects-not-taught` | "Arabic: not taught for 2 weeks; ..." | subject, from, to | class id | last completed week |
| `low-attendance` | "Attendance 33%" | date, present, marked | class order | last completed week |
| `pending-work` | forms not filled; MCQs pending, conducted, in the syllabus | dates, or the MCQs | the pending report's | last 28 days, choosable |
| `class-summary` | expected, forms filled, held, not held, not filled; held of expected and of forms filled; attendance; average students and minutes; times each subject was taught | dates, with length and attendance, reason, or topic | level order, class id | last 28 days, choosable |
| `conduction` | weeks, held, not held, not filled; held of expected and of forms filled; attendance | the weeks, with the class date, or the reason | the Conduction report's | last four completed weeks, choosable in whole weeks |
| `weekly` | each week: held (how many times), not held, not filled | does not open | class order | last four completed weeks, choosable in whole weeks |
| `class-sessions` | all sessions, those of the period; the last one's day, Quran verse and topics | of the period: day, held or not, verse, subjects, minutes, present, marked, reason | level order, code | last 28 days, choosable |
| `subjects-taught` | a row for each class and week it was held: the last day, the topics of each subject | does not open | level order, code, week | last 28 days, choosable |
| `active-teachers` | a row for each teacher: highest level, number of classes, their codes, the classes attended and who teaches those | does not open | name | none |
| `mcq-adherence` | expected, conducted, pending, skipped, adherence % | the MCQs | adherence, then class order | none |

"Class order" is gender, level order, class id. The last completed week is Sunday to Saturday, of the UTC day.

## 3. Requirements (current behaviour)
"DB" is `db/tests/SavedReportTests.cs`, "DB limits" is `db/tests/SavedReportLimitTests.cs`, "DB week" is `db/tests/SavedWeeklyReportTests.cs`, "DB class" is `db/tests/SavedClassReportTests.cs`, "DB list" is `db/tests/SavedClassListTests.cs`, "DB message" is `db/tests/ReportMessageTests.cs`, "DB made" is `db/tests/MadeReportTests.cs`, "DB connector" is `db/tests/ConnectorSavedTests.cs`, "DB history" is `db/tests/ReportHistoryTests.cs`; "Hurl" is `domains/reporting/spec/tests/`; "App" is `hosts/app/test/features/saved_reports/`.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| REP-R2 | WHEN a report is run THEN the system SHALL use exactly its stored definition; only its filters may change | The same question every time | Must | Test: DB limits `Query_parameters_that_are_not_filters_change_nothing`; Hurl `report-run.hurl` |
| REP-R3 | The system SHALL offer gender, level and a class search as filters, with only the choices inside the reader's access | As the old report | Must | Test: DB `A_level_and_a_search_narrow_the_rows_and_keep_every_level_choice`; Hurl `report-run.hurl`; App `TC-REP-R3-03` |
| REP-R4 | WHERE a report has a period THEN the system SHALL work out its dates at each run, and let the reader choose other dates where the report allows it | The same question every week | Must | Test: DB week `TC_REP_R4_01...`; Hurl `report-weekly.hurl` |
| REP-R8 | The system SHALL download the report as Excel and as PDF with the same classes, order and figures as the screen; the MCQ adherence Excel file SHALL also list each standard MCQ of those classes with every column of the spreadsheet of all classes | One file replaces two | Must | Test: DB `TC_REP_R8_01...`, `TC_REP_R8_02...`; DB week `TC_REP_R8_03...`; Hurl `report-download.hurl`, `report-weekly.hurl` |
| REP-R10 | The system SHALL show the filters and the period in force, and that the report covers only what the reader may see | A total is not mistaken for the whole of TSR | Must | Test: DB `TC_REP_R10_01...`; DB week `TC_REP_R10_03...`; App `TC-REP-R10-02` |
| REP-R11 | IF a run would show more than 10,000 rows (Subjects taught: 3,000, because the app draws every row at once), a file would hold more than 50,000, or the data cannot be read whole THEN the system SHALL say the report is too large; IF reading and calculating takes longer than 10 seconds (a single database query has 5 seconds) THEN it SHALL say it could not be prepared in time; in both cases it gives no figures | A cut list looks complete | Must | Test: `ReportLimits.Tests.cs`; DB limits `TC_REP_R11_02...`, `More_rows_than...`, `A_dataset_that_is_not_whole...`, `A_query_that_runs_into_its_own_timeout...`; DB week `TC_REP_R11_03...` |
| REP-R12 | The system SHALL show each figure's rule in one sentence | Two people read it the same way | Should | Test: `ReportRunner.Tests.cs` `TC_REP_R12_01...`; Hurl `report-run.hurl`; App `TC-REP-R12-02` |
| REP-R14 | WHEN a report runs THEN the system SHALL limit its rows to the reader's access at that moment | | Must | Test: DB `TC_REP_R14_01...`; DB week `TC_REP_R14_03...`; Hurl `report-run.hurl` |
| REP-R18 | IF a reader has no access to the report THEN the system SHALL refuse with the reason, not show an empty report | Empty looks like "nothing to do" | Must | Test: DB limits `A_member_without_reports_is_refused...`; Hurl; App `TC-REP-R18-02` |
| REP-R24 | The system SHALL take the text of a message from a fixed list: This Week's wording, the pending reminder, and one for forms filled late | One voice; no free text | Must | Test: `TeacherMessages.Tests.cs`, `PendingMessage.Tests.cs`; DB message `TC_REP_R24_01...`; app `this_week_model_test.dart` |
| REP-R25 | WHEN the button is pressed THEN the system SHALL find the teacher from a class in the reader's report now, and check that the reader may see that teacher's number, before giving it | A number is private | Must | Test: DB message `TC_REP_R25_01...`; Hurl `report-message.hurl` |
| REP-R26 | The system SHALL show the message before WhatsApp opens on the reader's own device | The reader sends it, not the system | Must | Test: App `TC-REP-R26-01` |
| REP-R27 | The system SHALL open one message to one teacher per press | No bulk sending | Must | Test: App `TC-REP-R27-01` |
| REP-R28 | IF the reader may not see the teacher's number THEN the system SHALL NOT offer the button | As today | Must | Test: DB message `TC_REP_R28_01...` to `_04`; App `TC-REP-R28-01` |
| REP-R29 | The system SHALL record who opened which message, for which class, when and from which report, without the number or the text; IF a reader has opened 60 in an hour THEN it SHALL refuse the next one and say why; IF the record cannot be written THEN it SHALL give no number | | Must | Test: DB message `TC_REP_R29_01...` to `_03` |
| REP-R30 | The system SHALL show on the row that a message was opened, by whom and when, and SHALL NOT call it sent | Two people do not write twice | Should | Test: DB message `TC_REP_R30_01...`; App `TC-REP-R30-01` |
| REP-R35 | The usage record SHALL hold each run and download with its reader, gender, level, whether a search was used, time and number of rows; neither the search text, the period, the place nor the rows. Only the person's own history holds those filters (REP-R163) | To see what is used; a search can hold a name | Must | Test: DB `TC_REP_R35_01...`, `_02`, `_03`; DB week `..._R35_04...` |
| REP-R38 | An old report SHALL stay visible and unchanged until the owner approves hiding it; those replaced are listed in `AppRoutes.replacedReports` | Nobody loses a working report | Must | Test: App `TC-REP-R38-01` (`reports_screen_test.dart`) |
| REP-R39 | The old reports' addresses SHALL keep answering while a supported app version calls them | Apps already installed | Must | Test: `domains/classes/spec/tests/report-*.hurl` |
| REP-R40 | Every difference from an old number SHALL be written down and approved by the owner | | Must | Test: DB `TC_REP_R40_01...`; DB week `TC_REP_R41_01...`, `TC_REP_R42_01...`; DB class `TC_REP_R51_01...`, `TC_REP_R52_01...`; DB list `TC_REP_R54_01...`, `TC_REP_R55_01...`, `TC_REP_R56_01...`; differences in section 9 |
| REP-R41 | The system SHALL offer Pending work with the same classes, order, numbers and dates as today's pending report for the same period | One of the weekly points | Must | Test: DB week `TC_REP_R41_01...` |
| REP-R42 | The system SHALL offer Forms not filled, Classes not held, Subjects not taught and Low attendance, each with the classes, order and wording of This Week's list | The rest of the weekly check | Must | Test: DB week `TC_REP_R42_01...` |
| REP-R43 | The system SHALL offer Forms filled late: the forms filled more than 3 days after the class's date, with both dates and the days between | "Not on time" | Must | Test: `domains/classes/api/domain/LateForms.Tests.cs`; DB week `TC_REP_R43_02...` to `_04`; Hurl `report-weekly.hurl` |
| REP-R44 | The system SHALL list the weekly reports together, in the order of the weekly check | One place | Must | Test: `ReportCatalog.Tests.cs` `TC_REP_R49_03...`; Hurl `report-list.hurl`; App (`reports_screen_test.dart`, `search_provider_test.dart`) |
| REP-R45 | The system SHALL offer country and city as filters, with only the choices inside the reader's access | "Region" | Must | Test: DB week `TC_REP_R45_01...`, `_02`; Hurl `report-weekly.hurl` |
| REP-R46 | WHERE a figure can be opened, the system SHALL list exactly the dates, weeks, sessions or MCQs it counts | A number can be checked (was REP-R9) | Must | Test: DB week `TC_REP_R46_01...`, `_02`; DB limits `The_rows_behind_a_figure_are_the_MCQs_it_counts`; Hurl `report-detail.hurl` |
| REP-R47 | WHEN an account is deleted THEN the system SHALL remove that person from the record of openings, as opener and as teacher | Erasure | Must | Test: DB message `TC_REP_R47_01...`, `_02` |
| REP-R48 | WHEN one class's figure is opened THEN the system SHALL read that class only | Speed | Must | Test: DB week `TC_REP_R48_01...` |
| REP-R49 | The app SHALL list the saved reports the server names for this reader, in the server's order and groups, on the Reports page and in search; IF the list cannot be loaded THEN the page SHALL say so, offer a retry and still show the other reports | A new report needs no app release | Must | Test: Hurl `report-list.hurl`; App `TC-REP-R49-04` to `-06` |
| REP-R50 | IF the server names a report of a layout this app version cannot draw THEN the app SHALL leave it out | No broken page on an older app | Must | Test: App `TC-REP-R50-01` |
| REP-R51 | The system SHALL offer Class summary with the classes, order and numbers of today's Class summary for the same days | One of the most used reports | Must | Test: DB class `TC_REP_R51_01...` to `_05`; Hurl `report-class.hurl` |
| REP-R52 | The system SHALL offer Conduction with the classes, order and numbers of today's Conduction report for the same weeks | One of the most used reports | Must | Test: DB class `TC_REP_R52_01...` to `_04`; Hurl `report-class.hurl` |
| REP-R53 | The system SHALL name each share of classes held by what it is a share of | The two old reports show different shares under one name | Must | Test: DB class `TC_REP_R53_01...`; `ReportCatalog.Tests.cs` `TC_REP_R53_02...` |
| REP-R54 | The system SHALL offer Class sessions: each class's number of sessions, the last one and its Quran verse, with the classes, order and texts of today's report, opening the sessions of a chosen period | Is the class being recorded, and where it has reached | Must | Test: DB list `TC_REP_R54_01...` to `_03`; Hurl `report-lists.hurl` |
| REP-R55 | The system SHALL offer Subjects taught: for each class and week, the topics of each subject, as today's Subject conduction report | What was taught | Must | Test: DB list `TC_REP_R55_01...` to `_03`; `ReportLimits.Tests.cs` `TC_REP_R55_04...`; Hurl `report-lists.hurl` |
| REP-R56 | The system SHALL offer Active teachers: for each teacher of the gender shown, the classes taught and attended, as today's report; a filter SHALL keep a teacher one of whose classes it matches | Who is teaching | Must | Test: DB list `TC_REP_R56_01...` to `_03`; Hurl `report-lists.hurl` |
| REP-R57 | The system SHALL offer the Weekly report, with the classes, order and weeks of today's, as a table of classes and weeks on a wide window and week by week on a phone | A year at a glance; a phone has no room for it | Should | Test: DB class `TC_REP_R57_01...` to `_04`; Hurl `report-weeks.hurl`; App `TC-REP-R57-06` |
| REP-R58 | WHEN someone follows the address of a hidden report THEN the app SHALL open the saved report that replaced it; its everyday words SHALL find that report in search | Saved links keep working | Must | Test: App `TC-REP-R58-01` (`replaced_reports_router_test.dart`), `-02` and `-03` (`app_router_test.dart`), `TC-REP-R58-04` (`destinations_test.dart`); Patrol `persona_gents_admin_weeks_test.dart` |
| REP-R22 | The server SHALL check who may make reports and who may share them | | Must | Test: DB made `TC_REP_R22_01...`; Hurl `report-preview.hurl` |
| REP-R89 | A person who may open reports SHALL be able to ask new questions and save them for themselves; sharing SHALL need the permission to share reports | Keeping one's own question harms nobody; a common one reaches everyone | Must | Test: DB connector `TC_REP_R89_01...`, `_02`; `db/tests/AccessTests.cs` |
| REP-R100 | WHEN a person saves a question THEN they SHALL be able to give it a short name, unique among their own | Asked again by name | Must | Test: DB connector `TC_REP_R100_01...` to `_03`; Hurl `report-make.hurl` |
| REP-R106 | People who may share SHALL be able to make a question common, with a short name unique among common ones, in TSR; IF its maker may no longer share THEN they SHALL be able to change or name it only once it is not shared | One name, one common question | Must | Test: DB connector `TC_REP_R106_01...`, `_02`; DB saving `_03` |
| REP-R59 | The system SHALL run a report made of any class figures together, in the chosen column order | | Must | Test: DB made `TC_REP_R59_01...`; `MadeReport.Tests.cs` |
| REP-R60 | The system SHALL give each figure the same number, for the same class and days, as the ready-made report it comes from | One truth | Must | Test: DB made `TC_REP_R60_01...`; `ClassCounts.Tests.cs` |
| REP-R61 | WHERE a report has conditions, the system SHALL list only the rows that meet all of them (a figure at least, at most or equal to a number; a level, country or city that is one of those chosen) | | Must | Test: `MadeReportRunner.Tests.cs` `TC_REP_R61_01...`, `_02`; DB made |
| REP-R62 | WHERE a report is grouped by teacher, level, city or country, the system SHALL give one row per group with its number of classes, and SHALL work out shares and averages from the counts behind them | An average of percentages misleads | Must | Test: `MadeReportRunner.Tests.cs` `TC_REP_R62_01...`, `_02`; DB made `TC_REP_R62_03...` |
| REP-R63 | The system SHALL order a made report by any chosen column, either way | | Must | Test: `MadeReportRunner.Tests.cs` `TC_REP_R63_01...` |
| REP-R64 | WHEN a figure of a group is opened THEN the system SHALL list its classes with that figure, under the filters on screen | A number can be checked | Should | Test: DB made `TC_REP_R62_01_and_R64_01...`; App `TC-REP-R64-02` |
| REP-R65 | IF there is nothing to count THEN a made report SHALL show the figure as empty, and a condition on it SHALL NOT match | 0% attendance is not "no attendance taken" | Must | Test: `MadeReportRunner.Tests.cs` `TC_REP_R65_01...`; DB made |
| REP-R66 | The system SHALL state the conditions, the grouping and the order in words with the report | | Must | Test: `MadeReport.Tests.cs` `TC_REP_R66_01...`; DB made; in the file: DB saving `TC_REP_R66_02...` |
| REP-R71 | IF a report names a figure that does not exist THEN the system SHALL say which one, and SHALL NOT run the rest | The rest looks whole | Must | Test: `MadeReport.Tests.cs` `TC_REP_R71_01...`; DB made; DB saving `TC_REP_R71_03...` |
| REP-R67 | WHERE a person may open reports, the system SHALL let them start from nothing or from a copy of a report, choose its title, columns, conditions, grouping, order, period and gender, and see the result before saving | | Must | Test: DB saving `TC_REP_R67_02...`, `_03`; App `TC-REP-R67-01`; Patrol `persona_gents_admin_make_report_test.dart` |
| REP-R6 | The system SHALL NOT let anyone change a ready-made report | | Must | Test: DB saving `TC_REP_R6_01...`; Hurl `report-make.hurl` |
| REP-R68 | The system SHALL keep a made report private to its maker until they share it, and then list it for everyone who may open reports | | Must | Test: DB saving `TC_REP_R68_01...`; Hurl `report-make.hurl` |
| REP-R5 | WHEN a report is changed THEN the system SHALL keep the earlier version and who changed it | | Should | Test: DB saving `TC_REP_R5_01...` |
| REP-R69 | The system SHALL show who made a shared report | | Must | Test: DB saving `TC_REP_R68_01_and_R69_01...`; App `TC-REP-R69-01` |
| REP-R70 | The maker SHALL be able to stop sharing or delete their report; a super admin SHALL be able to do so for any that is shared | | Must | Test: DB saving `TC_REP_R70_01...`; Hurl `report-make.hurl` |
| REP-R23 | The system SHALL NOT save a search text or a member number in a report, and SHALL ask the maker to leave people's names out of the title | A shared title reaches every reader | Must | Test: DB saving `TC_REP_R23_01...`; App `TC-REP-R23-01` |
| REP-R72 | WHEN a maker's account is deleted THEN the system SHALL remove their private reports and their name from the shared ones | | Must | Test: DB saving `TC_REP_R72_01...` |
| REP-R161 | WHEN a person runs a custom query or a ready-made report, in TSR or through an AI app, THEN the system SHALL add the run to that person's history | Nothing asked is lost track of | Must | Test: DB history `TC_REP_R161_01...`, `_02`; Hurl `report-history.hurl` |
| REP-R162 | WHEN a run is started from the history or from a saved report THEN the system SHALL add it to the history of the same query, however many times it is repeated | One entry for one question | Must | Test: DB history `TC_REP_R162_01...` |
| REP-R163 | A run SHALL hold its time, filters, search, dates, number of rows, and where it was run from; never the rows. A run whose search is longer than 100 letters is answered and not kept | What was asked, not the answer | Must | Test: DB history `TC_REP_R163_01...`, `_02...`, `TC_REP_R161_01...`; App `TC-REP-R163-01` |
| REP-R164 | WHEN a person opens a past run THEN the system SHALL run it with the same filters on today's figures, within what the person may see today, and SHALL say so on the page | Reach and figures change | Must | Test: DB history `TC_REP_R164_01...`; App `TC-REP-R164-01`, `-02` |
| REP-R165 | WHERE a run used the report's usual period, running it again SHALL use that period counted from today; WHERE dates were chosen, those dates | The same question again | Must | Test: DB history `TC_REP_R165_01...`, `_02`; App `TC-REP-R165-01` |
| REP-R166 | The page SHALL list every custom report the person made, with its short name, when it was last run and how often | One place for what they made | Must | Test: DB history `TC_REP_R166_01...`; App `TC-REP-R166-01` |
| REP-R167 | WHILE a person is still changing the filters or typing a search on an open report, the system SHALL keep one run, the last one, not one for each change | A history of questions, not of keystrokes | Should | Test: DB history `TC_REP_R167_01...` to `_04`; App `TC-REP-R167-01` |
| REP-R168 | Only the person SHALL see their history; they SHALL be able to remove a run or an entry; it SHALL be deleted with the account | A search can hold a name | Must | Test: DB history `TC_REP_R168_01...` to `_04`; App `TC-REP-R168-01` to `-03` |
| REP-R170 | IF a report in the history no longer exists, or the person may no longer open it, THEN the system SHALL say so and give no figures | No title or figure after access ends | Must | Test: DB history `TC_REP_R170_01...`, `_02`; App `TC-REP-R170-01`, `-02` |
| REP-R171 | IF the history cannot be written THEN the report SHALL still answer | The history is a help, not a gate | Must | Test: DB history `TC_REP_R171_01...` to `_03` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| REP-Q1 | Security | The usage record holds no search text, no row and no member number besides the reader's user id; no log holds a search, a place or a date of the history | No member data in logs | Must | Test: DB `TC_REP_R35_01...` |
| REP-Q3 | Security | The teacher's number is in no report answer, preview, log, error or record: only in the answer to an opening, after the record | No member data beyond the need | Must | Test: DB message `TC_REP_R28_02...`, `TC_REP_R29_03...` |
| REP-Q2 | Performance | At 700 active classes and 60,000 sessions a report answers within 2 seconds, one class within half a second | It is used for a weekly round | Should | Analysis: `db/tests/SavedWeeklyReportTimingTests.cs`, run by name |

## 5. Rules and permissions
- `reports:read` for the gender shown (the gender lock wins); for a reader whose `classes:read` is assigned-only, only the assigned classes. The demo class and closed classes are never listed.
- **Late forms:** filled is when the form was saved on the phone (else stored); edits do not move it; deleted records do not count; two on one date count once, by the earliest; a class not held has a form too. The day of filling is counted in the time zone of the class's oldest live schedule slot, else UTC. The period applies to the class date.
- **The weekly lists** are This Week's own rules. **Pending work** is the pending report's.
- **Country and city** are matched ignoring case and outer spaces; the choices are those of every class the reader may see, in the first spelling; a blank place is no choice. Other spellings stay separate.
- **Level choices** are every level of the reader's classes; MCQ adherence offers the levels of its rows.
- MCQ adherence leaves out a class with no standard MCQ.
- **Class summary:** Expected counts schedule slots while the class was running; Not filled is Expected less Forms filled, never below 0. A class with no schedule or no teacher is not listed.
- **Conduction:** a week with two forms counts twice; attendance is over the class's students today.
- **Class sessions:** a session is a class form, held or not. The number of all sessions and the last session do not follow the period, so a class held today is the last session before it counts in a period.
- **Subjects taught:** weeks are Monday to Sunday, as in the report it replaces (the other saved reports use Sunday to Saturday); "Conducted" is a subject taught with no topic written.
- **Active teachers:** a teacher is listed by their own gender, for classes of that same gender; the classes attended are among those the reader may see.
- **The button** is on the six weekly reports only. The number is seen as in This Week (`teachers:lookup` for the teacher's gender); a number held by two accounts is given to nobody. The hourly limit counts openings, not texts shown.
- **Made reports** need `reports:read` to ask, preview, save, change and copy; sharing with everyone also needs `saved-reports:create` (the super admin role, and those given it by name). The reader's filters and the conditions on level, country and city choose the classes; then they are grouped; then the conditions on figures are checked on the row as shown. A teacher is one member, not one name; a city is one of its country; classes without the value are one group without a name. Empty cells are last in any order, ties are in class order.
- **A made report** is found like a ready-made one, by its key, so an app that knows no made reports lists, opens and downloads a shared one. It opens with the gender and the days (7, 28, 90 or 365, up to yesterday) it was saved with; the reader may ask for others. Another's private report answers as one that does not exist. The app asks for the list again when another person signs in on the same device (App `saved_report_list_person_test.dart`). A maker who may no longer share still changes and deletes theirs, and may stop sharing them. At most 100 a person. A report may have a short name: a maker's own are unique, across their reports and their saved questions about students, and so are the shared ones, ignoring case; a report saved through an AI app shows that app to its maker only.
- **A latest question** is a report by the key `asked-{number}`, for its owner only: it runs, opens, downloads and is copied like a made one, and cannot be changed or shared. Its search text and fixed dates are not part of the key: whoever runs it gives them as filters. Saved under a short name (in TSR or in the AI app) it becomes a private report with a period in days; one with a search cannot be saved. A question about one student is different: it is listed by member number, is opened and saved only in the AI app, and stays a question ([connector.md](connector.md)).
- **A copy** of a ready-made report is offered for Class summary and MCQ adherence, whose every column is a figure of the engine.
- **History** ([connector.md](connector.md) for what an AI app reads of it): a run is an answered `GET /saved-reports/{key}`, or `run_report`, `run_saved` or `ask` at offset 0. Previews, downloads, opened figures, refusals, lookups and runs of a question about one student are not runs. An entry is one report key: a ready-made one, `made-{id}` or `asked-{id}`; saving a question as a report starts a new `made-` entry.
- **Still changing filters:** a run in TSR without `opened=1`, of the same report as the person's last run of it, replaces that run when that one was made in TSR at most 1 minute before with other filters (a search counts with its capitals, dates only when chosen). The app sends `opened=1` on the first request of a page, so opening a past run is always a new one. Runs through an AI app are never merged.
- **Dates:** a run keeps the dates it used and whether they were chosen; only chosen dates are given again.
- **Count and last date** of an `asked-` entry are those of its question, which every new run raises (a replaced one does not); of another entry, those of its runs. A question kept before there was a history has no run; its `last` still holds its search and dates.
- **A report that is gone**, or no longer the reader's to open, is listed as "A report that is no longer there", never by its old title. One that uses a figure there no longer is keeps its title and does not open.
- **Removal:** by the owner, one run or an entry; an `asked-` entry takes its question with it. Deleting a question or a made report removes its owner's runs of it. No end date.
- A run that cannot be written (also when the person's lock is not free within 2 seconds) is logged without values; the report answers.
- **"Opened by"** is the latest opening of the last 7 days of the same report, for the class's present teacher.

## 6. Interfaces
- **Screens** (`hosts/app/lib/features/saved_reports/`): the report, opened from Reports (also found by app search), the rows behind a figure, and the form that makes a report. They draw the columns the server describes, as cards, or as a table on a wide window; the filters are applied by the server.
- **API:** `GET /saved-reports` (the list), `GET /saved-reports/{key}`, `/rows/{id}`, `/download`, `POST /rows/{id}/message`, `POST /saved-reports/preview` and `/preview/rows/{id}`; for made reports `POST /saved-reports`, `PUT` and `DELETE /{key}`, `PUT /{key}/sharing`, `PUT /{key}/short-name`, `GET /{key}/definition`, `GET /saved-reports/figures`; for latest questions `GET /report-questions`, `POST /report-questions/{key}/save`, `DELETE /report-questions/{key}`; for the history `GET /report-history`, `GET /report-history/{key}`, `DELETE /report-history/{key}` and `/report-history/{key}/runs/{id}` (`spec/api.yaml`). `GET /saved-reports` gives the reader's own made reports `lastRunAt` and `times`. Country, city, the period, the date column and the row's message are additions; an older app ignores them.
- **Events:** none.

## 7. Data
No tables of its own. `platform.report_runs` (user id, report, version, kind, gender, level, searched, rows, time): append only; a member's rows are deleted when their account deletion is completed, and a run that ends after that is not recorded. A row of a connected AI app is kept 12 months; the others have no retention limit yet.

`platform.report_messages` (opener's user id, teacher's member number, class, report, time): never the number or the text; a member's rows, as opener or teacher, are deleted when their account deletion is completed. No retention limit yet.

`platform.made_reports` (maker's user id, shared, short name, app, version, times) and `platform.made_report_versions` (title, definition, who changed it, time): append only until the report is deleted. When the maker's account deletion is completed the private ones are deleted and the shared ones name nobody. `platform.report_questions`: see [connector.md](connector.md).

`platform.report_history` (user id, report key, gender, level, country, city, search, dates, whether they were chosen, number of rows, app, time): the runs of each person, never the rows; read by its owner only; no end date; removed by its owner, with the question or report, and with the account.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| REP-D1 | Ready-made definitions are held in code; those people make are kept by platform, a row for each version | Account deletion must reach them and cannot reach this domain |
| REP-D2 | The data and its access rule stay in the domain that owns the question (`ClassReports` in classes) | One home for the rule |
| REP-D3 | Filtering, counting and ordering are done in memory | A few hundred classes |
| REP-D4 | A run that is refused is not recorded; a failed write of the log never fails the report | The log is for use, not security |
| REP-D5 | A figure is the number of items behind it; the shares, averages and expected classes of Class summary and Conduction are worked out where the old reports work them out | The list cannot differ from the number |
| REP-D6 | The number leaves the server only with a recorded opening | The record cannot be skipped by a client |
| REP-D7 | The server names the list and each report's layout | New reports reach installed apps |
| REP-D8 | Hidden: Weekly Report, Class Summary, Subject Conduction, MCQ Adherence, Active Teachers. Kept: Conduction Report (names students), Pending Work (its Remind sends a notification in the app), Class Sessions (its file holds every session of every class), This Week | Hidden only where nothing is lost that people act on |

## 9. Known limitations, gaps and open questions
Differences from the reports they replace:
- This Week suggests "Call" from 4 weeks; Classes not held shows only the weeks.
- A class whose teacher is missing or not a member is always "Form not submitted", as in This Week, even with forms recorded.
- A week with two held days followed by a day not held counts as not held, as in This Week.
- The pending report writes a missing teacher as empty text; the cell here is empty.
- This Week builds its message in the app and does not record it; only the saved reports' openings are recorded.
- Level choices are all the reader's levels, not only those listed.
- A class whose teacher's number two accounts hold is listed and counted once; the old reports list it twice.
- Conduction counts the week across New Year once; the old report counts it twice, so every class has a week more there, often as not filled.
- Conduction ends with the last completed week; the old report also counts the week in progress.
- Class summary: Not filled is never below 0; the old report shows a negative number when there are more forms than expected classes.
- Class summary ends yesterday; the old report counts today.
- Class summary gives the subjects as counts; the old report also gives each as a share of the classes held.
- A reader who may see all reports but only assigned classes gets the assigned classes; the old Class summary and Conduction show them all.
- The Weekly report opens on the last four completed weeks, not the current month, and names a week by its first day ("29 Nov"), not "Wk 5".
- Subjects taught ends yesterday; the old report counts today. The first and last week hold only the days inside the period.
- Subjects taught counts the week across New Year once; the old report gives it as two weeks. It names a week by its days, not its number, and takes days, not months.
- Class sessions leaves out a class whose level is missing; the old report lists it with an empty level.
- Active teachers shows no member number; the old report shows the token.
- A reader who may see all reports but only assigned classes gets the assigned classes in these three too; the old ones show them all.
- The hidden MCQ Adherence also gave a file of one class; the saved one gives the file of the classes shown (search for one class).
- A made report shows a share or average with nothing to count as empty; the ready-made ones show 0.

Gaps:
- Nothing checks a title for people's names; the form asks.
- Two changes to one report at once: the later one is the present version, and neither person is told.
- The app keeps the list of reports until it is opened again: a report someone else shares or deletes meanwhile shows then.
- Subjects taught for every class over a long period is above the 3,000 rows of a screen: the reader chooses a level, a place or fewer days, or downloads the file. The old report shows it.
- Forms entered in bulk after their classes (loaded history) show as late, under the class's present teacher.
- A fixed week can change between the screen and the rows behind a figure on Sunday 00:00 UTC.
- No Patrol journey as a coordinator: in the lane the persona coordinator reaches only the demo class AYD1, which the reports never list.
