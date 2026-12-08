# Quiz participation statistics by city

Owner domain: `assessment` · Status: built (API and app screens)

## 1. Purpose
A quiz administrator sees how many members took part in the quiz competition, in which city and in which episode, who won, and the contact table behind any city or the winners. PHP shows this as a page (`score/stats.php`, "View Stats" of the quiz admin); the API answers the same figures as JSON.

## 2. Actors and scope
- **Actors:** a member granted `quiz:admin`.
- **In scope:** the figures (totals and cities), the members of a city, the winners list.
- **Out of scope:** changing any quiz data (reads only); a gender scope (PHP has none).

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| QSTATS-R1 | WHEN a quiz admin asks for the statistics THEN the system SHALL answer, per city, the distinct members who took part and their count per episode, the cities with most members first | PHP page | Must | Test: `db/tests/QuizStatsTests.cs` `A_quiz_admin_gets_the_figures_by_city_with_two_spellings_grouped`; `QuizStats.Tests.cs` |
| QSTATS-R2 | The system SHALL group the cities by their stored text split at the comma, lower cased, capitalised and normalised again (PHP `stats.php`) | Two spellings of one city count once | Must | Test: `QuizStats.Tests.cs` `A_stored_city_is_split_lowered_capitalised_and_normalised_as_the_stats_page_does`; `QuizStatsTests` (same test as R1) |
| QSTATS-R3 | WHEN the statistics are asked THEN the system SHALL answer the totals: participants (submissions per episode, distinct members overall), valid members and winners (the Mega winners in the total only) | PHP totals rows | Must | Test: `QuizStats.Tests.cs` `The_totals_row_counts_participants_valid_members_and_winners` |
| QSTATS-R4 | WHERE `only_winners` is set the system SHALL keep members with a full score in some episode; WHERE `only_students` is set, members enrolled in an active class; `max` (default 30, below 1 gives 30, at most 1000) limits the city rows, not the totals | PHP filters | Must | Test: `QuizStatsTests` `Only_winners_keeps_...`, `Only_students_keeps_...` |
| QSTATS-R5 | WHEN the members of a city are asked THEN the system SHALL list them with the columns the PHP page shows, by name, a page at a time; WHEN the city is `winners`, the winners with episode and prize sorted by episode then prize as text | PHP member table | Must | Test: `QuizStatsTests` `The_members_of_a_city_carry_what_the_page_shows_in_name_order`, `The_winners_list_...`, `The_city_list_takes_the_same_filters_and_is_paged` |
| QSTATS-R6 | IF the caller lacks `quiz:admin` THEN the system SHALL refuse with 403 before reading anything (401 when not signed in) | contact data | Must | Test: `QuizStatsTests` `A_member_without_quiz_admin_is_refused...`; Hurl `admin-quiz-stats-new-api.hurl` |
| QSTATS-R7 | IF the city is unknown THEN the system SHALL answer 200 with no members; IF `city` is missing THEN 422 | PHP fails on an unknown city | Must | Test: `QuizStatsTests` `An_unknown_city_has_no_members_and_a_missing_city_is_refused` |
| QSTATS-R8 | IF a gender, language or age range is not a known id THEN the system SHALL show "Not specified" | PHP `reference_list` | Should | Test: `QuizStatsTests` `Unknown_values_of_gender_language_and_age_range_read_not_specified`; `QuizStats.Tests.cs` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| QSTATS-Q1 | Security | The member list SHALL NOT carry `id` or the last login address (PHP selects them, the page does not show them) | least data | Must | Inspection: `features/admin-quiz-stats-members/AdminQuizStatsMembers.cs`; `QuizStatsTests` (column order) |

## 5. Rules and permissions
`quiz:admin` (`Permissions.CanAsync`, `QuizAdmin.GuardAsync`). No gender scope.

## 6. Interfaces
- **API:** `GET /admin/quiz/stats`, `GET /admin/quiz/stats/members` (`spec/api.yaml`; contract `spec/tests/admin-quiz-stats-new-api.hurl`).
- **Screens:** the app's Quiz admin screen has "View stats" (`hosts/app/lib/features/admin/screens/quiz_stats_screen.dart`: stats as of, totals, city table, the two filters) and a paged member list per city or Winners (`quiz_stats_members_screen.dart`); tests `hosts/app/test/features/admin/quiz_stats_screen_test.dart`, Patrol `persona_super_admin_quiz_stats_test.dart`. **Events:** none.

## 7. Data
Reads the quiz state documents (`scoreboard`, `quiz_day`, `winners`, `participants`, `timestamps`) and, through views, `membership.v_members` (with `age_range` and `language`, added for this), `identity.v_users`, `classes.v_enrolments`, `classes.v_classes`, `platform.v_genders`, `platform.v_languages` (added for this). Writes nothing. Member data is never logged.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| QSTATS-D1 | The four age range labels are fixed in code (`QuizStats.AgeRangeLabel`); PHP's `age_ranges` table is not kept | owner, 8 Dec 2026 |
| QSTATS-D2 | Per-episode figures are keyed by episode number, ascending | PHP's columns can drift from its headers |

## 9. Known limitations, gaps and open questions
- The app has no Max cities field (the API default of 30 applies). The members of a city are those in the stored scoreboard, as PHP; the figures are as old as the last download (`stats_as_of`).
- A gender stored as text ("Male") reads "Not specified"; PHP's typed call would fail on it.
