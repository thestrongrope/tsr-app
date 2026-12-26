# GET /reports/registrations/removed contract (issue 391; new API only): the people removed from a class who are in no active class.
# Variables: base_url and auth_<alias> (db/synthetic/membership-regcat-fixtures.sql). The database holds other people too, so every case looks at the fixture members only.

# 1. Without sign-in: 401; without registrations:read: 403
GET {{base_url}}/reports/registrations/removed
HTTP 401

GET {{base_url}}/reports/registrations/removed
Authorization: {{auth_regcat_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

# 2. Removed twice: once, with the class left last (deactivated) and the earlier one; an active or placeholder person is not listed
GET {{base_url}}/reports/registrations/removed
Authorization: {{auth_regcat_admin}}
HTTP 200
[Asserts]
jsonpath "$.gender" == 1
jsonpath "$.complete" == true
jsonpath "$.people[?(@.token==906113)].classCode" == "RGC-G-92"
jsonpath "$.people[?(@.token==906113)].teacherName" == "Regcat Member 906105"
jsonpath "$.people[?(@.token==906113)].joinedOn" == "2025-04-01"
jsonpath "$.people[?(@.token==906113)].leftOn" == "2025-06-11"
jsonpath "$.people[?(@.token==906113)].days" == 71
jsonpath "$.people[?(@.token==906113)].reason" == "Class deactivated: regcat"
jsonpath "$.people[?(@.token==906113)].requestedClass" == "RGC-G-91"
jsonpath "$.people[?(@.token==906113)].earlierClasses[0].classCode" == "RGC-G-91"
jsonpath "$.people[?(@.token==906113)].earlierClasses[0].reason" == "Regcat moved away"
jsonpath "$.people[?(@.token==906115)]" not exists
jsonpath "$.people[?(@.token==906116)]" not exists
jsonpath "$.people[?(@.token==906114)]" not exists

# 3. Gender reach; an unrecorded joined date is null
GET {{base_url}}/reports/registrations/removed?gender=1
Authorization: {{auth_regcat_ladies_admin}}
HTTP 200
[Asserts]
jsonpath "$.gender" == 2
jsonpath "$.people[?(@.token==906114)].joinedOn" == null
jsonpath "$.people[?(@.token==906114)].days" == null
jsonpath "$.people[?(@.token==906113)]" not exists

GET {{base_url}}/reports/registrations/removed?gender=2
Authorization: {{auth_regcat_coord}}
HTTP 200
[Asserts]
jsonpath "$.gender" == 1
jsonpath "$.people[?(@.token==906113)]" exists
jsonpath "$.people[?(@.token==906114)]" not exists
