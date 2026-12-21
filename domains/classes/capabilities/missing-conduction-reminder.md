# Missing-conduction reminder: the notifier's source

Owner domain: `classes` · Status: live (read by the `whatsapp-reminders` worker through `ConductionReportSupply`; see `domains/notifications/capabilities/whatsapp-reminders.md`)

## 1. Purpose
Each week the WhatsApp reminder worker sends every teacher a WhatsApp message listing the class dates with no conduction record (reminder type `cform_missing`). PHP built the messages in a page, `web/api_conduction_report.php`. PHP is switched off at the cut-over, so this route is the same source. The notifier reads only `messages[]`.

## 2. Actors and scope
- **Actor:** the notifier, with a shared key. No member signs in (PHP's session path served a web page that no longer exists).
- **In scope:** `GET /reports/missing-conduction`.
- **Out of scope:** sending the messages; PHP's `classes[]` detail (the teacher's email, raw records), `levels`, `format=md` and `since_inception`. The notifier reads none of them, and they carry member data.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| MCR-R1 | IF `TSR_REPORT_API_KEY` is absent or empty THEN the system SHALL answer 500 `{"detail": "API key authentication is not configured."}` whatever the header says | PHP's answer; the API still starts | Must | Test: `db/tests/MissingConductionReportTests.cs` `Without_the_setting_...`; `ReportApiKey.Tests.cs` |
| MCR-R2 | IF the `X-API-Key` header is missing or differs from the setting THEN the system SHALL answer 401 `{"detail": "Invalid API key."}`, with no data, comparing in constant time | PHP's `hash_equals` | Must | Test: `MissingConductionReportTests` `A_missing_or_wrong_key_...`, `A_member_s_sign_in_is_not_a_way_in`; Hurl `report-missing-conduction.hurl` |
| MCR-R3 | The system SHALL check the key before any database work | an unauthenticated caller costs no query | Must | Test: `MissingConductionReportTests` `The_key_is_checked_before_the_database_is_touched` |
| MCR-R4 | WHEN the key is right THEN the system SHALL answer `date_range{start,end}`, `filters{gender,lang,city,country,levels}`, `messages[]` and `summary{total_classes,classes_with_missing_data,classes_up_to_date,teachers_to_contact}` with PHP's snake_case names, and nothing else | the notifier's contract | Must | Test: `MissingConductionReportTests` `The_answer_holds_no_member_data_...`, `Messages_are_sorted_...`; Hurl |
| MCR-R5 | The system SHALL list the active classes of the gender (default gents; `ladies` only for that exact word), of the levels named in `levels` (case-insensitive; unknown names dropped; none matched means every level) and of `city` and `country` when given, each with a teacher | PHP's query | Must | Test: `MissingConductionReportTests` `The_gender_levels_and_city_filters_...`; `MissingConductionRules.Tests.cs` |
| MCR-R6 | The system SHALL expect a class on each date from the later of the window start and the class's start (`started_on`, else its creation day) to the window end that falls on a non-deleted scheduled weekday (1 Monday to 7 Sunday), and SHALL count a date as covered by a non-deleted record on that date, else by a record of the same ISO week that was conducted or was not conducted with a reason (not empty, not "0"); every other expected date is missing | PHP's rule, exactly | Must | Test: `MissingConductionRules.Tests.cs` (year boundary included); `MissingConductionReportTests` `A_record_on_the_date_...`, `Deleted_sessions_...` |
| MCR-R7 | The system SHALL give one message per teacher with missing dates, in PHP's words (`ConductionReminder`), dates `dd-MMM-yyyy` oldest first, sorted by `total_missing` descending (ties in class order), with `teacher_mobile` as PHP's `dialable(mobile, country)`, "" when it cannot be completed | the notifier sends nothing to "" | Must | Test: `ConductionReminder.Tests.cs`, `DialableNumber.Tests.cs`; `MissingConductionReportTests` `A_teacher_with_dates_...`, `A_number_that_cannot_...` |
| MCR-R8 | Without `from_date` and `to_date` the system SHALL use today minus `leeway` (default 3) as the end and three weeks before today as the start | PHP's defaults | Must | Test: `MissingConductionRules.Tests.cs`; `MissingConductionReportTests` `Without_dates_...` |
| MCR-R9 | IF a date is not a real day, `leeway` is outside 0 to 3650, or the window is over 366 days THEN the system SHALL answer 422 `{"detail": ...}` | bounded work; PHP throws or has no bound | Must | Test: `MissingConductionReportTests` `A_date_that_is_not_a_day_...` |
| MCR-R10 | IF the setting is present and shorter than 32 characters THEN the API SHALL not start | a weak key is a misconfiguration | Must | Test: `MissingConductionReportTests` `A_key_shorter_than_32_characters_...`; `ReportApiKey.Tests.cs` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification |
|---|---|---|---|---|---|
| MCR-Q1 | Performance efficiency | Four queries (levels, classes, schedules, sessions), never one per class; at most 20000 classes | bounded work | Must | Inspection: `ReportMissingConduction.cs` |
| MCR-Q2 | Security | The key is never logged or echoed | no secret in logs | Must | Inspection; `A_missing_or_wrong_key_...` |

## 5. Rules and permissions
Key only; no `access` check, no gender lock, no reach (PHP's key path is a system caller with full access). The demo class AYD1 is not left out, as in PHP's page.

## 6. Interfaces
- **API:** `GET /reports/missing-conduction?gender&lang&levels&from_date&to_date&leeway&city&country`, header `X-API-Key`. `lang` is accepted and echoed (`english`, `hinglish`, `gujarati`, `swahili`; else `hinglish`) and changes nothing. Catalog kind `public` (no member token). Gateway block in `hosts/gateway/default.conf`.
- **Setting:** `TSR_REPORT_API_KEY` (`docs/deployment.md`). The notifier's `REPORT_API_KEY` must hold the same value, and its path setting must point at this route.
- **In process:** `ConductionReportSupply`, which also reads one teacher's classes when the query carries `TeacherToken` (the run's re-read before each send; the token is not in the route's answer), (`features/report-missing-conduction`) answers notifications' port `IConductionReport` with the same window rule and the same build as the route; a window the rule refuses is a failed reminder run with the rule's text (`db/tests/TestWhatsAppReportSupplyTests.cs`).
- **Events:** none.

## 7. Data
Reads `classes.classes`, `class_levels`, `class_schedules`, `class_sessions` and `membership.v_members` (teacher name, mobile, country). Writes nothing.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| MCR-D1 | Key only, no member path | PHP's session path served a page that no longer exists |
| MCR-D2 | `classes[]`, `levels`, `format=md`, `since_inception` left out | the notifier reads none; `classes[]` carries emails and records |
| MCR-D3 | A class's start is a date (`started_on`, else the UTC creation day). PHP keeps the creation time, so a class created during the end day does not expect that day there; here it does | simpler; depends on a timezone PHP did not fix either |
| MCR-D4 | "Today" is the UTC day, as the other reports | the repo's convention |
| MCR-D5 | The link in the message is the constant `ReportMissingConductionSlice.PortalLink`, `https://thestrongrope.com/classes` (PHP's was the account host, switched off at the cut-over): the app opens it at its Classes tab, a browser without the app lands on the home page | no setting for it exists here |

## 9. Known limitations, gaps and open questions
- **Not run:** no PHP parity (the synthetic PHP copy has no key). The Hurl file runs on the new API only (`tools/contract-missing-conduction.sh test`).
