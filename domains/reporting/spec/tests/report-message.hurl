# The WhatsApp button of the saved reports, POST /saved-reports/{key}/rows/{id}/message (new API only). Run by tools/contract-reports2.sh test.
# Fixtures db/synthetic/saved-reports-fixtures.sql, which also empties the record of openings of its classes and of r2_week. Teacher 921014's number is r2_week's to see; 921015's (class 98116) is not.

# 1. TC-REP-R28: the row offers the button only where the number may be seen
GET {{base_url}}/saved-reports/forms-not-filled
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows[0].id" == 98111
jsonpath "$.rows[0].message.canOpen" == true
jsonpath "$.rows[0].message.openedBy" == null
jsonpath "$.rows[0].message.openedAt" == null
jsonpath "$.rows[1].id" == 98116
jsonpath "$.rows[1].message.canOpen" == false

# 2. TC-REP-R24, R26: the text first, without a number
POST {{base_url}}/saved-reports/forms-not-filled/rows/98111/message
Authorization: {{auth_r2_week}}
{"open": false}
HTTP 200
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.text" == "Salaamun Alaikum\n\nClass Number: R2W-111\nPending C Form(s): 1\n\nTSR CC Team"
jsonpath "$.number" not exists

POST {{base_url}}/saved-reports/forms-late/rows/98115/message
Authorization: {{auth_r2_week}}
{"open": false}
HTTP 200
[Asserts]
jsonpath "$.text" contains "C Form(s) filled more than 3 days after class: 2"

# 3. TC-REP-R29, R30: opening gives the number and marks the row
POST {{base_url}}/saved-reports/forms-not-filled/rows/98111/message
Authorization: {{auth_r2_week}}
{"gender": 1, "open": true}
HTTP 200
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.number" == "+910000921014"
jsonpath "$.text" contains "Class Number: R2W-111"

GET {{base_url}}/saved-reports/forms-not-filled
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows[0].message.openedBy" == "R2 Member 921009"
jsonpath "$.rows[0].message.openedAt" exists

# 4. The refusals: none carries a number
POST {{base_url}}/saved-reports/forms-not-filled/rows/98116/message
Authorization: {{auth_r2_week}}
{"open": true}
HTTP 403
[Asserts]
jsonpath "$.detail" == "This teacher's number is not available to you"
jsonpath "$.number" not exists

POST {{base_url}}/saved-reports/forms-not-filled/rows/98112/message
Authorization: {{auth_r2_week}}
{"open": true}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Class not found"

POST {{base_url}}/saved-reports/forms-not-filled/rows/0/message
Authorization: {{auth_r2_week}}
{"open": true}
HTTP 404

POST {{base_url}}/saved-reports/mcq-adherence/rows/98111/message
Authorization: {{auth_r2_week}}
{"open": true}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Report not found"

POST {{base_url}}/saved-reports/forms-late/rows/98115/message
Authorization: {{auth_r2_week}}
{"open": true, "from": "2026-01-01"}
HTTP 422

POST {{base_url}}/saved-reports/forms-not-filled/rows/98111/message
Authorization: {{auth_r2_nobody}}
{"open": true}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

POST {{base_url}}/saved-reports/forms-not-filled/rows/98111/message
{"open": true}
HTTP 401
