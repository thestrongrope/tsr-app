# Pending class form reminders

Owner domain: `classes` (the weekly send is `notifications`, `whatsapp-reminders.md`) · Status: server built; the app parts (PCF-R5 on the phone, PCF-R7, the dates on screen) are built by the app half of issue 381

## 1. Purpose
A teacher and a coordinator read a pending-form count they can check against the class's dates, and a teacher who has filled the form is not asked again.

## 2. When a class date is pending
A date on the class's schedule is pending when it has no record on that date, and no record of the same ISO week (Monday to Sunday) that says the class was held or why it was not. Deleted records count for nothing.

- A class counts from its first day (its start date, else the day it was created, UTC) to its shutdown and completion days, and never later than yesterday. Today is not counted.
- Only an active class whose teacher is a member. Two schedule slots on one day are one date.
- One held form covers its whole week, so for a class that meets twice a week it can hide the other day.
- A record of the same week outside the period still covers a date inside it (the weekly WhatsApp reminder reads its own window only).

## 3. Reminders and what each counts
| Reminder | Count | Period |
|---|---|---|
| Weekly WhatsApp (`missing-conduction-reminder.md`) | the dates, listed | the run's window |
| Coordinator's "remind teachers" (`POST /reports/pending/nudge`) | the dates, listed under each class | the report's |
| Home's card (`GET /me/pending-forms`) | the dates | 28 days to yesterday |
| Pending report and its download (`GET /reports/pending`) | the dates | 28 days to yesterday, or the days or months chosen |
| After-class notification (app) | no count | the class day |

The Class summary's "Not filled" (class slots minus sessions) is a different figure and can differ.

## 4. Requirements
Tests: **DB** = `db/tests/PendingDatesTests.cs`, **Message** = `api/features/report-pending-nudge/ReportPendingNudge.Tests.cs`, **Hurl** = `spec/tests/report-pending-days-new-api.hurl` and `report-pending-new-api.hurl`.

| ID | Requirement (EARS) | Priority | State and verified by |
|---|---|---|---|
| PCF-R1 | WHEN a reminder states a number of pending class forms THEN the system SHALL state the dates it counts | Must | built: DB "PCF_R1_R3", Message, `MePendingFormsTests.cs`; weekly: `ConductionReminder.Tests.cs` |
| PCF-R2 | The coordinator's reminder SHALL list the pending dates of each class, oldest first; IF they do not fit in the message THEN it SHALL say how many more there are | Must | built: Message "PCF_R2" (all dates, cut dates, classes left out, an earlier year) |
| PCF-R3 | IF a session was filled more than once THEN the system SHALL NOT let it reduce the count of another date | Must | built: DB "PCF_R1_R3", "PCF_R3" (three); weekly: `MissingConductionRules.Tests.cs` |
| PCF-R4 | IF a teacher has no pending class form when a reminder is about to be sent THEN the system SHALL NOT send it | Must | built. Coordinator: DB "PCF_R4" (a teacher with a pending MCQ is still reminded, of the MCQ only: Message "PCF_R4"). Weekly: `TestWhatsAppRemindersTests`, `TestWhatsAppReportSupplyTests` |
| PCF-R5 | IF the form of a class date is already filled, as far as the phone knows, THEN the app SHALL NOT show the after-class notification for that date | Should | server: `formDates` on `GET /classes` (DB "PCF_R5"); app half |
| PCF-R6 | The Home card, the coordinator's reminder and the pending report SHALL cover the last 4 weeks, up to yesterday, unless a coordinator chooses other dates on the report; the reminder SHALL cover the period the report shows | Must | server: DB "PCF_R6", Hurl; sending the report's days: app half |
| PCF-R7 | WHEN a person taps a pending count THEN the app SHALL show the dates behind it | Should | app half |

## 5. Interfaces
- `GET /reports/pending`, its `/download` and the nudge take days (`fromDay`, `toDay`) or months (`from`, `to`); the report answers `periodFrom`, `periodTo` and each class's `dates`.
- The reminder message: under "Pending C Form(s): N" the dates as "2 Dec, 9 Dec", with the year when it is not the year of the period's last day. At most 500 characters: the first class that does not fit gives as many dates as do, then "and N more"; the rest read "…and N more classes (M forms)".
- Code: `api/domain/PendingForms.cs` (the dates), `MissingConductionRules.cs` (the rule), `PendingReport.cs` (the period).

## 6. Decisions
| ID | Decision | Reason |
|---|---|---|
| PCF-D1 | The weekly worker reads the report again for the one teacher just before each send, with a 60 second limit (a linked `CancelAfter` token). Nothing pending: the message is recorded `skipped`. Still pending: the fresh text goes out | a run lasts minutes; a form filled meanwhile must not be nagged |
| PCF-D2 | A re-read that fails or times out records that teacher `failed` with a plain reason and the run goes on; the number changing between plan and re-read is its own reason; nothing is sent in either case | one teacher's failure must not drop the rest |
| PCF-D3 | Every teacher reminder counts dates by the weekly reminder's rule, not "slots minus sessions" | a net figure hides a missing form |
