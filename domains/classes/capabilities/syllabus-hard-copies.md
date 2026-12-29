# Syllabus hard copies

Owner domain: `classes` · Status: live on the server and in the web app since 0.15.45, on phones with the first app release after 2.1.0; nobody holds the handling right until the owner grants it

## 1. Purpose
A teacher asks in the app for printed copies of one subject's syllabus material for their class. HR sees the requests of its classes in one list and marks each fulfilled or declined; the teacher sees what became of it (issue 400).

## 2. Actors and scope
- **Actors:** the current teacher of an active class (asks, cancels); a holder of `syllabus-copies:manage` (fulfils, declines).
- **In scope:** the requests of a class, the list of requests on the Manage tab.
- **Out of scope:** payment, stock and delivery tracking; coordinators asking; named students; free-text subjects; a push or WhatsApp message when a status changes.

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/SyllabusCopiesTests.cs` (each test's name holds the ID); **Unit** = `api/domain/CopyRequestRules.Tests.cs`; **Hurl** = `spec/tests/syllabus-copies-new-api.hurl` (new API only: PHP has no such routes); **Flutter** = `hosts/app/test/features/classes/syllabus_copies_test.dart`; **Patrol** = `hosts/app/integration_test/personas/persona_ladies_teacher_hard_copies_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| SYLREQ-R1 | WHEN the teacher of an active class names one active syllabus item of the class's level, a number of copies and an optional note THEN the system SHALL record an open request with the class, item, number, note, who and when | Must | DB; Hurl step 4; Patrol |
| SYLREQ-R2 | The system SHALL offer the count of active students as the number of copies (at least 1, at most 500) and accept a whole number from 1 to 500 | Must | DB, Unit; Hurl steps 1, 3; Flutter |
| SYLREQ-R3 | The system SHALL let a class hold several open requests, one per item | Must | DB (R1 test); Hurl step 5 |
| SYLREQ-R4 | IF the item already has an open request for the class THEN the system SHALL refuse with 409, also for two requests at once | Should | DB; Hurl step 5 |
| SYLREQ-R5 | IF the caller is not the teacher of the class, or the class is not active, THEN the system SHALL refuse with 403 and record nothing | Must | DB; Hurl step 2 |
| SYLREQ-R6 | WHERE the level has no active item the system SHALL refuse a request, saying there is no material | Must | DB; Flutter |
| SYLREQ-R7 | IF the item is not an active one of the level, or the number or note (over 500 characters) is out of bounds, THEN the system SHALL refuse with 422 | Must | DB, Unit; Hurl step 3 |
| SYLREQ-R8 | The system SHALL tell the app for which classes the member may ask (`syllabus-copies:request:taught` with the `taught` scope of `GET /me/permissions`), and the app SHALL show the tile only there | Must | DB; Flutter `class_dashboard_ui_test.dart` |
| SYLREQ-R9 | The system SHALL show the class's current teacher its requests, newest first, with who closed each, when and the closing note | Must | DB; Hurl step 8; Patrol |
| SYLREQ-R10 | WHILE a request is open the system SHALL let the class's current teacher cancel it | Must | DB; Hurl step 8; Flutter |
| SYLREQ-R11 | The system SHALL show a holder of the handling right the requests of the classes in reach, open first, filterable by status, by class code and never by class name | Must | DB; Hurl step 6; Flutter |
| SYLREQ-R12 | WHEN a holder marks an open request fulfilled or declined, with an optional note, THEN the system SHALL record the status, note, who and when | Must | DB; Hurl step 7; Flutter; Patrol |
| SYLREQ-R13 | IF the request is no longer open THEN the system SHALL refuse with 409 and keep the first outcome, also for two people at once | Must | DB; Hurl steps 7, 8 |
| SYLREQ-R14 | IF a request is outside the caller's reach THEN the system SHALL leave it out of the list and refuse to close it with 403 | Must | DB; Hurl steps 6, 7 |
| SYLREQ-R15 | The rights SHALL be checked through `access` and be grantable; no role holds the handling right | Must | DB |
| SYLREQ-R16 | WHERE a member holds the handling right the Manage tab SHALL show the tool, even with no other admin right | Must | DB; Flutter `admin_screen_test.dart`; Patrol |
| SYLREQ-R17 | WHEN a class is deactivated or its teacher changes THEN the system SHALL keep its requests; a holder for every class can still close the open ones of a deactivated class | Must | DB |
| SYLREQ-R18 | The system SHALL keep the subject name a request was made with, after the item is renamed, hidden or deleted | Should | DB |
| SYLREQ-R19 | The system SHALL record each request raised, cancelled and closed in the class audit trail | Should | DB (R1 and R12 tests) |

## 5. Rules and permissions
- `syllabus-copies:request:taught` is in access's taught set: every teacher holds it on the active classes they teach.
- `syllabus-copies:manage:all` and `:assigned` are given by a named grant only. `assigned` means the member's class access rules, so HR is limited to its assigned classes (SYLREQ-D1): the member needs the grant **and** class access.
- A request changes once, from `open` to `fulfilled`, `declined` or `cancelled`; the update asks for the open row, and the unique index `uq_syllabus_copy_requests_open` keeps one open request per class and item.

## 6. Interfaces
- **API** (`spec/api.yaml`): `GET` and `POST /classes/{class_id}/syllabus-copies`, `POST /classes/{class_id}/syllabus-copies/{request_id}/cancel`, `GET /admin/syllabus-copies?status=` (at most 1000, `complete` false when there are more), `POST /admin/syllabus-copies/{request_id}/close`. Shared code: `api/domain/CopyRequests.cs`, `CopyRequestRules.cs`.
- **Event:** `classes.syllabus_copies_changed`.
- **Screens:** the class page's tile "Syllabus hard copies" (`syllabus_copies_screen.dart`) and the Manage tool of the same name (`syllabus_copies_admin_screen.dart`), also found by search.

## 7. Data
`classes.syllabus_copy_requests`: member numbers only, no names. A person whose account is deleted shows no name.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| SYLREQ-D1 | HR handles the requests of its assigned classes, not of a gender | Owner, 28 Dec 2026: a named grant cannot name a gender; class access already says who sees which classes |
| SYLREQ-D2 | A request names a syllabus item, never free text | HR then knows what to print |
