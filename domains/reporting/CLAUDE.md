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
| `report-preview` | `POST /saved-reports/preview`, `/preview/rows/{id}` | built; a report being made (columns, conditions, grouping, order), not saved; permission `saved-reports:create` (issue 526) |

Thirteen reports, all version 1: `class-summary`, `conduction`, `mcq-adherence`, `weekly`, `class-sessions`, `subjects-taught`, `active-teachers` and the weekly check's `forms-not-filled`, `forms-late`, `classes-not-held`, `subjects-not-taught`, `low-attendance`, `pending-work`. The app screen is `hosts/app/lib/features/saved_reports/`. What it does: `capabilities/saved-reports.md`.

## Owns

No tables. The record of openings `platform.report_messages` is platform's, as the run log. The definitions (`api/domain/ReportCatalog.cs`, data only; `ReportDefinition.cs`), running them (`ReportRunner.cs`, pure), what a person makes (`MadeReport.cs`, the columns there are: `FigureCatalog.cs`, running it: `MadeReportRunner.cs`, pure), the answer both share (`ReportRunning.cs`), the limits (`ReportLimits.cs`) and the downloads.
The run log `platform.report_runs` is platform's: identity's account deletion must reach it and cannot reach this domain (a cycle).

## Dependencies

`access`, `classes`, `platform` (`ReportingModule.Dependencies`).

| Published interface or command used | Owner | For |
|---|---|---|
| `ClassReports.MayReadAsync` | classes | whether the reader gets the list |
| `ClassCounts` | classes | a group's counts added up, and the figures of counts |
| `Permissions.CanAsync` | access | who may make a report |
| `ClassReports.ReadAsync` | classes | every report's data, already limited to the reader (the access rule and the report rules stay in classes) |
| `ClassReports.MessageAsync` | classes | the message to one class's teacher, with the number only when the reader may see it |
| `ReportMessages` | platform | records an opening (with the hourly limit) and answers who last opened |
| `ReportExport` | platform | the files |
| `PlatformCommands.RecordReportRunAsync` | platform | the run log |

## Rules specific to this domain

- A new report goes on a shelf (`ReportCatalog.Shelves`): that lists it in every app that knows its layout. A new way of drawing needs a new `ReportLayout`, never `table`. With `weeks` the week columns are added at each run (`ReportRunner.For`): read a run's columns from `FilteredReport.Definition`, never from the catalog.
- The domain that owns the question owns the data, its rules and its access rule; `reporting` owns definitions, running and downloads. It writes no SQL over another domain's data.
- A change to what a report asks (columns, figures, rules, order) is a new version of its definition.
- The MCQ adherence report here and `GET /reports/mcq-adherence` (classes) must answer alike: `db/tests/SavedReportTests.cs` `TC_REP_R40_01...` compares them over HTTP. Every difference needs the owner's approval (REP-R40).
- A cell holds only text, a whole number, a one-decimal number (`PhpFloat`) or null; a new type is registered in `api/domain/ReportingJson.cs`.
- A made report never works out a figure itself: classes gives counts (`ClassCounts`) and turns them, or their sum over a group, into figures. A new figure is a count there and a column in `FigureCatalog`, with the rule of its ready-made report; `db/tests/MadeReportTests.cs` compares each one over HTTP.
- What a made report does not know is refused by name, never left out.
- The run log never holds the search text or the rows.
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
dotnet test db/tests --filter "FullyQualifiedName~SavedReportTests|FullyQualifiedName~SavedWeeklyReportTests|FullyQualifiedName~SavedClassReportTests|FullyQualifiedName~SavedClassListTests|FullyQualifiedName~ReportMessageTests|FullyQualifiedName~MadeReportTests"   # over HTTP (Docker)
tools/contract-reports2.sh test                                       # spec/tests/*.hurl with the reports2 fixtures
```
