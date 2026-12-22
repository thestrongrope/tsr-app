# Plan: issue 407, phase 1 (CAL-R1 to CAL-R12)

Spec: issue 407. This plan becomes the draft PR description. "The calendar's source" is the separate place that produces the public calendar page; its task (S) is tracked outside this repository.

## 1. Decisions

**D1 Owner: `content`.** The list is published public content with no member data, and `content` already runs a "copy a published set, keep the last good one" worker. `Dependencies` stays empty.

**D2 One table, `content.event_calendar`, one row (id 1).**

| Column | Type | Meaning |
|---|---|---|
| `id` | int, key, not generated | always 1 |
| `document` | jsonb, null | the last accepted list, in the answer shape of D3 |
| `accepted_at` | timestamptz, null | last successful read, also when nothing changed |
| `last_failure_at` | timestamptz, null | |
| `last_failure_cause` | citext, max 200, null | fixed phrase only |

- The import is failing when `last_failure_at > accepted_at`.
- One row makes the swap atomic, and a withdrawn event is simply absent. `assessment.quiz_state` is the jsonb precedent.
- Rejected: rows for events and month starts plus a state table (3 tables, a mapping layer, a reader could mix two versions). Nothing in phase 1 queries a single event.

**D3 One route: `GET /calendar`**, `.RequireMember(createsMember: true)` like `GET /holy-quran`. No permission; 401 `{"detail": ...}`. The stored document is sent as it is:

```json
{"monthStarts":[{"year":1448,"month":7,"startsOn":"2026-12-11"}],
 "events":[{"id":"example-occasion-1448","title":"Example occasion","kind":"occasion","date":"2026-12-23",
   "hijri":{"year":1448,"month":7,"day":13},
   "sources":[{"name":"Example calendar","dates":["2026-12-23"]}]}]}
```

- Nothing accepted yet: 200 with two empty lists. No ETag or cache headers (about 100 events, fetched only when the calendar opens).

**D4 What the source publishes:** `https://calendar.thestrongrope.com/events.json`, the D3 shape plus `"version": 1`. `id` is stored in the source, never derived from date or title (title plus Hijri year is not unique). `sources` holds full names and is `[]` for a quiz. Hijri dates are numbers.

**D5 Import: worker `event-calendar-import`** (a `PeriodicWorker`): one tick at start, then hourly. It sends nothing outward.
- Fetch: a named `HttpClient` set up like `YouTubeFeed`: 10 s timeout, 1 MB, no redirects, a generic `User-Agent`. Setting `TSR_EVENT_CALENDAR_URL`: absent means the public address in code; empty means no call (test stacks and `db/tests/TestApi.cs`).
- Check the whole list; one fault refuses all of it. Refused when: not `version` 1, or a list missing or empty; over 2,000 events, or a blank or repeated `id`; a title blank or over 300 characters, a kind blank or over 20, an invalid date; a Hijri month outside 1-12 or day outside 1-30; a month start repeated, or two consecutive published months not 29 or 30 days apart. An unknown `kind` is accepted.
- CAL-R8: refused when `events * 2 < last` or `monthStarts * 2 < last`, counted from the stored document (after 99, 49 is refused and 50 accepted). A refusal keeps the document, writes time and cause, and logs one warning.
- Withdrawn event: absent from the next accepted list, so absent from the next answer.
- Tested without the network: the tick is called directly with a stub `HttpMessageHandler` (pattern: `db/tests/YouTubeFeedTests.cs`) and a fixed clock.

**D6 Hijri date: a pure Dart function**, `HijriDate? hijriDateOf(DateTime day, List<HijriMonthStart> starts)`, in `hosts/app/lib/features/event_calendar/hijri_date.dart`.
- Take the latest start on or before the day; day number = difference + 1.
- If the next Hijri month's start is published, that month ends there. If not, show days 1 to 29 only (whether day 30 exists is unknown, CAL-R5).
- Count with `DateTime.utc(y, m, d)`: local midnights lose a day at clock changes.
- CAL-R6: always show the event's own `hijri`. If the day has a computed date and it differs, add "Calendars differ by a day".
- The screen says once that the Islamic day begins at the sunset before.

