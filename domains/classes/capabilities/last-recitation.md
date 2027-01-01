# Last recitation shown to the teacher

Owner domain: `classes` · Status: built (API and app)

## 1. Purpose
A teacher starting a class needs to know where the Quran recitation stopped last time without opening the previous session (issue 387, feedback of 22 Nov 2026). The surah and verse are recorded with each session; this shows the latest of them on the class's page and on a new conduction form.

## 2. Actors and scope
- **Actors:** the teacher of the class, and whoever else holds `sessions:create` on it (those who may already open its conduction form).
- **In scope:** `lastRecitation` on `GET /classes/{class_id}` and on `GET /classes/{class_id}/conduction/new`; the line on the teacher's class dashboard and on the new conduction form.
- **Out of scope:** what a session records about the recitation; any student-facing screen; the edit form of a past session; the class list.

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/LastRecitationTests.cs`; **Hurl** = `domains/classes/spec/tests/last-recitation-new-api.hurl` (new API only: PHP sends no such field); **Flutter** = `hosts/app/test/features/classes/class_last_recitation_test.dart`, `conduction_surah_prefill_test.dart` (group `the verse field`), `conduction_edit_quran_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| VERSE-R1 | WHEN a teacher opens a class they teach THEN the app SHALL show the surah and verse recorded in its latest conducted session that records a surah (latest by day, then by id) | Must | Test: DB `The_class_and_the_new_form_carry_the_latest_conducted_session_that_records_a_surah`; Flutter `a teacher sees the surah by name and the verse` |
| VERSE-R2 | WHEN a teacher opens a new class form THEN the app SHALL show the last recorded surah and verse | Must | Test: DB (as R1); Flutter `a new form shows the last recited surah by name, with its verse, and preselects that verse` |
| VERSE-R3 | The app SHALL name the surah, not only give its number (the name comes from `content.v_quran`; the number stands in only when the name is missing) | Should | Test: DB (as R1); Flutter `the surah number stands in for a missing name, and no verse is left out` |
| VERSE-R4 | IF no conducted session of the class records a surah THEN the app SHALL show nothing in its place | Must | Test: DB `A_class_with_no_session_or_no_recorded_surah_has_none`; Flutter `a teacher of a class with no recorded surah sees nothing`, `a new form with no recorded surah shows no last-recited line` |
| VERSE-R5 | The system SHALL NOT send `lastRecitation` to a caller who may not open the class's conduction form, nor show it on a student-facing screen | Must | Test: DB `A_student_of_the_class_is_not_shown_it`; Flutter `a student of the class sees nothing` |
| VERSE-R6 | The verse field of the class form SHALL be a number that is typed, with the chosen surah's range (1 to its verse count) below it. IF the typed verse is outside that range THEN the app SHALL say so and not save. WHEN a new form opens on the surah of the last recitation and its verse is within that surah's count THEN the app SHALL fill in that verse; otherwise it SHALL leave the verse empty. WHEN the surah changes or is cleared THEN the app SHALL clear the verse. WHEN an edited record's verse is outside the surah's count THEN the app SHALL show the field empty. WHERE the server sends no verse count THEN the app SHALL take any verse from 1. A stored verse outside the surah's count SHALL be kept and sent unchanged on save unless the teacher changes the surah or verse | Must | Test: Flutter group `the verse field`; Patrol `persona_ladies_teacher_last_recitation_test.dart` |
| VERSE-R7 | WHEN a class form is saved, or a form kept on the device is sent, or the page of a teacher's only class is pulled down THEN the app SHALL ask the server for the last recitation again, so the class page does not keep the old verse | Must | Test: Flutter `after a save the class detail is fetched again, so the class page behind the form shows the verse just recorded` (`conduction_offline_save_test.dart`), `a waiting record that is sent has the class detail fetched again` (`conduction_queue_retry_test.dart`), `pulling down the page of an only class asks for the verse again` |

## 5. Rules and permissions
`lastRecitation` on the class answer is filled only for a caller holding `sessions:create` on the class (the permission of the conduction form); everyone else gets null. On the form's answer the existing `sessions:create` guard applies. No permission changed.

## 6. Interfaces
- **Screens:** the teacher's class dashboard (`class_dashboard_screen.dart`, reads the class detail) and the new conduction form (`conduction_form_screen.dart`), both with the line `Last recited: <surah name>, verse <n>`, key `last-recitation`.
- **API:** `lastRecitation: {surah, surahName, verse} | null` on `GET /classes/{class_id}` and `GET /classes/{class_id}/conduction/new` (`spec/api.yaml`); additive, `latestSurah` stays. `verse` is null when none was recorded.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| VERSE-D1 | The last verse on a new class form is preselected in the verse dropdown (VERSE-R6), replacing the earlier rule that it was only shown for reference | The old website form did this and members asked for it back; the teacher can change it before saving |
| VERSE-D2 | It is shown to the class's teachers and to whoever may already open the class form, and on no student-facing screen | Owner's decision, 21 Dec 2026 |
