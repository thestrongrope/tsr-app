# The standard MCQs and their page

Owner domain: `assessment` · Status: live

## 1. Purpose
The standard MCQs that classes copy are written and kept on TSR's own page, in English, Roman Urdu and Gujarati, so that the
three versions of a lesson stand together and nothing reaches a class before it is put in use.

## 2. Actors and scope
- **Actors:** an editor (holds `standard-mcqs:update`: the super admin, and members given the permission); a reviewer (holds
  `standard-mcqs:review`, given by name, and the super admin) for the translations assigned to them; a reviewer's or editor's AI app.
- **In scope:** writing, changing, pasting many, putting in use, the history; assigning translations to reviewers with an alert;
  the checks of a translation against its English; the agreed names (terms); marking translations to look at again; drafts
  sent by an AI app ([connector.md](../../reporting/capabilities/connector.md), REP-R204 on).
- **Out of scope:** AI on TSR's server; archiving the old Gujarati MCQs; removing a lesson; MCQs for Bilal and Salman.

Words: *lesson* (one MCQ set, tied by its code without the language letters: `MK-AQ-AD-01`); *text* (its headings and
questions in one language, code `EN-`, `UR-` or `GU-` plus that); *in use* (copied into the standard MCQs that classes and
reports read); *draft* (saved, not in use since); *translation* (the Roman Urdu or Gujarati text); *look again* (a translation
in use whose English has since changed its words).

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/McqPageTests.cs`; **Unit** = `api/domain/PastedRows.Tests.cs`, `McqContent.Tests.cs`; **Hurl** =
`spec/tests/standard-mcq-sets-new-api.hurl`, `standard-mcq-review-new-api.hurl`, `standard-mcq-sheet-gone-new-api.hurl`; **Review** =
`db/tests/McqReviewTests.cs`; **Terms** = `db/tests/McqTermsTests.cs`, `api/domain/McqCheck.Tests.cs`; **App** =
`hosts/app/test/features/admin/standard_mcqs_screen_test.dart`, `mcq_review_test.dart`,
`test/features/home/mcq_review_reminder_test.dart`, `test/core/services/action_link_test.dart`; **Patrol** =
`hosts/app/integration_test/personas/persona_super_admin_standard_mcqs_test.dart`,
`persona_gents_admin_standard_mcqs_refused_test.dart`, `persona_reviewer_mcqs_test.dart`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| MCQT-R9 | The system SHALL let only a holder of `standard-mcqs:update` add standard MCQs, and only an editor, or a reviewer for what is assigned to them, change them, on a page of TSR | Must | Test: DB `TC_MCQT_R9_02`, Hurl; Demonstration: Patrol |
| MCQT-R10 | The page SHALL show the languages of each question with its right answer marked: side by side on a wide window, one at a time under the English on a narrow one | Must | Test: App; Demonstration: Patrol |
| MCQT-R12 | WHEN a text is put in use THEN the system SHALL offer it to classes in that language at every level of the lesson, and not before | Must | Test: DB `TC_MCQT_R12_01` |
| MCQT-R1 | IF a translation has not as many questions as its English, or not the same other answers and reasons in each, THEN the system SHALL refuse to put it in use and name the question; its code is the English one's with the language's letters | Must | Test: Review `TC_MCQT_R1_01`, Unit |
| MCQT-R3 | IF a passage of Arabic of an English field does not stand in the same field of the translation letter for letter and mark for mark (spaces compared as one), or the English text is a draft, THEN the system SHALL refuse to put the translation in use | Must | Test: Review `TC_MCQT_R3_01`, Unit |
| MCQT-R2 | WHEN a translation is saved, pasted or put in use THEN the system SHALL give it the topic and subject of the terms; IF a name is missing THEN it SHALL refuse to put it in use and name it | Must | Test: Terms; Inspection of the first book |
| MCQT-R8 | WHEN a topic or subject name is changed THEN the system SHALL write it to every translation of that language whose English is in use under that name, also where classes read it, and leave the copies classes hold | Must | Test: Terms |
| MCQT-R4 | A draft, by a person or an app, SHALL reach no class, lookup or report | Must | Test: Review `TC_MCQT_R4_01`, DB `ConnectorTests` `TC_REP_R205_01` |
| MCQT-R13 | WHEN an English text is put in use again with other words THEN the system SHALL mark its translations in use "look again" and keep offering them | Must | Test: Review `TC_MCQT_R13_01` |
| MCQT-R17 | The system SHALL list who has each translation and narrow the list by translation, state and reviewer, and let an editor assign up to 500 at once or take the assignment away | Must | Test: Review, App; Demonstration: Patrol |
| MCQT-R18 | WHOEVER may give permissions SHALL be able to give and take away the review permission, effective at the next request | Must | Test: Review `TC_MCQT_R18_01` |
| MCQT-R19 | A reviewer SHALL see and change only the translation assigned to them, with its English (read only): read, save, put in use, history; anything else SHALL answer as not found | Must | Test: Review `TC_MCQT_R19_01`, App, Hurl; Demonstration: Patrol |
| MCQT-R20 | WHILE a reviewer has translations to check, Home SHALL say how many and open them; at none, or if the question fails, it SHALL say nothing | Must | Test: Review, App `TC-MCQT-R20-01` |
| MCQT-R21 | WHEN translations are assigned THEN the system SHALL send one alert for the call, none where nothing changed; app 2.1.0 shows its list of alerts when it is opened | Must | Test: Review `TC_MCQT_R21_01`, App `TC-MCQT-R21-02` |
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
- **Who** (`api/domain/McqAccess.cs`, asked at each request). An editor holds `standard-mcqs:update` and may do everything. A
  reviewer holds `standard-mcqs:review` and may, for the MCQ and language assigned to them: read it with its English, save it,
  put it in use, see its history. Anything else is 404 for a reviewer. Without either permission: 403. An assignment whose
  holder lost the permission stays without effect and the list still shows the name. English cannot be assigned.
- **Assigning:** only a holder of the review permission can be named. Assigning again to the same person changes nothing and
  alerts nobody (assigning takes the lock of putting in use and is refused while that runs); assigning to somebody else takes it from the one before, who is not alerted. The alert "Standard MCQs" is in the
  same transaction and links to `/standard-mcqs/reviews`.
- **Checks before a translation is put in use** (`api/domain/McqCheck.cs`): MCQT-R1 and R3, and the terms. A set without an
  English text keeps only the checks of any text. If the English is taken out of use, its translations stay in use and one can
  be put in use again only when the English is back. A draft may fail the checks when a person saves it; the page lists the faults.
- **Terms:** an editor keeps topic, subject and word names for Roman Urdu and Gujarati; reviewers read them. A topic or subject has no space around it. A word is a hint
  for whoever translates and no rule enforces it. Renaming does not raise a text's version and is in the history (`renamed`).
- The language letters of a code are the server's; nobody types those of a translation.
- Levels are chosen when a lesson is written; a paste into another level adds that level, which the history records. The level
  reaches the classes when the pasted text is put in use.
- A text holds all its questions, and is saved and put in use whole.
- A text is in use while the tables that classes read hold it, also when it was edited since (then the page says that an
  older wording is in use). It can be put in use again after it was taken out.
- A draft made by an AI app says "Drafted by AI" until a person saves it or puts it in use.

## 6. Interfaces
- **Screens** (`hosts/app/lib/features/admin`): Manage, "Standard MCQs" (`standard_mcqs_screen.dart`, with "Review filters",
  assigning and `mcq_terms_screen.dart`, "Terms"), `mcq_editor_screen.dart`, `mcq_paste_screen.dart`,
  `mcq_history_screen.dart`; "MCQs to check" (`mcq_reviews_screen.dart`, route `/standard-mcqs/reviews`, from Home, the alert,
  Manage and search). The reading direction follows each text.
- **API:** `/standard-mcqs/sets`, `.../{id}`, `.../{id}/texts/{language}`, `.../approve`, `.../withdraw`, `.../history`,
  `/standard-mcqs/paste`, `/standard-mcqs/assign`, `/standard-mcqs/reviewers`, `/standard-mcqs/terms`, `/me/mcq-reviews`
  (`spec/api.yaml`). `/standard-mcqs/sources` and `/update` answer 410. `AssessmentCommands` publishes what the connector
  uses: may translate, find MCQs to translate, save drafts.
- **Events:** `assessment.standard_mcqs_updated`, one per level, when a text is put in use, taken out of use or renamed.

## 7. Data
- `assessment.mcq_sets`, `mcq_texts` (`state` draft, in_use or look_again; `by_ai`), `mcq_text_history`, `mcq_assignments`,
  `mcq_terms`: the page. `mcq_archive`: a copy of the old Gujarati MCQs, which stay
  in use. `standard_mcqs`, `standard_mcq_questions`: what is in use, read by classes and reports (`v_standard_mcqs`); only
  putting in use and taking out of use write them.
- Personal data: member tokens in the history, on the texts, assignments and terms.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| MCQT-D1 | The page works on tables of its own, and putting in use copies the text across | a draft cannot reach a class by a forgotten filter, and readers do not change |
| MCQT-D2 | Putting in use replaces the rows of that code and language that are not deleted; a row that is there keeps its id | a list an app holds open still finds it |
| MCQT-D3 | The sheet is not read any more | one place |
| MCQT-D5 | No AI on TSR's server: a person's own app reads the English through the connector and sends drafts back | no key, setting or cost |
| MCQT-D6 | A translation reaches a class only when a person puts it in use | a draft made by AI is checked by a person first |
| MCQT-D4 | A reviewer reaches only the MCQ and language assigned to them, with one deliberate exception to that rule: beside an MCQ assigned to them, their AI app gets up to 2 translations in use (never a draft) of the same subject, whoever they are assigned to | for the wording; a text in use is what every class of that level already reads |

## 9. Known limitations, gaps and open questions
- Nothing removes a lesson or one of its levels.
- While somebody is correcting an untouched AI draft, their AI app may save a new version of it; their save is then refused
  and they open it again. Nothing stored is lost.
- The checks cover the question fields; that the order and the right answers are the same is for the proofreader.
- A new Gujarati text whose code an old Gujarati MCQ has cannot be put in use until the old ones are archived, which no
  route does yet.
- Where one code stands on two levels with different headings, the first putting in use gives both the headings of the text
  (those of the lowest level), and the other headings are not kept in the history. Production has no such case.
- A level added to a lesson reaches the other languages only when each is saved and put in use again.
- The moved-in lessons have no history until they are changed.
