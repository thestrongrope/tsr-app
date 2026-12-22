# Plan v2: issue 407, phase 1 (CAL-R1 to CAL-R12, CAL-R31 to CAL-R42)

Spec: issue 407 with its amendment of 22 Dec 2026 (several calendars to follow, a personal moon-sighting shift, choices on the device only). This replaces the first plan. "The calendar's source" is the separate place that produces the public calendar page; its task (S) is tracked outside this repository.

## 1. Decisions

**D1 Owner: `content`** owns the published list: public, no member data, `Dependencies` stays empty. The members' choices never reach the server (D13).

**D2 Table `content.event_calendar`, one row (id 1).** Unchanged from the first plan.

| Column | Type | Meaning |
|---|---|---|
| `id` | int, key, not generated | always 1 |
| `document` | jsonb, null | the last accepted list, in the answer shape of D3 |
| `accepted_at` | timestamptz, null | last successful read, also when nothing changed |
| `last_failure_at` | timestamptz, null | |
| `last_failure_cause` | citext, max 200, null | fixed phrase only |

The import is failing when `last_failure_at > accepted_at`. One row makes the swap atomic; a withdrawn event is simply absent.

**D3 Route `GET /calendar`**, `.RequireMember(createsMember: true)`. No permission; 401 `{"detail": ...}`. The stored document is sent as it is, the same for every member:

```json
{"calendars":[
   {"id":"tsr","name":"TSR","kind":"tsr","followedByDefault":true,"monthStarts":[]},
   {"id":"example-one","name":"Example calendar one","kind":"printed","followedByDefault":true,
    "monthStarts":[{"year":1449,"month":1,"startsOn":"2027-06-06"}]},
   {"id":"example-two","name":"Example calendar two","kind":"printed","followedByDefault":false,
    "monthStarts":[{"year":1449,"month":1,"startsOn":"2027-06-07"}]}],
 "events":[
   {"id":"example-occasion-c","title":"Example occasion C","kind":"occasion","hijri":{"year":1449,"month":1,"day":10},
    "dates":[{"calendar":"example-one","date":"2027-06-15"},{"calendar":"example-two","date":"2027-06-16"}]},
   {"id":"example-quiz-a","title":"Example quiz A","kind":"quiz","hijri":null,
    "dates":[{"calendar":"tsr","date":"2027-06-20"}]}]}
```

- `dates` replaces the old `date` and `sources`; `calendars[].monthStarts` replaces the old top-level `monthStarts`. A calendar may appear twice in `dates` (an occasion printed on two days).
- `hijri` is always present and is null for an event with a fixed English date; the app then shows the main calendar's Hijri date for that day.
- The order of `calendars` is the order shown, and decides the fallback main calendar.
- Nothing accepted yet: 200 with two empty lists. No ETag or cache headers.

**D4 What the source publishes:** `https://calendar.thestrongrope.com/events.json`, the D3 shape plus `"version": 1` (nothing is live, so the number stays). Event and calendar `id`s are stored there, never derived from a name, date or title.

**D5 Import: worker `event-calendar-import`** (a `PeriodicWorker`): one tick at start, then hourly. It sends nothing outward.
- Fetch: a named `HttpClient`: 10 s timeout, 1 MB, no redirects, a generic `User-Agent`. `TSR_EVENT_CALENDAR_URL`: absent means the public address in code; empty means no call (test stacks and `db/tests/TestApi.cs`).
- The whole list is checked; one fault refuses all of it:
  - not `version` 1; no calendars or no events; over 2,000 events or over 20 calendars;
  - a calendar `id` or name blank or repeated, an `id` over 50 characters, a name over 300, a `kind` blank or over 20;
  - more than one `printed` calendar with `followedByDefault`, or that one without a month start (the TSR calendar is a default beside it);
  - (a `printed` calendar with few or no month starts, or no event date at all, is accepted: Imamia Jantri has almost none, and its dates pass);
  - within one calendar: over 120 month starts, a month outside 1-12, a repeated month start, or two month starts n Hijri months apart not 29n to 30n days apart (which also refuses a wrong order);
  - an event `id` blank, repeated or over 200 characters, a title blank or over 300, a `kind` blank or over 20, `dates` empty or over 40, a date naming a calendar not in the list, a repeated calendar and date pair;
  - in any id, name, title or kind: a control character, U+2028, U+2029, U+202A to U+202E or U+2066 to U+2069 (the zero-width joiners are allowed);
  - an event with a date in a `printed` calendar but `hijri` null; a Hijri month outside 1-12 or day outside 1-30.
  - An unknown event or calendar `kind` is accepted.
