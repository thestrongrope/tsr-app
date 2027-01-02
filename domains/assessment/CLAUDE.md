# domains/assessment/

Spot quizzes, standard MCQs, quiz competitions. Owns schema `assessment`. Every route is built (no `api/Planned.cs`).

## Status

One folder per route under `api/features/`; each slice's header comment names its route, its order of checks, its PHP source and its deviations. Shapes: `spec/api.yaml`.

| Group | Slices |
|---|---|
| A member takes a quiz and reads scores | 9: `class-quizzes`, `open-quizzes`, `quiz-by-code`, `quiz-detail`, `quiz-questions`, `quiz-submit` (the one write), `quiz-my-score`, `class-my-scores`, `child-scores` |
| A teacher or class admin manages a class's quizzes | 15: `manage-*` (the scores list and one student's answers are `manage-scores` and `manage-score-answers`; `capabilities/mcq-scores.md`; the standard list also serves the offer after the class form, `capabilities/mcq-after-form.md`; the sheet is a PDF through platform's `ReportExport.DownloadPageAsync`; publish calls notifications' `AnnounceCountedAsync`) |
| Copy picker | 3: `copy-classes`, `copy-topics`, `copy-quizzes` |
| The standard MCQ page (`capabilities/standard-mcqs.md`) | 13: `standard-mcq-assign`, `standard-mcq-reviewers`, `standard-mcq-terms`, `my-mcq-reviews`, `standard-mcq-sets`, `standard-mcq-set`, `standard-mcq-set-create`, `standard-mcq-text-save`, `standard-mcq-text-approve`, `standard-mcq-text-withdraw` (these two alone write the standard MCQ tables), `standard-mcq-text-history`, `standard-mcq-paste`, `standard-mcq-sheet-gone` (the two old sheet routes, 410) |
| Quiz competition admin | 9: `admin-quiz*` (the last two, `admin-quiz-stats` and `admin-quiz-stats-members`, are the participation statistics by city; `capabilities/quiz-city-stats.md`) |
| Quiz competition status for the app's home banner | 1: `quiz-info` (public, optional bearer) |
| A quiz of our own, not on Google (`capabilities/quiz-competition.md`) | admin (`quiz:admin`): `admin-competitions`, `admin-competition`, `admin-competition-copy`, `admin-competition-pictures`, `admin-competition-themes`, `admin-competition-theme-pictures`, `admin-competition-theme-pick`, `admin-competition-questions`, `admin-competition-state`, `admin-competition-run` (also closes and opens all entries, and publishes winners), `admin-competition-invited` (who may try a quiz in testing, and the search for them), `admin-competition-draw`; worker `quiz-reminders` (`api/workers/`); members: `competition-episode` (also a quiz's list of episodes), `competition-rules`, `competition-winners` (public); public, no sign-in: `competition-pictures`. Correct options leave only `admin-competition-questions` and, to who has entered, `competition-episode` |

Not verified against a real service: the Google client (the Google quizzes use it).

Tables (26): `competitions`, `competition_episodes`, `competition_questions` (quizzes of our own; migration `QuizCompetitions`), `competition_entries`, `competition_winners`, `competition_left_out` (migration `QuizCompetitionEntries`), `competition_invited` (migration `CompetitionInvited`); the migration `QuizPicturesAndThemes` added two columns, `competition_pictures`, `competition_themes` and `competition_theme_pictures`), `spot_quizzes`, `spot_quiz_questions`, `spot_quiz_submissions`, `spot_quiz_responses`, `standard_mcqs`, `standard_mcq_questions`, `mcq_sets`, `mcq_texts`, `mcq_text_history`, `mcq_archive` (the MCQ page; migration `McqPage`, which also moved the standard MCQs in), `mcq_assignments`, `mcq_terms` (reviewing; migrations `McqAssignments`, `McqTerms`), `quiz_campaigns` (migration `Initial`), `quiz_state` (migration `QuizState`), `quiz_registrations` and `quiz_responses` (migration `QuizCompetitionHistory`: PHP's old quiz competition, not `spot_quiz_responses`). Nothing here writes the last two: the extra-student link reads them as blockers (by identity user id, `userid`), and the data move copies them. Names, keys and indexes follow PHP's. A class, level, language, topic or member is a plain integer (another domain's row); PHP declared no foreign key between these tables. `spot_quiz_questions.is_arabic` (a `bit(1)`) is `boolean`; the tinyint flags are `smallint`.

## Dependencies

`access` (`Permissions`), `notifications` (`NotificationsCommands.AnnounceAsync`, written by the settings refresh when a quiz goes live, and `AnnounceCountedAsync` by a quiz publish), `platform` (`ReportExport`) (`AssessmentModule.Dependencies`). No public interface.

Published for the connector (`reporting`): `AssessmentCommands.MayTranslateAsync`, `FindMcqsToTranslateAsync` and `SaveMcqDraftsAsync`; the drafts commit one by one on their own.

Published command: `AssessmentCommands.MoveQuizRecordsAsync(tx, fromToken, toToken, dropFromQuizIds, dropToQuizIds, ct)` (`api/AssessmentCommands.cs`): the losing side's submissions and responses are deleted, the rest move to the other token, no quiz lock (as PHP). Its only caller is `classes` (the extra-student link); proved by `db/tests/LinkCommandsTests.cs`. `AssessmentCommands.EraseWinnerDetailsAsync(tx, token, ct)` empties name and city of a member's winner rows; its only caller is `identity` (account deletion), proved by `db/tests/TestDeletionTests.cs`. The quiz sheet import reads an old number as the member's (`domain/LinkedTokens.cs`; the downloaded participants and `excluded_tokens` through `identity.v_token_aliases`; the quiz-info check stays unmapped, as PHP); proved by `db/tests/LinkImportTests.cs`.

Read in SQL through published views: `identity.v_token_aliases`, `classes.v_enrolments` (enrolment, enrolled students), `classes.v_classes` (class code, status, level name and order, city, gender, language), `identity.v_users` (a student's email), `platform.v_genders` and `platform.v_languages` (the statistics' labels), `membership.v_members` (who changed a standard MCQ; the member's gender, name, city, country, and age range and language for the statistics), `membership.v_guardian_links` (a parent's link).

## Rules for this domain

- **Who may manage.** The manage routes are for the class teacher, a current class admin student and a super admin; the copy routes are NOT for teachers or class admins (a super admin, a gender admin, a coordinator). The checks are `mcqs:manage` and `mcqs:copy` on a class (`domain/ManageAccess.cs`).
- **The answer key.** `GET /mcq/manage/{quiz_id}` carries the answer key: it is refused before any read to everyone else (db tests pin it). Scores, the offline screen and the sheet show the answer key or students' scores: reachable only after `mcqs:manage`. The answers are never in the key-less routes: the questions route never selects the answer column; only the caller's own answered quizzes show the correct text.
- **An answered quiz is not edited** (owner's decision; PHP edits it and orphans the answers): `PUT /mcq/manage/{quiz_id}` answers 409. An edit locks the quiz row `for update`; every answer writer (`quiz-submit`, `manage-offline-save`) takes it `for share` first and refuses with 409 when the quiz's questions changed since it read them (`domain/QuizLock.cs`; details in the header of `manage-update`). Contract: `manage-update-new-api.hurl`, and PHP's old behaviour in `manage-update-php-only.hurl`.
- **The quiz code** is unique, stricter than PHP (owner's decision): index `spot_quizzes_code`, migration `QuizCodeUnique`. A new quiz is inserted only through `domain/NewQuiz.cs` (it replaces PHP's insert trigger: an 8 character base 36 `code`, any supplied value ignored; it draws again on a taken code). Production had no duplicate and no empty code.
- **Google Sheets** are reached only through `domain/ISheets.cs`; `GoogleSheets.cs` calls the REST API over HTTP with a service-account JWT (no SDK).
- **Standard MCQs:** `standard_mcqs` and `standard_mcq_questions` hold only what is in use; drafts stay in the page's tables and only `standard-mcq-text-approve` copies them across (and `-withdraw` takes them out, and a changed name in `standard-mcq-terms` rewrites it). A reviewer's reach is `domain/McqAccess.cs`. Level ids: Abuzar 2, Miqdad 3, Ammar 4.
- **Quiz state.** Table `quiz_state(name pk, document jsonb, updated_at)` replaces PHP's JSON files (the documents and what a reset clears: `domain/QuizStateStore.cs`). Member data (names, tokens, cities) lives only in these documents and the responses; never in logs or events.
- **A Grand download reads one tab,** `Form Responses 1`, whatever `total_quizzes` says (a value left by a Mega cycle made Google refuse the second tab; PHP since 5 Dec 2026, tsr-account PR 1252). A Mega download reads `total_quizzes` tabs.
- **A new quiz starts clean.** Its first download after its first episode starts puts away winners drawn before that start (`domain/QuizCycle.cs`; PHP kept them, so generate drew nobody for the next quiz). Within a quiz generate never replaces a winner; regenerate does.
- **Who may run the quiz.** `quiz:admin` and `quiz:reset` are held by the super admin role and by named grants; a grant of quiz admin brings quiz reset with it (`domains/access/capabilities/permissions.md`, PERM-D8).
- **The cross-day winners check** is a matching (no cap of 20 started episodes).
- **GET /quiz/info is public** (domains/CLAUDE.md rule 4): callable signed out because the home banner shows before sign-in. It returns only what the competition shows everyone (the quiz name, dates and status), never a member's data, and a signed-in caller (an optional bearer, `MemberRoute.Optional`: a bad bearer is 401, a member is never created) only adds the forms (prefilled with their own token, name, email, place and mobile) and their own flags. A signed-out caller gets no form at all, not even its id: taking part needs a sign-in, so that members can be reached and their results kept (owner, 27 Dec 2026). The settings are read from the settings sheet when the saved copy is 60 seconds old (`domain/QuizSettingsRefresh.cs`, shared with the admin refresh); a busy lock or a failing sheet serves the saved copy. 60 calls a minute per client address. A live quiz of our own comes first, without a sheet read (`domain/CompetitionHome.cs`), then the Google quiz, then, for a quiz admin or a member invited to it, ours in testing. When a quiz of our own first goes live every member is told once (`competitions.announced_at`), with the wording and savepoint of the Google announcement.
- **Advisory locks** (transaction-level, single bigint key, `domain/AssessmentLocks.cs`; membership's 3001 is the two-key form): 5001 standard MCQs (putting in use, saving a paste), 5002 quiz admin (PHP `quiz_admin`). No other code may use 5001 to 5099.
- **Fixtures.** `tools/assessment-contract.sh` resets its fixtures on every run (the submit and edit files write rows). No two files answer the same quiz as the same member. Run its prepare LAST, after the classes one (root `CLAUDE.md`). Ids, and what each fixture member is for: the header of each fixture file.

## Settings

All optional: the API starts without them, and without the first two a sheet route answers 502 or "could not be read".

| Setting | Meaning |
|---|---|
| `TSR_GOOGLE_SERVICE_ACCOUNT_B64` | base64 service-account JSON, never logged |
| `TSR_QUIZ_SETTINGS_SHEET_ID` | PHP `QUIZ_SETTINGS_GOOGLE_SHEET_ID` |
| `TSR_APP_WEB_BASE` | the web app's address: a published quiz's `link` (the manage list and one quiz) is this plus `/mcq/<code>`. Without it the link is on `TSR_PUBLIC_WEB_BASE` (`ShareLinks.Base`, `shared/api`), and without that on PHP's fallback host (`domain/ManageAccess.cs`, tested by `ManageAccess.Tests.cs`). The push of a publish still uses `TSR_PUBLIC_WEB_BASE` |

## Where things are

| Need | File |
|---|---|
| The HTTP contract | `spec/api.yaml`; behaviour in `spec/tests/<slice>.hurl` (`*-new-api.hurl` run on the new API only, `*-php-only.hurl` on PHP only) |
| Rules shared by slices (each file's header says what it holds and its PHP source) | `api/domain/`: taking a quiz `QuizRules`, `QuizAccess`, `AnswerBody`, `QuizResult`, `ScoreRows`, `Paging`, `Refusals`; managing `ManageAccess`, `QuizEdit`, `QuizLock`, `QuizCode`, `NewQuiz`, `OptionOrder`, `ClassStudents`, `OfflineBatch`, `QuizSheet`, `DuplicateAnswer`; the competition `QuizSettings`, `QuizEligibility`, `QuizDraw` (the `IQuizRandom` seam), `QuizDrawFlow`, `QuizOverview`, `QuizAdmin`, `QuizStateStore`, `QuizSettingsRefresh`, `QuizInfoBody`, `QuizStats` (the city statistics, pure), `QuizStatsQuery`; quizzes of our own `Competition` (records and the checks of a save), `CompetitionReadiness`, `CompetitionStore`, `PictureImage`, `CompetitionPictureStore`, `CompetitionThemeStore`, `CompetitionEntryStore`, `CompetitionPlay`, `CompetitionDraw`, `CompetitionRules` (the sentences members read), `CompetitionStanding` (who sees it, who cannot win), `CompetitionRun`, `CompetitionMega` (the Mega draws, pure), `CompetitionMegaReport`, `CompetitionWarnings`, `DistinctWinners`, `CompetitionHome`, `CompetitionJson` and `CompetitionViews` (wire shapes, snake_case) |
| Fixtures (the same rows for PHP under the same name in `tools/parity-php/`) | `db/synthetic/assessment-a1-fixtures.sql` (member routes), `assessment-a2-fixtures.sql` (manage and copy) |
| Database tests | `db/tests/AssessmentA1Tests.cs`, `AssessmentA2Tests.cs`, `TestQuizwritesTests.cs`, `TestSheets*Tests.cs` |
| PHP facts, quirks, what each route exposes | `docs/specs/initial-build/assessment-a1-notes.md`, `assessment-a2-notes.md`, `lane-quiz-writes-notes.md`, `test-quizwrites-notes.md`, `lane-sheets-notes.md`, `test-sheets-notes.md` |
| Schema design | `docs/specs/initial-build/schema-phase-design.md`, `schema-phase-tables.csv`, `schema-phase-notes.md` |

## Checks

```
dotnet test domains/assessment/api/tests   # rules and the model: the tables of schema "assessment"
dotnet test db/tests                       # the migrated database and the routes
tools/assessment-contract.sh test          # Hurl on the test stack (parity: the same files on PHP)
tools/contract-quizwrites.sh test          # create, copy, scores, offline, sheet, publish (also parity)
tools/contract-sheets.sh test              # the MCQ page and the quiz admin (parity: the quiz admin)
```

## Events (outbox, in the transaction of the change; no consumer)

| Event | Payload | Written by |
|---|---|---|
| `assessment.quiz_answered` | quizId, classId, token (never the answers) | POST /mcq/quizzes/{quiz_id}/responses (none for a refusal or a lost race) |
| `assessment.quiz_updated` | quizId, classId, token (no text, no answers) | PUT /mcq/manage/{quiz_id} (every successful save; none for a refusal, including a quiz that has answers) |
| `assessment.quiz_deactivated` | quizId, classId, token, deactivated (true or false) | POST /mcq/manage/{quiz_id}/deactivate, only when the state changes (a repeat writes the row as PHP does but no event) |
| `assessment.quiz_created` | quizId, classId (the class of the new quiz), token, source (new, standard or copy) | POST /classes/{class_id}/mcq, .../standard/{mcq_id}/copy, POST /mcq/manage/{quiz_id}/copy |
| `assessment.offline_answers_recorded` | quizId, classId, token, count (students saved; no names, answers or scores) | POST /mcq/manage/{quiz_id}/offline (none for a refusal or a rolled back batch) |
| `assessment.quiz_published` | quizId, classId, token | POST /mcq/manage/{quiz_id}/publish |
| `assessment.standard_mcqs_updated` | languageId, levelId, quizzes | POST /standard-mcqs/sets/{id}/texts/{language}/approve and .../withdraw (one per level; quizzes is 1) |
| `assessment.competition_changed` | competitionId, action: created, saved, copied, banner_saved, banner_removed, questions_saved, state_changed, left_out_changed, test_entries_cleared, winners_published, drawn or drawn_again (never a question, an answer or a member) | the quiz of our own writes |
| `assessment.competition_entered` | competitionId, episode, token (never an answer or a score) | `competition-episode` |
| `assessment.quiz_state_changed` | action: settings_refresh, download, generate, regenerate, publish or reset | the quiz admin writes |

Consumed: none.

## Published views (rule 2; migration `PublishedViews`, read-only to the API role)

| View | Columns | Known readers |
|---|---|---|
| `v_quizzes` | quiz_id, class_id, topic, published_at, max_marks (every quiz, answered or not; migration `QuizTopics`), name (last; the label of a quiz conflict in the extra-student link; migration `PublishLinkBlockers`), deactivated_at (last; migration `QuizzesDeactivatedAt`), mcq_code (last; set on a class's copy of a standard MCQ, null on any other quiz; migration `StandardMcqColumns`) | classes (student figures, MCQ summary reports, the Student Matrix, Home's pending MCQs) |
| `v_quiz_results` | class_id, token, quiz_id, published_at, correct, max_marks, answered (the member's response count), answered_at (their first response's time), topic (migration `QuizTopics`), deactivated_at and mcq_code (last; migration `StandardMcqColumns`); migration `QuizResultsAnswered` | classes (my and child performance, roster, student reports, MCQ summary reports) |
| `v_standard_mcqs` | code, level_id, language_id (standard MCQs not deleted; migration `McqAdherenceViews`), topic, subject, lesson, name, sort_order (migration `McqReportViews`), question_count (migration `McqQuestionCount`) | classes (pending report, MCQ adherence reports, the connector's MCQ lookup) |
| `v_class_mcq_copies` | class_id, mcq_code, quiz_id (the latest copy), published_at (the latest publish time); one row per standard MCQ per class, deactivated copies left out; migration `McqAdherenceViews` | classes (pending report, MCQ adherence reports) |
| `v_link_blockers` | token (null), user_id, source: one row per `quiz_registrations.userid` and `quiz_responses.userid`, read as identity user ids as PHP reads them; migration `PublishLinkBlockers` | classes (the extra-student link, issue 169) |
| `v_quiz_takings` | quiz_id, token, answered (responses), correct (`is_correct` = 1), submitted_at (the latest submission, null if none); one row per quiz the member has a submission or a response for; migration `PublishLinkBlockers` | classes (the extra-student link preview: each side's numbers; Home's pending MCQs: who has attempted) |
