# Team meetings

Owner domain: `access` · Status: partial (issue 200, release 3: part A, the meetings, and part B, the rhythm and the report of overdue teams and groups; not released)

## 1. Purpose
A team or a group schedules its meetings, members see when and where the next one is, and whoever runs it records who came and what was agreed. HR sets how often each should meet and sees which are overdue.

## 2. Actors and scope
- **Actors:** a team's coordinators and data administrators; a group's lead; the person named to lead a group's meeting; anybody invited.
- **In scope:** scheduling once or repeated, changing, cancelling, guests, recording and correcting, the caller's own meetings, their screens and their place in the calendar, closing a team or group, account deletion; the rhythm, the report of overdue teams and groups and the shares of attendance.
- **Out of scope:** reminders, action points, and reading another team's minutes from the report.

## 3. Requirements (current behaviour)
DB = `db/tests/MeetingsTests*.cs`, unit = `domains/access/api/domain/MeetingRights.Tests.cs` and `Repeats.Tests.cs`, Hurl = `domains/access/spec/tests/meetings.hurl`; W = `hosts/app/test/features/meetings/`; CW = `hosts/app/test/features/event_calendar/meetings_in_calendar_test.dart`; Patrol = `hosts/app/integration_test/personas/persona_coordinator_meetings_test.dart` (written, not yet run); each test carries the id `TC-<requirement>`. The requirement numbers are those of issue 200.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| TEAM-R21 | WHEN a coordinator or data administrator, or a group's lead, schedules a meeting THE system SHALL record its date, time, time zone, length, place, link, agenda and who leads it, and show it to those invited: a team's present members, or a group's lead, coordinators and their stand-ins | One place to look | Must | Test: DB, Hurl `R21` |
| TEAM-R22 | WHERE a meeting repeats (weekly, fortnightly or monthly on the same weekday of the month) THE system SHALL write each date to the end date, at the same local time across a change of the clocks; the end is at most a year after the first date and a year from today | Set once | Should | Test: unit, DB `R22` |
| TEAM-R23 | The system SHALL let the scheduler add to or take off one planned meeting's list, a guest of either side included, by the whole member number, showing the name only | A meeting is not always the whole team | Must | Test: DB `R23`, Hurl `R21` |
| TEAM-R24 | WHEN a meeting that has begun is recorded THE system SHALL keep the minutes and each mark: present, absent or excused | What happened | Must | Test: DB, Hurl `R24` |
| TEAM-R25 | WHEN a meeting is cancelled THE system SHALL keep it with its reason and refuse to record it | It is not a held meeting | Must | Test: DB, Hurl `R25` |
| TEAM-R26 | IF a member later leaves the team THEN the system SHALL leave a recorded meeting's attendance unchanged | The past stays true | Must | Test: DB `R26` |
| TEAM-R27 | IF anybody else tries to schedule, change, cancel or record a team's meeting THEN the system SHALL refuse | The team runs its own meetings | Must | Test: unit, DB, Hurl `R27` |
| TEAM-R28 | The system SHALL give the caller the meetings they are invited to, or may change or record, between two days at most 100 apart, each with its instant and its zone | The app shows each in the member's own time | Must | Test: DB `R28` |
| TEAM-R38 | The system SHALL show a meeting, its minutes included, only to the present members of its team or people of its group, to those invited to it and to those who may record it; to anybody else it reads as an unknown one | Minutes are the team's | Must | Test: unit, DB `R38` |
| TEAM-R40 | WHEN an account deletion is completed THE system SHALL delete the person's rows in every meeting's list and record of changes and clear them as its leader and from whom others stood in for; the meetings stand | Erasure; a name typed into minutes stays | Must | Test: DB `R40` |
| TEAM-R54 | The system SHALL let only a group's lead schedule and change its meetings, and the lead and the person named to lead one meeting record or cancel it (the rest of a repeat: the lead only). Once recorded, whoever led it corrects it only while still of the open group | A meeting is not lost when the lead is away | Must | Test: unit, DB `R54` |
| TEAM-R55 | IF a group has no lead THEN the system SHALL refuse a meeting for it and say that HR must name one | Nobody could run it | Must | Test: DB `R55` |
| TEAM-R56 | WHEN somebody joins or leaves a team or group THE system SHALL show it in its planned meetings and leave held and cancelled ones | No list to keep by hand | Must | Test: DB `R56` |
| TEAM-R57 | WHERE a meeting repeats THE system SHALL change or cancel one date, or that date and all planned ones after it; a new date moves each by the same number of days, and a new leader must be invited to each | One holiday does not undo a repeat | Must | Test: DB `R57` |
| TEAM-R58 | WHEN a team or group is closed THE system SHALL cancel its coming meetings, with who was invited, and keep the past ones | Nothing of a closed team stays due | Must | Test: DB `R58` |
| TEAM-R59 | IF a meeting's start has not come THEN the system SHALL refuse to record it | Nothing has happened yet | Must | Test: DB `R59` |
| TEAM-R60 | WHEN a meeting is entered with a past date THE system SHALL let it be recorded | Not every meeting is scheduled | Must | Test: DB `R60` |
| TEAM-R61 | WHEN the minutes or marks of a held meeting are corrected THE system SHALL keep the old ones with who and when | Accountability | Must | Test: DB `R61` |
| TEAM-R62 | WHEN somebody came uninvited THE system SHALL let them be recorded as present | The record is of who came | Must | Test: DB `R62` |
| TEAM-R63 | WHEN a stand-in is present and their coordinator is not THE system SHALL show the coordinator as represented | Somebody came for them | Must | Test: DB `R63` |
| TEAM-R64 | The system SHALL hold a row about a person only for the meetings they were invited to or came to | A share of attendance counts only those | Must | Test: DB `R64` |
| TEAM-R65 | IF somebody invited was not marked THEN the system SHALL show them as not marked, never as absent | Silence is not absence | Must | Test: DB `R65` |
| TEAM-R69 | WHEN a meeting is past its end and neither recorded nor cancelled THE system SHALL mark it as waiting for those who may record it | It is not forgotten | Must | Test: DB `R69` |
| TEAM-R70 | The system SHALL show in a member's calendar every meeting they are invited to, in the month, week, day (at its time and length) and agenda views and on Home's card of today, with its own icon and the word "Meeting", in a neutral colour | One calendar, and green and black stay for occasions | Must | Test: CW `R70`, `hosts/app/test/features/home/today_card_test.dart` `TC-R70-01`; Patrol |
| TEAM-R71 | WHEN a member taps a meeting in the calendar or on Home THE system SHALL open it: time, place or link, agenda and people | One tap to what is needed | Must | Test: CW `R71` |
| TEAM-R75 | WHEN a meeting is cancelled THE system SHALL keep it in the calendar and lists, struck through and said as cancelled | Not removed unseen | Must | Test: CW `R75`, W `meeting_screen_test.dart` `R75` |
| TEAM-R76 | WHILE the phone is offline THE system SHALL show the meetings of the calendar last saved (40 days back to 59 ahead of that fetch), and SHALL remove them from the phone at sign-out | Opens offline; shared phones | Must | Test: CW `R76` |

