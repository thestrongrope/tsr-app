# Weekly report

Owner domain: `classes` · Status: live

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
A coordinator or admin sees, for a range of months, in which weeks each class in reach was conducted, and compares weeks and classes at a glance (issue 434).

## 2. Actors and scope
- **Actors:** anyone with `reports:read` for the gender.
- **In scope:** the screen's two layouts and the shared file. One week in detail: the Conduction report.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| WEEKLY-R1 | WHILE the wide layout is on, the report SHALL show one table: a row for each class, a column for each week of the months chosen | Must | Test: App `weekly_grid_test.dart` (`TC-WEEKLY-R1-01`) |
| WEEKLY-R2 | The table SHALL name each month over its own weeks, and the code, level and teacher of each class; a week's dates show on its heading | Must | Test: App `TC-WEEKLY-R2-01` |
| WEEKLY-R3 | WHEN the table is wider or longer than the window THEN the class code and the headings SHALL stay in sight as it scrolls | Must | Test: App `TC-WEEKLY-R3-01` and the scrolling tests beside it |
| WEEKLY-R4 | Each cell SHALL say conducted (with the number when more than once), not conducted or not filled, by an icon as well as a colour, and in words with its class and week to a screen reader | Must | Test: App `TC-WEEKLY-R4-01` |
| WEEKLY-R5 | The months, gender, level and search SHALL filter the table as they filter the cards | Must | Test: App `weekly_report_screen_test.dart` (`TC-WEEKLY-R5-01`) |
| WEEKLY-R6 | WHILE the wide layout is off, the report SHALL show one week at a time as cards | Must | Test: App `TC-WEEKLY-R6-01` |

## 5. Rules and permissions
- `reports:read` for the gender, and the classes in the caller's reach.
- The screen and the file read the same answer (`api/domain/WeeklyReport.cs`), so they cannot differ.

## 6. Interfaces
- **Screen:** `hosts/app/lib/features/reports/screens/weekly_report_screen.dart`; the table is `widgets/weekly_grid.dart`.
- **API:** `GET /reports/weekly` and `/reports/weekly/download` (`spec/api.yaml`).

## 9. Known limitations, gaps and open questions
- Only the rows in sight are built: 160 classes by 53 weeks is too much to draw on every letter of a search.
- The table takes no keyboard focus, so scrolling it needs a mouse or trackpad.
