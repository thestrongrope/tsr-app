# domains/reporting/

Runs saved reports: a report is described once, as data, and answers the same question every time, within what the reader may see.

## Status

| Slice | Route | State |
|---|---|---|
| `report-list` | `GET /saved-reports` | built; the reader's list, by group and in order |
| `report-run` | `GET /saved-reports/{key}` | built; not in PHP |
| `report-detail` | `GET /saved-reports/{key}/rows/{id}` | built |
| `report-download` | `GET /saved-reports/{key}/download` | built (xlsx or PDF through platform's `ReportExport`) |
| `report-message` | `POST /saved-reports/{key}/rows/{id}/message` | built; the WhatsApp text, and with `open` the teacher's number after the record |
| `report-make` | `POST /saved-reports`, `PUT` and `DELETE /saved-reports/{key}`, `PUT /{key}/sharing`, `PUT /{key}/short-name`, `GET /{key}/definition`, `GET /saved-reports/figures` | built; save, change, share, name, delete a report of one's own, and what the form starts from (issues 526 and 535) |
| `report-questions` | `GET /report-questions`, `POST /report-questions/{key}/save`, `DELETE /report-questions/{key}` | built; the reader's latest questions (issue 535) |
| `report-history` | `GET /report-history`, `GET /report-history/{key}`, `DELETE /report-history/{key}` and `/{key}/runs/{id}` | built; the reader's own history of runs (issue 621) |
| `report-preview` | `POST /saved-reports/preview`, `/preview/rows/{id}` | built; a report being made (columns, conditions, grouping, order), not saved; permission `reports:read` |
| `connector` | `POST /mcp` | built; the tools of a member's connected AI app: reading, asking, saved questions, people, class and MCQ lookups, student attendance and one student's record, changes of teams, feedback and classes by the owning domain's command (issue 535), and drafts of MCQ translations (issue 648); the sign-in is identity's. `capabilities/connector.md` |

Thirteen reports, all version 1: `class-summary`, `conduction`, `mcq-adherence`, `weekly`, `class-sessions`, `subjects-taught`, `active-teachers` and the weekly check's `forms-not-filled`, `forms-late`, `classes-not-held`, `subjects-not-taught`, `low-attendance`, `pending-work`. The app screen is `hosts/app/lib/features/saved_reports/`. What it does: `capabilities/saved-reports.md`.

## Owns

No tables. The reports people make (`platform.made_reports`, `made_report_versions`), the questions they asked (`report_questions`), their history of runs (`report_history`) and the record of openings `platform.report_messages` are platform's, as the run log. The definitions (`api/domain/ReportCatalog.cs`, data only; `ReportDefinition.cs`), running them (`ReportRunner.cs`, pure), what a person makes (`MadeReport.cs`, the columns there are: `FigureCatalog.cs`, running it: `MadeReportRunner.cs`, pure; the classes behind a group's figure: `GroupRows.cs`), a report by its key (`ReportFinder.cs`), who may do what with a made one (`ReportMakers.cs`), the history in words (`ReportRuns.cs`), saving under a short name and the words of a latest question (`SavedQuestions.cs`), what a copy of a ready-made one starts from (`ReportCopies.cs`), the answer both share (`ReportRunning.cs`), the limits (`ReportLimits.cs`) and the downloads.
The run log `platform.report_runs` is platform's: identity's account deletion must reach it and cannot reach this domain (a cycle).

## Dependencies

`access`, `assessment`, `classes`, `platform` (`ReportingModule.Dependencies`).

| Published interface or command used | Owner | For |
|---|---|---|
| `AssessmentCommands.MayTranslateAsync`, `FindMcqsToTranslateAsync`, `SaveMcqDraftsAsync` | assessment | the connector's drafts of MCQ translations |
| `ClassReports.MayReadAsync` | classes | whether the reader gets the list |
| `ClassCounts` | classes | a group's counts added up, and the figures of counts |
| `Permissions.CanAsync`, `RoleIdAsync` | access | who may share a report; the super admin, who may remove a shared one |
| `MadeReports` | platform | keeps the reports people make and the questions they asked |
| `ReportHistory` | platform | records each run of a person, and lists and removes them |
| `ClassReports.AttendanceAsync` | classes | the attendance of one class or student for the connector: reach, figures and names stay in classes |
| `ClassReports.RecordAsync`, `ClassCodesAsync` | classes | one student's record for the connector, and the class code of a kept question |
| `ClassChanges` | classes | the connector's changes of classes: previewing and making them |
| `ClassLookups.FindPeopleAsync`, `FindClassesAsync`, `FindMcqsAsync` | classes | the connector's lookups: what is found and which details are shown stay in classes |
| `ClassReports.ReadAsync` | classes | every report's data, already limited to the reader (the access rule and the report rules stay in classes) |
| `ClassReports.MessageAsync` | classes | the message to one class's teacher, with the number only when the reader may see it |
| `ReportMessages` | platform | records an opening (with the hourly limit) and answers who last opened |
| `ReportExport` | platform | the files |
| `PlatformCommands.RecordReportRunAsync`, `DeleteOldConnectedRunsAsync` | platform | the run log, and the 12 months of the rows of connected apps |

