# Teams, release 1 (issue 200): the /admin/teams routes and GET /me/teams. New API only (PHP has none of them).
# Variables: base_url and auth_grants_<token> (tools/contract-grants.sh). Fixtures: db/synthetic/teams-fixtures.sql (read its header). Only this file touches members 932001 to 932005 and
# their teams. The list holds other teams too (a shared stack), so teams are asserted by their names, which begin "Hurl".

# TC-R1-01: a team with a parent is listed with its name, gender and parent.
POST {{base_url}}/admin/teams
Authorization: {{auth_grants_932001}}
{"name": "  Hurl Outer  ", "gender": 1}
HTTP 200
[Captures]
outer: jsonpath "$.team.id"
[Asserts]
jsonpath "$.team.name" == "Hurl Outer"
jsonpath "$.team.gender" == 1
jsonpath "$.team.parent" == null
jsonpath "$.team.has_had_members" == false
jsonpath "$.team.members" count == 0

POST {{base_url}}/admin/teams
Authorization: {{auth_grants_932001}}
{"name": "Hurl Inner", "gender": 1, "parent_id": {{outer}}}
HTTP 200
[Captures]
inner: jsonpath "$.team.id"
[Asserts]
jsonpath "$.team.parent.id" == {{outer}}
jsonpath "$.team.parent.name" == "Hurl Outer"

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
jsonpath "$.teams[0].members[0].*" count == 2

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
