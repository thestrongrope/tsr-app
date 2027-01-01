# The report of overdue meetings (issue 200, release 3 part B): how often a team or group should meet, and the /admin/meetings/report routes. New API only (PHP has none of them).
# Variables: base_url, auth_grants_<token>, meeting_past (yesterday) (tools/contract-grants.sh). Fixtures: db/synthetic/meeting-report-fixtures.sql (read its header). Only this file touches members
# 932021 to 932024 and their team and group. The report holds other teams too (a shared stack), so entries are asserted by their names, which begin "Hurl Report".

POST {{base_url}}/admin/teams
Authorization: {{auth_grants_932021}}
{"name": "Hurl Report Crew", "gender": 1}
HTTP 200
[Captures]
team: jsonpath "$.team.id"

POST {{base_url}}/admin/teams/{{team}}/members
Authorization: {{auth_grants_932021}}
{"token": 932022, "position": "coordinator"}
HTTP 200

POST {{base_url}}/admin/teams/{{team}}/members
Authorization: {{auth_grants_932021}}
{"token": 932023, "position": "member"}
HTTP 200

POST {{base_url}}/admin/team-groups
Authorization: {{auth_grants_932021}}
{"name": "Hurl Report Leads", "gender": 1, "team_ids": [{{team}}]}
HTTP 200
[Captures]
group: jsonpath "$.group.id"

# TC-TEAM-R68-01: nothing set yet.
GET {{base_url}}/admin/meetings/report
Authorization: {{auth_grants_932021}}
HTTP 200
[Asserts]
jsonpath "$.genders" count == 2
jsonpath "$.entries[?(@.name=='Hurl Report Crew')].state" == "not_set"

# TC-TEAM-R20-01: the rhythm of a team and of a group; an unknown one is 422.
PATCH {{base_url}}/admin/teams/{{team}}
Authorization: {{auth_grants_932021}}
{"rhythm": "weekly"}
HTTP 200
[Asserts]
jsonpath "$.team.rhythm" == "weekly"

PATCH {{base_url}}/admin/teams/{{team}}
Authorization: {{auth_grants_932021}}
{"rhythm": "daily"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Choose weekly, fortnightly, monthly, when needed or does not meet."

PATCH {{base_url}}/admin/team-groups/{{group}}
Authorization: {{auth_grants_932021}}
{"rhythm": "when_needed", "lead_token": 932024}
HTTP 200
[Asserts]
jsonpath "$.group.rhythm" == "when_needed"

POST {{base_url}}/me/meetings
Authorization: {{auth_grants_932022}}
{"team_id": {{team}}, "date": "{{meeting_past}}", "time": "10:00", "timezone": "UTC", "length_minutes": 30, "place": "Hurl secret place", "link": "https://example.invalid/hurl-secret", "agenda": "Hurl secret agenda"}
HTTP 200
[Captures]
meeting: jsonpath "$.meeting.id"

POST {{base_url}}/me/meetings/{{meeting}}/record
Authorization: {{auth_grants_932022}}
{"marks": [{"number": 932022, "mark": "present"}], "minutes": "Hurl secret minutes"}
HTTP 200

# TC-TEAM-R29-01, TC-TEAM-R30-01: held yesterday is on time; "when needed" is apart.
GET {{base_url}}/admin/meetings/report
Authorization: {{auth_grants_932021}}
HTTP 200
[Asserts]
jsonpath "$.entries[?(@.name=='Hurl Report Crew')].state" == "on_time"
jsonpath "$.entries[?(@.name=='Hurl Report Crew')].last_held" == {{meeting_past}}
jsonpath "$.entries[?(@.name=='Hurl Report Crew')].waiting" == 0
jsonpath "$.entries[?(@.name=='Hurl Report Leads')].state" == "when_needed"
body not contains "secret"

# TC-TEAM-R31-01, TC-TEAM-R39-01: the coordinator sees their own team's shares, and no minutes, agenda, place or link.
GET {{base_url}}/admin/meetings/report/teams/{{team}}
Authorization: {{auth_grants_932022}}
HTTP 200
[Asserts]
jsonpath "$.entry.name" == "Hurl Report Crew"
jsonpath "$.meetings" count == 1
jsonpath "$.meetings[0].state" == "held"
jsonpath "$.people" count == 2
jsonpath "$.people[?(@.name=='Hurl Report Person 932022')].present" == 1
jsonpath "$.people[?(@.name=='Hurl Report Person 932023')].not_marked" == 1
# TC-TEAM-R39-02: who came to the held meeting, by name.
jsonpath "$.meetings[0].people" count == 2
jsonpath "$.meetings[0].people[?(@.name=='Hurl Report Person 932022')].mark" == "present"
jsonpath "$.meetings[0].people[?(@.name=='Hurl Report Person 932023')].represented" == false
jsonpath "$.meetings[0].people[?(@.name=='Hurl Report Person 932023')].uninvited" == false
body not contains "number"
body not contains "secret"

GET {{base_url}}/admin/meetings/report/groups/{{group}}
Authorization: {{auth_grants_932024}}
HTTP 200
[Asserts]
jsonpath "$.entry.kind" == "group"

GET {{base_url}}/admin/meetings/report/teams/{{team}}
Authorization: {{auth_grants_932023}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Team not found"

GET {{base_url}}/admin/meetings/report/groups/{{group}}
Authorization: {{auth_grants_932022}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Group not found"

GET {{base_url}}/admin/meetings/report
Authorization: {{auth_grants_932022}}
HTTP 403

GET {{base_url}}/admin/meetings/report
HTTP 401
