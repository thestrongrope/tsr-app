# Session kind: in person or online

Owner domain: `classes` · Status: built (API and app); the report counts (MODE-R3) are deferred

## 1. Purpose
Teachers who travel teach part of their classes online. Today only the class as a whole has a format; this records, session by session, whether a conducted session met in person or online (issue 385, approved by the owner on 20 Dec 2026).

## 2. Actors and scope
- **Actors:** whoever may record or edit a class's conduction (`sessions:create`, `sessions:update`), usually its teacher.
- **In scope:** the kind on the conduction form (new and edit), stored with the session, returned on the session answers, shown where the app lists a class's sessions (the conduction list card and the session detail sheet).
- **Out of scope:** MODE-R3, counts in a report (deferred: no report shows how many sessions were in person or online yet); a third kind; changing a class's own format; a backfill of sessions recorded before this change.

## 3. Requirements (current behaviour)
Tests: **Unit** = `domains/classes/api/domain/ConductionRules.Tests.cs`; **DB** = `db/tests/SessionKindTests.cs`; **Hurl** = `domains/classes/spec/tests/session-kind-new-api.hurl` (new API only: PHP has no such field); **Flutter** = `hosts/app/test/features/classes/conduction_session_kind_test.dart`, `conduction_list_session_kind_test.dart`; **Patrol** = `hosts/app/integration_test/personas/persona_ladies_teacher_session_kind_test.dart` (written, not yet run).

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| MODE-R1 | WHEN a teacher fills the class form for a conducted session THEN the app SHALL ask whether it was in person or online, preset to the class's format | Must | Test: Flutter `a new form is preset to the class format and offers both choices`, `an in-person class presets In person`, `a changed choice is the kind that is saved`; Patrol |
| MODE-R2 | WHEN a teacher edits a recorded session THEN the app SHALL let them change its kind | Must | Test: Flutter `an edit shows the stored kind, not the class format`, `an edit can change the kind`; DB `An_edit_changes_the_kind_...` |
| MODE-R3 | WHERE a report counts conducted sessions, the system SHALL show how many were in person and how many online | Should | Deferred (see section 2). The kind is shown on the session list instead: Flutter `each conducted session shows its kind, ...` |
| MODE-R4 | IF a session is recorded as not conducted THEN the app SHALL NOT ask for its kind, and the system SHALL store none | Must | Test: Flutter `not conducted hides the choice and sends no kind`; Unit `A_class_not_held_stores_no_session_kind_...`; DB `A_session_not_conducted_stores_no_kind_...` |
| MODE-R5 | IF a class form arrives without a kind THEN the system SHALL record the class's format | Must | Test: DB `A_request_without_a_kind_records_the_class_s_format`; Hurl step 2 |
| MODE-R8 | WHEN an edit arrives without a kind THEN the system SHALL keep the stored kind of a session that was conducted and stays conducted (a stored none stays none), and SHALL record the class's format only when the session turns from not conducted to conducted | Must | Test: DB `An_edit_changes_the_kind_keeps_it_when_none_is_sent_...`, `An_edit_without_a_kind_keeps_a_session_recorded_before_the_column_...`, `An_edit_without_a_kind_that_turns_a_missed_session_...`; Hurl |
| MODE-R6 | IF a conducted session arrives with a kind other than "Online" or "Offline" THEN the system SHALL refuse it with 422 and write nothing | Must | Test: Unit `A_held_class_with_another_session_kind_is_refused`; DB `A_wrong_kind_is_refused_...`; Hurl step 5 |
| MODE-R7 | The system SHALL leave sessions recorded before this change without a kind, and the app SHALL show nothing for them | Must | Test: DB `A_session_recorded_before_the_column_stays_null_...`; Flutter list test |

## 5. Rules and permissions
No permission changed: the kind is written by the existing conduction create and update, under the same guards.

## 6. Interfaces
- **API** (`spec/api.yaml`, additive): request field `sessionKind` on `POST /classes/{id}/conduction` and `PUT /classes/{id}/conduction/{session_id}`; answer field `sessionKind` on every session (`null` when none); `class.format` on the conduction header (list, one record, new form). Values: `"Online"`, `"Offline"`, the spelling of a class's format. Store apps 2.0.2 and earlier send none.
- **Data:** `classes.class_sessions.session_kind`, nullable, `citext`, at most 10 characters (migration `SessionKind`, expand only).
- **App:** a two-choice control, key `session-kind`, labels "In person" (`Offline`) and "Online", on the conduction form; the label key `session-kind-label` on the list card.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| MODE-D1 | The values are "Online" and "Offline", as a class's format is spelled; the app says "In person" for "Offline" | one vocabulary for the class and its sessions |
| MODE-D2 | The default for a missing kind on a new record is the class's format at the time of saving (anything but "Online", in any case, counts as "Offline"; the format is free text); an edit keeps what is stored (MODE-R8) | forward compatibility with store apps already in members' hands |
| MODE-D3 | Older sessions are not backfilled | the class's format at the time is not known |
| MODE-D4 | Editing a session recorded before this change starts on the class's format, and saving records it | the control has no empty choice |
