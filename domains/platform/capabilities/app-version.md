# App version check (start-up update prompt)

Owner domain: `platform` · Status: live

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
When the mobile app starts it asks which build is the lowest allowed and which is the newest, so it can block a build that
is too old, and offer the update to a signed-in member when something in it is for them. One optional announcement is shown to
anyone. It must work for a build whose
sign-in has expired, and a lost or half-edited catalog file must never lock anyone out.

## 2. Actors and scope
- **Actors:** the app (asks, no sign-in), the member, the person who edits the catalog file.
- **In scope:** `GET /app-version`; reading and validating the catalog; the permissive fallback; who is offered an update.
- **Terms:** an update is **required** below the lowest allowed build and **recommended** below the newest. A note's **audience** is one or more of everyone, students (attend a class), parents (have a linked child), teachers (teach a class, whatever their role), coordinators (have assigned classes) and admins (manage a gender or every class), or **list only**. A member can be in several.
- **Out of scope:** the release history list (`release-notes.md`); changing the file (a deploy); moving the data into a table.

## 3. Requirements (current behaviour)
`U` = `api/domain/AppCatalog.Tests.cs`; `P` = `api/domain/AppCatalog.Production.Tests.cs`; `H` = `spec/tests/app-version.hurl`; in `hosts/app/test/core/version/`: `A` = `update_audience_test.dart`, `S` = `startup_alert_host_test.dart`; `J` = the Patrol journeys `persona_member_update_prompt_test.dart` and `persona_ladies_teacher_update_prompt_test.dart`.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| APPVER-R1 | WHEN anyone asks, signed in or not, THEN the system SHALL return 200 with an object holding `android`, `ios`, then `announcement` when there is one, in that order | the app reads it before it can sign in | Must | Test: H case 1, 4; U `The_payload_keeps_the_order_android_ios_announcement` |
| APPVER-R2 | IF the catalog is missing, unreadable, larger than 1 MiB, not valid JSON or not a JSON object or list THEN the system SHALL return 200 with minimumBuild 1, recommendedBuild 1 and the fixed store URL for both platforms, and log it | a lost file must not lock every client out | Must | Test: U `A_missing_file_serves_the_fallback`, `A_file_that_is_not_a_json_object_or_list_serves_the_fallback`, `A_file_with_a_byte_order_mark_serves_the_fallback_like_php`, `A_file_with_invalid_utf8_serves_the_fallback`; size cap: none yet (section 9) |
| APPVER-R3 | IF a platform has no `minimumBuild` that is a JSON integer (a quoted "12", 12.0, 1e2, a number beyond 64 bits, null, missing) THEN the system SHALL give that platform alone the fallback block, with no `latest` | a typo must degrade one platform, not the request | Must | Test: H case 2; U `A_minimumBuild_that_is_not_a_json_integer_gives_that_platform_the_fallback_block`, `A_platform_entry_without_a_minimumBuild_is_the_fallback_block`, `A_missing_platform_is_the_fallback_block`, `A_platform_that_fell_back_never_gets_latest_even_when_a_release_has_build_1` |
| APPVER-R4 | The system SHALL accept any JSON integer that fits 64 bits as a build (including 0, -0 and negatives) | PHP `is_int` | Must | Test: U `Any_json_integer_that_fits_64_bits_is_accepted_as_minimumBuild` |
| APPVER-R5 | The system SHALL use the catalog's `recommendedBuild` when it is an integer, else the `minimumBuild` | the recommended build can never be below nothing | Must | Test: U `A_recommendedBuild_that_is_an_integer_is_used`, `A_recommendedBuild_that_is_not_an_integer_becomes_the_minimumBuild`, `A_missing_recommendedBuild_becomes_the_minimumBuild` |
| APPVER-R6 | The system SHALL use the catalog's `storeUrl` when it is a non-empty string, else the platform's fixed store URL | a bad link must not break the prompt | Must | Test: U `A_storeUrl_that_is_a_non_empty_string_is_used`, `A_storeUrl_that_is_empty_or_not_a_string_is_the_fallback_url`, `The_store_url_is_written_with_unescaped_slashes_and_unicode` |
| APPVER-R7 | WHEN a valid release in the catalog has, for a platform, an integer build equal to that platform's `recommendedBuild` THEN the system SHALL add `latest` `{version, notes}` from the first such release in file order; otherwise `latest` SHALL be absent, not null | the prompt shows the notes of the build being offered | Must | Test: H case 1; U `Latest_is_the_first_release_in_file_order_whose_build_equals_the_recommendedBuild`, `Latest_skips_releases_that_do_not_match_and_keeps_the_file_order`, `Latest_is_absent_not_null_when_no_release_matches`, `Latest_needs_an_integer_build_so_a_quoted_build_never_matches`, `Latest_is_looked_up_per_platform` |
| APPVER-R8 | The system SHALL validate releases one by one and drop (with a log line) each one without a non-empty string `version`, a string `date` of the shape YYYY-MM-DD (shape only; 2030-99-99 passes; PHP lets one final newline through) and a `builds` object or list; a dropped release never affects the others or the minimum | a bad entry must not hide the rest | Must | Test: U `A_release_without_a_non_empty_string_version_is_dropped`, `A_release_whose_date_is_not_a_yyyy_mm_dd_string_is_dropped`, `A_date_is_checked_for_its_shape_only_and_php_lets_one_final_newline_through`, `A_release_without_a_builds_object_is_dropped`, `A_release_that_is_not_an_object_is_dropped_and_the_next_one_is_still_used`, `A_malformed_release_never_drops_the_others` |
| APPVER-R9 | IF `releases` is not a list or object THEN the system SHALL ignore it | same | Must | Test: U `A_releases_value_that_is_not_a_list_is_ignored`, `A_releases_value_that_is_an_object_is_read_as_its_values_in_file_order_like_php` |
| APPVER-R10 | The system SHALL keep only non-empty string notes of a release, in order | empty lines are noise | Should | Test: H case 1; U `Notes_keep_only_non_empty_strings_in_order`, `Notes_that_are_not_a_list_become_an_empty_list`, `Missing_notes_are_an_empty_list` |
| APPVER-R11 | WHEN the catalog has an `announcement` with a non-empty string `id` and `title` THEN the system SHALL add it with `body` as the string given, else ""; a null, absent or malformed one SHALL be left out, not null | a new id is what makes the app show it again | Must | Test: H case 3; U `A_valid_announcement_is_added_after_the_platforms`, `A_missing_or_malformed_announcement_is_left_out_not_null`, `An_announcement_body_that_is_not_a_string_becomes_empty` |
| APPVER-R12 | The system SHALL ignore unknown keys, and when a key repeats SHALL use the last value | hand-edited files carry comments | Should | Test: U `Unknown_keys_are_ignored_and_the_last_duplicate_wins` |
| APPVER-R13 | WHERE the app runs on Android and Google Play can offer the update, WHEN it starts below the minimum build THEN the app SHALL start Google Play's full-screen update (issue 362, AIU-R2) | the member updates without leaving the app | Must | Test: `hosts/app/test/core/version/update_required_screen_test.dart` "AIU-R2"; on a real install: not yet (section 9) |
| APPVER-R14 | WHERE the app runs on Android and Google Play can offer the update, WHEN APPVER-R19 says to offer it THEN the app SHALL let Google Play download it in the background and, once downloaded, offer a dismissable restart; only the member's choice restarts the app (AIU-R3, R4, R5) | the same, without interrupting | Must | Test: `hosts/app/test/core/version/startup_alert_host_test.dart` "AIU-R3, R4", "AIU-R5", "a downloaded update waiting", "R14" |
| APPVER-R15 | IF Google Play cannot offer the update, or the update fails, or the member leaves a required update THEN the app SHALL show its store-link prompt (blocking when required) (AIU-R6, R7, R9) | an update must never strand a member | Must | Test: the same file "AIU-R6" (two cases); `update_required_screen_test.dart` "AIU-R6, R7"; `play_update_test.dart` |
| APPVER-R16 | IF the member says no to a recommended update in Google Play THEN the app SHALL show no other update prompt in that session and SHALL offer it again on the next start (AIU-R8) | no nagging in one sitting | Must | Test: `startup_alert_host_test.dart` "AIU-R8" |
| APPVER-R17 | The system SHALL let each release note name one or more audiences, or list only | relevance is decided per change, not per release | Must | Test: U `Audiences_are_listed_beside_the_notes_in_the_same_order`; P `Every_audience_is_a_word_the_app_knows_and_list_only_stands_alone`; A "R17" |
| APPVER-R18 | IF a note names no audience, or one the app does not know, THEN the app SHALL treat it as for everyone | a mistake must not hide a change | Must | Test: A "R18"; `release_notes_test.dart` "audiences that are missing or cannot be matched up"; P |
| APPVER-R19 | WHEN a signed-in member starts the app, or signs in, with a recommended update waiting THEN the app SHALL offer it, once per start, only if at least one note since the member's build is for them, or APPVER-R27 applies | a prompt that is usually irrelevant is not read | Must | Test: A "R19", "audiencesOf"; S "R19" (two cases), "a parent is asked"; J |
| APPVER-R20 | WHEN the app decides APPVER-R19 THEN it SHALL count the notes of every release after the member's build, up to the recommended one | a skipped release may have mattered to them | Must | Test: A "R20" |
| APPVER-R21 | WHEN the app shows its own update prompt THEN it SHALL list only the notes that are for that member, newest release first | the message fits the reader | Must | Test: S "R21"; J |
| APPVER-R22 | WHILE nobody is signed in the app SHALL NOT offer a recommended update | who the person is, is not known yet | Must | Test: S "R22"; J |
| APPVER-R23 | WHEN an update is required THEN the app SHALL ask for it before sign-in, whoever the person is | an app that is too old may not be able to sign in | Must | Test: `hosts/app/test/app_shell_test.dart` "R23"; S "a required update shows no alert" |
| APPVER-R24 | IF the app cannot tell which audiences a member belongs to THEN it SHALL count only those it knows, always including everyone, and SHALL NOT delay or block the member; IF the notes cannot be read THEN it SHALL offer nothing and record nothing | a prompt is a courtesy | Must | Test: S "R24" (three cases) |
| APPVER-R25 | IF a member presses Later THEN the app SHALL NOT offer the same build to that member again on that device, and SHALL still offer it to another member who signs in there | families share a phone | Should | Test: S "R25", "a newer build asks again" |
| APPVER-R26 | The system SHALL give `latest.notes` as plain text with every note, whatever its audience | builds before 2.0.5 show that list to everyone | Must | Test: U `The_update_prompt_of_an_installed_build_still_gets_every_note_as_text`; H case 1 |
| APPVER-R27 | WHEN the member's build was released more than 8 weeks before the recommended one THEN the app SHALL offer the update even if no note is for them | otherwise the first they hear may be a required update | Must | Test: A "R27"; S "R27" |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| APPVER-Q1 | Reliability | No input file makes the route answer anything but 200 | fail open | Must | Test: U (R2, R3, R8); the file read catches only IO and access errors |
| APPVER-Q2 | Compatibility | Byte-for-byte the same body as the PHP API for the shared synthetic catalog | store-live builds | Must | Demonstration: `tools/platform-contract.sh parity` and `dev`; checked once by comparing the two bodies with `cmp` |
| APPVER-Q3 | Security | The route returns only catalog contents (numbers, public URLs, release text); it reads no request input | it is public | Must | Inspection: `api/features/app-version/AppVersion.cs` |

