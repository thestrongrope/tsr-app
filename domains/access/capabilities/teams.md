# Teams (who belongs to which team)

Owner domain: `access` · Status: partial (release 1 of issue 200: teams, their members and groups; their meetings, and how often each should meet, are `meetings.md`; action points and rights from a team are not built)

## 1. Purpose
HR keeps TSR's teams of volunteers and their members in the app, and each member sees the teams they belong to and who else is in them.
A group is teams that HR has chosen because they work together; its people are the coordinators of those teams, with their stand-ins.
Neither a team nor a group gives anybody a right.

## 2. Actors and scope
- **Actors:** a holder of `teams:manage` (HR; the super admin holds it for every team); any member, for their own teams; a team's coordinator, for their own stand-in.
- **In scope:** defining, changing and closing a team, adding, moving and removing its members, groups of teams, a coordinator's stand-in, the record of every change, finding the person to add, a person's teams, "My teams".
- **Out of scope:** meetings (`meetings.md`), action points, rights that follow from a team, messages to a team, sending someone in one's place to a single meeting (issue 200, later releases or features).

## 3. Requirements (current behaviour)
DB = `db/tests/TeamsTests*.cs`, unit = `domains/access/api/domain/TeamRules.Tests.cs`, Hurl = `domains/access/spec/tests/teams.hurl`, widget = `hosts/app/test/features/teams/`; each test carries the id `TC-<requirement>`. The requirement numbers are those of issue 200.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| TEAM-R1 | WHEN a holder of the right creates a team THE system SHALL record its name (1 to 100 characters) and its gender | HR keeps the list of teams | Must | Test: DB, unit, Hurl `R1`; Patrol `persona_super_admin_teams_test.dart` |
| TEAM-R2 | The system SHALL keep every team in one gender, and SHALL NOT let it change once the team has had a member, nor while it is in a group | Gender decides who may see the team and its history | Must | Test: DB `R2` |
| TEAM-R3 | WHEN a holder adds a member THE system SHALL record the position: coordinator, data administrator or member | Later releases follow from the position | Must | Test: DB, unit, Hurl `R3`; Patrol |
| TEAM-R4 | The system SHALL let one member belong to several teams, on either side, each with its own position | People serve in more than one team | Must | Test: DB `R4` |
| TEAM-R5 | WHEN a holder removes a member THE system SHALL end the membership and keep who ended it and when | The past stays readable | Must | Test: DB `R5`; Patrol |
| TEAM-R6 | IF a caller without the right, a team's own coordinator included, calls a team administration route THEN the system SHALL refuse; the one thing a coordinator changes is their own stand-in (TEAM-R50) | Only HR defines teams | Must | Test: DB, Hurl `R6` |
| TEAM-R7 | The right SHALL reach only the gender it is held for, or every team where it is held for all; a team outside the reach SHALL be answered as an unknown one | Gender segregation | Must | Test: unit, DB, Hurl `R7` |
| TEAM-R13 | The system SHALL record every change to a team or a membership with the old and new value, who made it and when; a refused change SHALL write nothing | Accountability | Must | Test: DB `R13` |
| TEAM-R14 | WHEN a member opens their own teams THE system SHALL show each present team, their position and the other members with positions, without member numbers | Members know who is in their team | Must | Test: DB, widget `R14`; Patrol `persona_member_my_teams_test.dart` |
| TEAM-R15 | WHEN a holder lists teams THE system SHALL show each present team of their reach with its members and positions | HR's overview | Must | Test: DB, widget `R15` |
| TEAM-R16 | WHEN a holder searches for someone to add THE system SHALL show name, member number, codes of the active classes attended and taught, city and present teams, and no phone number, email address or class name | Two accounts of one person can be told apart; nothing more is needed | Must | Test: DB, widget `R16` |
| TEAM-R17 | IF the person is already in the team, or the number is the shared guest number (0), THEN the system SHALL refuse and say why | One live membership per person and team | Must | Test: DB `R17` |
| TEAM-R18 | WHEN a holder closes a team THE system SHALL cancel its coming meetings (TEAM-R58 in `meetings.md`), end its memberships, take it off every list and out of every group, and keep its history; a closed team SHALL NOT be changed or opened again | Ended teams stay readable | Must | Test: DB `R18`; Patrol |
| TEAM-R19 | WHEN a holder opens a person THE system SHALL show their present and past teams on the sides the holder reaches | HR sees a volunteer's service | Should | Test: DB, widget `R19` |
| TEAM-R40 | WHEN an account deletion is completed THE system SHALL delete the person's memberships, every standing in they are part of and the changes recorded about them, and clear them as a lead; the teams and groups stand | Erasure | Must | Test: DB `R40` |
| TEAM-R41 | WHEN a holder creates a group THE system SHALL record its name, its gender and the teams they choose | Teams that work together are seen together | Must | Test: DB, Hurl, widget `R41`; Patrol |
| TEAM-R42 | The system SHALL put a team in a group only when a holder chooses it, never by its name, place or coordinators | Groups are HR's choice | Must | Test: DB `R42` |
| TEAM-R43 | The system SHALL let a team be in several groups, or in none, and SHALL keep a group to present teams of its own gender, never another group | Gender segregation; one level is enough | Must | Test: DB, Hurl `R43` |
| TEAM-R44 | The system SHALL show as a group's people every present coordinator of its teams and each one's stand-in, marked with whom they stand in for, each person once, so that a change of either needs no change of the group | No second list to keep | Must | Test: DB `R44` |
| TEAM-R46 | WHEN a group is renamed or closed, or its teams or lead change, THE system SHALL record who did it and when, and the teams SHALL stand unchanged | Accountability | Must | Test: DB `R46` |
| TEAM-R47 | WHEN a member opens their own teams THE system SHALL show the groups they are among the people of, with the group's teams and the others' names, without member numbers | They know whom to work with | Must | Test: DB, widget `R47`; Patrol `persona_member_my_teams_test.dart` |
| TEAM-R48 | The right to manage teams SHALL cover groups, with the same reach by gender | One right | Must | Test: DB, Hurl `R48` |
| TEAM-R49 | WHERE a holder names a group's lead THE system SHALL show them first among its people, marked as its lead, until it is changed or cleared; the lead has no right over the teams | A group has one person to turn to | Must | Test: DB, widget `R49`; Patrol |
| TEAM-R50 | WHEN a coordinator chooses, changes or removes a stand-in for themselves in a team they coordinate, or a holder of the right does so for any of the team's coordinators, THE system SHALL record it with who did it and when | A coordinator who cannot attend has someone in their place | Must | Test: DB, Hurl, widget `R50`; Patrol |
| TEAM-R51 | IF the chosen person is not a present member of that team, or is one of its coordinators, THEN the system SHALL refuse and say why; a coordinator has at most one stand-in in each team | The stand-in knows the team | Must | Test: DB, Hurl `R51` |
| TEAM-R52 | WHEN the coordinator or the stand-in leaves the team, the coordinator stops being one, the stand-in becomes one, or the team is closed THE system SHALL end the standing in | Nobody stands in for a place that is gone | Must | Test: DB `R52` |
| TEAM-R53 | A stand-in SHALL gain no right over the team, its members or a group | Only HR defines teams | Must | Test: DB `R53` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| TEAM-Q1 | Reliability | Two requests at once never leave two live memberships of one person in one team, nor a closed team in a group, nor two stand-ins for one coordinator in one team | Data stays sound without clean-up | Must | Test: DB `R17`, `R43`, `R51` |
| TEAM-Q2 | Compatibility | `GET /me/permissions` of a member without the right is unchanged | Store builds read it | Must | Test: DB `R12` |
| TEAM-Q3 | Usability | The screens work at 360 and 1200 wide, and at twice the text size on a phone | Phones and the web app | Must | Test: widget layout tests |