### The rhythm and the report (part B)
R = `db/tests/MeetingReportTests.cs`, RU = `domains/access/api/domain/MeetingReport.Tests.cs`, RH = `domains/access/spec/tests/admin-meetings-report.hurl`, CM = `db/tests/ConnectorMeetingTests.cs`; AW = `hosts/app/test/features/meetings/meeting_report_test.dart`; AP = `hosts/app/integration_test/personas/persona_super_admin_meetings_report_test.dart` (written, not yet run).

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| TEAM-R20 | WHEN HR sets how often a team or group should meet THE system SHALL record weekly, fortnightly, monthly, when needed or does not meet, with who and when; the same again SHALL change nothing | The measure of the report | Must | Test: R, RH, AW `R20`; AP |
| TEAM-R29 | WHEN HR opens the meetings report THE system SHALL show for each team and group of their side the last meeting held, the next planned, how many wait to be recorded and whether it is overdue, the longest overdue first | Where to act | Must | Test: R, RU, RH, AW `R29` |
| TEAM-R30 | The system SHALL show those marked "does not meet" or "when needed" apart, never as overdue, and SHALL NOT leave them out | Nothing goes unseen | Must | Test: R, RU, RH, AW `R30` |
| TEAM-R31 | WHEN HR, a team's coordinator or a group's lead opens attendance THE system SHALL show each person's share of the held meetings of the last 12 months they were invited to, excused ones left out | Who comes | Must | Test: R, RU, RH, AW `R31` |
| TEAM-R39 | The system SHALL show HR whether each meeting was held, who came to each held one (by name, with their mark, represented and uninvited) and each person's share, and SHALL NOT put minutes, agenda, place or link in any answer of the report | Minutes are the team's | Must | Test: R, RH, CM, AW `R39` |
| TEAM-R63 | WHERE a coordinator was not present and their stand-in was THE system SHALL count them as present and say how often that was | The place was filled | Must | Test: R, RU `R63` |
| TEAM-R64 | The system SHALL count for a person only the meetings they were invited to | Joining late is not absence | Must | Test: R, RU `R64` |
| TEAM-R65 | IF an invited person has no mark THEN the system SHALL count them as not marked, outside the share, and not absent | Nothing is guessed | Must | Test: R, RU `R65` |
| TEAM-R66 | The system SHALL call a rhythm overdue after more than 10 days (weekly), 17 (fortnightly) or 35 (monthly) without a held meeting, counted from the last held one or, before the first, from the day the rhythm was set | A few days to record it | Must | Test: RU `R66` |
| TEAM-R67 | WHERE the last meeting was cancelled THE system SHALL show that and its reason beside the overdue mark | Says why | Must | Test: R `R67` |
| TEAM-R68 | The system SHALL show a team or group with no rhythm as "not set", apart | Not overdue by default | Must | Test: R, RH, AW `R68` |
| TEAM-R83 | WHERE a person may manage teams THE system SHALL give their connected AI app the report and the attendance they see in TSR, without minutes, agenda, place or link | The same in both places | Must | Test: CM `R83` (`connector.md`) |
| TEAM-R84 | WHERE a super admin has allowed changes THE system SHALL let them set rhythms through their AI app, shown first and made after a yes | Set many at once | Should | Test: CM `R84` (`connector.md`) |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| MEET-Q1 | Security | No member number leaves the server but to those who may record that meeting | Who runs a meeting is not HR | Must | Test: DB `R38` |
| MEET-Q2 | Security | At most 20 numbers a minute, and 100 a day, are turned into names for one member: look up, add by hand and each uninvited person of a record | The membership cannot be browsed | Must | Test: DB `R23`; unit `MeetingLookups.Tests.cs` |
| MEET-Q4 | Security | Who has no part in a meeting, team or group is refused before any lock is taken | A flood of refused calls must not hold up others | Must | Test: DB `R27_02` |
| MEET-Q3 | Reliability | A deletion, a closing and a recording at once end without a deadlock and leave no row about the deleted person | Data stays sound | Must | Test: DB `R40` |

