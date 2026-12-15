# Home: My Classes

Owner domain: `classes` (the app, `hosts/app`) · Status: live

## 1. Purpose
A member opens the app and sees their classes on Home, the ones they are responsible for first, each with the level guide one tap away. Presentation only: no rule and no API change; the list comes from `GET /classes`.

## 2. Actors and scope
- **Actors:** any signed-in member with a class (teacher, class admin, manager, student).
- **Out of scope:** the Classes tab and the class's own page; a reminder for pending conduction forms (`missing-conduction-reminder.md`).

Words: *class admin* (a class the member attends and is MCQ admin of); *the limit* (two classes).

## 3. Requirements (current behaviour)
Tests: **Widget** = `hosts/app/test/features/classes/class_dashboard_ui_test.dart` (group "Home class order"), **Home** = `hosts/app/test/features/home/home_screen_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| HOME-R1 | The app SHALL list a member's classes on Home in this order: the classes they teach, the classes they manage, the classes they attend, and among the attended ones a class they are class admin of first; each group keeps the server's order | Must | Test: Widget "HOME-R1" |
| HOME-R2 | The app SHALL show every class the member teaches or is class admin of; the limit of two SHALL apply only to the remaining classes, and "View all" SHALL show while a class is left out | Must | Test: Widget "HOME-R2" (three cases) |
| HOME-R3 | WHEN a member taps "Guide" on a class card THEN the app SHALL open that class's level guide; a tap elsewhere on the card opens the class's page. The button has a tooltip "Read the level guide" and a tap target of at least 48 px | Must | Test: Home "HOME-R3" (three cases) |
| HOME-R4 | IF the member has no class THEN the app SHALL NOT show the "My Classes" section | Must | Test: Home "HOME-R4" |

## 4. Interfaces
- **App:** `hosts/app/lib/features/home/presentation/widgets/my_classes_widget.dart` (`orderForHome`, `classesOnHome`); routes `/classes/{id}/dashboard` and `/classes/{id}/guide`.
- A group label ("Conducting", "Managing", "Attending") opens each group.

## 5. Decisions in force
- HOME-D1: a class the member attends as its class admin is listed under "Attending", as the PHP web app did (owner, 15 Dec 2026); it has no label of its own.
