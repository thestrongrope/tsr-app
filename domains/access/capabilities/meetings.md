# Team meetings

Owner domain: `access` · Status: partial (issue 200, release 3 part A, server side: the routes; no screens yet, and no report of overdue teams and groups)

## 1. Purpose
A team or a group schedules its meetings, members see when and where the next one is, and whoever runs it records who came and what was agreed.

## 2. Actors and scope
- **Actors:** a team's coordinators and data administrators; a group's lead; the person named to lead a group's meeting; anybody invited.
- **In scope:** scheduling once or repeated, changing, cancelling, guests, recording and correcting, the caller's own meetings, closing a team or group, account deletion.
- **Out of scope:** reminders, the calendar and other screens, action points, how often a team should meet and the report of overdue ones, HR's and the super admin's view.

## 3. Requirements (current behaviour)
DB = `db/tests/MeetingsTests*.cs`, unit = `domains/access/api/domain/MeetingRights.Tests.cs` and `Repeats.Tests.cs`, Hurl = `domains/access/spec/tests/meetings.hurl`; each test carries the id `TC-<requirement>`. The requirement numbers are those of issue 200.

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
| TEAM-R54 | The system SHALL let only a group's lead schedule and change its meetings, and the lead and the person named to lead one meeting record or cancel it (the rest of a repeat: the lead only) | A meeting is not lost when the lead is away | Must | Test: unit, DB `R54` |
| TEAM-R55 | IF a group has no lead THEN the system SHALL refuse a meeting for it and say that HR must name one | Nobody could run it | Must | Test: DB `R55` |
| TEAM-R56 | WHEN somebody joins or leaves a team or group THE system SHALL show it in its planned meetings and leave held and cancelled ones | No list to keep by hand | Must | Test: DB `R56` |
| TEAM-R57 | WHERE a meeting repeats THE system SHALL change or cancel one date, or that date and all planned ones after it; a new date moves each by the same number of days | One holiday does not undo a repeat | Must | Test: DB `R57` |
| TEAM-R58 | WHEN a team or group is closed THE system SHALL cancel its coming meetings, with who was invited, and keep the past ones | Nothing of a closed team stays due | Must | Test: DB `R58` |
| TEAM-R59 | IF a meeting's start has not come THEN the system SHALL refuse to record it | Nothing has happened yet | Must | Test: DB `R59` |
| TEAM-R60 | WHEN a meeting is entered with a past date THE system SHALL let it be recorded | Not every meeting is scheduled | Must | Test: DB `R60` |
| TEAM-R61 | WHEN the minutes or marks of a held meeting are corrected THE system SHALL keep the old ones with who and when | Accountability | Must | Test: DB `R61` |
| TEAM-R62 | WHEN somebody came uninvited THE system SHALL let them be recorded as present | The record is of who came | Must | Test: DB `R62` |
| TEAM-R63 | WHEN a stand-in is present and their coordinator is not THE system SHALL show the coordinator as represented | Somebody came for them | Must | Test: DB `R63` |
| TEAM-R64 | The system SHALL hold a row about a person only for the meetings they were invited to or came to | A share of attendance counts only those | Must | Test: DB `R64` |
| TEAM-R65 | IF somebody invited was not marked THEN the system SHALL show them as not marked, never as absent | Silence is not absence | Must | Test: DB `R65` |
| TEAM-R69 | WHEN a meeting is past its end and neither recorded nor cancelled THE system SHALL mark it as waiting for those who may record it | It is not forgotten | Must | Test: DB `R69` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| MEET-Q1 | Security | No member number leaves the server but to those who may record that meeting | Who runs a meeting is not HR | Must | Test: DB `R38` |
| MEET-Q2 | Security | At most 20 numbers a minute are turned into names for one member: look up, add by hand and each uninvited person of a record | The membership cannot be browsed | Must | Test: DB `R23` |
| MEET-Q3 | Reliability | A deletion, a closing and a recording at once end without a deadlock and leave no row about the deleted person | Data stays sound | Must | Test: DB `R40` |

## 5. Rules and permissions
- No permission is involved: the position in the team, or the group's lead, is read in the transaction of the write (`api/domain/MeetingRights.cs`).
- Limits: length 5 to 720 minutes; place 200, link 500 (http or https), agenda 4,000, reason 500, minutes 20,000 characters; a date from 2000 to a year from today.

## 6. Interfaces
- **Screens:** none yet.
- **API:** the nine `/me/meetings` routes and `can_schedule` on `GET /me/teams`; shapes and refusals in `spec/api.yaml`, contract tests in `spec/tests/meetings.hurl` (run by `tools/contract-grants.sh test`).
- **Events:** none. Nobody is notified.

## 7. Data
`access.meetings` (one row per date; `series` joins a repeat), `access.meeting_people` and `access.meeting_changes`. They hold member numbers and user ids, no name; names are read from `membership.v_members`. A planned meeting's list is worked out at each read and stored only as the hand changes; it is written down when the meeting is recorded or cancelled. Kept without a limit; on account deletion: TEAM-R40. Every row with a member number blocks the link of an extra student's account (`v_link_blockers`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| MEET-D1 | A repeat writes its dates at once | No worker has to make the next one |
| MEET-D2 | Minutes are free text | Action points are a later release |
| MEET-D3 | A meeting of a closed team or group is read only | Nobody holds the position that records it |

## 9. Known limitations, gaps and open questions
- **Not built:** screens, calendar, reminders, rhythm and report, HR's and the super admin's view.
- A repeat's rule is not kept: its end cannot be extended, only a new repeat made.
- A planned meeting already past, of a team closed since, stays planned and is seen by nobody but a guest.
- Who leads a meeting can be chosen by member number only, which the app learns from a meeting's list.
