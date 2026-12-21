# Pending class form reminders

Owner domain: `classes` (the weekly send is `notifications`, `whatsapp-reminders.md`) · Status: PCF-R4 built for the weekly WhatsApp reminder only · Issue 381

## 1. Purpose
A teacher and a coordinator read a pending-form count they can check against the class's sessions, and a teacher who has filled the form is not reminded again.

## 2. Reminders and what each counts today
| Reminder | Count | State |
|---|---|---|
| Weekly WhatsApp | per class, the dates in the run's window with no record, listed by date (`ReportMissingConduction`, `missing-conduction-reminder.md`); each date stands alone | meets PCF-R1 and PCF-R3; PCF-R4 built |
| Coordinator's "remind teachers" (`POST /reports/pending/nudge`) | per class, one net figure (slots minus sessions) over the months, no dates | not done: PCF-R1, R3, R4 |
| Home's card (`GET /me/pending-forms`) | per class, the last 15 days, slots minus sessions | not done |
| Pending report screen (`GET /reports/pending`) | the same net figure | not done |
| After-class notification | no count | not done (PCF-R5, app) |

## 3. Requirements
| ID | Requirement (EARS) | Priority | State and verified by |
|---|---|---|---|
| PCF-R1 | WHEN a reminder states a number of pending class forms THEN the system SHALL state the dates it counts or the period it covers | Must | weekly: met (`ConductionReminder.Tests.cs`); coordinator: not done |
| PCF-R2 | The coordinator's reminder SHALL list each pending date per class | Should | not done |
| PCF-R3 | IF a session was filled more than once THEN the system SHALL NOT let it reduce the count of another pending session | Must | weekly: met (`MissingConductionRules.Tests.cs`); coordinator: not done |
| PCF-R4 | IF a teacher has no pending class form when a reminder is about to be sent THEN the system SHALL NOT send it | Must | weekly: built, `TestWhatsAppRemindersTests` `A_teacher_whose_forms_were_filled_after_...`, `A_teacher_with_forms_still_pending_...`, `A_re_read_that_fails_...`, `A_teacher_whose_number_changed_...`; `TestWhatsAppReportSupplyTests` `A_read_for_one_teacher_...`. Coordinator: not done |
| PCF-R5 | IF the form of a session is filled THEN the app SHALL NOT show the after-class notification | Should | not done |

## 4. Decisions
| ID | Decision | Reason |
|---|---|---|
| PCF-D1 | The weekly worker reads the report again for the one teacher just before each send, with a 60 second limit (a linked `CancelAfter` token). Nothing pending: the message is recorded `skipped`. Still pending: the fresh text goes out | a run lasts minutes; a form filled meanwhile must not be nagged |
| PCF-D2 | A re-read that fails or times out records that teacher `failed` with a plain reason and the run goes on; the number changing between plan and re-read is its own reason; nothing is sent in either case | one teacher's failure must not drop the rest |
