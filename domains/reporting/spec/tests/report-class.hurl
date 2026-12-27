# Class summary and Conduction as saved reports (new API only). Run by tools/contract-reports2.sh test.
# Fixtures db/synthetic/saved-reports-fixtures.sql (classes 98111 to 98116, dates relative to today); r2_week reaches exactly those. Only 98111 has a schedule, on Mondays, and no form in the last completed week.

# 1. TC-REP-R51-05: access
GET {{base_url}}/saved-reports/class-summary
HTTP 401

GET {{base_url}}/saved-reports/class-summary
Authorization: {{auth_r2_nobody}}
HTTP 403

GET {{base_url}}/saved-reports/conduction
Authorization: {{auth_r2_teacher}}
HTTP 403

# 2. TC-REP-R51-01 and R53-01: the last 28 days hold four Mondays; both shares are named
GET {{base_url}}/saved-reports/class-summary
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.title" == "Class summary"
jsonpath "$.filters.period.canChange" == true
jsonpath "$.columns" count == 18
jsonpath "$.columns[3].key" == "expected"
jsonpath "$.columns[3].opens" == false
jsonpath "$.columns[5].opens" == true
jsonpath "$.columns[8].label" == "Held, of expected"
jsonpath "$.columns[8].kind" == "percent"
jsonpath "$.columns[9].label" == "Held, of forms filled"
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98111
jsonpath "$.rows[0].cells[3]" == 4
jsonpath "$.rows[0].cells[9]" == 100
jsonpath "$.rows[0].message" not exists

# 3. TC-REP-R51-03: what was taught
GET {{base_url}}/saved-reports/class-summary/rows/98111?figure=arabic
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.title" == "R2W-111"
jsonpath "$.columns[0].kind" == "date"
jsonpath "$.columns[1].key" == "topic"
jsonpath "$.rows" count >= 1

GET {{base_url}}/saved-reports/class-summary/rows/98111?figure=expected
Authorization: {{auth_r2_week}}
HTTP 422

# 4. TC-REP-R51-04: the period
GET {{base_url}}/saved-reports/class-summary?from=2026-01-01&to=2026-01-31
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.filters.period.from" == "2026-01-01"
jsonpath "$.filters.period.to" == "2026-01-31"

GET {{base_url}}/saved-reports/class-summary?from=2024-01-01&to=2026-01-01
Authorization: {{auth_r2_week}}
HTTP 422

# 5. TC-REP-R52-01: the last four completed weeks
GET {{base_url}}/saved-reports/conduction?search=R2W-111
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.columns" count == 10
jsonpath "$.columns[3].label" == "Weeks"
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].cells[3]" == 4
jsonpath "$.rows[0].cells[4]" == 3
jsonpath "$.rows[0].cells[5]" == 0
jsonpath "$.rows[0].cells[6]" == 1
jsonpath "$.rows[0].cells[7]" == 75
jsonpath "$.rows[0].cells[8]" == 100

GET {{base_url}}/saved-reports/conduction/rows/98112?figure=notHeld
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.columns" count == 4
jsonpath "$.rows" count == 3
jsonpath "$.rows[0].cells[3]" == "R2 holiday"

# 6. TC-REP-R52-02: chosen days are widened to whole weeks
GET {{base_url}}/saved-reports/conduction?from=2026-12-02&to=2026-12-02
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.filters.period.from" == "2026-11-29"
jsonpath "$.filters.period.to" == "2026-12-05"

# 7. TC-REP-R51-05: no message, and the file
POST {{base_url}}/saved-reports/class-summary/rows/98111/message
Authorization: {{auth_r2_week}}
Content-Type: application/json
{"open": false}
HTTP 404

GET {{base_url}}/saved-reports/conduction/download?format=xlsx
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
header "Content-Disposition" contains "Conduction.xlsx"
