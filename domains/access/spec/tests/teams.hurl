# Teams and groups, release 1 (issue 200): the /admin/teams and /admin/team-groups routes, GET /me/teams and the stand-in routes. New API only (PHP has none of them).
# Variables: base_url and auth_grants_<token> (tools/contract-grants.sh). Fixtures: db/synthetic/teams-fixtures.sql (read its header). Only this file touches members 932001 to 932005 and
# their teams and groups. The list holds others too (a shared stack), so teams and groups are asserted by their names, which begin "Hurl".

# TC-R1-01: a team is listed with its name and gender.
POST {{base_url}}/admin/teams
Authorization: {{auth_grants_932001}}
{"name": "  Hurl Outer  ", "gender": 1}
HTTP 200
[Captures]
outer: jsonpath "$.team.id"
[Asserts]
jsonpath "$.team.name" == "Hurl Outer"
jsonpath "$.team.gender" == 1
jsonpath "$.team.has_had_members" == false
jsonpath "$.team.members" count == 0

POST {{base_url}}/admin/teams
Authorization: {{auth_grants_932001}}
{"name": "Hurl Inner", "gender": 1}
HTTP 200
[Captures]
inner: jsonpath "$.team.id"

GET {{base_url}}/admin/teams
Authorization: {{auth_grants_932001}}
HTTP 200
[Asserts]
jsonpath "$.genders" count == 2
jsonpath "$.teams[?(@.name=='Hurl Inner')].gender" == 1

POST {{base_url}}/admin/teams
Authorization: {{auth_grants_932001}}
{"name": "Hurl Ladies", "gender": 2}
HTTP 200
[Captures]
ladies: jsonpath "$.team.id"

# TC-R3-01: each of the three positions is shown; an unknown one is 422.
POST {{base_url}}/admin/teams/{{inner}}/members
Authorization: {{auth_grants_932001}}
{"token": 932004, "position": "coordinator"}
HTTP 200
[Asserts]
jsonpath "$.team.members[0].token" == 932004
jsonpath "$.team.members[0].name" == "Hurl Team Person 932004"
jsonpath "$.team.members[0].position" == "coordinator"
jsonpath "$.team.has_had_members" == true

POST {{base_url}}/admin/teams/{{inner}}/members
Authorization: {{auth_grants_932001}}
{"token": 932005, "position": "data_administrator"}
HTTP 200
[Asserts]
jsonpath "$.team.members[1].position" == "data_administrator"

PATCH {{base_url}}/admin/teams/{{inner}}/members/932005
Authorization: {{auth_grants_932001}}
{"position": "member"}
HTTP 200
[Asserts]
jsonpath "$.team.members[1].position" == "member"

PATCH {{base_url}}/admin/teams/{{inner}}/members/932005
Authorization: {{auth_grants_932001}}
{"position": "chair"}
HTTP 422

POST {{base_url}}/admin/teams/{{inner}}/members
Authorization: {{auth_grants_932001}}
{"token": 932005, "position": "member"}
HTTP 409
[Asserts]
jsonpath "$.detail" == "They are already in this team."

GET {{base_url}}/me/teams
Authorization: {{auth_grants_932004}}
HTTP 200
[Asserts]
jsonpath "$.teams" count == 1
jsonpath "$.teams[0].name" == "Hurl Inner"
jsonpath "$.teams[0].position" == "coordinator"
jsonpath "$.teams[0].members" count == 1
jsonpath "$.teams[0].members[0].name" == "Hurl Team Person 932005"
jsonpath "$.teams[0].members[0].*" count == 3

GET {{base_url}}/admin/teams/people?q=932004
Authorization: {{auth_grants_932002}}
HTTP 200
[Asserts]
jsonpath "$.people" count == 1
jsonpath "$.people[0].*" count == 6
jsonpath "$.people[0].teams[0].team_name" == "Hurl Inner"

GET {{base_url}}/admin/teams/people/932004
Authorization: {{auth_grants_932002}}
HTTP 200
[Asserts]
jsonpath "$.person.token" == 932004
jsonpath "$.history[0].ended_at" == null
jsonpath "$.history[0].team_closed" == false

# TC-R6-01: signed out 401; a team's own coordinator without the right 403.
GET {{base_url}}/admin/teams
HTTP 401

GET {{base_url}}/me/teams
HTTP 401