## 5. Rules and permissions
None: public (`security: []`, reason in `domains/platform/CLAUDE.md`). No `access` check.

## 6. Interfaces
- **API:** `GET /app-version` (`spec/api.yaml`). The app also reads `GET /release-notes` for the audiences, the member's own saved permissions, and `GET /me/children` only when a new note is for parents. **Setting:** `TSR_APP_VERSIONS_FILE` (path of the catalog; unset gives the fallback).
- **Events:** none.

## 7. Data
The catalog file, read on every request (no cache). No table, no PII. Changing it needs a deploy. The build a member said Later to is kept on the device, under their token number.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| APPVER-D1 | The catalog stays a file, as in PHP | parity first; a table is a later decision |
| APPVER-D2 | A JSON list counts as a usable catalog (it gives the fallback blocks) | PHP `is_array` accepts both; same answer either way |
| APPVER-D3 | JSON is written with unescaped slashes and non-ASCII characters (.NET "relaxed" escaping) | PHP `JSON_UNESCAPED_*`; `<`, `>`, `&` and ` ` may differ in bytes from PHP, never in meaning |
| APPVER-D4 | The app, not the API, decides who is asked | it only decides whether to interrupt; the notes are public, and `/app-version` must work without a sign-in |
| APPVER-D5 | The announcement comes before the update | it needs no sign-in and no further request, so it does not wait |
| APPVER-D6 | A note for everyone always prompts; a small one is marked list only. The audience is approved with the wording (`docs/release.md`) | approved with issue 470, 26 Dec 2026 |

## 9. Known limitations, gaps and open questions
- **Google Play in-app update (APPVER-R13 to R16) is not proven on a build installed from Google Play.** The tests use a stand-in for Google Play; the real paths need internal app sharing.
- **Test gaps:** the 1 MiB size cap of the catalog (APPVER-R2) has no test; an unreadable file (permissions) has none.
- PHP does not bound the file size; the new API does (a deliberate difference).
