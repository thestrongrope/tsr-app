# The saved reports of the weekly check, GET /saved-reports/{key} with its rows and file (new API only). Run by tools/contract-reports2.sh test.
# Fixtures db/synthetic/saved-reports-fixtures.sql (classes 98111 to 98116, all dates relative to today); r2_week reaches exactly those.

# 1. TC-REP-R42-01: the four lists of the last completed week
GET {{base_url}}/saved-reports/forms-not-filled
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.title" == "Forms not filled"
jsonpath "$.filters.period.canChange" == false
jsonpath "$.filters.city.choices" count == 1
jsonpath "$.filters.city.choices[0]" == "R2week"
jsonpath "$.filters.country.choices[0]" == "India"
jsonpath "$.columns" count == 4
jsonpath "$.columns[3].opens" == false
jsonpath "$.rows" count == 2
jsonpath "$.rows[0].id" == 98111
jsonpath "$.rows[1].id" == 98116
jsonpath "$.rows[0].cells[3]" == "Form not submitted"

GET {{base_url}}/saved-reports/classes-not-held
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98112
jsonpath "$.rows[0].cells[3]" == "No class for 3 weeks"

GET {{base_url}}/saved-reports/classes-not-held/rows/98112?figure=finding
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.columns[0].kind" == "date"
jsonpath "$.rows" count == 3

GET {{base_url}}/saved-reports/subjects-not-taught
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98113
jsonpath "$.rows[0].cells[3]" == "Arabic: not taught for 2 weeks"

GET {{base_url}}/saved-reports/low-attendance
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98114
jsonpath "$.rows[0].cells[3]" == "Attendance 33%"

GET {{base_url}}/saved-reports/low-attendance/rows/98114?figure=finding
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows[0].cells[1]" == 1
jsonpath "$.rows[0].cells[2]" == 3

# 2. TC-REP-R43-01: filled 5 days after is late, 3 days after is not
GET {{base_url}}/saved-reports/forms-late
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.filters.period.canChange" == true
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98115
jsonpath "$.rows[0].cells[3]" == 2

GET {{base_url}}/saved-reports/forms-late/rows/98115?figure=late
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 2
jsonpath "$.rows[0].cells[2]" == 5

GET {{base_url}}/saved-reports/pending-work
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98111

# 3. TC-REP-R4-02: the dates of a choosable period are refused in the pending report's words; a fixed week ignores them
GET {{base_url}}/saved-reports/forms-late?from=2026-01-01
Authorization: {{auth_r2_week}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "from and to must be dates as YYYY-MM-DD, from not after to"

GET {{base_url}}/saved-reports/pending-work?from=2026-02-30&to=2026-03-01
Authorization: {{auth_r2_week}}
HTTP 422

GET {{base_url}}/saved-reports/pending-work?from=2026-03-02&to=2026-03-01
Authorization: {{auth_r2_week}}
HTTP 422

GET {{base_url}}/saved-reports/forms-late?from=2025-01-01&to=2026-01-03
Authorization: {{auth_r2_week}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The range can cover at most a year"

GET {{base_url}}/saved-reports/forms-not-filled?from=x
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 2

# 4. TC-REP-R45-02: a place narrows, an unknown one is refused
GET {{base_url}}/saved-reports/forms-not-filled?country=india&city=r2week
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.filters.city.value" == "R2week"
jsonpath "$.rows" count == 2

GET {{base_url}}/saved-reports/forms-not-filled?city=R2ville
Authorization: {{auth_r2_week}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Unknown city"

GET {{base_url}}/saved-reports/forms-not-filled/download?format=xlsx&country=Nowhere
Authorization: {{auth_r2_week}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Unknown country"

GET {{base_url}}/saved-reports/forms-not-filled/download?format=xlsx
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
header "Content-Disposition" contains "Forms-not-filled.xlsx"

# 5. TC-REP-R48-02: id 0, a word, a class out of reach, a class with nothing to list
GET {{base_url}}/saved-reports/forms-late/rows/0?figure=late
Authorization: {{auth_r2_week}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Class not found"

GET {{base_url}}/saved-reports/forms-late/rows/abc?figure=late
Authorization: {{auth_r2_week}}
HTTP 404

GET {{base_url}}/saved-reports/forms-late/rows/98101?figure=late
Authorization: {{auth_r2_week}}
HTTP 404

GET {{base_url}}/saved-reports/forms-late/rows/98112?figure=late
Authorization: {{auth_r2_week}}
HTTP 404

# 6. TC-REP-R14-03: a member without reports
GET {{base_url}}/saved-reports/pending-work
Authorization: {{auth_r2_nobody}}
HTTP 403
