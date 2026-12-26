# Class Conduction list

Owner domain: `classes` · Status: live

## 1. Purpose
A teacher sees the conduction records of a class, how many sessions were held and missed, and reaches any record.

## 2. Actors and scope
- **Actors:** teacher, and anyone else with `sessions:create` on the class.
- **In scope:** the list, its figures, period and filter, opening a record.
- **Out of scope:** the record form, the check of a date, the reports.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| CONDLIST-R1 | WHEN the list is asked without a period or filter the system SHALL give all the class's records, newest day first, a page at a time (20, at most 100). | Store apps ask this way. | Must | Test: `db/tests/ConductionListFilterTests.cs` |
| CONDLIST-R2 | WHEN a period is given the system SHALL narrow the list and the total, conducted and missed figures to it, both ends included; either end may be left open. | The figures say which days they cover. | Must | Test: same |
| CONDLIST-R3 | WHEN the list is asked for conducted or missed sessions the system SHALL narrow the list and its pages only, never the figures. | The other figures stay in view. | Must | Test: same |
| CONDLIST-R4 | IF a date or the filter value is invalid, or the first day is after the last, THEN the system SHALL refuse and say why. | No silent wrong answer. | Must | Test: `domains/classes/api/features/conduction-list/ConductionList.Tests.cs` |
| CONDLIST-R5 | The screen SHALL show the period in force, "All time" until one is chosen, and offer to choose one and to return to all time. | | Must | Test: `hosts/app/test/features/classes/conduction_list_filter_test.dart` |
| CONDLIST-R6 | WHEN Total, Conducted or Missed is tapped the screen SHALL show those records and mark the choice; tapping it again, or Total, shows all. Each figure's accessible label says what a tap does. | Missed sessions are reached directly. | Must | Test: same |
| CONDLIST-R7 | WHEN there are more records than shown the screen SHALL offer to load more; a new period or filter starts again from the first page. | A missed session can be on any page. | Must | Test: same |
| CONDLIST-R8 | WHEN a record can no longer be edited the screen SHALL open its details and say so. | | Must | Test: same |
| CONDLIST-R9 | WHEN the list is refreshed after an edit the screen SHALL keep the period and filter. | | Must | Test: same |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| CONDLIST-Q1 | Security | Dates and the filter reach the database as parameters only. | No SQL from strings. | Must | Inspection: `ConductionList.cs` |

## 5. Rules and permissions
Active class, then `sessions:create` on it; no gender check. The server decides `editable`: ten days from when the record was saved.

## 6. Interfaces
- **Screens:** Class Conduction.
- **API:** `GET /classes/{class_id}/conduction` (`spec/api.yaml`; `spec/tests/conduction-list.hurl`, `conduction-list-totals-new-api.hurl`).
- **Events:** none.

## 7. Data
Reads `class_sessions`; owns nothing of its own.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| CONDLIST-D1 | A load more or a refresh reads every shown page again, one request per page. | A record that changed cannot be missed or listed twice. |

## 9. Known limitations, gaps and open questions
- The date picker starts at November 2021; older records are seen under "All time" only.
- Pulling the list down does not reload it.
- The persona journey is `integration_test/personas/persona_ladies_teacher_conduction_filter_test.dart`.