- CAL-R8: refused when `events * 2 < last` or, summed over all calendars, `monthStarts * 2 < last` (after 99 events, 49 is refused and 50 accepted). A refusal keeps the document, writes time and cause, and logs one warning.
- Tested without the network: the tick is called directly with a stub `HttpMessageHandler` and a fixed clock.

**D6 Hijri date and shown dates: pure Dart functions** in `hosts/app/lib/features/event_calendar/`.
- `HijriDate? hijriDateOf(DateTime day, List<HijriMonthStart> starts)` keeps its signature. Take the latest start on or before the day; day number = difference + 1. If the next Hijri month has a start, the month ends there; if not, show days 1 to 29 only. Never show a number over 30.
- `List<HijriMonthStart> shiftedStarts(calendar, shifts)` moves each shifted month's start by its -1 or +1. The month view passes `hijriDateOf` the **main** calendar's shifted starts and no other calendar's.
- `List<ShownEvent> shownEvents(events, calendars, choices)`: for each event and each date in a followed calendar, date shown = printed date + that calendar's shift for the event's Hijri year and month (0 when `hijri` is null or the calendar is not `printed`). **Never recompute a date from the Hijri day:** some calendars print a night occasion a day early, and that must survive. Merge entries of one event with the same shown date; each keeps its calendar names and printed dates.
- Count with `DateTime.utc(y, m, d)`: local midnights lose a day at clock changes.
- CAL-R6: show the event's own `hijri`; if the day has a Hijri date and it differs, add "Calendars can differ by a day".
- The screen says once that the Islamic day begins at the sunset before.

**D7 Class times: no server change.** `GET /classes` already gives `role` and `schedules`. They always show, whatever is followed.
- Keep `!cls.isManaging` (the server marks a class "managing" only when the caller neither teaches nor attends it).
- Pure function `classTimesBetween(classes, from, to, toPhone)`: match `schedule.day % 7` with `weekday % 7` (0 is Sunday); build the instant in the schedule's zone, with the `Asia/Kolkata` fallback of `_locationFor` in `scheduled_notification_service.dart`; pad the range a day each side.
- Trap: in this app `tz.local` is UTC, so `TZDateTime.toLocal()` gives UTC. Convert through `millisecondsSinceEpoch` to a plain `DateTime`. `toPhone` is injected for tests.

**D8 Offline copy: one per member**, key `event_calendar:<token>` in `cache_box`, through `SavedCopies` with `maxAge: null`.
- It holds `fetchedAt`, the list, and id, name and schedules of the shown classes.
- Refresh: show the saved copy, then fetch `/calendar` and `ClassesRepository.getEnrolledClasses(allowSaved: false)`. Save only when both succeed, so there is one honest "last updated". A 403 on classes means no classes. Any other failure keeps the saved copy on screen.
- When: on opening the screen, on pull-down, when the phone comes back online, and on resume after 1 hour.
- Sign-out: a new step in `clearPerUserLocalData`. Copy the `isCurrentOwner` guard of `calendar_repository.dart`, so a late answer is never saved for the next member.

**D9 Time zones:** an all-day event is a plain date and never passes through a zone. Only class times convert.

**D10 Widget: `table_calendar` 3.3.0** (Apache-2.0). It fits the locked `intl` 0.20.3; `kalender` and Syncfusion need `timezone` 0.11 (the app has 0.10.1). We draw the cell (English day, Hijri day, one icon per kind); the agenda is our own list. The builder checks its current docs first. Its `prioritizedBuilder` output is wrapped with `excludeSemantics: true`, so the selected day's list under the grid must carry the Hijri date and events as text. Scale `rowHeight` with text size. If neither can be done, hand-build the grid.

**D11 Entry point:** a Home tile "Calendar" for every signed-in member, above "My class alerts" and outside its `showMyClasses` condition. Route `/calendar`, name `eventCalendar`, outside the tabs. A guest opening the address sees `SignInInvite`.

**D12 CAL-R12:** nothing in `hosts/app/lib/features/calendar/` or `domains/notifications/` changes.

