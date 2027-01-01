# access: glossary

| Term | Meaning | In code |
|---|---|---|
| **Action** | `resource:action`, with no scope, e.g. `classes:read`. What a handler asks about. | `string action` |
| **Permission** | A full name `resource:action:scope`, e.g. `classes:read:gender`. 116 in the catalog. | `access.permissions` |
| **Scope** | How far a permission reaches: `all`, `gender`, `gents`, `ladies`, `assigned`, `own`, `taught`, `enrolled`, `self`. | the last part of the name |
| **Target** | What a check is about: nothing, a class, a gender, or a teacher's gender. | `AccessTarget` |
| **Reach** | What a list may show: all, one gender, and/or a set of class ids. | `Reach` |
| **Role** | A number on the user: 0 member, 1 super admin, 3 gents admin, 4 ladies admin, 5 class coordinator (shown as "CC admin"), 6 class teacher (unused), 7 finance. | `access.roles`, `access.user_roles` |
| **Named grant** | A permission given to one user, with a reason; held until revoked. | `access.user_permissions` |
| **Class access rule** | Gives a CC admin reach over classes by gender, city, country, level or tag. | `access.class_access_rules` |
| **Member set / own set / taught set** | Permissions held by every member / by someone who teaches or holds an MCQ flag / by someone who teaches. | `PermissionSets` |
| **Team** | A gents or a ladies team. Closed, never deleted or opened again. | `access.teams` |
| **Position** | A member's place in a team: `coordinator` (Coordinator), `data_administrator` (Data administrator), `member` (Member). It gives no right. | `access.team_members` |
| **Group** | A name, a gender (fixed), teams HR chose (a team may be in several; never another group), and at most one lead. Its people are the present coordinators of its teams, their stand-ins and the lead, worked out at each read. It gives no right. | `access.team_groups`, `team_group_teams` |
| **Lead** | The one person HR names to lead a group (none is allowed). No right over its teams. | `access.team_groups.lead_token` |
| **Stand-in** | A present member of a team, not a coordinator, whom a coordinator (or HR) chooses for that coordinator. At most one per coordinator and team. It gives no right. | `access.team_stand_ins` |
| **Membership** | One person in one team. It ends (when, by whom); it is deleted only with the account. | `access.team_members` |
| **Meeting** | One date of a team's or a group's meeting: `planned`, `held` or `cancelled`. A repeat writes its dates at once, under one series. | `access.meetings` |
| **Invited** | Of a planned meeting: who the team or group has today (`by_team`), with those added (`by_hand`) and taken off by hand. Written down when recorded or cancelled; `uninvited` came without being invited. A guest of a meeting is one added by hand. | `access.meeting_people` |
| **Rhythm** | How often HR says a team or group should meet: weekly, fortnightly, monthly, when needed, does not meet; or not set. **Overdue:** no held meeting for longer than it allows. | `access.teams.rhythm`, `team_groups.rhythm` |
| **Represented** | A coordinator not present whose stand-in is. Worked out, never stored. | `MeetingViews` |
| **Guest** | A user with token 0: holds nothing. | `Caller.Token == 0` |
