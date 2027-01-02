# domains/access/

AuthZ: what a caller may do, and in which scope. Parity first: PHP's `PermissionsModel` is copied as it behaves,
quirks included (facts: `docs/specs/initial-build/phase-2-permissions-recon.md`, `permission-map.csv`; notes and gaps:
`phase-2a-notes.md`). Capabilities: `capabilities/permissions.md` (requirements PERM-R1 to R25, each with its test) `capabilities/teams.md` (who belongs to which team) and `capabilities/meetings.md` (their meetings).

## Status

Every operation is built (no `api/Planned.cs`). Each slice's header comment names its route; shapes: `spec/api.yaml`.

| Part | State |
|---|---|
| Interface `Permissions`: `CanAsync(caller, action, target)`, `ReachAsync(caller, action)` (managedReach, searchReach, genderLock, assignedOnlyIds in one `Reach`), `ClassIdsAsync(caller, action)` (the active classes `CanAsync` allows, at once; for the connector's lookups), `ForUserAsync(caller)`, `RoleIdAsync(caller)` (the role id for GET /me) | built; `api/Permissions.cs`, rules in `api/domain/AccessEngine.cs` |
| Catalog (117 permissions, 7 roles, role grants): all 106 of PHP's, the three `teams:manage:*` (migration `Teams`, issue 200: `all` held by the super admin role, `gents` and `ladies` by named grant only), `standard-mcqs:review:all` (migration `McqReviewPermission`, issue 648: the super admin role, others by named grant), and `search-report:read:all`, `saved-reports:create:all`, `student-matrix:read:taught`, `class-students:enrol:taught` and the three `syllabus-copies:*`, which PHP does not have | built; migrations `CatalogFromPhp` (regenerate: `tools/access-catalog/export.sh`), `SearchReportPermission`, `LinkAndDesktopAppPermissions` (PHP's `students:link:*` and `desktop-app:read:all`, with PHP's grants; PERM-D7) `QuizSuperAdminRoleGrant` (the super admin role holds `quiz:admin:all` and `quiz:reset:all`; PERM-D8) `SavedReportsCreatePermission` (`saved-reports:create:all`, issue 526) with `ShareOnlySavedReportsPermission` (it is for sharing, and only role 1 holds it; issue 535) `StudentMatrixTaughtPermission` (`student-matrix:read:taught`, in the taught set, no role grant; issue 330) and `TeacherEnrolTaughtPermission` (`class-students:enrol:taught`, issue 390: in no set and no role grant, switched off 25 Dec 2026) `StudentAttendancePermission` with `RemoveStudentAttendancePermission` (added and taken away again; issue 535) and `SyllabusCopiesPermissions` (issue 400: `syllabus-copies:request:taught` in the taught set; `syllabus-copies:manage:all` and `:assigned` by named grant only, no role grant) |
| User roles (`access.user_roles`), named grants, class access rules (tables) | built; written only by the ten admin routes below |
| Class access rule matching (`RuleMatcher`) | built, unit tested; has no classes to match until `classes` exists |
| Port `IClassScopes` (default `NoClasses`) | built; `classes` supplies the real one (`ClassFacts` also carries code and name, for the class access screens) |
| Read routes `GET /me/permissions` (PHP's version 5), `GET /me/permissions/{permission}`, `GET /user/permissions` | built (slices `me-permissions`, `me-permission`, `user-permissions`) |
| Grant routes (`permissions:manage`): member search, member view, grant, revoke; class access routes (`class-access:manage`): member search, member view, options, preview, grant a rule, revoke a rule | built (slices `admin-permission-*`, `class-access-*`); notes `docs/specs/initial-build/lane-access-notes.md`, `test-grants-notes.md` |
| Teams and groups, release 1 (issue 200): HR defines teams, their members and groups of teams, members read their own, and a coordinator chooses a stand-in (eleven `/admin/teams` and three `/admin/team-groups` routes, `teams:manage`; `GET /me/teams` and two own stand-in routes, no permission). Nothing here gives anybody any right | built (slices `admin-team*`, `me-team*`; rules `TeamRules`, `TeamStore`, `StandInStore`, `GroupStore`, `TeamPeople`, `MyTeams`); tests `db/tests/TeamsTests*.cs`, `spec/tests/teams.hurl` |
| Team meetings, release 3 part A (issue 200): nine `/me/meetings` routes, no permission; who may do what is `MeetingRights` (the position or the group's lead, read in the write's transaction) | built (slices `me-meeting*`; rules `MeetingRights`, `Repeats`, `MeetingStore`, `MeetingPeople`, `MeetingViews`, `MeetingInput`); tests `db/tests/MeetingsTests*.cs`, `spec/tests/meetings.hurl` |
| Team meetings, part B (issue 200): the rhythm, `GET /admin/meetings/report` and one team or group of it; `teams:manage` by side, the one also for its coordinator or lead | built (slices `admin-meetings-report`, `admin-meeting-report-of`; rules `MeetingReport`; read `MeetingReports`, public, also for `reporting`) |
| Header `X-Permissions-Revision` on signed-in responses | built, database tested, Hurl cases not yet run |
| Data access | converted (issue 99): plain SQL through the data source (`Sql`, `DbTx`, `DbRow`, `shared/api`), no Entity Framework call at run time; `AccessContext` and `Migrations/` stay for the migrate job (`AccessModule.AddAccessMigrations`, called by the host in migrate mode only) |

## Owns

- Schema `access`: `roles`, `permissions`, `role_permissions`, `user_permissions` (named grants), `user_roles` (one row per
  user whose role is not 0; `user_id` is a plain id, no foreign key to identity), `class_access_rules` and `class_access_rule_conditions`; `teams`, `team_members` (a row ends, never deleted but with the account) and `team_changes` (one row per changed fact); `team_stand_ins`, `team_groups` (with `lead_token`), `team_group_teams` (rows end as memberships do) and `team_group_changes`; `meetings`, `meeting_people` (`stands_in_for` is an array of member numbers) and `meeting_changes`.
- The three constant sets (`api/domain/PermissionSets.cs`: member 21, own 8, taught 4: `class-students:update:taught`, `parents:add-direct:taught`, and this side's own `student-matrix:read:taught` (migration `StudentMatrixTaughtPermission`; it opens the Student Matrix and no other report) and `syllabus-copies:request:taught`). `class-students:enrol:taught` is in the catalog and in no set: teachers adding and removing students is switched off (`domains/classes/capabilities/teacher-enrol.md`).

## Dependencies

None (`AccessModule.Dependencies`); the admin and team routes read `membership.v_members`, `identity.v_users`, `identity.v_completed_deletions`, `classes.v_class_levels`, `classes.v_classes` and `classes.v_enrolments` in SQL only (published views), and classes through the port. Every other domain lists `access`. The one thing flowing the
other way is the port `IClassScopes`, which `classes` implements: it is the only interface between domains that
would otherwise form a cycle. Do not add another.

## How a check works

An action is `resource:action` (no scope). The caller holds names from: the member set (token above 0), the role's
`role_permissions`, live named grants (`revoked_at` null), the own set (teaches or MCQ-flagged an active class), the
taught set (teaches one), all intersected with the catalog. Scopes: `all`, `gender` (role 3 gents, 4 ladies, never
the profile gender), `assigned` (class access rules), `own`, `taught`, `enrolled`, `self`, and the fixed sides `gents` and `ladies` (they reach their gender whoever holds them; only `teams:manage` has them, and its one reach helper is `TeamRules.GendersOf`). No target: any held scope
allows. Class target: the class must be active, then any scope matching. Gender target: `all` both, `gender` the
admin's, `assigned` any gender of an assigned class, others none. Teacher gender: widened (ladies in the set gives
both). A guest (token 0) holds nothing. An unknown action throws (a bug in the caller); PHP's "storage unreadable
means deny" is not copied, a database error is a 500. The exception: the routes that show a member what they hold
(`GET /me/permissions`, the named-grant member view, grant and revoke) answer 503 `Permissions could not be loaded. Try again.`
as PHP does (`Permissions.ForUserOrUnavailableAsync`, the route filter `AnswersUnavailable`).

## The answer of GET /me/permissions (version 5)

`navigation`, `revision`, the ETag and the 304: capability PERM-R12 and R18 to R22, decision PERM-D5; the pure rules are in
`api/domain/PermissionsSnapshot.cs`. The revision must stay PHP's value for the same answer: the gateway sends some paths to PHP and some here.

## The header X-Permissions-Revision (every domain's signed-in responses)

`api/PermissionsRevisionHeader.cs`, middleware the host adds with `app.UsePermissionsRevision()` right after `app.UseIdentity()`
(the rule is here; the host has that one line). What it promises: capability PERM-R23 to R25, PERM-D6, PERM-Q3. What an agent must know beyond that:

- No header: a request refused at sign-in (401, `User not found`,
  `Registration incomplete`, `Account deletion pending`, recently deleted, a `precheck:` refusal), a route without `RequireMember`
  (public reads, `/health`, `/auth/debug-token`), and permissions that cannot be loaded (logged as a warning; the request goes on). An unhandled error (500) has no header.
- Cost: the request's one resolution, 2 commands (PHP: 7): one on access's tables (role, catalog, stored names, whether a live class
  access rule exists: `Permissions.StoredAsync`) and one through the port (`IClassScopes.MembershipsAsync`); a member with class access
  rules pays 4 more (rules, conditions, active classes and their tags). Paid on every signed-in request and kept by `Permissions`, so the route's own
  checks read nothing again; a route that checks no permission pays it only for the header, as in PHP.
- Because that resolution is
  kept, a route that changes what its caller holds and then asks `Permissions` about the caller must call `Permissions.Forget` first
  (the grant routes do).

Tests: `db/tests/PermissionsRevisionHeaderTests.cs`.

## Quirks kept on purpose (each has a test named Quirk)

Assigned scope passes a gender check for every gender the user has an assigned class in; a class target is refused
when the class is inactive, even with scope `all`; the legacy `/user/permissions` lists the two derived roles but never
grants their pages. Not in access: token 1001 is always an eligible teacher (`classes.php`, a classes rule) and
`users.gender` holding `'1'` and `'Male'` (membership owns it; the admin routes read it from `membership.v_members` and map it with `AdminMembers.GenderOf`).

## Stricter than PHP, on purpose (owner decision)

Three rules, capability PERM-R15 to R17 and PERM-D4: a grant to oneself is 422 (`admin-permission-grant`); only a super admin changes the class access rules of a super admin or gender admin; a rule is removed only by who granted it or a super admin (`ClassAccessOperator.GuardAsync`, `RevokeGuardAsync`). Hurl cases that pin PHP's
looseness are in `*-php-only.hurl`, the new rules in `*-new-api.hurl` (`admin-permission-self`, `class-access-peers`, `class-access-revoke`); `tools/contract-grants.sh` runs each kind on its own side only.

## Known open difference

Rule text (city, country, tag) matches ordinal ignore-case; PHP's `LOWER()=LOWER()` under MariaDB's accent-insensitive collation
also treats `Zürich` and `Zurich` as equal. Not built; settle it when `classes` is built and class fixtures exist
(`docs/specs/initial-build/php-parity-feedback.md`). A class two rules reach is listed twice in `assigned`, as PHP's view does.

## Published commands (`api/AccessCommands.cs`)

`RemoveRoleAsync(tx, userId, ct)` deletes a user's `user_roles` row on the caller's `DbTx`. Used by `classes` (the extra-student link: PHP's `users` delete took the role with it); proved by `db/tests/LinkCommandsTests.cs`. `Permissions` is scoped per request and the person removed is never the caller, so nothing is cleared from it.

`TeamChanges` (`api/TeamChanges.cs`) is the published command and read of teams for a connected AI app (`reporting`): `PreviewOrMakeAsync` runs 1 to 50 changes through the writes of the screens (`domain/TeamWrites.cs`, `GroupWrites.cs`) on the caller's transaction, which it never commits, and answers what differs as lines; it refuses all but a super admin. It takes the locks of the whole list before the first change, in the order groups' lock, team rows by id, members by number (its caller has already taken platform's erasure lock, so no account deletion runs beside it). Every line names a team or group with its side and number. `ListAsync` answers the teams and groups. A new write of teams belongs in those two files, so that the screen and the app cannot differ. Proved by `db/tests/ConnectorChangeTests.cs`.

`EraseTeamsAsync(tx, token, ct)` takes the member's lock, deletes their team memberships, the standing in by or for them and the change rows about them (`token` or `for_token`), and clears `lead_token` where it is theirs; in meetings it deletes their list and change rows, clears `led_by` and takes them out of `stands_in_for`, one write for each row. The teams, groups and meetings stay. Used by `identity` (the completion of an account deletion); proved by `db/tests/TeamsTests.Records.cs`.

`LockMemberAsync(tx, token, ct)` takes class 6001 for the member on the caller's `DbTx` (below), so the caller runs after any write to that member's grants, role or class access rules that has begun, and before the next. Used by `classes` (the extra-student link: its blocker check must not be overtaken by a grant); proved by `db/tests/LinkRaceTests.cs`. Lock several members lowest number first.

## Teams and groups (issue 200)

Order in a write: sign-in, right, body, then in ONE transaction: the groups' lock where the table below says so, the team's row `for update` (or the group, read), reach (404 `Team not found` / `Group not found`, the same answer for an unknown one and one on the other side), closed (409), the rest.
Each changed fact writes one change row (`team_changes` or `team_group_changes`) and one event; a refusal and a change to the same value write nothing. A member number is only ever in a change row's `token` or `for_token`, so that an account deletion finds it.
A team's gender is fixed once it has had a membership row (409), and cannot change while it is in a group (422). Closing a team ends its memberships and takes it out of every group (one `team_removed` each).
A group's gender is fixed at creation; its teams are present teams of that gender (422, one sentence). Its people are never stored: present coordinators of its present teams, their stand-ins and the lead, each once, the lead first. Closing a group ends its team rows; `lead_token` stays as history.
A group's row is not locked when it is read: the groups' lock serialises the writes, and the row is locked only as it is written, after any member's lock. An account deletion holds the member's lock and then updates that row, so a lock taken earlier could deadlock with it.

A stand-in is a present member of the team who is not one of its coordinators, chosen by that coordinator or by a holder of the team's side, under the team's row and both members' locks (lowest number first). It ends with its cause, in the same transaction: either person removed, the coordinator stops being one, the stand-in becomes one (`stand_in_removed`), or the team is closed (only `closed` is written). An own route answers 404 `Team not found` for a team that is unknown, closed or not the caller's, and 403 to a member who does not coordinate it.

## Where things are

| Need | File |
|---|---|
| The interface and loader | `api/Permissions.cs`, `api/AccessTypes.cs` |
| The revision header on signed-in responses | `api/PermissionsRevisionHeader.cs`, `AccessModule.UsePermissionsRevision` |
| Decision rules, no database | `api/domain/AccessEngine.cs`, `RuleMatcher.cs`, `PermissionSets.cs`, `LegacyPermissions.cs`, `PermissionsSnapshot.cs` (navigation, revision) |
| The classes port | `api/IClassScopes.cs` |
| Tables, migrations (the migrate job only; no run-time code names the context, `hosts/api/tests/RunTimeEfUseTests.cs`) | `api/AccessContext.cs`, `api/Migrations/`, `AccessModule.AddAccessMigrations` |
| Data access: `NpgsqlDataSource` or `DbTx` (a read route opens a short transaction; no path holds two connections) | `api/Permissions.cs`, `api/domain/PermissionGrants.cs`, `AdminMembers.cs`, `ClassAccessStore.cs`, the writes in `features/*/` |
| JSON: answers `AccessJson.Answers` (the host's options, relaxed encoder), events `AccessJson.Default` | `api/domain/AccessJson.cs` |
| The grant and class access rules | `api/domain/GrantRules.cs`, `ClassAccessRules.cs` (no database), `ClassAccessStore.cs`, `ClassAccessOperator.cs`, `MemberLock.cs` |
| Words, contract, behaviour | `spec/glossary.md`, `spec/api.yaml`, `spec/tests/*.hurl` |
| Database tests | `db/tests/AccessTests.cs`, `TestGrantsTests.cs`, `PermissionsRevisionHeaderTests.cs`, `AccessRuleConditionTests.cs`, `AccessFailureTests.cs`, `AccessPoolTests.cs` |

## Checks

```
dotnet test domains/access/api/tests       # rules, no database
dotnet test db/tests                       # catalog, stored roles and grants, the routes (Docker)
tools/access-contract.sh test              # Hurl contract on the test stack (never dev: it may hold real data)
tools/access-contract.sh parity            # the same files on PHP (parity stack up, tools/parity-php/README.md)
tools/contract-grants.sh test              # the grant, class access, team and meeting routes (spec/tests/admin-permission-*.hurl, class-access-*.hurl, teams.hurl, meetings.hurl); also parity, without teams and meetings
```

## Advisory locks

| Lock | Use |
|---|---|
| class 6001 (`pg_advisory_xact_lock(6001, token)`, `MemberLock`) | every write to one member's named grants, role or class access rules, the add of a member to a team and the choice of a stand-in (taken after the team's row), naming a group's lead, and the erasure of their memberships, standing in and lead; PHP's `UPDATE users SET roleid = roleid` row lock. No other code may use class 6001; another domain takes it only through `AccessCommands.LockMemberAsync`. |
| class 6002 (`pg_advisory_xact_lock(6002, 0)`, `GroupStore.LockAsync`), the groups' lock | every group write, closing a team and a change of a team's gender, so that no closed or other-side team can end up in a group. Taken before any row. |

## Meetings (issue 200)

A write takes the team's row or, for a group, the groups' lock; reads the caller's part (`MeetingStore.OpenAsync`, 404 for a meeting they have none in); then takes the locks of every member whose number it may write, lowest first, and looks again (`MeetingPeople.LockedAsync`); then writes. Closing a team or a group calls `MeetingStore.CancelComingAsync` before it ends anything.

## Events

| Event | Payload | Written by |
|---|---|---|
| `access.permission_granted` | grantId, token, permission, grantedBy | POST /admin/permissions/members/{token}/grants |
| `access.permission_revoked` | grantId, token, permission, revokedBy | POST /admin/permissions/grants/{id}/revoke |
| `access.class_access_rule_created` | ruleId, token, gender, grantedBy | POST /admin/class-access/members/{token}/rules |
| `access.class_access_rule_revoked` | ruleId, token, revokedBy | POST /admin/class-access/rules/{id}/revoke |
| `access.team_changed` | teamId, change (`created`, `renamed`, `gender_changed`, `closed`, `member_added`, `position_changed`, `member_removed`, `stand_in_set`, `stand_in_removed`), by (absent on the two stand-in changes); no member number, because an account deletion erases the change rows and the outbox keeps its events | every `/admin/teams` write and the own stand-in routes, one per changed fact |
| `access.team_group_changed` | groupId, change (`created`, `renamed`, `team_added`, `team_removed`, `lead_set`, `lead_removed`, `closed`), by; no member number | every `/admin/team-groups` write, and closing a team that is in a group, one per changed fact |

Consumed: none. A write drops the member's cached answers (`Permissions.Forget`) before it answers with their refreshed view; the class access version is not stored (the member's role id and a fingerprint of their live rule ids).

## Published views (rule 2; migration `PublishLinkBlockers`, then `Teams` and `Meetings`, read-only to the API role)

| View | Columns | Known readers |
|---|---|---|
| `v_link_blockers` | token, user_id, source: one row per `class_access_rules.token`, `team_members.token`, `team_groups.lead_token`, `team_group_changes.token`, `meeting_people.token` and `.stands_in_for`, `meetings.led_by` and `meeting_changes.token` (by token, user_id null) and per `user_permissions.user_id` (by id, token null). A revoked grant or rule, an ended membership and a closed group's lead count: PHP refuses the link on any row | classes (the extra-student link, issue 169) |