## 5. Rules and permissions
- The report: `teams:manage` for its side; the attendance of one team or group also for its coordinator or lead. Anybody else gets 404 for one and 403 for the whole report. Names only, no member numbers.
- Scheduling and recording need no permission: the position in the team, or the group's lead, is read in the transaction of the write (`api/domain/MeetingRights.cs`).
- Limits: length 5 to 720 minutes; place 200, link 500 (http or https), agenda 4,000, reason 500, minutes 20,000 characters; a date from 2000 to a year from today.

## 6. Interfaces
- **Screens** (`hosts/app/lib/features/meetings/`; buttons show only where the answer allows them):
  - "My teams": for each team and group the meetings waiting to be recorded (from the last 60 days) and the next four coming (within 39 days), and "Schedule a meeting" where `can_schedule`.
  - A meeting: time in the phone's zone, length, place, link, agenda, who leads, people with their marks, minutes; change, cancel with a reason, record, add a person by member number (the name shows first) or take one off.
  - The form: date, time, length, place, link, agenda and, for a new one, a repeat with its end. A new meeting is set in the phone's zone; a change keeps the meeting's own zone and sends only what changed. Who leads is chosen when changing. A repeat asks "This one" or "This and all after it".
  - Recording: one tap marks present, absent or excused (a second tap clears), people who came uninvited are added by number, then the minutes. What was typed stays when saving fails. The same page corrects a held meeting.
  - Calendar and Home's card of today (`features/event_calendar/`). A server without meetings (404) shows none and everything else works.
  - Manage, People, "Teams", tab "Meetings": overdue, then on time, then the others; one opens its attendance and meetings, and a held meeting opens to its people by mark. "Should meet" with "Change" on a team's and a group's page. "Attendance" in "My teams" for a team's coordinator and a group's lead.
