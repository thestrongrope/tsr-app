# Registrations: placing who is waiting (Manage), and the lists (Reports)

Owner domain: `membership` · Status: live

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
One place for the people who follow up registrations: who is waiting to be placed, who has newly registered and never been in a class, and who was removed from a class and is in none now, with what that class was. The people waiting are placed or rejected in Manage; the report in Reports only lists.

## 2. Actors and scope
- **Actors:** whoever holds `registrations:read` for a gender: super administrator, gents or ladies administrator, a coordinator with a class of that gender.
- **In scope:** where the actions and the lists are; the three categories of the report and their downloads.
- **Out of scope:** the rules of placing and rejecting (`class-request.md` REG-R13), restoring a student, how a removal is recorded.

## 3. Requirements (current behaviour)
`D` = `db/tests/RegistrationCategoriesTests*.cs`; `U` = the domain's unit tests in `api/domain/`; `H` = `spec/tests/report-registrations-{new,removed}{,-download}-new-api.hurl`; `W` = the widget test `hosts/app/test/features/reports/registration_categories_test.dart`.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| REGCAT-R1 | The report SHALL offer the categories waiting list (the default), newly registered and removed from a class | different people follow up each group | Must | Test: W |
| REGCAT-R2 | WHEN the category is removed THEN the system SHALL list each person removed from a class (by hand, by a transfer, by the class being deactivated) who is in no active class, once, latest to leave first | a person in another class has not left | Must | Test: D `...TC_REGCAT_R2_01...`, `R2_02`, `R2_03` |
| REGCAT-R3 | For each removed person the system SHALL show their details, the class left (its code), its teacher, the joined date, the leaving date, the days between and the reason recorded | what the follow-up needs | Must | Test: D `...R3_01...`; H removed; W |
| REGCAT-R4 | IF a person was removed from more than one class THEN the system SHALL show the class left last, and every earlier one on request | one row per person | Should | Test: D `...R4_01`, `R4_02`; W |
| REGCAT-R5 | The system SHALL apply the caller's gender reach to every category and its download | gender segregation | Must | Test: D `...R5_01...`; H |
| REGCAT-R6 | The page's one right SHALL decide every category, decided by the API | a category is a filter | Must | Test: D `...R6_01`; H |
| REGCAT-R7 | The waiting list, its download and the placed download SHALL keep the people, fields and files that store builds read | forward compatibility | Must | Test: D `...R7_01`; `report-registrations*.hurl` |
| REGCAT-R8 | WHEN the category is newly registered THEN the system SHALL list each person on the waiting list who has never had an enrolment, newest registration first | never in a class, no number of days | Must | Test: D `...R8_01...`; H new |
| REGCAT-R9 | IF the joined date is not recorded, or is after the leaving date, THEN the system SHALL show the time between as unknown | never zero or a guess | Must | Test: U `RemovedRegistrations.Tests.cs`; D `...R9_01...`; W |
| REGCAT-R10 | WHILE a person is in an active class the system SHALL NOT list them as newly registered or removed | a placed person needs no follow-up | Must | Test: D `...R10_01...` |
| REGCAT-R11 | Each category SHALL have a download in xlsx and PDF with what the page shows | follow up away from the page | Should | Test: D `...R11_01`, `R11_02`; H download files; W |
| REGCAT-R12 | The app SHALL offer placing, rejecting and creating a class on the Manage page only, which shows the waiting list; the report SHALL offer the lists and their files and no action | acting on people is not a report | Must | Test: `hosts/app/test/features/reports/registrations_screen_test.dart` (TC-REGCAT-R12-01, 02); Patrol `persona_coordinator_registrations_test.dart`, `persona_coordinator_registration_categories_test.dart` |
| REGCAT-R13 | WHEN a member holds `registrations:read` THEN the system SHALL show them the Manage tab and its Registrations card, with or without the right to read reports | the page is a Manage tool | Must | Test: `domains/access/api/domain/PermissionsSnapshot.Tests.cs`; `admin_screen_test.dart`, `app_router_test.dart` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| REGCAT-Q1 | Performance | Each removed-list query SHALL run in under 1 s with 20,000 enrolments | the command timeout is 5 s | Must | Analysis: EXPLAIN ANALYZE, 79 ms and 11 ms when built |
| REGCAT-Q2 | Performance | IF a list has more than 5000 people THEN the system SHALL give the 5000 most recent and say so; IF a PDF would hold more than 1000 THEN 422 "This list is too long for a PDF. Share it as Excel." | bounded work | Must | Test: D `...CAP_01`, `CAP_02` |
| REGCAT-Q3 | Security | Removal reasons and member data SHALL never be logged; only this domain SHALL read the reasons from `classes` | free text about a person | Must | Inspection; Test: `hosts/api/tests/RemovalsViewReaderTests.cs` |

## 5. Rules and permissions
- Gender is the person's own recorded gender ('1' or '2'), not the class's. No row scope beyond the gender: a coordinator sees every person of their gender, removal reasons included.
- Left out of every category: a person with any rejected form, with no account (an erased account has no gender), or on the organisation's own email domain. A person with **no email** is listed under removed only; the waiting list, and so newly registered, leave them out.
- An **active class** is an enrolment not removed in a class that is active. An open enrolment in a deactivated or missing class is not one.
- The class left is the latest removal; a tie goes to the newest enrolment row. One entry per class.
- A removed person's registration details are the waiting list's own (all their forms together), so both categories read the same.

## 6. Interfaces
- **Screens:** Manage, Registrations (`/admin/registrations`, acts) and Manage, Reports, Registrations (`/admin/reports/registrations`, lists), both `hosts/app/lib/features/reports/screens/registrations_screen.dart`.
- **API:** `GET /reports/registrations` and `/download`, `/allocated/download`, `/newly-registered` and `/download`, `/removed` and `/download` (`spec/api.yaml`, `spec/tests/`).
- **Events:** none.

## 7. Data
No tables of its own: reads this domain's profiles and forms, and `classes.v_classes`, `v_enrolments`, `v_removals`. Names, contact details and removal reasons are personal data; erasure removes a person from every category.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| REGCAT-D1 | "Dropped out" and "removed" are one category; newly registered has no time window | owner, 22 Dec 2026 |
| REGCAT-D2 | The categories are routes of their own, not a parameter of the waiting list | an older server would answer a parameter with the waiting list under the wrong name |
| REGCAT-D3 | The teacher shown is the class's current one | the teacher at the time of leaving is not stored |
| REGCAT-D4 | Placing and rejecting are in Manage, the lists stay in Reports | owner, 27 Dec 2026: an actionable page is not a report |

## 9. Known limitations, gaps and open questions
- People on the organisation's own email domain are not listed, which includes students a teacher added in bulk and who never gave an address.
- A person whose only enrolment is still open in a closed class, and who was never removed, is in neither new category.
- One rejected form also hides a removed person.
- The waiting list's download holds fewer columns than its screen (issue 389, waiting on a decision).