## 5. Rules and permissions
- `teams:manage:all`: the super admin role. `teams:manage:gents` and `teams:manage:ladies`: given by name on the Access screen, by the super admin; no role holds them. Every route takes its reach from `TeamRules.GendersOf`.
- People are found on both sides whatever the reach (TEAM-R4); their teams are shown only on the sides reached.
- `GET /me/teams` needs no permission: it answers the caller's own teams and groups only, each with `can_schedule` for its meetings. A plain member of a team does not see the groups the team is in.
- A coordinator sets their own stand-in on `/me/teams`, without `teams:manage`; a holder does it for any coordinator of a team they reach. Being a coordinator is checked in the same transaction as the write.

## 6. Interfaces
- **Screens:** Manage, People, "Teams" (teams and groups, one team, one group, add a person, a person's teams); Me, "My teams" (shown only to a member who is in a team or among a group's people); search lists "Teams" for holders. `hosts/app/lib/features/teams/`.
- **API:** the eleven `/admin/teams` routes, the three `/admin/team-groups` routes, `GET /me/teams` and the two `/me/teams/{id}/stand-in` routes; shapes and refusals in `spec/api.yaml`, contract tests in `spec/tests/teams.hurl` (run by `tools/contract-grants.sh test`).
- **Events:** publishes `access.team_changed` and `access.team_group_changed`; consumes none. Nobody is notified.
- **Command:** `AccessCommands.EraseTeamsAsync`, called by `identity` when a deletion is completed.