- **Report API:** `GET /admin/meetings/report` and `/admin/meetings/report/{teams or groups}/{id}`; the rhythm is `rhythm` of `PATCH /admin/teams/{id}` and `PATCH /admin/team-groups/{id}`; contract tests in `spec/tests/admin-meetings-report.hurl`. Read for the connector by `MeetingReports` (`api/MeetingReports.cs`), which the routes use too.
- **API:** the nine `/me/meetings` routes and `can_schedule` on `GET /me/teams`; shapes and refusals in `spec/api.yaml`, contract tests in `spec/tests/meetings.hurl` (run by `tools/contract-grants.sh test`).
- **Events:** none. Nobody is notified.

## 7. Data
`access.teams` and `access.team_groups` hold `rhythm` and `rhythm_set_at`; overdue is worked out at each read and stored nowhere. `access.meetings` (one row per date; `series` joins a repeat), `access.meeting_people` and `access.meeting_changes`. They hold member numbers and user ids, no name; names are read from `membership.v_members`. A planned meeting's list is worked out at each read and stored only as the hand changes; it is written down when the meeting is recorded or cancelled. Kept without a limit; on account deletion: TEAM-R40. Every row with a member number blocks the link of an extra student's account (`v_link_blockers`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| MEET-D1 | A repeat writes its dates at once | No worker has to make the next one |
| MEET-D2 | Minutes are free text | Action points are a later release |
| MEET-D3 | A meeting of a closed team or group is read only | Nobody holds the position that records it |
| MEET-D4 | A repeating meeting does not set the rhythm | What is planned and what should be are two things |

## 9. Known limitations, gaps and open questions
- Somebody recorded as having come uninvited reads that meeting, its minutes included.
- Minutes that were corrected stay in the record of changes, with any name typed into them, after that person's account is deleted.
- **Not built:** reminders.
- A rhythm cannot be taken back to "not set".
- A meeting held but not recorded looks like none; the report says how many wait.
- A repeat's rule is not kept: its end cannot be extended, only a new repeat made.
- A planned meeting already past, of a team closed since, stays planned and is seen by nobody but a guest.
- Who leads a meeting is chosen from the people of that meeting, so only after it is scheduled.
- A held meeting is reached from the calendar, not from "My teams".
- A meeting waiting to be recorded for more than 60 days leaves "My teams"; the calendar keeps it for those invited.
- Offline, a month outside the saved days shows only the meetings saved.
