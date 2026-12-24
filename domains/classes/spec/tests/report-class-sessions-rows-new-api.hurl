# The class session history over a period, the rows behind the Class summary's figures (issue 416), new API only. Variables: base_url and auth_<alias>. B5A fixtures (see report-conduction.hurl).
# The summary of 11-2025 counts 2025-10-26 to 2025-12-06. 9581 has slots Monday and Thursday (12 in the period) and sessions on 3, 10, 13, 17, 24 and 27 Nov, the first and last not held. 9584 is outside the coordinator's reach.

# 1. Without sign-in: 401; without reports:read: 403, before the dates are read
GET {{base_url}}/reports/class-sessions/9581?from=x
HTTP 401

GET {{base_url}}/reports/class-sessions/9581?from=x
Authorization: {{auth_outsider}}
HTTP 403

# 2. The period: the sessions, their figures and the slot days without a form
GET {{base_url}}/reports/class-sessions/9581?from=2025-10-26&to=2025-12-06
Authorization: {{auth_rp_coord}}
HTTP 200
[Asserts]
jsonpath "$.from" == "2025-10-26"
jsonpath "$.to" == "2025-12-06"
jsonpath "$.sessions" count == 6
jsonpath "$.sessions[0].held" == false
jsonpath "$.sessions[0].marked" == 0
jsonpath "$.sessions[0].subjects" count == 0
jsonpath "$.sessions[4].date" == "2025-11-10"
jsonpath "$.sessions[4].duration" == 45
jsonpath "$.sessions[4].subjects[0]" == "arabic"
jsonpath "$.sessions[4].subjects[1]" == "aqaed"
jsonpath "$.sessions[4].subjects" count == 2
jsonpath "$.notFilled" count == 6
jsonpath "$.notFilled[0]" == "2025-10-27"
jsonpath "$.notFilled[1]" == "2025-10-30"
jsonpath "$.notFilled[2]" == "2025-11-06"
jsonpath "$.notFilled[3]" == "2025-11-20"
jsonpath "$.notFilled[4]" == "2025-12-01"
jsonpath "$.notFilled[5]" == "2025-12-04"

# 3. Both edge days are in, the days outside are not
GET {{base_url}}/reports/class-sessions/9581?from=2025-11-10&to=2025-11-24
Authorization: {{auth_rp_coord}}
HTTP 200
[Asserts]
jsonpath "$.sessions" count == 4
jsonpath "$.sessions[0].date" == "2025-11-24"
jsonpath "$.sessions[3].date" == "2025-11-10"

# 4. Without dates: every session, the three period fields null
GET {{base_url}}/reports/class-sessions/9581
Authorization: {{auth_rp_coord}}
HTTP 200
[Asserts]
jsonpath "$.sessions" count == 6
jsonpath "$.sessions[4].duration" == 45
jsonpath "$.from" == null
jsonpath "$.to" == null
jsonpath "$.notFilled" == null

# 5. Out of reach: nothing, as for a class that does not exist
GET {{base_url}}/reports/class-sessions/9584?from=2025-10-26&to=2025-12-06
Authorization: {{auth_rp_coord}}
HTTP 200
[Asserts]
jsonpath "$.sessions" count == 0
jsonpath "$.notFilled" count == 0

# 6. One date without the other, or a range the wrong way round: 422
GET {{base_url}}/reports/class-sessions/9581?from=2025-11-01
Authorization: {{auth_rp_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "from and to must be dates as YYYY-MM-DD, from not after to"

GET {{base_url}}/reports/class-sessions/9581?from=2025-11-02&to=2025-11-01
Authorization: {{auth_rp_coord}}
HTTP 422
