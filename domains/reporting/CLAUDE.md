# domains/reporting/

Runs saved reports: a report is described once, as data, and answers the same question every time, within what the reader may see.

## Status

| Slice | Route | State |
|---|---|---|
| `report-run` | `GET /saved-reports/{key}` | built; not in PHP |
| `report-detail` | `GET /saved-reports/{key}/rows/{id}` | built |
| `report-download` | `GET /saved-reports/{key}/download` | built (xlsx or PDF through platform's `ReportExport`) |

One report: `mcq-adherence`, version 1. The app screen is `hosts/app/lib/features/saved_reports/`. What it does: `capabilities/saved-reports.md`.

## Owns

No tables. The definitions (`api/domain/ReportCatalog.cs`, data only; `ReportDefinition.cs`), running them (`ReportRunner.cs`, pure), the limits (`ReportLimits.cs`) and the downloads.
The run log `platform.report_runs` is platform's: identity's account deletion must reach it and cannot reach this domain (a cycle).

## Dependencies

`access`, `classes`, `platform` (`ReportingModule.Dependencies`).

| Published interface or command used | Owner | For |
|---|---|---|
| `McqSyllabusDataset.ReadAsync` | classes | the rows, already limited to the reader (the access rule stays in classes) |
| `ReportExport` | platform | the files |
| `PlatformCommands.RecordReportRunAsync` | platform | the run log |

## Rules specific to this domain

- The domain that owns the question owns the dataset and its access rule; `reporting` owns definitions, running and downloads. It writes no SQL over another domain's data.
- A change to what a report asks (columns, figures, rules, order) is a new version of its definition.
- The MCQ adherence report here and `GET /reports/mcq-adherence` (classes) must answer alike: `db/tests/SavedReportTests.cs` `TC_REP_R40_01...` compares them over HTTP. Every difference needs the owner's approval (REP-R40).
- A cell holds only text, a whole number, a one-decimal number (`PhpFloat`) or null; a new type is registered in `api/domain/ReportingJson.cs`.
- The run log never holds the search text or the rows.

## Events

None.

## Checks

```
dotnet test domains/reporting/api/tests                               # runner and limits
dotnet test db/tests --filter "FullyQualifiedName~SavedReportTests"   # over HTTP (Docker)
tools/contract-reports2.sh test                                       # spec/tests/*.hurl with the reports2 fixtures
```