## Rules specific to this domain

- A new report goes on a shelf (`ReportCatalog.Shelves`): that lists it in every app that knows its layout. A new way of drawing needs a new `ReportLayout`, never `table`. With `weeks` the week columns are added at each run (`ReportRunner.For`): read a run's columns from `FilteredReport.Definition`, never from the catalog.
- The domain that owns the question owns the data, its rules and its access rule; `reporting` owns definitions, running and downloads. It writes no SQL over another domain's data.
- A change to what a report asks (columns, figures, rules, order) is a new version of its definition.
- The MCQ adherence report here and `GET /reports/mcq-adherence` (classes) must answer alike: `db/tests/SavedReportTests.cs` `TC_REP_R40_01...` compares them over HTTP. Every difference needs the owner's approval (REP-R40).
- A cell holds only text, a whole number, a one-decimal number (`PhpFloat`) or null; a new type is registered in `api/domain/ReportingJson.cs`.
- A made report never works out a figure itself: classes gives counts (`ClassCounts`) and turns them, or their sum over a group, into figures. A new figure is a count there and a column in `FigureCatalog`, with the rule of its ready-made report; `db/tests/MadeReportTests.cs` compares each one over HTTP.
- What a made report does not know is refused by name, never left out.
- A saved made report is found by `ReportFinder` and from there runs as any other, with the reader's access: a new route by key asks it, never `ReportCatalog`. It holds no class ids and no search text (a latest question keeps its search beside the definition, for its owner only); what is stored is `MadeReport.ToJson`, never the body as sent.
- Renaming or removing a figure key breaks the reports that use it (REP-R71): keep the key, or change the saved definitions in a migration.
- The run log never holds the search text or the rows. The history holds a person's filters, search and dates for that person alone: never the rows, and never in a log.
- Every way of answering a report to a person records the run (`ReportOpening.KeepRunAsync`): a new one must too.
- A connector tool runs the code behind the route of the same report (what both need is in `api/domain/`), and its answer writes only the fields named in `features/connector/ToolAnswers.cs` (the history and latest_questions: `api/domain/ReportRuns.cs`): never a row's `canOpen`, `openedBy`, a teacher's token or another maker's name. Only `student_attendance`, `student_record` (and `run_saved` of a question about a student), `find_people` and `find_classes` name members (they and `find_mcqs` answer only when their run-log row is written); a name, contact detail or anything typed into them goes to no log, run-log row, exception text or saved question.
- A teacher's number leaves only in the answer to `open: true`, after the record is committed; never log it, the text or a name.
- A `Count` figure counts the items its `Behind` names, so never give a count its own source of truth.
- A `Figure` is worked out by the source (`ClassFigures` in classes); one that opens must have as many items behind it (`SavedClassReportTests.cs` counts them). Class summary and Conduction answer as `GET /reports/summary` and `/conduction` do, and the Weekly report as `/weekly`, compared over HTTP there.
- `Words` are texts the source gives by column key (`ClassLists` in classes). Class sessions, Subjects taught and Active teachers answer as `GET /reports/class-sessions`, `/subject-conduction` and `/active-teachers` do, compared over HTTP in `SavedClassListTests.cs`.
- A row is of one class, except a teacher's: `ListedClass.Classes` holds every class it is about, and the filters keep the row when one of them matches. Its `id` is the first class, never a member number. An `id` may repeat (a row for each week), so a report with repeated ids opens nothing.
- A share is named by what it is a share of, never "Conduction %" (REP-R53).
- The weekly reports answer as This Week and the pending report do: `db/tests/SavedWeeklyReportTests.cs` compares them over HTTP.

## Events

None.

## Checks

```
dotnet test domains/reporting/api/tests                               # runners, made reports and limits
dotnet test db/tests --filter "FullyQualifiedName~SavedReportTests|FullyQualifiedName~SavedWeeklyReportTests|FullyQualifiedName~SavedClassReportTests|FullyQualifiedName~SavedClassListTests|FullyQualifiedName~ReportMessageTests|FullyQualifiedName~MadeReportTests|FullyQualifiedName~MadeReportSavingTests|FullyQualifiedName~ConnectorTests"   # over HTTP (Docker); ConnectorTests includes the student and lookup tests
tools/contract-reports2.sh test                                       # spec/tests/*.hurl with the reports2 fixtures
```
