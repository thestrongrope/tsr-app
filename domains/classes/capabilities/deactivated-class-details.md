# Details of a deactivated class

Owner domain: `classes` · Status: built (API and app)

## 1. Purpose
A coordinator who finds a class in the Deactivated classes list needs to open it and read its details (issue 382, feedback of 17 Dec 2026).

## 2. Actors and scope
- **Actors:** a member holding `deactivated-classes:manage` (the permission that shows the list).
- **In scope:** `GET /classes/{class_id}` for a deactivated class; the row tap on the Deactivated classes screen and its read-only details view.
- **Out of scope:** every other route of a deactivated class (students, sessions, manage, class form, writes) stays closed; reactivating a class.

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/ClassDetailDeactivatedTests.cs`; **Hurl** = `domains/classes/spec/tests/class-detail-deactivated-new-api.hurl` (new API only: PHP answers 404 to everyone); **Flutter** = `hosts/app/test/features/admin/deactivated_classes_screen_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| DEACT-R1 | WHEN a member selects a class in the Deactivated classes list THEN the app SHALL open that class's details | Must | Test: Flutter `a row opens the class's details, read only (DEACT-R1, R2)` |
| DEACT-R2 | The details of a deactivated class SHALL be read only: no action is offered, and every write on the class is still refused | Must | Test: Flutter (as R1); DB `A_holder_still_cannot_write_to_a_deactivated_class`; Hurl step 4 |
| DEACT-R3 | IF the server refuses the details THEN the app SHALL say so and SHALL NOT open them | Must | Test: Flutter `a refused class does not open and says why (DEACT-R3)` |
| DEACT-R4 | The system SHALL answer a deactivated class to a holder of `deactivated-classes:manage` and, for every other caller, with the 404 of a class that does not exist (same body) | Must | Test: DB `A_holder_reads_a_deactivated_class_read_only_whatever_its_gender`, `Everyone_else_gets_the_404_of_a_class_that_does_not_exist`; Hurl steps 1 to 2 |
| DEACT-R5 | The system SHALL answer an active class exactly as before | Must | Test: DB `An_active_class_answers_a_non_holder_as_before`; Hurl step 3 |

## 5. Rules and permissions
`deactivated-classes:manage` with no target, checked in the handler (`Permissions.CanAsync`). `classes:read` is not asked for a deactivated class. The answer has the class card's shape with `status` `I`, `role` `managing`, no join code, `teacherMobile` null (the list shows no phone) and `lastRecitation` null; only status `I` is answered, as the list. No permission changed.

## 6. Interfaces
- **API:** `GET /classes/{class_id}` (`spec/api.yaml`), slice `features/class-detail/ClassDetail.cs`; no new route.
- **Screens:** `deactivated_classes_screen.dart` (row key `deactivated-class-<id>`; the server is asked first, a refusal is shown as a message), `deactivated_class_details_screen.dart` (name, code, level, gender, teacher name, format, location, start, schedule).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| DEACT-D1 | Whoever may see the Deactivated classes list may open a deactivated class's details, read only; nobody else gains anything | Owner, 21 Dec 2026 |
| DEACT-D2 | No gender scope is applied, because the list applies none (it shows every closed class to a holder; owner's decision, 14 Nov 2026) | The details must not be narrower or wider than the list |
| DEACT-D3 | A simple read-only view, not the class dashboard | The dashboard calls routes that stay closed for a deactivated class |