## 7. Data
`access.teams` (with `rhythm`, TEAM-R20 in `meetings.md`), `access.team_members` (a membership is a row that ends), `access.team_stand_ins` (rows end the same way) and `access.team_changes`; `access.team_groups` (with the lead), `access.team_group_teams` and `access.team_group_changes`. The people of a group are worked out at each read and stored nowhere else. They hold member numbers and user ids, no name, phone or email address; names are read from `membership.v_members`.
Kept without a limit; on account deletion: TEAM-R40. A row in `team_members`, ended or not, and a place as a lead, present or past, block the link of an extra student's account (`v_link_blockers`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| TEAM-D1 | Fixed scopes `gents` and `ladies`, not the scope `gender` | `gender` follows from the gents and ladies admin roles, which HR may not hold |
| TEAM-D2 | Teams have no parent; teams that work together are put in a group, and there is no group inside a group | A team can work with several others, which one parent cannot show; a group gives no reach into its teams (owner, 31 Dec 2026) |
| TEAM-D3 | A coordinator cannot change their own team, but chooses their own stand-in | Only HR adds and removes (owner, 20 Dec 2026); the coordinator knows who can attend for them (owner, 31 Dec 2026) |
| TEAM-D4 | Today's roles, named grants and class access rules stay beside teams | Nobody loses access on the day teams arrive |
| TEAM-D5 | A member sees names and positions of the others, not member numbers | Enough to know who is in the team |
| TEAM-D6 | People are searched across the whole membership, with no limit on the number of searches | Managing teams is an HR role, and HR works with every member (owner, 31 Dec 2026) |
| TEAM-D7 | A group's gender is fixed when it is made | It is made anew in a moment, and its history stays on one side |
| TEAM-D8 | Nobody is named to a group but its lead; a coordinator's stand-in takes that place | The group follows its teams, with no second list to keep (owner, 31 Dec 2026) |

## 9. Known limitations, gaps and open questions
- **Phones:** the screens reach phones with the first store build after 2.1.0; until then a holder of only `teams:manage` sees Manage without a Teams tile there. The web app has them with the server release.
- **Web addresses:** only the list and "My teams" have an address of their own; one team, one group, the picker and a person open from them.
- **Not built:** action points and rights that follow from a team (issue 200).
