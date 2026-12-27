# The Weekly report as a saved report (new API only). Run by tools/contract-reports2.sh test.
# Fixtures db/synthetic/saved-reports-fixtures.sql (classes 98111 to 98116, dates relative to today): 98111 has no form in the last completed week, 98112 was not held in it.

# 1. TC-REP-R57-04: access
GET {{base_url}}/saved-reports/weekly
HTTP 401

GET {{base_url}}/saved-reports/weekly
Authorization: {{auth_r2_nobody}}
HTTP 403

# 2. TC-REP-R57-01 and 02: the last four completed weeks, a column each
GET {{base_url}}/saved-reports/weekly
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.columns" count == 7
jsonpath "$.columns[2].from" not exists
jsonpath "$.columns[3].kind" == "week"
jsonpath "$.columns[3].from" exists
jsonpath "$.columns[3].to" exists
jsonpath "$.columns[3].opens" == false
jsonpath "$.rows" count == 6
jsonpath "$.rows[0].id" == 98111
jsonpath "$.rows[0].cells[5]" == 1
jsonpath "$.rows[0].cells[6]" == null
jsonpath "$.rows[1].cells[6]" == 0
jsonpath "$.rows[0].message" not exists

# 3. TC-REP-R57-03: chosen days are widened to whole weeks
GET {{base_url}}/saved-reports/weekly?from=2026-12-04&to=2026-12-07
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.columns" count == 5
jsonpath "$.columns[3].key" == "2026-11-29"
jsonpath "$.columns[3].label" == "29 Nov to 5 Dec 2026"
jsonpath "$.columns[4].to" == "2026-12-12"

# 4. TC-REP-R57-04: no week opens rows; the file
GET {{base_url}}/saved-reports/weekly/rows/98111?figure=2026-11-29
Authorization: {{auth_r2_week}}
HTTP 422

GET {{base_url}}/saved-reports/weekly/download?format=xlsx
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
header "Content-Disposition" contains "Weekly-report.xlsx"