**D13 The choices: on the device only**, one JSON document per member in `settings_box`, key `calendar_choices:<token>`, written by a small `CalendarChoicesStore` (pattern: `RecentActionsStore`):

```json
{"followed":["tsr","example-one"],"main":"example-one",
 "shifts":[{"calendar":"example-one","year":1449,"month":1,"days":1}]}
```

- A shift is keyed by calendar, year and month, because two calendars can start one month a day apart: one shift for both would be wrong for one. `days` is -1 or 1; "as printed" removes the entry. It applies whenever its calendar is followed, main or not.
- **One rule on sign-out: preferences stay, private content goes.** `clearPerUserLocalData` does not touch this key, and its comment lists it under "Deliberately NOT cleared"; it runs for every sign-out. Only `_wipeAfterDeletion` in `auth_provider.dart` deletes the key, for the deleted member, with the token read before the session is cleared; a failure is added to `failed`.
- The key holds the token, and only the signed-in member's key is ever read, so the next member gets the default.
- A document that cannot be read counts as no choices. Ids no longer offered are ignored but kept.
- A reinstall or a new phone starts from the default (Android backup is off in the manifest; an iPhone restored from a backup may bring them back; do not rely on it). In the web app the choices belong to that browser.
- Rejected: a server table and routes (the owner's decision; later, opt-in).

**D14 Defaults live in the list, not in code.** With no saved choices: follow every calendar with `followedByDefault`; main is the first followed `printed` one in list order. The same fallback serves a main calendar that is gone. No printed calendar followed, or none of the followed ids offered any more: no Hijri dates in the first case, the default in the second. The first save writes the resolved default `followed` and `main` with the change, so a later change of the default does not reach that member.

**D15 The sheet "My calendars"**, opened from the calendar's app bar and from the name of the main calendar above the grid: a switch per calendar with the period its dates cover, worked out from the events ("1 Dec 2026 to 23 Dec 2026"; the last switch on cannot be turned off), the choice of main when two or more printed ones are followed, and per followed printed calendar its months with "a day earlier / as printed / a day later". Months listed: those with a start or an occasion, from the current one on, plus any already shifted. Each change is saved at once, offline too. One line says: "Kept on this device only. Another device, a new phone or a reinstall starts from the default." A shifted occasion shows "Printed 15 Jun, moved by you" in the agenda and detail, and the month header says "Moved by you", with undo.

**D16 Say when a calendar has nothing (CAL-R42).** Under the month grid and in the agenda's month: for each followed `printed` calendar with no shown date in that English month, "<name> has no dates for <month year>". In the selected day's panel, when `hijriDateOf` is null: "<main calendar> gives no Hijri date for this day"; where the printed starts do date the day and only the member's shift removed it, "You moved <month> <year> in <calendar>, so this day has no Hijri date"; or "Follow a printed calendar to see the Hijri date" when none is followed.

## 2. Not in phase 1, and the seams

Not built: alerts, personal events, admin screens, audiences, timed or regional events, two-day shifts, choices on the server, a `v_*` view, a today's-Hijri-date line on Home.

| Later need | Seam |
|---|---|
| Phase 2: an alert follows a corrected event or a shift (R15, R43) | event `id` plus calendar `id`; `shownEvents` gives the date; alerts are kept and set on the phone, where the shifts are |
| Phase 2: a withdrawn event cancels its alert | it is absent from the answer |
| Phase 2: personal events on the device | their own store, private content: cleared on a chosen sign-out (R45), not kept like the choices |
| Later: opt-in sync (R44) | the choices are one document per member, read and written in one class; it can go as it is to one table and two routes in `notifications`, which owns `/me/calendar*` and the erasure |
| Fuller Imamia Jantri data, another calendar, another default | the source publishes it; no release |
| Phase 3: staff and regional events | their own table, merged in the same route as events of a `tsr` calendar, or a further calendar |
| Phase 3: times, places, audience | new optional fields. The phase 1 app must ignore unknown fields, show an unknown event `kind` as "Event" and treat an unknown calendar `kind` like `tsr` |

## 3. Verification plan

Files: `EC` = `db/tests/EventCalendarImportTests.cs`; `HURL` = `domains/content/spec/tests/calendar.hurl`; Flutter tests in `hosts/app/test/features/event_calendar/`; `PATROL` = `hosts/app/integration_test/personas/persona_member_event_calendar_test.dart`.

| Requirement | Proof |
|---|---|
| R1 | Widget: month and agenda show both kinds, each with an icon and a text label; semantics test on the selected day's list. PATROL: Home tile, month, agenda, an event |
| R2 | HURL: every field. Widget: the detail shows title, kind, both dates and each offered calendar's date, followed or not; a quiz shows the main calendar's Hijri date and no calendar list |
| R3 | Unit: taught and attended kept, managed left out; days 0 and 7 are both Sunday |
| R4 | Unit `hijri_date_test.dart`: first day, last day, year change, across a clock change; with two calendars followed only the main one counts; changing main changes the number |
| R5 | Unit: before the first start, in an unknown month, day 30 with the next start unknown: null, also when another followed calendar has the start. Widget: English dates only, the occasion still there |
| R6 | Widget: an occasion printed a day early shows its own date and the sentence; a matching one does not |
| R7 | EC: a second list with a moved, an added and a withdrawn event replaces the first; `GET /calendar` answers it. Provider test with a fake clock: fetch on open and on resume after 1 hour |
| R8 | EC: 99 accepted, then none, 49, a 500, a timeout, broken JSON, one case per fault of D5: the 99 stay (and a printed calendar with no month start is accepted), cause and time recorded, one warning; 50 is accepted; half the month starts counted over all calendars |
| R9 | Repository test: yesterday's copy with yesterday's date; still there after 8 days offline, class times included. PATROL: open, `NetworkSwitch.goOffline()`, reopen |
| R10 | `local_data_cleaner_test.dart`: the copy is gone for every member. Repository test: an answer arriving after sign-out is not saved |
| R11 | Unit: 20:00 India on 5 Jan is 14:30 in London on 5 Jan; 01:00 India falls on the day before; an all-day event stays on its date |
| R12 | Existing `hosts/app/test/features/calendar/*`, `db/tests/TestCalendarTests.cs` and `tools/contract-calendar.sh` pass with no edit |
| R31 | HURL: `calendars` with every field. Widget: the sheet lists all, in order, by name |
| R32 | Unit: only followed calendars' events; class times stay. Widget: the last switch cannot be turned off. |
| R33 | Unit: no choices gives the default set; none of the followed ids offered gives the default; a first save that only shifts a month also writes the default `followed` and `main`. Widget: the main calendar's name shows |
| R34 | Unit: main chosen; main unfollowed or withdrawn falls to the first followed printed one; none printed gives no Hijri dates |
| R35 | Unit: same date once with two names; a day apart twice, each with its name |
| R36 | Unit: +1 and -1 move the start and that month's occasions; a night-before occasion stays a day early after the shift; other months, the other calendar, a quiz and class times stay; two calendars meet on one date after a shift; changing main leaves the shift on its own calendar; never day 31 |
| R37 | Widget: printed date and "moved by you" in agenda, detail and header; undo restores. PATROL: shift a month, see the occasion move, undo |
| R38 | Store test: choices survive a restart and apply offline; another member's token reads the default; no request carries them |
| R39 | `local_data_cleaner_test.dart`: after the sign-out clean-up the choices key is still there while the saved copy is gone; the same member reads them again |
| R40 | Auth provider test: the deletion wipe removes the deleted member's choices and no other member's |
| R41 | Widget: the sentence is on "My calendars" |
| R42 | Widget: a followed calendar with no dates in the month is named, one with dates is not; a day with no Hijri date names the main calendar; a calendar with one occasion and no month start works as the only and main one |
| Route | HURL: 401 without sign-in, 200 for a plain member. EC: empty lists before the first import |

Standard gates: .NET build with zero warnings, unit and db tests, Hurl on a lane, `flutter analyze`, `flutter test`.

## 4. Tasks

- [x] **T1 Freeze the first contract.** Superseded in part by T1b; the route, its access rule and the glossary's event terms stand.
- [x] **T1b Change the contract.** `domains/content/spec/api.yaml` (`EventCalendarResponse`, new `Calendar` and `EventDate`; `CalendarSource` goes), `glossary.md` (printed calendar, TSR calendar, main calendar, shift), and `calendar.sample.json` rewritten: two printed calendars a day apart on one occasion and equal on another, a third with one occasion and no month start, a month with no start, an occasion printed a day early, a quiz with `hijri` null, an unknown kind. Done: valid JSON that agrees with `api.yaml` and passes every rule of D5.

After T1b, **T2, T3 and S run in parallel**; they share no files.

- [x] **T2 Server: the list.**
  - **Changes:** the records in `domain/EventCalendar.cs`, `domain/ContentJson.cs` and its test; the rules in `domain/EventCalendarRules.cs` (D5); in `domain/EventCalendarImport.cs` the count query of `ShrunkAsync` (month starts now sit inside each calendar) and the document built in `TickAsync`; the empty answer in `features/calendar/Calendar.cs`; `EC`, `calendar.hurl` and its SQL fixture.
  - **Stays:** the table and migration, worker, fetch and its limits, failure handling, route and access rule, gateway line, `WorkerModeTests.cs`, `ContentPoolTests.cs`, `TestApi.cs`, the empty URL in `docker-compose.test.yml` and `tools/test-stack.sh`.
  - Done: the R7, R8, R31 and route rows pass, Hurl passes on a lane.
- [x] **T3 App logic, no screen** (restart on the new shape). `hosts/app/lib/features/event_calendar/`: models, `hijri_date.dart`, `class_times.dart`, `shown_events.dart`, `calendar_choices_store.dart`, repository, provider; a step and a comment in `lib/core/services/local_data_cleaner.dart` and its test; the deletion step in `lib/features/auth/providers/auth_provider.dart`. The work on class times and `hijriDateOf` carries over; models, repository and provider change. Done: the unit, repository and provider tests of R3 to R7, R9 to R11, R32 to R36 and R38 to R40 pass.
- [x] **T4 The screens** (after T3). `table_calendar` in `hosts/app/pubspec.yaml` and the lock file; calendar, agenda, event detail and "My calendars". Done: the widget tests of R1, R2, R5, R6, R31 to R33, R37, R41 and R42 pass, also at large text size.
- [x] **T5 Entry, journey, documents** (after T2 and T4). `route_config.dart`, `app_router.dart`, `home_screen.dart`; the Patrol journey, its SQL fixture and `tools/patrol-lane.sh`; `domains/content/capabilities/event-calendar.md`, `domains/content/CLAUDE.md`, `docs/deployment.md`, `docs/operations.md`, `docs/testing.md`. Done: the journey passes on a persona lane and every requirement links to a test.
- [ ] **S The calendar's source publishes `events.json`** (outside this repository). Everything above can finish before it, against the sample.
  - **Needed for phase 1.** Code: calendar and event ids that are stored; dates per calendar; month starts per calendar, worked out from the occasions where they agree; TSR events under the TSR calendar; all three printed calendars, Imamia Jantri with the 7 occasions it has. A person: check those month starts (about 12 each for Jaffery Foundation and Anjuman-e-Hussainy Chennai, 2 for Imamia Jantri) against the printed copies, and settle Ramadan 1448 for Anjuman-e-Hussainy Chennai (four occasions imply 9 Feb 2027, two night occasions imply 8 Feb). A month nobody checked is left out.
  - **Would improve it.** Fuller Imamia Jantri data: a source for its 2027 dates is not known yet. Copy the missing starts from the printed calendars: Rabi' al-Thani 1449 for the other two, Jumada al-Awwal 1449 for Jaffery Foundation (without them its followers see no Hijri dates from 2 Sep to 31 Oct 2027).

**Release order:** S is live; the server release is deployed; only then the owner adds `event-calendar-import` to `TSR_WORKERS`; check `GET /calendar`; then the app build.

## 5. Risks

- Adding the worker name to `TSR_WORKERS` before the server release that knows it stops the whole workers container, push included.
- A month start worked out from one occasion can be a day off if that occasion is printed for the night before; hence the check by a person.
- Imamia Jantri is the only one with occasions in December 2026 and has none in 2027: a member who follows only it sees the CAL-R42 sentence every month.
- Choices exist only on the device: a reinstall loses them, and the member is told (CAL-R41).
- After a shift, a neighbouring month can show 28 days until the member shifts it too; accepted in the spec.
- Year-end: removing over half the events at once is refused; the source must keep past events or remove them in steps.
- Taking a calendar out of the list removes it for its followers; those who followed nothing else fall back to the default.
- "Where an operator sees it" is a log warning and a table row; nothing alerts anyone.
- `startedOn` is not used, so a class not yet begun shows its weekly times in earlier weeks.
- Not verified at plan time: `table_calendar` in this app; whether `markerBuilder` output reaches screen readers; the import in the native image (lanes run no import; check after the deploy).
