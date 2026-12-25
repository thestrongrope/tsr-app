# GET /reports/pending, its download and the reminder's preview with chosen days (fromDay, toDay: YYYY-MM-DD), new API only (issue 381; PHP takes months only). Nothing here sends.
# B5C fixtures (see report-pending.hurl): rc_coord; 9565 (Wednesdays) misses 1, 22 and 29 October 2025; 9564 has an unpublished MCQ and no missing form in October.

# 1. The days are the period, and win over months
GET {{base_url}}/reports/pending?fromDay=2025-10-01&toDay=2025-10-22&from=01-2024&to=01-2024
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.from" == "10-2025"
jsonpath "$.to" == "10-2025"
jsonpath "$.periodFrom" == "2025-10-01"
jsonpath "$.periodTo" == "2025-10-22"
jsonpath "$.teachers[0].classes[0].classId" == 9565
jsonpath "$.teachers[0].classes[0].dates" count == 2
jsonpath "$.teachers[0].classes[0].dates[0]" == "2025-10-01"
jsonpath "$.teachers[0].classes[0].dates[1]" == "2025-10-22"

# 2. The reminder's preview lists the dates of the days sent
POST {{base_url}}/reports/pending/nudge
Authorization: {{auth_rc_coord}}
{"teacher": 901911, "fromDay": "2025-10-01", "toDay": "2025-10-31"}
HTTP 200
[Asserts]
jsonpath "$.body" == "Salaamun Alaikum\n\nClass Number: RC-G-565\nPending C Form(s): 3\n1 Oct, 22 Oct, 29 Oct\n\nClass Number: RC-G-564\nPending MCQ(s): 1\n\nTSR CC Team"
jsonpath "$.sent" == false

# 3. The download is named by the days
GET {{base_url}}/reports/pending/download?format=xlsx&fromDay=2025-10-01&toDay=2025-10-31
Authorization: {{auth_rc_coord}}
HTTP 200
Content-Disposition: attachment; filename="Pending-Gents-2025-10-01-to-2025-10-31.xlsx"

# 4. Both days or neither, real days, in order, at most 366 days apart
GET {{base_url}}/reports/pending?fromDay=2025-10-01
Authorization: {{auth_rc_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "from and to must be dates as YYYY-MM-DD, from not after to"

GET {{base_url}}/reports/pending?fromDay=2025-10-02&toDay=2025-10-01
Authorization: {{auth_rc_coord}}
HTTP 422

GET {{base_url}}/reports/pending?fromDay=2025-02-30&toDay=2025-03-01
Authorization: {{auth_rc_coord}}
HTTP 422

GET {{base_url}}/reports/pending?fromDay=%00&toDay=2025-03-01
Authorization: {{auth_rc_coord}}
HTTP 422

GET {{base_url}}/reports/pending?fromDay=2025-01-01&toDay=2026-01-03
Authorization: {{auth_rc_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The range can cover at most a year"

GET {{base_url}}/reports/pending/download?format=xlsx&toDay=2025-10-01
Authorization: {{auth_rc_coord}}
HTTP 422

POST {{base_url}}/reports/pending/nudge
Authorization: {{auth_rc_coord}}
{"teacher": 901911, "fromDay": "2025-10-01"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "from and to must be dates as YYYY-MM-DD, from not after to"
