# The standard MCQs and their page

Owner domain: `assessment` · Status: live

## 1. Purpose
The standard MCQs that classes copy are written and kept on TSR's own page, in English, Roman Urdu and Gujarati, so that the
three versions of a lesson stand together and nothing reaches a class before it is put in use.

## 2. Actors and scope
- **Actors:** a member who holds `standard-mcqs:update` (the super admin, and members given the permission).
- **In scope:** writing, changing, pasting many, putting in use, the history.
- **Out of scope:** reviewers, assigning, alerts, terms, AI drafts, comparison checks between languages, archiving the old
  Gujarati MCQs; removing a lesson or taking it out of use; MCQs for Bilal and Salman.

Words: *lesson* (one MCQ set, tied by its code without the language letters: `MK-AQ-AD-01`); *text* (its headings and
questions in one language, code `EN-`, `UR-` or `GU-` plus that); *in use* (copied into the standard MCQs that classes and
reports read); *draft* (saved, not in use since).

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/McqPageTests.cs`; **Unit** = `api/domain/PastedRows.Tests.cs`, `McqContent.Tests.cs`; **Hurl** =
`spec/tests/standard-mcq-sets-new-api.hurl`, `standard-mcq-sheet-gone-new-api.hurl`; **App** =
`hosts/app/test/features/admin/standard_mcqs_screen_test.dart`; **Patrol** =
`hosts/app/integration_test/personas/persona_super_admin_standard_mcqs_test.dart`,
`persona_gents_admin_standard_mcqs_refused_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| MCQT-R9 | The system SHALL let only a holder of `standard-mcqs:update` add and change the standard MCQs, on a page of TSR | Must | Test: DB `TC_MCQT_R9_02`, Hurl; Demonstration: Patrol |
| MCQT-R10 | The page SHALL show the languages of each question with its right answer marked: side by side on a wide window, one at a time under the English on a narrow one | Must | Test: App; Demonstration: Patrol |
| MCQT-R12 | WHEN a text is put in use THEN the system SHALL offer it to classes in that language at every level of the lesson, and not before | Must | Test: DB `TC_MCQT_R12_01` |
| MCQT-R6 | WHEN a text is put in use again THEN the system SHALL leave the copies that classes hold as they are | Must | Test: DB `TC_MCQT_R6_01` |
| MCQT-R14 | The system SHALL keep who saved and who put in use each text, when, and the text before | Must | Test: DB `TC_MCQT_R14_01` |
| MCQT-R28 | IF a save, a put in use or a taking out of use names another version than the stored one THEN the system SHALL refuse it and change nothing | Must | Test: DB `TC_MCQT_R14_01` |
| MCQT-R22 | WHEN a holder takes an MCQ out of use in a language THEN the system SHALL stop offering it to classes in that language, and keep its text as a draft and every class's copy as it is | Must | Test: DB `TC_MCQT_R22_01`, `A_text_edited_after_it_was_put_in_use_can_still_be_taken_out_of_use`, Hurl, App; Demonstration: Patrol |
| MCQT-R23 | IF a text has no question, or one of its questions has no question or no right answer, THEN the system SHALL keep it as a draft and refuse to put it in use | Must | Test: DB `A_half_written_text_is_kept_but_not_put_in_use`, `A_text_without_questions_is_not_put_in_use` |
| MCQT-R24 | WHEN a paste is previewed THEN the system SHALL say which level a lesson would be newly offered to, and the number of questions now and after where they differ | Must | Test: DB `A_preview_names_the_level_a_lesson_would_get_and_the_questions_it_has_and_the_save_records_the_level`, App; Demonstration: Patrol |
| MCQT-R25 | IF someone else saved one of the lessons of a paste since its preview THEN the system SHALL refuse the save and save nothing | Must | Test: DB `A_paste_saved_after_someone_else_saved_one_of_its_lessons_saves_nothing`, App |
| MCQT-R26 | IF an old Gujarati MCQ that is not archived has a text's code THEN the system SHALL keep the text as a draft and refuse to put it in use | Must | Test: DB `A_text_whose_code_an_old_Gujarati_MCQ_still_has_is_saved_but_not_put_in_use` |
| MCQT-R27 | IF a paste has more than 500 lessons THEN the system SHALL refuse it | Should | Test: DB `A_paste_has_at_most_500_lessons` |
| MCQT-R15 | The system SHALL read rows pasted from a spreadsheet, show the lessons that would be new or changed and the rows at fault, and save nothing while a row is at fault or on a preview | Should | Test: DB `TC_MCQT_R15_02`, Unit, App |
| MCQT-R16 | The two routes of the former MCQ sheet SHALL answer that the MCQs are now kept in TSR | Must | Test: DB `TC_MCQT_R16_02`, Hurl |

## 5. Rules and permissions
- `standard-mcqs:update` on every route of the page (`api/domain/McqAccess.cs`).
- The language letters of a code are the server's; nobody types those of a translation.
- Levels are chosen when a lesson is written; a paste into another level adds that level, which the history records. The level reaches the classes
  when the pasted text is put in use.
- A text holds all its questions, and is saved and put in use whole.
- A text is in use while the tables that classes read hold it, also when it was edited since (then the page says that an
  older wording is in use). It can be put in use again after it was taken out.
- Saving and putting in use do not check one language against another.

## 6. Interfaces
- **Screens:** Manage, "Standard MCQs" (`hosts/app/lib/features/admin`: `standard_mcqs_screen.dart`, `mcq_editor_screen.dart`,
  `mcq_paste_screen.dart`, `mcq_history_screen.dart`). The reading direction follows each text.
- **API:** `/standard-mcqs/sets`, `.../{id}`, `.../{id}/texts/{language}`, `.../approve`, `.../withdraw`, `.../history`,
  `/standard-mcqs/paste` (`spec/api.yaml`). `/standard-mcqs/sources` and `/update` answer 410.
- **Events:** `assessment.standard_mcqs_updated`, one per level, when a text is put in use or taken out of use.

## 7. Data
- `assessment.mcq_sets`, `mcq_texts`, `mcq_text_history`: the page. `mcq_archive`: a copy of the old Gujarati MCQs, which stay
  in use. `standard_mcqs`, `standard_mcq_questions`: what is in use, read by classes and reports (`v_standard_mcqs`); only
  putting in use and taking out of use write them.
- Personal data: member tokens in the history and on the texts.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| MCQT-D1 | The page works on tables of its own, and putting in use copies the text across | a draft cannot reach a class by a forgotten filter, and readers do not change |
| MCQT-D2 | Putting in use replaces the rows of that code and language that are not deleted; a row that is there keeps its id | a list an app holds open still finds it |
| MCQT-D3 | The sheet is not read any more | one place |
| MCQT-D4 | A reviewer reaches only the MCQ and language assigned to them, with one deliberate exception to that rule: beside an MCQ assigned to them, their AI app gets up to 2 translations in use (never a draft) of the same subject, whoever they are assigned to | for the wording; a text in use is what every class of that level already reads |

## 9. Known limitations, gaps and open questions
- Nothing removes a lesson or one of its levels.
- A new Gujarati text whose code an old Gujarati MCQ has cannot be put in use until the old ones are archived, which no
  route does yet.
- Where one code stands on two levels with different headings, the first putting in use gives both the headings of the text
  (those of the lowest level), and the other headings are not kept in the history. Production has no such case.
- A level added to a lesson reaches the other languages only when each is saved and put in use again.
- The moved-in lessons have no history until they are changed.