**D7 Class times: no server change.** `GET /classes` already gives `role` and `schedules`.
- Keep `!cls.isManaging` (the server marks a class "managing" only when the caller neither teaches nor attends it).
- Pure function `classTimesBetween(classes, from, to, toPhone)`: match `schedule.day % 7` with `weekday % 7` (0 is Sunday); build the instant in the schedule's zone, with the `Asia/Kolkata` fallback of `_locationFor` in `scheduled_notification_service.dart`; pad the range a day each side, because the date can shift.
- Trap: in this app `tz.local` is UTC, so `TZDateTime.toLocal()` gives UTC. Convert through `millisecondsSinceEpoch` to a plain `DateTime`. `toPhone` is injected for tests.

**D8 Offline copy: one per member**, key `event_calendar:<token>` in `cache_box`, through `SavedCopies` with `maxAge: null`.
- It holds `fetchedAt`, the server answer, and id, name and schedules of the shown classes (the class list's own copy expires after 7 days; `SavedCopies.read` does not return the save time).
- Refresh: show the saved copy, then fetch `/calendar` and `ClassesRepository.getEnrolledClasses(allowSaved: false)`. Save only when both succeed, so there is one honest "last updated". A 403 on classes means no classes. Any other failure keeps the saved copy on screen.
- When: on opening the screen, on pull-down, when the phone comes back online, and on resume after 1 hour (worker hour + app hour + 5 minutes of source caching stays near 2 hours, CAL-R7).
- Sign-out: a new step in `clearPerUserLocalData`. Copy the `isCurrentOwner` guard of `calendar_repository.dart`, so a late answer is never saved for the next member.

**D9 Time zones:** an all-day event is a plain date and never passes through a zone. Only class times convert.

**D10 Widget: `table_calendar` 3.3.0** (Apache-2.0). It fits the locked `intl` 0.20.3; `kalender` and Syncfusion need `timezone` 0.11 (the app has 0.10.1). It supplies month paging and layout; we draw the cell (English day, Hijri day, one icon per kind); the agenda is our own list. The builder checks its current docs first. Its docs say `prioritizedBuilder` output is wrapped with `excludeSemantics: true`, so the selected day's list under the grid must carry the Hijri date and events as text. Scale `rowHeight` with text size. If neither can be done, hand-build the grid.

**D11 Entry point:** a Home tile "Calendar" for every signed-in member, above "My class alerts" and outside its `showMyClasses` condition. Route `/calendar`, name `eventCalendar`, outside the tabs. A guest opening the address sees `SignInInvite`.

**D12 CAL-R12:** nothing in `hosts/app/lib/features/calendar/` or `domains/notifications/` changes.

## 2. Not in phase 1, and the seams

Not built: alerts, personal events, admin screens, audiences, timed or regional events, a published `v_*` view, a today's-Hijri-date line on Home.

| Later need | Seam |
|---|---|
| Phase 2: an alert follows a corrected event | the stored `id`; `notifications` keys alerts by it, with no cross-domain foreign key |
| Phase 2: a withdrawn event cancels its alert | it is absent from the answer |
| Phase 3: staff events | their own table, merged in the same route; the import only replaces its own document |
| Phase 3: times, places, audience | new optional fields; audience filtered on the server. The phase 1 app must ignore unknown fields and show an unknown `kind` as "Event" |

## 3. Verification plan

Files: `EC` = `db/tests/EventCalendarImportTests.cs`; `HURL` = `domains/content/spec/tests/calendar.hurl`; Flutter tests in `hosts/app/test/features/event_calendar/`; `PATROL` = `hosts/app/integration_test/personas/persona_member_event_calendar_test.dart`.

| Requirement | Proof |
|---|---|
| R1 | Widget: month and agenda show both kinds; each has an icon and a text label; semantics test on the selected day's list. PATROL: Home tile, month, agenda, an event |
| R2 | HURL: every field. Widget: the detail shows title, kind, both dates and each source's date; a quiz shows no sources |
| R3 | Unit: taught and attended kept, managed left out; days 0 and 7 are both Sunday |
| R4 | Unit `hijri_date_test.dart`: first day, last day, year change, across a clock change |
| R5 | Unit: before the first start, in an unpublished month, day 30 with the next start unknown: null. Widget: English dates only |
| R6 | Widget: an occasion whose date is off by one shows its own date and the sentence; a matching one does not |
| R7 | EC: a second list with a moved, an added and a withdrawn event replaces the first; `GET /calendar` answers it. Provider test with a fake clock: fetch on open and on resume after 1 hour. Unit: Hijri dates shift a day and the occasion shows once |
| R8 | EC: 99 accepted, then none, 49, a 500, a timeout, broken JSON, a repeated id: the 99 stay, cause and time recorded, one warning; 50 is accepted; a later success sets `accepted_at` after the failure |
| R9 | Repository test: yesterday's copy with yesterday's date; still there after 8 days offline, class times included. PATROL: open, `NetworkSwitch.goOffline()`, reopen |
| R10 | `local_data_cleaner_test.dart`: the copy is gone, for every member. Repository test: an answer arriving after sign-out is not saved |
| R11 | Unit: 20:00 India on 5 Jan is 14:30 in London on 5 Jan; 01:00 India falls on the day before; an all-day event on 5 Jan stays there |
| R12 | Existing `hosts/app/test/features/calendar/*`, `db/tests/TestCalendarTests.cs` and `tools/contract-calendar.sh` pass with no edit |
| Route | HURL: 401 without sign-in, 200 for a plain member. EC: empty lists before the first import |

Standard gates: .NET build with zero warnings, unit and db tests, Hurl on a lane, `flutter analyze`, `flutter test`.

## 4. Tasks

- [x] **T1 Freeze the contract.** `domains/content/spec/api.yaml`, `glossary.md`, and an invented sample `domains/content/spec/calendar.sample.json` that both test suites read (a month with no start, an off-by-one occasion, a quiz, an unknown kind). Done: valid JSON that agrees with `api.yaml`.

T2, T3 and S then run in parallel; they share no files.

- [ ] **T2 Server: table, import, route.** `domains/content/api/`: `ContentContext.cs`, a new migration, `ContentModule.cs`, `domain/ContentJson.cs` and its test, `domain/EventCalendarImport.cs`, `workers/EventCalendarWorker.cs`, `features/calendar/Calendar.cs`; `hosts/gateway/default.conf`, `docs/specs/initial-build/operations.csv`; `hosts/api/tests/WorkerModeTests.cs`; `db/tests/` (new `EC`, `TestApi.cs`, `SchemaPhaseTests.cs`, `ContentPoolTests.cs`); `docker-compose.test.yml` and the lane override in `tools/test-stack.sh` (empty URL); `calendar.hurl`, a SQL fixture and its loading (reuse `tools/contract-edge.sh`). Done: the R7, R8 and route rows pass, Hurl passes on a lane.
- [ ] **T3 App logic, no screen.** New `hosts/app/lib/features/event_calendar/`: models, `hijri_date.dart`, `class_times.dart`, repository, provider; a step in `lib/core/services/local_data_cleaner.dart` and its test. Done: the unit and repository tests of R3 to R7 and R9 to R11 pass.
- [ ] **T4 The screen** (after T3). `table_calendar` in `hosts/app/pubspec.yaml` and the lock file; screen, agenda and event detail in the T3 folder. Done: the widget tests of R1, R2, R5 and R6 pass, also at large text size.
- [ ] **T5 Entry, journey, documents** (after T2 and T4). `route_config.dart`, `app_router.dart`, `home_screen.dart`; the Patrol journey, its SQL fixture and `tools/patrol-lane.sh`; `domains/content/capabilities/event-calendar.md`, `domains/content/CLAUDE.md`, `docs/deployment.md`, `docs/operations.md`, `docs/testing.md`. Done: the journey passes on a persona lane and every requirement links to a test.
- [ ] **S The calendar's source publishes `events.json`** (outside this repository). Everything above can finish before it, against the sample.

**Release order:** S is live; the server release is deployed; only then the owner adds `event-calendar-import` to `TSR_WORKERS`; check `GET /calendar`; then the app build.

## 5. Risks

- Adding the worker name to `TSR_WORKERS` before the server release that knows it stops the whole workers container, push included.
- Month starts need a person's decision before release (some months have no occasion to infer from; one month has two candidate first days).
- Year-end: removing over half the events at once is refused; the source must keep past events or remove them in steps.
- "Where an operator sees it" is a log warning and a table row; nothing alerts anyone.
- `startedOn` is not used, so a class not yet begun shows its weekly times in earlier weeks.
- Not verified at plan time: `table_calendar` in this app; whether `markerBuilder` output reaches screen readers; the import in the native image (lanes run no import; check after the deploy).
