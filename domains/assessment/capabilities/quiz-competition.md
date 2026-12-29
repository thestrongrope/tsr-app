# Quiz competitions on our own platform

Owner domain: `assessment` · Status: partial

## 1. Purpose
A quiz admin prepares and runs a quiz in our own app, without Google. A quiz is for engagement, not for evaluation. A whole Grand quiz runs on our platform: testing, live, one entry per member, the draw and the winners. A Mega quiz can be prepared but not made live. Quizzes set up on Google run as before.

## 2. Actors and scope
- **Actors:** quiz admin (holds `quiz:admin`; clearing test entries also `quiz:reset`), member, signed-out visitor.
- **In scope:** creating, preparing and copying a quiz; making a Grand quiz live; answering it; the rules page; the draw and the winners; our quiz on Home (`/quiz/info`).
- **Out of scope:** running a Mega quiz, and everything about setting up the Google quiz (`quiz_state`, `/admin/quiz*`).

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| QCOMP-R1 | WHEN a quiz admin creates a quiz THE system SHALL record its kind (Grand or Mega), title, series, winners frame picture, the day registration opens, its end and the day it leaves Home | One place for the settings | Must | Test: `db/tests/CompetitionTests.cs` `Every_setting_of_a_quiz_is_read_back_as_saved` |
| QCOMP-R2 | WHEN a quiz admin saves an episode's questions THE system SHALL record for each its text, its 2 to 6 options and the one correct option | Scoring needs one answer | Must | Test: `Questions_with_2_and_6_options_come_back_in_order_with_their_correct_option`, `domain/Competition.Tests.cs` |
| QCOMP-R3 | The system SHALL let a quiz admin set the prizes (a label and a number of winners), the passing score and the excluded countries, refusing by name a country that is not in the country list members' profiles are checked against, and keeping each as that list spells it (no check while the list is empty) | Each quiz has its own, and a misspelt country would exclude nobody | Must | Test: `Every_setting_of_a_quiz_is_read_back_as_saved`, `An_excluded_country_that_is_not_in_the_country_list_is_422_and_nothing_changes`, `An_excluded_country_typed_without_its_accents_is_saved_as_the_country_list_spells_it`, `domain/Competition.Tests.cs` |
| QCOMP-R4 | WHEN a quiz admin copies a quiz THE system SHALL create one of the same kind with its settings, banner and number of episodes, but no date and no question | Setting up again is slow | Should | Test: `A_copy_has_the_settings_and_no_dates_or_questions_and_leaves_the_original_alone`, `A_copy_takes_the_banner_along_at_an_address_of_its_own` |
| QCOMP-R5 | WHILE a quiz is in testing THE system SHALL show it to quiz admins only, who can answer and draw it and, with `quiz:reset`, clear that test data | Members see nothing unfinished | Must | Test: `db/tests/CompetitionEntryTests.cs` `In_testing_members_see_nothing_and_a_quiz_admin_runs_it_and_clears_only_its_own_test_data` |
| QCOMP-R6 | WHEN a quiz admin changes the end of a quiz THE system SHALL show the new end on every read | One stored end | Must | Test: `A_changed_end_is_what_every_read_shows` |
| QCOMP-R7 | WHEN a quiz admin changes the questions of an episode members have entered, or of the live quiz's episode that has started, THE system SHALL keep question ids and refuse an added question, a removed option or an option moved to another place (its text may be corrected where it stands); with entries it SHALL also ask for confirmation and score every entry again when a correct option changes or a question is removed | Mistakes are found while the quiz runs | Must | Test: `With_entries_a_change_of_questions_needs_a_confirmation_and_scores_every_entry_again`, `With_entries_an_option_cannot_move_to_another_place`, `Once_the_live_quiz_is_being_answered_its_questions_keep_their_shape_without_any_entry`, `Before_its_start_a_live_quiz_takes_any_change_of_questions` |
| QCOMP-R9 | The system SHALL take one entry per member and episode; a repeated send answers with the first, also after the end | One chance each, and a lost answer is not a lost entry | Must | Test: `Two_sends_at_the_same_moment_give_one_entry_and_a_later_one_answers_with_it_also_after_the_end` |
| QCOMP-R11 | The system SHALL send no question before the start and take no entry from the end on | Fairness | Must | Test: `No_question_before_the_start_no_entry_after_the_end_and_no_correct_option_before_entering` |
| QCOMP-R13 | WHEN a member has entered THE system SHALL show their score and the correct options at once, and to nobody who has not entered | Learning | Must | Test: `After_entering_a_member_sees_their_option_and_the_correct_one` |
| QCOMP-E1 | IF a member's profile shows an excluded country THEN the system SHALL tell them before any question and take no entry | Indian law | Must | Test: `A_member_of_an_excluded_country_is_told_before_any_question_and_cannot_enter` |
| QCOMP-E9 | IF a member's profile has no name or no country THEN the system SHALL tell them to complete it before any question (also in `/quiz/info`), take no entry and leave them out of the draw; an entry already made keeps showing its result. The open app sends a member with an unfinished profile to it and back to the quiz; the rules stay open | An entry can be sent without the app (owner, 29 Dec 2026) | Must | Test: `A_member_without_a_name_or_a_country_cannot_enter_or_win_and_an_entry_made_keeps_its_result`, `claim_link_router_test.dart` |
| QCOMP-E3 | The system SHALL leave out of the draw the winners of the last episodes held before the quiz (2 by default, 0 to 30; ours and Google's), changed by hand by a quiz admin, and tell them they can take part but not win | Prizes reach more people | Must | Test: `A_recent_winner_and_a_member_left_out_by_hand_enter_and_are_told_why_they_cannot_win`, `The_last_two_episodes_are_taken_across_our_own_quizzes_and_googles_and_0_leaves_nobody_out` |
| QCOMP-E5 | The system SHALL show each quiz's rules to anyone, with its values, naming no member | Members know the terms | Must | Test: `The_rules_are_public_with_this_quizs_values_and_no_excluded_member`, `domain/CompetitionRules.Tests.cs` |
| QCOMP-R15 | WHILE our quiz is on Home THE system SHALL answer it from `/quiz/info` in the fields an installed app reads, its button opening `/quiz/{id}/1` | No store release is needed to see it | Must | Test: `Home_answers_our_live_quiz_in_the_shape_an_installed_app_reads`, `competition_quiz_test.dart` |
| QCOMP-R16 | WHEN a Grand quiz first goes live THE system SHALL announce it to all registered members once, in the words of the Google quiz; a failed announcement SHALL NOT undo going live | As a Google quiz | Must | Test: `Going_live_announces_the_quiz_to_every_member_once`, `A_failing_announcement_does_not_undo_going_live` |
| QCOMP-R19 | WHEN a quiz has ended THE system SHALL let a quiz admin draw its winners at random among members who passed and can win, nobody twice, keeping replaced winners | The draw is the prize | Must | Test: `db/tests/CompetitionDrawTests.cs`, `domain/CompetitionDraw.Tests.cs` |
| QCOMP-R26 | WHEN a quiz admin uploads a picture for a quiz THE system SHALL keep it as the quiz's banner in place of any earlier one, if it is a JPG or PNG by content of at most 2 MB and 4000 pixels on each side, and SHALL refuse it in a plain sentence otherwise; the admin can also remove it | The header of today's Google form, so that today's pictures fit | Must | Test: `domain/BannerImage.Tests.cs`, `db/tests/CompetitionBannerTests.cs` `A_file_over_2_MB_and_a_file_that_is_no_picture_are_refused_and_nothing_changes`, `competition_test.dart` group `the banner` |
| QCOMP-R27 | The system SHALL answer a quiz's banner address, or none, with the episode view, the admin read and the rules, and SHALL serve the picture at it to anyone, with no sign-in, cacheable for a year; an earlier address SHALL find nothing | Phone and web show it the same way | Must | Test: `An_uploaded_picture_is_on_every_read_of_the_quiz_and_served_to_anyone_with_its_type_for_a_year`, `A_new_picture_has_a_new_address_and_a_removed_or_wrong_address_is_404` |
| QCOMP-R28 | WHILE a quiz has a banner THE system SHALL show it whole above the title, on the first screen, while answering, with the result and on the rules; without one, or when it cannot be loaded, the title alone and nothing blocked | It names the quiz at a glance | Must | Test: `competition_quiz_test.dart` group `the banner`; Patrol `persona_super_admin_competition_banner_test.dart` |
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
| QCOMP-Q1 | Security | Correct options are sent only by the questions route and, to a member who has entered, with their result; they appear in no log, event or error text | The answer key | Must | Test: `No_question_or_answer_reaches_an_event`, `spec/tests/admin-competitions-new-api.hurl`; Inspection: logs |
| QCOMP-Q2 | Reliability | The second of two saves made on the same version is refused and the first stays | Two admins at once | Must | Test: `The_second_of_two_saves_at_the_same_version_is_409_and_the_first_stays` |

## 5. Rules and permissions
`quiz:admin` (the super admin role and named grants); clearing test entries also `quiz:reset`. No scope. A live quiz is seen by every member; taking part needs a sign-in, the rules do not. Limits: a banner is a JPG or PNG up to 2 MB and 4000 by 4000 pixels, best 4:1 (1600 by 400); questions up to 50 an episode, text up to 1,000 characters, option up to 300; prizes up to 10, label 1 to 60, 1 to 1,000 winners; title up to 200 characters, series 100, a picture address 2,000; up to 250 excluded countries of 100 characters; dates between the years 2000 and 2100; passing score 1 to 100 percent (100 when new); the winners frame picture is an `https` address; added rules text up to 5,000 characters; a request body is at most 1 MB.

## 6. Interfaces
- **Screens:** Quiz admin, section "Quizzes on our own platform" (`hosts/app/lib/features/admin/widgets/competition_list.dart`); the quiz editor, with its banner (choose, preview, replace, remove), and an episode's questions (`screens/competition_*.dart`). Dates are typed and shown in India time. Made for web and desktop; usable on a phone. A refused save names the field as the screen does, in a plain sentence. Journeys: `integration_test/personas/persona_super_admin_prepares_a_quiz_test.dart`, `persona_super_admin_quiz_preparing_cases_test.dart`, `persona_gents_admin_no_quiz_admin_test.dart`.
- **Member screens:** the Home banner, `/quiz/{id}/{episode}` and `/quiz/{id}/rules` (`hosts/app/lib/features/grand_quiz/screens/`). Admin: "Run this quiz" (`features/admin/screens/competition_run_screen.dart`). A quiz page that is the only screen (opened by a link through sign-in) offers Home; the open quiz reads its end again every 30 seconds and once when the time reaches zero, and a refusal to send is dropped once the end is moved (`competition_quiz_test.dart`).
- **API:** `/admin/competitions` (list, read, save, copy, questions, run, state, draw, left-out, test-entries/clear), `/competitions/{id}/episodes/{number}` (and `/entry`), `/competitions/{id}/rules`, `/admin/competitions/{id}/banner` and the public `/competitions/{id}/banner/{key}` (contract: `spec/tests/admin-competitions-new-api.hurl`, run by `tools/contract-sheets.sh`).
- **Events:** publishes `assessment.competition_changed` and `assessment.competition_entered`.
- **Notifications:** one announcement by `NotificationsCommands.AnnounceAsync` when a quiz first goes live.

## 7. Data
`assessment.competitions`, `competition_episodes`, `competition_questions`, `competition_banners`, `competition_entries`, `competition_winners`, `competition_left_out`. Personal data: member tokens with their answers and scores, winners' names and places, and the tokens of the admins who changed a quiz. A completed account deletion empties the name and city of the member's winner rows, replaced ones too (`AssessmentCommands.EraseWinnerDetailsAsync`, test `A_completion_erases_what_PHP_erases_and_keeps_what_PHP_keeps`); the other rows hold only the number and stay. The extra-student link moves them to the kept number.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| QCOMP-D1 | A quiz has one stored end: a Grand quiz's end, a Mega quiz's winner announcement | Changing it changes it everywhere |
| QCOMP-D2 | A quiz has one version for its settings and all its questions | A save never overwrites what its author has not seen |
| QCOMP-D3 | A question is saved only with a correct option, so a quiz never lacks one | One less state to check |
| QCOMP-D4 | Removing an episode that has questions needs the admin's confirmation | Questions are not lost by accident |
| QCOMP-D5 | A quiz of our own has one fixed look: no colours to set; a banner picture is its one thing of its own (owner, 29 Dec 2026) | Nobody needs colours; today's quizzes have a header picture |
| QCOMP-D8 | A banner is in a table of its own and its address holds a key new with each upload; changing it leaves the quiz's version | Reading a quiz never reads the picture, it caches for long, and unsaved settings still save |
| QCOMP-D6 | An episode with entries cannot be removed | Entries are not lost by accident |
| QCOMP-D7 | A quiz admin sees the name of a member whose number they add to the left out list | They must see whom they leave out |

## 9. Known limitations, gaps and open questions
- A Mega quiz cannot be made live or drawn.
- The recent winners of the Google quiz are only those of its current cycle, as `quiz_state` holds it.
- A live quiz can be saved incomplete.
- No quiz can be deleted.
- A Mega episode without questions warns nobody.
