# Teams (who belongs to which team)

Owner domain: `access` · Status: partial (release 1 of issue 200: teams and their members; meetings, action points and rights from a team are not built)

## 1. Purpose
HR keeps TSR's teams of volunteers and their members in the app, and each member sees the teams they belong to and who else is in them.
A team gives nobody any right.

## 2. Actors and scope
- **Actors:** a holder of `teams:manage` (HR; the super admin holds it for every team); any member, for their own teams.
- **In scope:** defining, changing and closing a team, adding, moving and removing its members, the record of every change, finding the person to add, a person's teams, "My teams".
- **Out of scope:** meetings, action points, rights that follow from a team, messages to a team (issue 200, later releases or features).

## 3. Requirements (current behaviour)
DB = `db/tests/TeamsTests*.cs`, unit = `domains/access/api/domain/TeamRules.Tests.cs`, Hurl = `domains/access/spec/tests/teams.hurl`, widget = `hosts/app/test/features/teams/`; each test carries the id `TC-<requirement>`. The requirement numbers are those of issue 200.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| TEAM-R1 | WHEN a holder of the right creates a team THE system SHALL record its name (1 to 100 characters), its gender and, where given, its parent: a present team of the same gender, never the team itself or one below it | Teams mirror how TSR is organised | Must | Test: DB, unit, Hurl `R1`; Patrol `persona_super_admin_teams_test.dart` |
| TEAM-R2 | The system SHALL keep every team in one gender, and SHALL NOT let it change once the team has had a member | Gender decides who may see the team and its history | Must | Test: DB `R2` |
| TEAM-R3 | WHEN a holder adds a member THE system SHALL record the position: coordinator, data administrator or member | Later releases follow from the position | Must | Test: DB, unit, Hurl `R3`; Patrol |
| TEAM-R4 | The system SHALL let one member belong to several teams, on either side, each with its own position | People serve in more than one team | Must | Test: DB `R4` |
| TEAM-R5 | WHEN a holder removes a member THE system SHALL end the membership and keep who ended it and when | The past stays readable | Must | Test: DB `R5`; Patrol |
| TEAM-R6 | IF a caller without the right, a team's own coordinator included, calls a team administration route THEN the system SHALL refuse | Only HR defines teams | Must | Test: DB, Hurl `R6` |
| TEAM-R7 | The right SHALL reach only the gender it is held for, or every team where it is held for all; a team outside the reach SHALL be answered as an unknown one | Gender segregation | Must | Test: unit, DB, Hurl `R7` |
| TEAM-R13 | The system SHALL record every change to a team or a membership with the old and new value, who made it and when; a refused change SHALL write nothing | Accountability | Must | Test: DB `R13` |
| TEAM-R14 | WHEN a member opens their own teams THE system SHALL show each present team, their position and the other members with positions, without member numbers | Members know who is in their team | Must | Test: DB, widget `R14`; Patrol `persona_member_my_teams_test.dart` |
| TEAM-R15 | WHEN a holder lists teams THE system SHALL show each present team of their reach with its members and positions | HR's overview | Must | Test: DB, widget `R15` |
| TEAM-R16 | WHEN a holder searches for someone to add THE system SHALL show name, member number, codes of the active classes attended and taught, city and present teams, and no phone number, email address or class name | Two accounts of one person can be told apart; nothing more is needed | Must | Test: DB, widget `R16` |
| TEAM-R17 | IF the person is already in the team, or the number is the shared guest number (0), THEN the system SHALL refuse and say why | One live membership per person and team | Must | Test: DB `R17` |
| TEAM-R18 | WHEN a holder closes a team THE system SHALL end its memberships, take it off every list and keep its history; a closed team SHALL NOT be changed or opened again | Ended teams stay readable | Must | Test: DB `R18`; Patrol |
| TEAM-R19 | WHEN a holder opens a person THE system SHALL show their present and past teams on the sides the holder reaches | HR sees a volunteer's service | Should | Test: DB, widget `R19` |
| TEAM-R40 | WHEN an account deletion is completed THE system SHALL delete the person's memberships and the changes recorded about them; the team stands | Erasure | Must | Test: DB `R40` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| TEAM-Q1 | Reliability | Two requests at once never leave two live memberships of one person in one team, nor a loop of parents | Data stays sound without clean-up | Must | Test: DB `R17`, `R1_02_two_parent_changes` |
| TEAM-Q2 | Compatibility | `GET /me/permissions` of a member without the right is unchanged | Store builds read it | Must | Test: DB `R12` |
| TEAM-Q3 | Usability | The screens work at 360 and 1200 wide, and at twice the text size on a phone | Phones and the web app | Must | Test: widget layout tests |

## 5. Rules and permissions
- `teams:manage:all`: the super admin role. `teams:manage:gents` and `teams:manage:ladies`: given by name on the Access screen, by the super admin; no role holds them. Every route takes its reach from `TeamRules.GendersOf`.
- People are found on both sides whatever the reach (TEAM-R4); their teams are shown only on the sides reached.
- `GET /me/teams` needs no permission: it answers the caller's own teams only.

## 6. Interfaces
- **Screens:** Manage, People, "Teams" (list, one team, add a person, a person's teams); Me, "My teams" (shown only to a member who is in a team); search lists "Teams" for holders. `hosts/app/lib/features/teams/`.
- **API:** the nine `/admin/teams` routes and `GET /me/teams`; shapes and refusals in `spec/api.yaml`, contract tests in `spec/tests/teams.hurl` (run by `tools/contract-grants.sh test`).
- **Events:** publishes `access.team_changed`; consumes none. Nobody is notified.
- **Command:** `AccessCommands.EraseTeamsAsync`, called by `identity` when a deletion is completed.

## 7. Data
`access.teams`, `access.team_members` (a membership is a row that ends) and `access.team_changes`. They hold member numbers and user ids, no name, phone or email address; names are read from `membership.v_members`.
Kept without a limit; on account deletion: TEAM-R40. A row in `team_members`, ended or not, blocks the link of an extra student's account (`v_link_blockers`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| TEAM-D1 | Fixed scopes `gents` and `ladies`, not the scope `gender` | `gender` follows from the gents and ladies admin roles, which HR may not hold |
| TEAM-D2 | The parent team is for display only; a closed parent leaves its child teams, shown without a parent | A parent's coordinator does not reach the teams below (owner, 20 Dec 2026) |
| TEAM-D3 | A coordinator cannot change their own team | Only HR adds and removes (owner, 20 Dec 2026) |
| TEAM-D4 | Today's roles, named grants and class access rules stay beside teams | Nobody loses access on the day teams arrive |
| TEAM-D5 | A member sees names and positions of the others, not member numbers | Enough to know who is in the team |
| TEAM-D6 | People are searched across the whole membership, with no limit on the number of searches | Managing teams is an HR role, and HR works with every member (owner, 31 Dec 2026) |

## 9. Known limitations, gaps and open questions
- **Phones:** the screens reach phones with the first store build after 2.1.0; until then a holder of only `teams:manage` sees Manage without a Teams tile there. The web app has them with the server release.
- **Web addresses:** only the list and "My teams" have an address of their own; one team, the picker and a person open from them.
- **Not built:** meetings, action points and rights that follow from a team (issue 200).
