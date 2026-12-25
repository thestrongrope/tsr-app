# Home: My Classes

Owner domain: `classes` (the app, `hosts/app`) · Status: live

## 1. Purpose
A member opens the app and sees their classes on Home, the ones they are responsible for first, each with the level guide one tap away. The list comes from `GET /classes`; above it, a reminder of the conduction forms pending and of the recent MCQs not every student has attempted, from `GET /me/pending-forms` (the dates for forms are the coordinators' pending report's, `pending-form-reminders.md`).

## 2. Actors and scope
- **Actors:** any signed-in member with a class (teacher, class admin, manager, student).
- **Out of scope:** the Classes tab and the class's own page; the weekly WhatsApp reminder (`missing-conduction-reminder.md`); the MCQ scores screen itself.

Words: *attempted* (the student has a submission or a response for the MCQ); *current students* (the class roster's: enrolment not removed, status A, a member with a profile); *class admin* (a class the member attends and is MCQ admin of); *the limit* (two classes).

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/MePendingFormsTests.cs`, **Reminder** = `hosts/app/test/features/home/home_screen_test.dart` (group "Home pending forms reminder"), **Hurl** = `domains/classes/spec/tests/me-pending-forms-new-api.hurl`, **Widget** = `hosts/app/test/features/classes/class_dashboard_ui_test.dart` (group "Home class order"), **Home** = `hosts/app/test/features/home/home_screen_test.dart`, **McqReminder** = the same file, group "Home pending MCQs reminder".

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| HOME-R1 | The app SHALL list a member's classes on Home in this order: the classes they teach, the classes they manage, the classes they attend, and among the attended ones a class they are class admin of first; each group is in the order of `GET /classes`: by level, then the number at the end of the class code (SM2 before SM15), then the code | Must | Test: Widget "HOME-R1"; DB `ClassOrderTests.cs` |
| HOME-R2 | The app SHALL show every class the member teaches or is class admin of; the limit of two SHALL apply only to the remaining classes, and "View all" SHALL show while a class is left out | Must | Test: Widget "HOME-R2" (three cases) |
| HOME-R3 | WHEN a member taps "Guide" on a class card THEN the app SHALL open that class's level guide; a tap elsewhere on the card opens the class's page. The button has a tooltip "Read the level guide" and a tap target of at least 48 px | Must | Test: Home "HOME-R3" (three cases) |
| HOME-R4 | IF the member has no class THEN the app SHALL NOT show the "My Classes" section | Must | Test: Home "HOME-R4" |
| HOME-R5 | WHEN a member opens Home and a class they teach has conduction forms pending THEN the app SHALL show a reminder that names the class, the number of pending forms and their dates, oldest first (the dates on screen: app half of issue 381) | Must | Test: Reminder "HOME-R5" (two cases), Patrol `persona_gents_admin_home_reminders_test.dart`, DB "HOME_R5", Hurl |
| HOME-R6 | WHEN a member opens Home and a class they are class admin of has conduction forms pending THEN the app SHALL show the same reminder | Must | Test: Reminder "HOME-R6", DB "HOME_R6", Hurl |
| HOME-R7 | WHEN the member taps the reminder THEN the app SHALL open that class's conduction forms | Must | Test: Reminder "HOME-R7", Patrol `persona_gents_admin_home_reminders_test.dart` |
| HOME-R8 | The system SHALL count as pending the class dates of the 28 days before today (today not counted) that have no form, by the rule of `pending-form-reminders.md` (PCF-R3, PCF-R6) | Must | Test: DB "HOME_R8" (day 29, 28, 1 and today), `PendingDatesTests.cs` |
| HOME-R9 | IF the member neither teaches the class nor is its class admin THEN the system SHALL NOT tell them its pending forms | Must | Test: DB "HOME_R9" (two cases), Reminder "HOME-R9", Hurl |
| HOME-R10 | IF no class of the member has a pending form THEN the app SHALL show no reminder; a failed call SHALL show nothing and leave Home working | Must | Test: DB "HOME_R10", Reminder "HOME-R10" and "a failed call" |
| HOME-R11 | WHEN a class the member teaches or is class admin of has an MCQ published in the window that some of its current students have not attempted THEN the reminder SHALL name the class and the MCQ and give the number of students who have not attempted it ("1 student has not attempted" for one); the rows sit under the form rows, newest published first, at most 50 | Must | Test: McqReminder "HOME-R11" (three cases), Patrol `persona_gents_admin_home_reminders_test.dart`, DB "HOME_R11" (count, order, class admin, plain student, a class not taught, a coordinator, the forms list unchanged), Hurl |
| HOME-R12 | WHEN the member taps an MCQ reminder THEN the app SHALL open that MCQ's scores | Must | Test: McqReminder "HOME-R12", Patrol `persona_gents_admin_home_reminders_test.dart` |
| HOME-R13 | IF every current student has attempted the MCQ, or it was not published in the window, or it is deactivated, THEN the system SHALL NOT remind about it | Must | Test: DB "HOME_R13" (everyone attempted, a removed student, another class's attempt, the window, draft and future, deactivated), Hurl |

## 4. Interfaces
- **App:** `hosts/app/lib/features/home/presentation/widgets/my_classes_widget.dart` (`orderForHome`, `classesOnHome`); routes `/classes/{id}/dashboard` and `/classes/{id}/guide`.
- **API:** `GET /me/pending-forms` -> `{items: [{classId, code, levelName, formsPending, dates}], mcqs: [{classId, code, quizId, name, notAttempted}]}`, only classes with something pending, only the caller's own (access scope `Own`, each allowing `sessions:create`); `domain/PendingForms.cs` (the dates the pending report lists, over `PendingForms.Recent`); `domain/PendingMcqs.cs` reads `assessment.v_quizzes` (class, published_at, deactivated_at, name) and `v_quiz_takings` against the roster. App: `home/providers/pending_forms_provider.dart` (asked only when the member has a class they teach or are class admin of; pull-to-refresh asks again), `widgets/pending_forms_reminder.dart` (the MCQ rows open `/classes/{id}/mcq/manage/{quizId}/scores`); an older API without `mcqs` reads as none.
- A group label ("Conducting", "Managing", "Attending") opens each group.

## Rules
- The window: an MCQ published on one of the 7 UTC calendar days before today, or today (so up to about 8 days back by the clock); a future or unpublished MCQ is never in it.
- A student who joined after the MCQ was published is counted as not attempted.
- Extra students are counted, as on the roster.
- Attempted is any answer or submission.

## 5. Decisions in force
- HOME-D1: a class the member attends as its class admin is listed under "Attending", as the PHP web app did (owner, 15 Dec 2026); it has no label of its own.
