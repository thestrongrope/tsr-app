# Event calendar (several calendars, TSR events, class times and team meetings)

Owner domain: `content` (the published list); the screens and a member's choices are in `hosts/app/lib/features/event_calendar/` · Status: partial (CAL-R1 to R42 are on production since 0.15.17; CAL-R46 to R61 are built and tested on the local stacks, not released)

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
A signed-in member sees, in one place, the dates of the calendars they choose to follow (each printed Islamic calendar
as its own, and the TSR calendar) together with their weekly class times and the team meetings they are invited to. A printed calendar does not change, but
sightings differ by region, so a member may move a Hijri month by a day for themselves. Days of celebration and of
mourning are told apart at a glance, and Home says what today is.

## 2. Actors and scope
- **Actors:** member (any signed-in member); guest (invited to sign in); the calendar's source (publishes the list);
  system (the `event-calendar-import` worker); operator (reads the worker's log and `content.event_calendar`).
- **In scope:** the import of the published list, `GET /calendar`, the month, week, day and agenda views,
  event detail and "My calendars", today's card on Home, the choices and the saved copy on the device.
- **Out of scope:** alerts, personal events, admin screens, timed or regional events, two-day shifts, choices on the
  server. "My class alerts" (`GET /me/calendar`, `notifications`) is a separate capability.

## 3. Requirements (current behaviour)
"A TSR event" is any event of an offered calendar, occasions included. Test files: `EC` = `db/tests/EventCalendarImportTests.cs`,
`HU` = `domains/content/spec/tests/calendar.hurl`; in `hosts/app/test/`: `F/` = `features/event_calendar/`;
`HO/` = `features/home/`;
`DV` = `F/day_view_test.dart`; `HG` = `F/hour_grid_test.dart`;
`PJ` = `hosts/app/integration_test/personas/persona_member_event_calendar_test.dart`.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| CAL-R1 | The system SHALL show a signed-in member one calendar, by month, week or day and as an agenda list, holding TSR events, the member's class times and their team meetings together, each kind distinguishable without relying on colour alone. | One place | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R1-01 to 03, "a day of the grid shows the Hijri number and one icon per kind"; `PJ` |
| CAL-R2 | The system SHALL show, for an event, its title, kind, English date and Hijri date and, for an occasion, the date each offered printed calendar gives. | Members compare calendars | Must | Test: `HU` case 2; `F/event_calendar_screen_test.dart` TC-CAL-R2-01, 02; `PJ` |
| CAL-R3 | The system SHALL show the weekly times of the classes the member attends or teaches, and not of classes they only manage, each by its class code, never its name. | An admin may manage hundreds | Must | Test: `F/class_times_test.dart` TC-CAL-R3-01, 02 |
| CAL-R4 | The system SHALL show one Hijri date for each day, counted from the month starts of the member's main calendar and the member's own adjustments to it. | Two Hijri dates in one day confuse | Must | Test: `F/hijri_date_test.dart` TC-CAL-R4-01 to 03; `F/shown_events_test.dart` TC-CAL-R34-01; `F/event_calendar_screen_test.dart` "a day of the grid shows the Hijri number and one icon per kind" |
| CAL-R5 | IF the main calendar gives no start for a day's Hijri month, THEN the system SHALL show no Hijri date for that day, SHALL NOT take one from another calendar, and SHALL still show that month's occasions. | No date is better than a mixed or wrong one | Must | Test: `F/hijri_date_test.dart` TC-CAL-R5-01, 02; `F/shown_events_test.dart` TC-CAL-R5-03; `F/event_calendar_screen_test.dart` TC-CAL-R5-01 |
| CAL-R6 | IF an occasion's own Hijri date differs from the Hijri date shown for the day it falls on, THEN the system SHALL show the occasion's own date and say that calendars can differ by a day. | Some calendars print the night before | Must | Test: `F/hijri_date_test.dart` TC-CAL-R6-01, 02; `F/event_calendar_screen_test.dart` TC-CAL-R6-01, "the detail of an occasion printed a day early says calendars differ" |
| CAL-R7 | WHEN TSR adds or withdraws an event, or fixes a mistake made in copying a printed calendar, THEN the system SHALL show the change within 6 hours to a member whose phone is online and who opens the app, without a new release. | Events and mistakes cannot wait for a release | Must | Test: `EC` `A_second_list_with_a_moved_an_added_and_a_withdrawn_event_replaces_the_first`; `F/event_calendar_repository_test.dart` TC-CAL-R7-01; `F/event_calendar_provider_test.dart` TC-CAL-R7-02; `F/event_calendar_screen_test.dart` TC-CAL-R7-03 |
| CAL-R8 | IF the published list cannot be read, is empty, breaks a rule of section 5, or holds fewer than half of the entries last accepted, THEN the system SHALL keep the last good list and record the failure where an operator sees it. | A silent failure would empty the calendar, a wrong list would show wrong dates | Must | Test: `EC` `A_refused_read_keeps_the_last_list_and_records_why`, `A_list_at_a_limit_of_the_rules_is_accepted`, `After_a_wrongly_accepted_list_setting_the_document_to_null_lets_the_normal_one_in`, `Under_half_the_month_starts_of_all_calendars_of_the_last_list_is_refused` |
| CAL-R9 | WHILE the phone is offline, the system SHALL show the calendar as last saved, with the date it was last updated. | Opens offline | Must | Test: `F/event_calendar_repository_test.dart` TC-CAL-R9-01, 02; `F/event_calendar_provider_test.dart` TC-CAL-R9-03; `PJ` |
| CAL-R10 | WHEN a member signs out, THEN the system SHALL remove their saved calendar from the device. | Shared phones | Must | Test: `core/services/local_data_cleaner_test.dart` TC-CAL-R10-03; `F/event_calendar_repository_test.dart` TC-CAL-R10-01, 02; `F/event_calendar_provider_test.dart` "a member switch while the calendar is open shows the new member's calendar" |
| CAL-R11 | The system SHALL keep an all-day event on its published date in every time zone, and SHALL show a timed event in the phone's time zone. | Members abroad | Must | Test: `F/event_calendar_models_test.dart` TC-CAL-R11-01; `F/class_times_test.dart` TC-CAL-R11-02, 03 |
| CAL-R12 | The system SHALL leave "My class alerts" as it is, and SHALL keep the answers that store builds up to 2.0.2 read unchanged, with no new kinds of item in them. | Those builds stay in use | Must | Test: the unchanged `features/calendar/` tests, `db/tests/TestCalendarTests.cs`, `tools/contract-calendar.sh` |
| CAL-R31 | The system SHALL offer the list of printed calendars TSR has published and the TSR calendar, by name. | The owner's request | Must | Test: `HU` case 2; `F/my_calendars_sheet_test.dart` TC-CAL-R31-01 |
| CAL-R32 | WHEN a member chooses which calendars to follow, one at least, THEN the system SHALL show the events of those calendars only. The member's class times always show. | The owner's request | Must | Test: `F/shown_events_test.dart` TC-CAL-R32-01, 02; `F/my_calendars_sheet_test.dart` TC-CAL-R32-01; `PJ` |
| CAL-R33 | IF a member has never chosen, THEN the system SHALL follow the TSR calendar and the one printed calendar TSR marks as the default, and SHALL show the name of the calendar the Hijri date comes from. | The calendar must work before any choice | Must | Test: `F/shown_events_test.dart` TC-CAL-R33-01 to 03, "a first choice after every followed calendar was withdrawn saves the default followed and main"; `F/event_calendar_screen_test.dart` TC-CAL-R33-01; `PJ` |
| CAL-R34 | WHERE a member follows more than one printed calendar, the system SHALL let them pick one as the main calendar. IF the main calendar is no longer followed or offered, THEN the first followed printed calendar in the published order SHALL take its place. | One rule for the Hijri date | Must | Test: `F/shown_events_test.dart` TC-CAL-R34-01 to 03; `F/my_calendars_sheet_test.dart` "the main calendar is chosen only between two or more followed" |
| CAL-R35 | WHERE followed calendars print the same date for an occasion, the system SHALL show it once with their names; otherwise it SHALL show it on each date with the name of the calendar that gives it. | No duplicates, no hidden difference | Must | Test: `F/shown_events_test.dart` TC-CAL-R35-01, 02; `F/event_calendar_screen_test.dart` TC-CAL-R35-01; `PJ` |
| CAL-R36 | WHEN a member shifts a Hijri month of a followed printed calendar by one day, earlier or later, THEN the system SHALL move that calendar's month start and its occasions of that month by that day, and nothing else: no other month or calendar, no event of the TSR calendar, no class time. | The sighting is local, a quiz date is not | Must | Test: `F/shown_events_test.dart` TC-CAL-R36-01 to 06, "a shift of a month in one year leaves the same month of the next"; `PJ` |
| CAL-R37 | WHILE a month is shifted, the system SHALL show the printed date beside the shifted one, say that the member moved it, and offer to undo it. | The printed date does not change | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R37-01; `PJ` |
| CAL-R38 | The system SHALL keep a member's calendar choices (calendars followed, main calendar, shifts) on the device only, apply them offline, and never apply or show them to another member who signs in there. | The owner's decision; shared phones | Must | Test: `F/calendar_choices_store_test.dart` TC-CAL-R38-01 to 03, "a member switch while the app runs shows the new member's choices"; `F/event_calendar_provider_test.dart` TC-CAL-R38-04; `PJ` |
| CAL-R39 | WHEN a member signs out, THEN the system SHALL keep their calendar choices on that device and apply them when the same member signs in there again. | Preferences, not private content, and there is no other copy | Must | Test: `core/services/local_data_cleaner_test.dart` TC-CAL-R39-01; `PJ` |
| CAL-R40 | WHEN the app learns that a member's account is deleted, THEN the system SHALL delete their calendar choices from that device. | Privacy | Must | Test: `features/auth/deletion_local_cleanup_test.dart` TC-CAL-R40-01 |
| CAL-R41 | The system SHALL say, where the choices are made, that they are kept on this device only: another device, a new phone or a reinstall starts from the default. | No surprise later | Must | Test: `F/my_calendars_sheet_test.dart` TC-CAL-R41-01; `PJ` |
| CAL-R42 | IF a followed printed calendar gives no date in the month shown, or the main calendar gives no Hijri date for the chosen day, THEN the system SHALL say so and name the calendar. WHERE the member's own shift is why the day has no Hijri date, it SHALL say that they moved the month. | An empty month must not read as "no occasions", nor the member's move as the calendar's gap | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R42-01, 02, "a followed printed calendar with no date at all is named", "a day that lost its Hijri date to the member's shift says they moved the month" |
| CAL-R46 | The system SHALL offer the calendar as Month, Week, Day and Agenda views. | The owner's request | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R46-01; `PJ` |
| CAL-R47 | WHILE the Week view is shown, the system SHALL show the seven days of the selected day's week, each with its English date, Hijri date, events and class times. | A week at a glance | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R47-01 to 04; `PJ` |
| CAL-R48 | WHILE the Day view is shown, the system SHALL show the selected day's English date, Hijri date, events and class times. | One day in full | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R48-01; `DV` TC-R72-01; `PJ` |
| CAL-R49 | WHEN a member moves forward or back, THEN the system SHALL move by one month in Month and Agenda, one week in Week and one day in Day, and SHALL offer a way back to today. | The step matches the view | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R49-01 to 03; `PJ` |
| CAL-R50 | WHEN a member changes the view, THEN the system SHALL keep the selected day. | They do not lose their place | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R50-01 |
| CAL-R51 | The system SHALL mark an occasion of celebration (wiladat, Eid and the like) in green and an occasion of mourning (shahadat, wafat and the like) in black, in every view and on Home. | The owner's request | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R51-01, 02; `HO/today_card_test.dart` TC-CAL-R56-01 |
| CAL-R52 | The system SHALL also show the difference by a word or a shape, and say it to a screen reader. | Colour alone excludes some members | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R52-01; `PJ` |
| CAL-R53 | WHERE a day has occasions of both kinds, the system SHALL show both marks. | Neither may hide the other | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R51-01, R53-01 |
| CAL-R54 | IF an occasion is published as neither, or with no such mark, THEN the system SHALL show it in a neutral colour and SHALL NOT guess from its title. | A wrong mark on a martyrdom offends | Must | Test: `F/event_calendar_models_test.dart` TC-CAL-R54-01; `F/event_calendar_screen_test.dart` R54-02; `EC` "no mark on any event", "an unknown mark"; `HU` case 2 |
| CAL-R55 | The system SHALL NOT use this green or black as the mark of quizzes, TSR events or class times. | Green must mean celebration only | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R55-01, 02; `HO/today_card_test.dart` TC-CAL-R56-01 |
| CAL-R56 | The system SHALL show a signed-in member, on the app's Home, a card with today's English date, Hijri date, occasions, TSR events and class times, by the same calendars and month shifts as their calendar. | Home and the calendar must agree | Must | Test: `HO/today_card_test.dart` TC-CAL-R56-01, 02; `PJ` |
| CAL-R57 | WHEN a member taps the card, THEN the system SHALL open the calendar on today. | It is the way into the calendar | Must | Test: `HO/today_card_test.dart` TC-CAL-R57-01; `HO/home_screen_test.dart` "a tap opens the calendar"; `PJ` |
| CAL-R58 | IF nothing falls on today, THEN the card SHALL say so and name the next occasion with its date. | An empty card teaches nothing | Should | Test: `HO/today_card_test.dart` TC-CAL-R58-01 |
| CAL-R59 | WHEN the date changes while the app stays open, THEN the card SHALL show the new day once Home is next seen. | Yesterday's occasion must not stay | Must | Test: `HO/today_card_test.dart` TC-CAL-R59-01 |
| CAL-R60 | IF the calendar cannot be read, THEN the card SHALL show the last saved calendar, and with none saved SHALL still open the calendar; Home SHALL show no error for it. | Home must work offline | Must | Test: `HO/today_card_test.dart` TC-CAL-R60-01 to 03; `HO/home_screen_test.dart` TC-CAL-R60-02 |
| CAL-R61 | IF the followed printed calendars have no dates yet for the month shown while another offered one has, THEN the system SHALL say so and offer to follow that one. | A calendar may start later than the member | Should | Test: `F/event_calendar_screen_test.dart` TC-CAL-R61-01, 03; `F/calendar_view_data_test.dart` TC-CAL-R61-02 |
| CAL-R62 | WHEN a member taps a class time in any view, THEN the system SHALL open that class's page. | The class is what they came for | Must | Test: `F/event_calendar_screen_test.dart` TC-CAL-R62-01; `PJ` |
| CAL-R63 | The app's search SHALL find the calendar for a signed-in member, and going back SHALL return to the search. | A page search cannot find looks missing | Must | Test: `hosts/app/test/features/search/destinations_test.dart` "a member finds the Calendar"; `hosts/app/test/core/router/push_shell_route_from_root_test.dart` "the calendar opens over search"; `PJ` |
| CAL-R64 | WHILE a phone's own bar covers the foot of the screen, the system SHALL end every calendar page's last item above it. | The last item was cut off | Must | Test: `F/event_calendar_screen_test.dart` "ends above the phone's own bar"; `PJ` |
| CAL-R65 | The Day view SHALL show the day hour by hour, each class and meeting at its time and as long as it lasts, those that overlap side by side, and what lasts all day above the hours. The hours run from 6:00 to midnight, further where an entry or the present time lies outside; a line marks the present time on today; they open at the first entry, or at now on a today with none. A screen reader reads the entries in order of time, without the empty hours. | A day's shape at a glance | Must | Test: `HG` TC-R72-01; `DV` TC-R72-01 |
| CAL-R66 | WHEN a member taps a day's heading in the month, week or agenda view, THEN the system SHALL open that day in the Day view. | One way into a day | Must | Test: `DV` TC-R73-01 |
| CAL-R67 | WHERE an entry has no known end, as a class, the system SHALL show it as one hour long. | A class publishes only its start | Must | Test: `DV` TC-R74-01 |

Team meetings in the calendar and on Home (their icon, word and colour, tap to open, cancelled, offline copy) are
TEAM-R70, R71, R75 and R76 in `domains/access/capabilities/meetings.md`.

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| CAL-Q1 | Reliability | One call to the source takes at most 10 seconds and 1 MB and follows no redirect. | A slow or hostile source cannot hold the workers | Must | Test: `EC` `The_client_has_a_10_second_timeout_a_1_MB_cap_and_names_itself` |
| CAL-Q2 | Usability | Every view, the detail and Home's card hold at text size 2.0. | Large text | Must | Test: `F/event_calendar_screen_test.dart` "every view and the detail hold at text size 2.0", `DV` and `HG` at text size 2.0, "a grid row grows with the text size"; `HO/today_card_test.dart` "the card holds at text size 2.0" |

## 5. Rules and permissions
`GET /calendar` needs a sign-in and no permission; the answer is the same for every member and holds no member data.
Class times come from `GET /classes`, which `access` already scopes, and meetings from `GET /me/meetings` (`access`),
the member's invitations only; if that call alone fails the calendar still updates, with the meetings saved last. The rules that check a list before it is accepted
are `api/domain/EventCalendarRules.cs`; one fault refuses the whole list:
- version 1, at least one calendar and one event; at most 20 calendars, 2,000 events, 120 month starts in a calendar
  and 40 dates for an event;
- a calendar id at most 50 characters, an event id 200, a name or title 300, a kind or a mark 20; none blank, ids and calendar
  names not repeated, and no control character, line separator or character that turns the direction of text (the
  zero-width joiners of Urdu and Persian are allowed);
- exactly one `printed` calendar is followed by default, and it has a month start; any other printed calendar may have
  no month start and no date;
- two month starts of a calendar, n Hijri months apart, are 29n to 30n days apart, so also not out of order;
- an event's mark may be left out; one the app does not know is accepted and shown as neutral;
- an event has dates, each of a listed calendar, none twice; with a date in a printed calendar it has a Hijri date.

## 6. Interfaces
- **Screens:** the card of today on Home (every signed-in member; `features/home/presentation/widgets/today_card.dart`);
  route `/calendar` (month, week, day and agenda, event detail, "My calendars"); a guest is invited to sign in.
- **API:** `GET /calendar` (`spec/api.yaml`; contract `spec/tests/calendar.hurl`).
- **Source:** `https://calendar.thestrongrope.com/events.json`, read by the worker at start and then hourly.
- **Events:** none.

## 7. Data
- `content.event_calendar`, one row: the last accepted list, when it was accepted, and when and why a read last
  failed. No personal data.
- On the device: the saved copy `event_calendar:<token>` (list, class times and meetings; removed at sign-out) and the choices
  `calendar_choices:<token>` (kept at sign-out, removed with the account). Neither is sent to the server.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| CAL-D1 | The list is one document in one row, sent as stored. | The swap is atomic and a withdrawn event is simply absent |
| CAL-D2 | A shifted date is the printed date moved, never counted again from the Hijri day. | Some calendars print a night occasion a day early |
| CAL-D3 | A shift is kept per calendar, year and month. | Two calendars can start one month a day apart |
| CAL-D4 | The defaults are in the published list, not in the app. | They change without a release |
| CAL-D5 | Whether an occasion is of celebration or mourning is an optional field of the published list, confirmed by a person at TSR. | The app never judges a title; a correction needs no release |
| CAL-D6 | The Day view's hours scroll by themselves, in at most 0.6 of the screen's height. | The heading and what lasts all day stay in sight while the hours open at the first entry |

## 9. Known limitations, gaps and open questions
- The published list gives no mark yet, so every occasion shows as neutral until TSR confirms them.
- Following an offered calendar does not make it the main one: where the main calendar gives no month start, a day
  still has no Hijri date until the member changes it in "My calendars".
- Home reads `GET /classes` twice: for its own list and for the calendar's saved copy.
- Choices exist only on the device: a reinstall or a new phone loses them.
- A class that runs past midnight is drawn whole on the day it starts, not on the next.
- After a shift, a neighbouring month can show 28 days until it is shifted too.
- A failed import is a log warning and a table row; nothing alerts anyone (`docs/operations.md`).
- A class not yet begun still shows its weekly times in earlier weeks.
- Removing over half the events or month starts at once is refused, so the source removes past ones in steps.
- A wrongly accepted, inflated list makes the corrected one fail that rule until an operator sets the stored list
  aside (`docs/operations.md`, "A wrong calendar list was accepted").
- The import has not run in the native image (lanes run no import): check after the first deploy.
