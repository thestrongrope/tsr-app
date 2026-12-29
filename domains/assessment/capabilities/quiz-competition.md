# Quiz competitions on our own platform

Owner domain: `assessment` · Status: partial

## 1. Purpose
A quiz admin prepares a Grand or Mega quiz in our own app, without Google. A quiz is for engagement, not for evaluation. Members do not see these quizzes: they cannot be answered or drawn yet, and every quiz is in testing. Quizzes set up on Google run as before.

## 2. Actors and scope
- **Actors:** quiz admin (holds `quiz:admin`).
- **In scope:** creating, preparing and copying a quiz; its episodes and questions; what it still lacks.
- **Out of scope:** making a quiz live, answering, drawing, results, and everything about the Google quiz (`quiz_state`, `/admin/quiz*`, `/quiz/info`).

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| QCOMP-R1 | WHEN a quiz admin creates a quiz THE system SHALL record its kind (Grand or Mega), title, series, banner, winners frame, colours, the day registration opens, its end and the day it leaves Home | One place for the settings | Must | Test: `db/tests/CompetitionTests.cs` `Every_setting_of_a_quiz_is_read_back_as_saved` |
| QCOMP-R2 | WHEN a quiz admin saves an episode's questions THE system SHALL record for each its text, its 2 to 6 options and the one correct option | Scoring needs one answer | Must | Test: `Questions_with_2_and_6_options_come_back_in_order_with_their_correct_option`, `domain/Competition.Tests.cs` |
| QCOMP-R3 | The system SHALL let a quiz admin set the prizes (a label and a number of winners), the passing score and the excluded countries | Each quiz has its own | Must | Test: `Every_setting_of_a_quiz_is_read_back_as_saved`, `domain/Competition.Tests.cs` |
| QCOMP-R4 | WHEN a quiz admin copies a quiz THE system SHALL create one of the same kind with its settings and number of episodes, but no date and no question | Setting up again is slow | Should | Test: `A_copy_has_the_settings_and_no_dates_or_questions_and_leaves_the_original_alone` |
| QCOMP-R5 | WHILE a quiz is in testing THE system SHALL show it to quiz admins only | Members see nothing unfinished | Must | Test: `Without_quiz_admin_every_route_is_403_before_any_read_and_signed_out_is_401` |
| QCOMP-R6 | WHEN a quiz admin changes the end of a quiz THE system SHALL show the new end on every read | One stored end | Must | Test: `A_changed_end_is_what_every_read_shows` |
| QCOMP-G1 | The system SHALL hold exactly one episode for a Grand quiz | A Grand quiz is one evening | Must | Test: `A_grand_quiz_cannot_be_saved_with_two_episodes` |
| QCOMP-G2 | WHILE a Grand quiz lacks its registration day, start, end, a question, a prize or a prize's winner count THE system SHALL name what is missing | Mistakes show up on the evening | Must | Test: `domain/CompetitionReadiness.Tests.cs` |
| QCOMP-M1 | The system SHALL let a quiz admin add, move and remove the episodes of a Mega quiz (1 to 30, numbered from 1 in order), each with its start and questions, and set the winner announcement, which is the end of the quiz | A Mega quiz runs over days | Must | Test: `Episodes_are_added_moved_and_removed_without_gaps_in_their_numbers` |
| QCOMP-M2 | The system SHALL let a quiz admin set the minimum number of episodes to pass for the overall prizes, from 1 to the number of episodes; none set means all | Overall prizes reward taking part | Must | Test: `domain/Competition.Tests.cs` `The_minimum_is_1_to_the_number_of_episodes` |
| QCOMP-M3 | WHILE a Mega quiz lacks its registration day, announcement, a start for any episode, the first episode's questions, a prize or a winner count THE system SHALL name what is missing | Later episodes' questions may come later | Must | Test: `domain/CompetitionReadiness.Tests.cs` |
| QCOMP-R23 | The system SHALL keep each quiz, and creating or changing one SHALL NOT change another | History stays | Must | Test: `A_copy_has_the_settings_and_no_dates_or_questions_and_leaves_the_original_alone` |
| QCOMP-R24 | The system SHALL leave the quiz set up on Google as it is when a quiz of our own is prepared | Both ways run side by side | Must | Test: `Preparing_a_quiz_of_our_own_leaves_the_google_quiz_alone` |
| QCOMP-R25 | IF a caller does not hold `quiz:admin` THEN the system SHALL refuse every route before it reads anything | No new right | Must | Test: `Without_quiz_admin_every_route_is_403_before_any_read_and_signed_out_is_401` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| QCOMP-Q1 | Security | Correct options are sent only by the questions route and appear in no log, event or error text | The answer key | Must | Test: `No_question_or_answer_reaches_an_event`, `spec/tests/admin-competitions-new-api.hurl`; Inspection: logs |
| QCOMP-Q2 | Reliability | The second of two saves made on the same version is refused and the first stays | Two admins at once | Must | Test: `The_second_of_two_saves_at_the_same_version_is_409_and_the_first_stays` |

## 5. Rules and permissions
`quiz:admin` (the super admin role and named grants). No scope. Limits: questions up to 50 an episode, text up to 1,000 characters, option up to 300; prizes up to 10, label 1 to 60, 1 to 1,000 winners; title up to 200 characters, series 100, a picture address 2,000; up to 250 excluded countries of 100 characters; dates between the years 2000 and 2100; passing score 1 to 100 percent (100 when new); pictures are `https` addresses; colours are `#rrggbb`; a request body is at most 1 MB.

## 6. Interfaces
- **Screens:** Quiz admin, section "Quizzes on our own platform" (`hosts/app/lib/features/admin/widgets/competition_list.dart`); the quiz editor and an episode's questions (`screens/competition_*.dart`). Dates are typed and shown in India time. Made for web and desktop; usable on a phone. A refused save names the field as the screen does, in a plain sentence. Journeys: `integration_test/personas/persona_super_admin_prepares_a_quiz_test.dart`, `persona_super_admin_quiz_preparing_cases_test.dart`, `persona_gents_admin_no_quiz_admin_test.dart`.
- **API:** `/admin/competitions`, `/admin/competitions/{id}`, `.../copy`, `.../episodes/{number}/questions` (contract: `spec/tests/admin-competitions-new-api.hurl`, run by `tools/contract-sheets.sh`).
- **Events:** publishes `assessment.competition_changed`.

## 7. Data
`assessment.competitions`, `competition_episodes`, `competition_questions`. The only personal data is the token of the admin who created and last saved a quiz; account deletion does not change it.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| QCOMP-D1 | A quiz has one stored end: a Grand quiz's end, a Mega quiz's winner announcement | Changing it changes it everywhere |
| QCOMP-D2 | A quiz has one version for its settings and all its questions | A save never overwrites what its author has not seen |
| QCOMP-D3 | A question is saved only with a correct option, so a quiz never lacks one | One less state to check |
| QCOMP-D4 | Removing an episode that has questions needs the admin's confirmation | Questions are not lost by accident |

## 9. Known limitations, gaps and open questions
- No quiz can be made live, answered or drawn.
- No quiz can be deleted.
- A Mega episode without questions warns nobody.
