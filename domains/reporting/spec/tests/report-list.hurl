# GET /saved-reports contract (new API only; PHP has no saved reports). Run by tools/contract-reports2.sh test.
# Variables: base_url and auth_r2_<alias> (see report-run.hurl).

# 1. TC-REP-R49-02: sign-in (401), no access (403: a plain member, a named grant only, a teacher, a student with the MCQ flag)
GET {{base_url}}/saved-reports
HTTP 401

GET {{base_url}}/saved-reports
Authorization: {{auth_r2_nobody}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/saved-reports
Authorization: {{auth_r2_named}}
HTTP 403

GET {{base_url}}/saved-reports
Authorization: {{auth_r2_teacher}}
HTTP 403

GET {{base_url}}/saved-reports
Authorization: {{auth_r2_mcq}}
HTTP 403

# 2. TC-REP-R49-01: a coordinator gets every report, by group and in order
GET {{base_url}}/saved-reports
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.groups" count == 2
jsonpath "$.groups[0].title" == "Weekly check (new)"
jsonpath "$.groups[0].reports" count == 6
jsonpath "$.groups[0].reports[0].key" == "forms-not-filled"
jsonpath "$.groups[0].reports[0].title" == "Forms not filled"
jsonpath "$.groups[0].reports[0].description" == "Classes with no form for last week"
jsonpath "$.groups[0].reports[0].layout" == "table"
jsonpath "$.groups[0].reports[1].key" == "forms-late"
jsonpath "$.groups[0].reports[2].key" == "classes-not-held"
jsonpath "$.groups[0].reports[3].key" == "subjects-not-taught"
jsonpath "$.groups[0].reports[4].key" == "low-attendance"
jsonpath "$.groups[0].reports[5].key" == "pending-work"
jsonpath "$.groups[1].title" == "Class reports (new)"
jsonpath "$.groups[1].reports" count == 7
jsonpath "$.groups[1].reports[0].key" == "class-summary"
jsonpath "$.groups[1].reports[0].layout" == "table"
jsonpath "$.groups[1].reports[1].key" == "conduction"
jsonpath "$.groups[1].reports[1].layout" == "table"
jsonpath "$.groups[1].reports[2].key" == "mcq-adherence"
jsonpath "$.groups[1].reports[2].layout" == "table"
jsonpath "$.groups[1].reports[3].key" == "weekly"
jsonpath "$.groups[1].reports[3].layout" == "weeks"
jsonpath "$.groups[1].reports[4].key" == "class-sessions"
jsonpath "$.groups[1].reports[4].layout" == "table"
jsonpath "$.groups[1].reports[5].key" == "subjects-taught"
jsonpath "$.groups[1].reports[5].layout" == "table"
jsonpath "$.groups[1].reports[6].key" == "active-teachers"
jsonpath "$.groups[1].reports[6].layout" == "table"

# 3. A reader of one class gets the same list
GET {{base_url}}/saved-reports
Authorization: {{auth_r2_one}}
HTTP 200
[Asserts]
jsonpath "$.groups[*].reports[*]" count == 13
