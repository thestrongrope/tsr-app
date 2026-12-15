# Home: My Classes

Owner domain: `classes` (the app, `hosts/app`) · Status: live

## 1. Purpose
A member opens the app and sees their classes on Home, the ones they are responsible for first, each with the level guide one tap away. The list comes from `GET /classes`; above it, a reminder of the conduction forms pending, from `GET /me/pending-forms` (the rule for what is pending is the coordinators' pending report's).

## 2. Actors and scope
- **Actors:** any signed-in member with a class (teacher, class admin, manager, student).
- **Out of scope:** the Classes tab and the class's own page; the weekly WhatsApp reminder (`missing-conduction-reminder.md`); pending MCQs on Home (HOME-R11).

Words: *class admin* (a class the member attends and is MCQ admin of); *the limit* (two classes).

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/MePendingFormsTests.cs`, **Reminder** = `hosts/app/test/features/home/home_screen_test.dart` (group "Home pending forms reminder"), **Hurl** = `domains/classes/spec/tests/me-pending-forms-new-api.hurl`, **Widget** = `hosts/app/test/features/classes/class_dashboard_ui_test.dart` (group "Home class order"), **Home** = `hosts/app/test/features/home/home_screen_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| HOME-R1 | The app SHALL list a member's classes on Home in this order: the classes they teach, the classes they manage, the classes they attend, and among the attended ones a class they are class admin of first; each group keeps the server's order | Must | Test: Widget "HOME-R1" |
| HOME-R2 | The app SHALL show every class the member teaches or is class admin of; the limit of two SHALL apply only to the remaining classes, and "View all" SHALL show while a class is left out | Must | Test: Widget "HOME-R2" (three cases) |
| HOME-R3 | WHEN a member taps "Guide" on a class card THEN the app SHALL open that class's level guide; a tap elsewhere on the card opens the class's page. The button has a tooltip "Read the level guide" and a tap target of at least 48 px | Must | Test: Home "HOME-R3" (three cases) |
| HOME-R4 | IF the member has no class THEN the app SHALL NOT show the "My Classes" section | Must | Test: Home "HOME-R4" |
| HOME-R5 | WHEN a member opens Home and a class they teach has conduction forms pending THEN the app SHALL show a reminder that names the class and the number of pending forms | Must | Test: Reminder "HOME-R5" (two cases), DB "HOME_R5", Hurl |
| HOME-R6 | WHEN a member opens Home and a class they are class admin of has conduction forms pending THEN the app SHALL show the same reminder | Must | Test: Reminder "HOME-R6", DB "HOME_R6", Hurl |
| HOME-R7 | WHEN the member taps the reminder THEN the app SHALL open that class's conduction forms | Must | Test: Reminder "HOME-R7" |
| HOME-R8 | The system SHALL count as pending a conduction form that was due in the 15 days before today (today not counted) and is not filed, by the rule of the coordinators' pending report | Must | Test: DB "HOME_R8" (day 16, 15, 1 and today) |
| HOME-R9 | IF the member neither teaches the class nor is its class admin THEN the system SHALL NOT tell them its pending forms | Must | Test: DB "HOME_R9" (two cases), Reminder "HOME-R9", Hurl |
| HOME-R10 | IF no class of the member has a pending form THEN the app SHALL show no reminder; a failed call SHALL show nothing and leave Home working | Must | Test: DB "HOME_R10", Reminder "HOME-R10" and "a failed call" |
| HOME-R11 | WHEN a class the member teaches or is class admin of has an MCQ pending from the last 7 days THEN the reminder SHALL also give the number of pending MCQs | Must | Not built yet: the pending-MCQ rule has no date; waits for the owner's decision |

## 4. Interfaces
- **App:** `hosts/app/lib/features/home/presentation/widgets/my_classes_widget.dart` (`orderForHome`, `classesOnHome`); routes `/classes/{id}/dashboard` and `/classes/{id}/guide`.
- **API:** `GET /me/pending-forms` -> `{items: [{classId, code, levelName, formsPending}]}`, only classes with something pending, only the caller's own (access scope `Own`, each allowing `sessions:create`); `domain/PendingForms.cs` with `SummaryRows.ForDaysAsync` (the pending report's own rule, for a range of days). App: `home/providers/pending_forms_provider.dart` (asked only when the member has a class they teach or are class admin of; pull-to-refresh asks again), `widgets/pending_forms_reminder.dart`.
- A group label ("Conducting", "Managing", "Attending") opens each group.

## 5. Decisions in force
- HOME-D1: a class the member attends as its class admin is listed under "Attending", as the PHP web app did (owner, 15 Dec 2026); it has no label of its own.