GET {{base_url}}/admin/teams
Authorization: {{auth_grants_932004}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You cannot manage teams"

POST {{base_url}}/admin/teams/{{inner}}/close
Authorization: {{auth_grants_932004}}
{}
HTTP 403

# TC-R7-01: a holder of one side does not see the other side's team, and cannot create one there.
GET {{base_url}}/admin/teams
Authorization: {{auth_grants_932002}}
HTTP 200
[Asserts]
jsonpath "$.genders" count == 1
jsonpath "$.teams[?(@.name=='Hurl Ladies')]" not exists
jsonpath "$.teams[?(@.name=='Hurl Inner')]" exists

GET {{base_url}}/admin/teams
Authorization: {{auth_grants_932003}}
HTTP 200
[Asserts]
jsonpath "$.teams[?(@.name=='Hurl Inner')]" not exists
jsonpath "$.teams[?(@.name=='Hurl Ladies')]" exists

PATCH {{base_url}}/admin/teams/{{ladies}}
Authorization: {{auth_grants_932002}}
{"name": "Hurl Renamed"}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Team not found"

POST {{base_url}}/admin/teams/{{ladies}}/members
Authorization: {{auth_grants_932002}}
{"token": 932005, "position": "member"}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Team not found"

POST {{base_url}}/admin/teams
Authorization: {{auth_grants_932002}}
{"name": "Hurl Not Mine", "gender": 2}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You cannot manage teams on that side"

PATCH {{base_url}}/admin/teams/{{inner}}
Authorization: {{auth_grants_932003}}
{"name": "Hurl Renamed"}
HTTP 404

# TC-R41-01: a group is made from two teams of one side. Its people are their coordinators.
POST {{base_url}}/admin/team-groups
Authorization: {{auth_grants_932001}}
{"name": "Hurl Group", "gender": 1, "team_ids": [{{outer}}, {{inner}}]}
HTTP 200
[Captures]
group: jsonpath "$.group.id"
[Asserts]
jsonpath "$.group.name" == "Hurl Group"
jsonpath "$.group.teams" count == 2
jsonpath "$.group.people" count == 1
jsonpath "$.group.people[0].token" == 932004
jsonpath "$.group.people[0].stands_in" count == 0
jsonpath "$.group.people[0].lead" == false

# TC-R43-01: a team of the other side is refused; a team is in two groups.
POST {{base_url}}/admin/team-groups
Authorization: {{auth_grants_932001}}
{"name": "Hurl Bad", "gender": 1, "team_ids": [{{ladies}}]}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Choose present teams on the same side."

POST {{base_url}}/admin/team-groups
Authorization: {{auth_grants_932001}}
{"name": "Hurl Second", "gender": 1, "team_ids": [{{inner}}]}
HTTP 200
[Captures]
second: jsonpath "$.group.id"

# TC-R50-01: a coordinator chooses and removes their own stand-in; HR does so for them. TC-R53-01: the stand-in may not choose.
GET {{base_url}}/me/teams
Authorization: {{auth_grants_932004}}
HTTP 200
[Captures]
member: jsonpath "$.teams[0].members[0].member_id"
[Asserts]
jsonpath "$.teams[0].my_stand_in" == null

POST {{base_url}}/me/teams/{{inner}}/stand-in
Authorization: {{auth_grants_932004}}
{"member_id": {{member}}}
HTTP 200
[Asserts]
jsonpath "$.teams[0].my_stand_in" == "Hurl Team Person 932005"

POST {{base_url}}/me/teams/{{inner}}/stand-in/remove
Authorization: {{auth_grants_932005}}
{}
HTTP 403

POST {{base_url}}/me/teams/{{inner}}/stand-in/remove
Authorization: {{auth_grants_932004}}
{}
HTTP 200
[Asserts]
jsonpath "$.teams[0].my_stand_in" == null

POST {{base_url}}/admin/teams/{{inner}}/members/932004/stand-in
Authorization: {{auth_grants_932002}}
{"token": 932005}
HTTP 200
[Asserts]
jsonpath "$.team.members[0].stand_in.token" == 932005

# TC-R49-01: the lead is first among the group's people.
PATCH {{base_url}}/admin/team-groups/{{group}}
Authorization: {{auth_grants_932002}}
{"lead_token": 932005}
HTTP 200
[Asserts]
jsonpath "$.group.people[0].token" == 932005
jsonpath "$.group.people[0].lead" == true

GET {{base_url}}/me/teams
Authorization: {{auth_grants_932005}}
HTTP 200
[Asserts]
jsonpath "$.groups[0].name" == "Hurl Group"
jsonpath "$.groups[0].you_lead" == true
jsonpath "$.groups[0].teams" count == 2
jsonpath "$.groups[0].people[0].name" == "Hurl Team Person 932004"
jsonpath "$.groups[0].people[0].*" count == 3

# TC-R48-01: the other side's group is unknown; signed out 401; without the right 403.
PATCH {{base_url}}/admin/team-groups/{{group}}
Authorization: {{auth_grants_932003}}
{"name": "Hurl Renamed"}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Group not found"

POST {{base_url}}/admin/team-groups
Authorization: {{auth_grants_932003}}
{"name": "Hurl Not Mine", "gender": 1}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You cannot manage teams on that side"

POST {{base_url}}/admin/team-groups/{{group}}/close
Authorization: {{auth_grants_932004}}
{}
HTTP 403

POST {{base_url}}/admin/team-groups/{{group}}/close
{}
HTTP 401

POST {{base_url}}/admin/team-groups/{{second}}/close
Authorization: {{auth_grants_932002}}
{}
HTTP 200
[Asserts]
jsonpath "$.closed" == true

# Remove and close.
POST {{base_url}}/admin/teams/{{inner}}/members/932005/remove
Authorization: {{auth_grants_932002}}
{}
HTTP 200
[Asserts]
jsonpath "$.team.members" count == 1

POST {{base_url}}/admin/teams/{{inner}}/close
Authorization: {{auth_grants_932002}}
{}
HTTP 200
[Asserts]
jsonpath "$.closed" == true

POST {{base_url}}/admin/teams/{{inner}}/close
Authorization: {{auth_grants_932002}}
{}
HTTP 409
[Asserts]
jsonpath "$.detail" == "This team is closed"

GET {{base_url}}/me/teams
Authorization: {{auth_grants_932004}}
HTTP 200
[Asserts]
jsonpath "$.teams" count == 0
