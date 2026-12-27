# Classes with missing details

Owner domain: `classes` · Status: built (API and app)

## 1. Purpose
An HR coordinator finds the active classes that have no start date, no language or no city, so they can be completed (issue 389, feedback of 16 and 17 Nov 2026). No class list can show them: the filters only match a value that is present.

## 2. Actors and scope
- **Actors:** a member who may update classes: the super admin, a gender admin (their gender), a coordinator (their assigned classes).
- **In scope:** the list route, and the Manage-tab card and list screen that open a class's manage screen.
- **Out of scope:** other details (teacher, schedule); making the three required when a class is created; the registrations download (GAPS-R4, a separate piece).

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/ClassesMissingDetailsTests.cs`; **Hurl** = `domains/classes/spec/tests/classes-missing-details-new-api.hurl` (new API only: PHP has no route); **Flutter** = `hosts/app/test/features/admin/classes_missing_details_screen_test.dart` and `admin_screen_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| GAPS-R1 | WHEN a caller asks for the classes with a missing detail THEN the system SHALL list the active classes in their reach whose start date, language or city is empty; a city of spaces is empty; a closed class is never listed | Must | Test: DB `A_super_admin_lists_each_active_class_with_a_missing_detail_and_what_it_lacks`, `A_class_with_every_detail_and_a_closed_class_are_not_listed`, `When_nothing_is_missing_the_list_is_empty`; Hurl steps 1 to 2; Flutter `a row opens the class's manage screen (GAPS-R1)` |
| GAPS-R2 | The list SHALL show, per class, its class code (never its name) and which details are missing, in the order startDate, language, city | Should | Test: DB (as R1), `A_row_names_the_class_its_level_and_its_teacher`; Flutter `each class shows its code and what it lacks (GAPS-R2)` |
| GAPS-R3 | IF a class is outside the caller's reach THEN the system SHALL NOT list it | Must | Test: DB `A_gender_admin_sees_only_the_classes_of_their_gender`, `A_coordinator_sees_only_the_classes_assigned_to_them`, `A_coordinator_with_no_assigned_class_sees_an_empty_list` |
| GAPS-R5 | IF the caller has no reach on `classes:update` THEN the system SHALL refuse with 403 and `{"detail": ...}` | Must | Test: DB `A_caller_who_cannot_update_classes_is_refused`; Hurl step 3 |
| GAPS-R6 | WHERE the member holds `classes:update` in any scope, the Manage tab SHALL show the card "Classes with missing details" (key `classes-missing-details`); with nothing missing the screen says "Every class has its start date, language and city." | Should | Test: Flutter `only whoever may update classes sees the missing details card`, `with nothing missing it says so` |
| GAPS-R7 | WHEN the member types in the search box THEN the screen SHALL show only the classes whose code or teacher contains the words, count them as "N of M", and say "No class matches your search." when none does | Should | Test: Flutter `search finds a class by code or teacher (GAPS-R7)`, `a search that finds nothing says so (GAPS-R7)`; Patrol |

## 5. Rules and permissions
`classes:update`, read as a reach (`Permissions.ReachAsync`, as the class list reads `classes:read`): all, the caller's gender, or the assigned classes (`c.id = any(ids)`). No reach at all is a 403; a coordinator with no assigned class has the reach and gets an empty list. `Permissions.CanAsync` with no target would count only scope `all` and refuse gender admins and coordinators, so it is not used. Nothing is written; no audit row.

## 6. Interfaces
- **API:** `GET /admin/classes/missing-details` answers `{classes: [{id, code, name, level, teacher, missing}]}` (`spec/api.yaml`), slice `features/admin-classes-missing-details/AdminClassesMissingDetails.cs`; ordered by code, at most 5000. Catalog row in `docs/specs/initial-build/operations.csv`.
- **Screens:** the Manage card (`admin_screen.dart`, shown from `PermissionsPayload.canListClassesMissingDetails`, never from a role name), `classes_missing_details_screen.dart` (row key `missing-details-class-<id>`; a row opens `/classes/<id>/manage`).
- **Patrol:** `integration_test/personas/persona_super_admin_classes_missing_details_test.dart`, fixture `db/synthetic/patrol-missing-details.sql` (class MDC1).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| GAPS-D1 | A detail is missing when the start date or language is null, or the city is null or blank; teacher and schedule do not count | Owner, 21 Dec 2026 |
| GAPS-D2 | The reach is the one a member already has to edit a class | The list must not show a class its reader cannot fix |
