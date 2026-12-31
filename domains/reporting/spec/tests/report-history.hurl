# A reader's own history of runs (issue 621, new API only). Run by tools/contract-reports2.sh test, alone and before report-make.hurl.
# Variables: base_url and auth_r2_<alias> (see report-run.hurl). Other files run reports too, so only what is run here is asserted; the entry is removed at the end.

# 1. Sign-in (401), who may not open reports (403)
GET {{base_url}}/report-history
HTTP 401

GET {{base_url}}/report-history
Authorization: {{auth_r2_nobody}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

DELETE {{base_url}}/report-history/class-summary
HTTP 401

DELETE {{base_url}}/report-history/class-summary/runs/1
Authorization: {{auth_r2_nobody}}
HTTP 403

# 2. An entry or a run that is not the reader's (404), and the count (422)
GET {{base_url}}/report-history/made-999999
Authorization: {{auth_r2_coord}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Report not found"

DELETE {{base_url}}/report-history/made-999999
Authorization: {{auth_r2_coord}}
HTTP 404

DELETE {{base_url}}/report-history/class-summary/runs/999999999
Authorization: {{auth_r2_coord}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Run not found"

GET {{base_url}}/report-history?count=201
Authorization: {{auth_r2_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Count must be a number from 1 to 200"

# 3. A report run in TSR is in the history, with its filters
GET {{base_url}}/saved-reports/class-summary?opened=1&search=history-contract
Authorization: {{auth_r2_coord}}
HTTP 200

GET {{base_url}}/report-history?count=200
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.entries[?(@.key == 'class-summary')].last.search" nth 0 == "history-contract"
jsonpath "$.entries[?(@.key == 'class-summary')].canOpen" nth 0 == true
jsonpath "$.entries[?(@.key == 'class-summary')].canSave" nth 0 == false
jsonpath "$.entries[?(@.key == 'class-summary')].needsDays" nth 0 == false
jsonpath "$.entries[?(@.key == 'class-summary')].title" count == 1
jsonpath "$.entries[?(@.key == 'class-summary')].times" count == 1
jsonpath "$.entries[?(@.key == 'class-summary')].lastRunAt" count == 1

GET {{base_url}}/report-history/class-summary
Authorization: {{auth_r2_coord}}
HTTP 200
[Captures]
run: jsonpath "$.runs[0].id"
[Asserts]
jsonpath "$.key" == "class-summary"
jsonpath "$.canOpen" == true
jsonpath "$.runs[0].search" == "history-contract"
jsonpath "$.runs[0].app" == null
jsonpath "$.runs[0].datesChosen" == false
jsonpath "$.runs[0].ranAt" exists
jsonpath "$.runs[0].gender" == 1
jsonpath "$.runs[0].rows" == 0

# 4. The latest questions stay as they were: a run adds none
GET {{base_url}}/report-questions
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.questions[?(@.key == 'class-summary')]" count == 0

# 5. A run, then the entry, is removed
DELETE {{base_url}}/report-history/class-summary/runs/{{run}}
Authorization: {{auth_r2_coord}}
HTTP 204

GET {{base_url}}/saved-reports/class-summary?opened=1&search=history-contract
Authorization: {{auth_r2_coord}}
HTTP 200

DELETE {{base_url}}/report-history/class-summary
Authorization: {{auth_r2_coord}}
HTTP 204

GET {{base_url}}/report-history/class-summary
Authorization: {{auth_r2_coord}}
HTTP 404
