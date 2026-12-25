# Saved reports

Owner domain: `reporting` · Status: partial (server and app; not released, the old report stays)

## 1. Purpose
An administrator or coordinator opens a report that is described once, always asks the same question and shows only what they may see. The first is MCQ adherence: per class, how many of its standard MCQs were conducted.

## 2. Actors and scope
- **Actors:** holders of `reports:read` (super admin, gender administrators, coordinators).
- **In scope:** running a report, the rows behind a figure, Excel and PDF, the run log.
- **Out of scope:** making, changing, saving or sharing reports; dates and periods; reports that name students; region as a filter.

## 3. Requirements (current behaviour)
"DB" is `db/tests/SavedReportTests.cs`, "DB limits" is `db/tests/SavedReportLimitTests.cs`; "Hurl" is `domains/reporting/spec/tests/`; "App" is `hosts/app/test/features/saved_reports/`.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| REP-R2 | WHEN a report is run THEN the system SHALL use exactly its stored definition; only its filters may change | The same question every time | Must | Test: DB limits `Query_parameters_that_are_not_filters_change_nothing`; Hurl `report-run.hurl` |
| REP-R3 | The system SHALL offer gender, level and a class search as filters, with only the choices inside the reader's access | As the old report | Must | Test: DB `A_level_and_a_search_narrow_the_rows_and_keep_every_level_choice`; Hurl `report-run.hurl`; App `TC-REP-R3-03` |
| REP-R8 | The system SHALL download the report as Excel and as PDF with the same classes, order and figures as the screen; the Excel file SHALL also list each standard MCQ of those classes with every column of the spreadsheet of all classes | One file replaces two | Must | Test: DB `TC_REP_R8_01...`, `TC_REP_R8_02...`; Hurl `report-download.hurl` |
| REP-R9 | WHEN a person opens a class's figure THEN the system SHALL list exactly the MCQs that figure counts | A number can be checked | Must | Test: DB limits `The_rows_behind_a_figure_are_the_MCQs_it_counts`; Hurl `report-detail.hurl`; App `TC-REP-R9-02` |
| REP-R10 | The system SHALL show the filters in force, and that the report covers only what the reader may see | A total is not mistaken for the whole of TSR | Must | Test: DB `TC_REP_R10_01...`; App `TC-REP-R10-02` |
| REP-R11 | IF a run would show more than 10,000 rows, a file would hold more than 50,000, or the rows cannot be read whole (200,000 at most) THEN the system SHALL say the report is too large; IF reading and calculating takes longer than 10 seconds (a single database query has 5 seconds) THEN it SHALL say it could not be prepared in time; in both cases it gives no figures | A cut list looks complete; a filter does not shorten the read | Must | Test: `ReportLimits.Tests.cs`; DB limits `TC_REP_R11_02...`, `More_rows_than...`, `A_dataset_that_is_not_whole...`, `A_query_that_runs_into_its_own_timeout...` |
| REP-R12 | The system SHALL show each figure's rule in one sentence | Two people read it the same way | Should | Test: `ReportRunner.Tests.cs` `TC_REP_R12_01...`; Hurl `report-run.hurl`; App `TC-REP-R12-02` |
| REP-R14 | WHEN a report runs THEN the system SHALL limit its rows to the reader's access at that moment | | Must | Test: DB `TC_REP_R14_01...`; Hurl `report-run.hurl` |
| REP-R18 | IF a reader has no access to the report THEN the system SHALL refuse with the reason, not show an empty report | Empty looks like "nothing to do" | Must | Test: DB limits `A_member_without_reports_is_refused...`; Hurl; App `TC-REP-R18-02` |
| REP-R35 | The system SHALL record each run and download with its reader, gender, level, whether a search was used, time and number of rows; neither the search text nor the rows | To see what is used; a search can hold a name | Must | Test: DB `TC_REP_R35_01...`, `_02`, `_03` |
| REP-R38 | The old report SHALL stay visible and unchanged until the owner has approved the new one | Nobody loses a working report | Must | Inspection: the old report's slices and screen |
| REP-R39 | The old report's addresses SHALL keep answering while a supported app version calls them | Apps already installed | Must | Test: `domains/classes/spec/tests/report-mcq-adherence*.hurl` |
| REP-R40 | Every difference from an old number SHALL be written down and approved by the owner | | Must | Test: DB `TC_REP_R40_01...` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| REP-Q1 | Security | The run log holds no search text, no row and no member number besides the reader's user id | No member data in logs | Must | Test: DB `TC_REP_R35_01...` |

## 5. Rules and permissions
`reports:read` for the gender shown (the gender lock wins); for a reader whose `classes:read` is assigned-only, only the assigned classes. The demo class and closed classes are never listed; a class with no standard MCQ is left out. Worst adherence first (the rounded percentage), ties by gender, level order and class id.

## 6. Interfaces
- **Screens** (`hosts/app/lib/features/saved_reports/`): the report, opened from the card "MCQ Adherence (new)" on Reports (also found by app search), and the rows behind a figure. They draw the columns the server describes, as cards, or as a table on a wide window; the filters are applied by the server, a search after a short pause in typing. Share as Excel or PDF sends the filters on screen. A refusal shows the server's reason; a failure that may pass offers Try again. Journey (gents admin): `integration_test/personas/persona_gents_admin_saved_report_test.dart`. It does not prove a coordinator's reach; the server's tests do (`TC_REP_R14_01...`, `TC_REP_R40_01...`).
- **API:** `GET /saved-reports/{key}`, `/rows/{id}`, `/download` (`spec/api.yaml`).
- **Events:** none.

## 7. Data
No tables of its own. `platform.report_runs` (user id, report, version, kind, gender, level, searched, rows, time): append only; a member's rows are deleted when their account deletion is completed, and a run that ends after that is not recorded. No retention limit yet.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| REP-D1 | Definitions are held in code | Saving definitions comes later |
| REP-D2 | The dataset and its access rule stay in the domain that owns the question | One home for the rule |
| REP-D3 | Filtering, counting and ordering are done in memory | About 220 active classes, one row per class and standard MCQ |
| REP-D4 | A run that is refused is not recorded; a failed write of the log never fails the report | The log is for use, not security |

## 9. Known limitations, gaps and open questions
- No Patrol journey as a coordinator: in the lane the persona coordinator reaches only the demo class AYD1, which the report never lists.
