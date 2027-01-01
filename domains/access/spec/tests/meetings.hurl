# Team meetings, release 3 part A (issue 200): the /me/meetings routes. New API only (PHP has none of them).
# Variables: base_url, auth_grants_<token> and meeting_next, a date a week from today (tools/contract-grants.sh). Fixtures: db/synthetic/meetings-fixtures.sql (read its header).
# Only this file touches members 932011 to 932016 and their team.

POST {{base_url}}/admin/teams
Authorization: {{auth_grants_932011}}
{"name": "Hurl Meetings", "gender": 1}
HTTP 200
[Captures]
team: jsonpath "$.team.id"

POST {{base_url}}/admin/teams/{{team}}/members
Authorization: {{auth_grants_932011}}
{"token": 932012, "position": "coordinator"}
HTTP 200

POST {{base_url}}/admin/teams/{{team}}/members
Authorization: {{auth_grants_932011}}
{"token": 932013, "position": "member"}
HTTP 200

POST {{base_url}}/admin/teams/{{team}}/members
Authorization: {{auth_grants_932011}}
{"token": 932014, "position": "member"}
HTTP 200

POST {{base_url}}/admin/teams/{{team}}/members/932012/stand-in
Authorization: {{auth_grants_932011}}
{"token": 932014}
HTTP 200

GET {{base_url}}/me/teams
Authorization: {{auth_grants_932012}}
HTTP 200
[Asserts]
jsonpath "$.teams[0].can_schedule" == true

# TC-R21-01: a coordinator schedules, and every present member sees it with all it says.
POST {{base_url}}/me/meetings
Authorization: {{auth_grants_932012}}
{"team_id": {{team}}, "date": "{{meeting_next}}", "time": "22:00", "timezone": "Asia/Kolkata", "length_minutes": 60, "place": "Hurl Room", "link": "https://example.invalid/call", "agenda": "Hurl agenda"}
HTTP 200
[Captures]
coming: jsonpath "$.meeting.id"
[Asserts]
jsonpath "$.meeting.people" count == 3
jsonpath "$.meeting.can_change" == true

GET {{base_url}}/me/meetings?from={{meeting_next}}&to={{meeting_next}}
Authorization: {{auth_grants_932013}}
HTTP 200
[Asserts]
jsonpath "$.meetings" count == 1
jsonpath "$.meetings[0].team.name" == "Hurl Meetings"
jsonpath "$.meetings[0].time" == "22:00"
jsonpath "$.meetings[0].starts_at" endsWith "T16:30:00Z"
jsonpath "$.meetings[0].length_minutes" == 60
jsonpath "$.meetings[0].place" == "Hurl Room"
jsonpath "$.meetings[0].link" == "https://example.invalid/call"
jsonpath "$.meetings[0].can_change" == false

GET {{base_url}}/me/meetings/{{coming}}
Authorization: {{auth_grants_932013}}
HTTP 200
[Asserts]
jsonpath "$.meeting.agenda" == "Hurl agenda"
jsonpath "$.meeting.people[0].number" == null
jsonpath "$.meeting.people[0].name" == "Hurl Meeting Person 932012"

GET {{base_url}}/me/meetings/{{coming}}/person?number=932015
Authorization: {{auth_grants_932012}}
HTTP 200
[Asserts]
jsonpath "$.name" == "Hurl Meeting Person 932015"
jsonpath "$.number" not exists

POST {{base_url}}/me/meetings/{{coming}}/people
Authorization: {{auth_grants_932012}}
{"number": 932015}
HTTP 200
[Asserts]
jsonpath "$.meeting.people" count == 4

# TC-R24-01: a meeting that has begun keeps its minutes and each mark.
POST {{base_url}}/me/meetings
Authorization: {{auth_grants_932012}}
{"team_id": {{team}}, "date": "2026-12-01", "time": "10:00", "timezone": "UTC", "length_minutes": 30}
HTTP 200
[Captures]
past: jsonpath "$.meeting.id"
[Asserts]
jsonpath "$.meeting.waiting" == true

POST {{base_url}}/me/meetings/{{past}}/record
Authorization: {{auth_grants_932012}}
{"marks": [{"number": 932013, "mark": "absent"}, {"number": 932014, "mark": "present"}], "minutes": "Hurl minutes"}
HTTP 200
[Asserts]
jsonpath "$.meeting.status" == "held"
jsonpath "$.meeting.minutes" == "Hurl minutes"
jsonpath "$.meeting.people[0].represented" == true
jsonpath "$.meeting.people[1].mark" == "absent"
jsonpath "$.meeting.people[2].mark" == "present"

# TC-R27-01: a plain member, a stand-in, a guest and HR with no part may change nothing; signed out 401.
PATCH {{base_url}}/me/meetings/{{coming}}
Authorization: {{auth_grants_932013}}
{"place": "x"}
HTTP 403
[Asserts]
jsonpath "$.detail" == "Only a coordinator or data administrator of the team can do that."

POST {{base_url}}/me/meetings/{{coming}}/cancel
Authorization: {{auth_grants_932014}}
{"reason": "x"}
HTTP 403

POST {{base_url}}/me/meetings/{{past}}/record
Authorization: {{auth_grants_932013}}
{"marks": []}
HTTP 403

DELETE {{base_url}}/me/meetings/{{coming}}/people/932013
Authorization: {{auth_grants_932015}}
HTTP 403

POST {{base_url}}/me/meetings
Authorization: {{auth_grants_932013}}
{"team_id": {{team}}, "date": "{{meeting_next}}", "time": "09:00", "timezone": "UTC", "length_minutes": 30}
HTTP 403

GET {{base_url}}/me/meetings/{{coming}}
Authorization: {{auth_grants_932011}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Meeting not found"

GET {{base_url}}/me/meetings/{{coming}}
Authorization: {{auth_grants_932016}}
HTTP 404

GET {{base_url}}/me/meetings/{{coming}}
HTTP 401

# TC-R25-01: cancelled with its reason, and no longer to be recorded.
POST {{base_url}}/me/meetings/{{coming}}/cancel
Authorization: {{auth_grants_932012}}
{"reason": "Hurl reason"}
HTTP 200
[Asserts]
jsonpath "$.meeting.status" == "cancelled"
jsonpath "$.meeting.cancel_reason" == "Hurl reason"

POST {{base_url}}/me/meetings/{{coming}}/record
Authorization: {{auth_grants_932012}}
{"marks": []}
HTTP 409
[Asserts]
jsonpath "$.detail" == "This meeting is cancelled."
