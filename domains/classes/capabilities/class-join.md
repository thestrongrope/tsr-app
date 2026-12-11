# Class join link

Owner domain: `classes` · Status: live

## 1. Purpose
A teacher or class admin shares a join link. Anyone who opens it sees the class it names; a signed-in member joins it, or rejoins it, inside the app. No page outside the app finishes the join.

## 2. Actors and scope
- **Actors:** a guest (opens the link, signs in), a signed-in member (joins).
- **In scope:** the preview of the class a link names, the join action, the join screen in the app.
- **Out of scope:** how the link is made and shared (the class's join-link share); the rules of enrolment itself (`classes` domain, `domain/Enrolment.cs`); the web page on the account host, which the cut-over points at the web build of this app (`docs/specs/cutover/plan.md`, decision 7).

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| JOIN-R1 | WHEN anyone opens a join link THEN the app SHALL show the class's name, level, language and gender, and say so when the class is not taking members | the person checks it is the right class | Must | Test: `hosts/app/test/features/classes/join_link_screen_test.dart` |
| JOIN-R2 | IF the code names no class THEN the app SHALL say "We could not find this class. The link may be wrong." | a wrong link must not look like a crash | Must | Test: `join_link_screen_test.dart` |
| JOIN-R3 | WHILE the member is signed out and the class is open the app SHALL offer "Sign in to join", keep the link, and return to this screen after sign-in | the link survives sign-in | Must | Test: `join_link_screen_test.dart`; `hosts/app/integration_test/journeys/guest_join_link_test.dart` |
| JOIN-R4 | WHEN a signed-in member taps "Join this class" THEN the app SHALL ask the API to join with the link's code (`POST /classes/join`), show a progress state, and accept no second tap meanwhile | no double submit | Must | Test: `join_link_screen_test.dart`; `hosts/app/test/features/classes/class_join_repository_test.dart` |
| JOIN-R5 | WHEN the API answers 200 THEN the app SHALL show the server's message ("Successfully joined the class!", "Welcome back! You have re-joined the class", or "You are already enrolled in this class"), reload the member's class list, and offer "Go to Classes" | the member sees the result and the new class | Must | Test: `join_link_screen_test.dart`; Patrol `hosts/app/integration_test/personas/persona_member_join_class_test.dart` |
| JOIN-R6 | IF the API refuses (gender not set, wrong gender, removed by someone else, no permission, invalid link) THEN the app SHALL show the server's own sentence on the screen, keep the button, and not reload the list | the member knows why and may retry | Must | Test: `join_link_screen_test.dart` |

## 5. Rules and permissions
The API decides everything: permission `classes:join`, the caller's gender against the class's, removal by someone else, rejoin or new enrolment. The refusals and their order are in the header of `domains/classes/api/features/class-join/ClassJoin.cs`; the app only shows them (repo rule 1).

## 6. Interfaces
- **Screen:** `hosts/app/lib/features/classes/screens/join_link_screen.dart`, route `/join/:code`. The link a teacher copies is `joinUrl` from the API: the web app's address plus `/join/<code>` (`https://app.thestrongrope.com/join/<code>` in production; setting `TSR_APP_WEB_BASE`, else `TSR_PUBLIC_WEB_BASE`; `domains/classes/api/domain/ClassCards.Tests.cs`). In a browser the web app's server sends it on to `/#/join/<code>`; the phone apps open it themselves, as they do the older links on the account and website hosts (`hosts/app/test/core/router/app_links_config_test.dart`).
- **API:** `GET /join/{code}` (public preview), `POST /classes/join` `{"link": "<code>"}`; contract tests in `domains/classes/spec/tests/`.

## 7. Data
The app keeps nothing: the class list is reloaded from the API after a join.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| JOIN-D2 | The copied link is on the web app's host, not the account host (11 Dec 2026) | The web app is where a browser finishes the join, and with no public base set the API gave no link, so the app showed no Copy Link |
| JOIN-D1 | Joining is finished in the app, never in a browser (8 Dec 2026) | At the cut-over the account host serves this same app, so a hand-over to it would show the same screen again |

## 9. Known limitations, gaps and open questions
- **Test gaps:** the Patrol journey has not been run by its author; it needs the seed `db/synthetic/patrol-join-class.sql` (loaded by `tools/patrol-lane.sh reset-personas`).
