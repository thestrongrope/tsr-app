# POST /saved-reports/preview contract (new API only; PHP has no saved reports). Run by tools/contract-reports2.sh test.
# Variables: base_url and auth_r2_<alias> (see report-run.hurl). Nothing is saved.

# 1. TC-REP-R22-02: sign-in (401), who may not make reports (403: a coordinator, a plain member), before the body is read
POST {{base_url}}/saved-reports/preview
Content-Type: application/json
{"columns": ["class"]}
HTTP 401

POST {{base_url}}/saved-reports/preview
Authorization: {{auth_r2_coord}}
Content-Type: application/json
{"columns": []}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

POST {{base_url}}/saved-reports/preview/rows/98101?figure=classes
Authorization: {{auth_r2_nobody}}
Content-Type: application/json
{"columns": [], "groupBy": "level"}
HTTP 403

# 2. TC-REP-R71-02: what is not known is named
POST {{base_url}}/saved-reports/preview
Authorization: {{auth_r2_super}}
Content-Type: application/json
{"columns": ["class", "marks"]}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Unknown column: marks"

# 3. TC-REP-R59-02: chosen columns in their order, in the shape of a ready-made report
POST {{base_url}}/saved-reports/preview?gender=1
Authorization: {{auth_r2_super}}
Content-Type: application/json
{"columns": ["class", "mcqAdherence", "held", "attendance"], "conditions": [{"field": "mcqExpected", "is": "atLeast", "value": 1}], "orderBy": "mcqAdherence", "descending": true}
HTTP 200
[Asserts]
jsonpath "$.key" == "preview"
jsonpath "$.scopeNote" == "Only the classes you may see. Only rows with MCQs in the syllabus at least 1. Ordered by MCQ adherence, highest first"
jsonpath "$.filters.gender.value" == 1
jsonpath "$.filters.period.canChange" == true
jsonpath "$.columns" count == 4
jsonpath "$.columns[0].key" == "class"
jsonpath "$.columns[1].kind" == "percent"
jsonpath "$.columns[1].rule" exists
jsonpath "$.columns[1].opens" == false
jsonpath "$.rows" count >= 1
jsonpath "$.rows[0].id" isInteger
jsonpath "$.rows[0].cells" count == 4
jsonpath "$.rows[0].message" not exists

# 4. TC-REP-R62-04 and R64-03: a row for each level with its number of classes, whose figures open; only MCQs, so no period
POST {{base_url}}/saved-reports/preview?gender=1
Authorization: {{auth_r2_gadmin}}
Content-Type: application/json
{"columns": ["mcqPending"], "groupBy": "level"}
HTTP 200
[Captures]
group: jsonpath "$.rows[0].id"
classes: jsonpath "$.rows[0].cells[1]"
[Asserts]
jsonpath "$.scopeNote" == "Only the classes you may see. One row for each level"
jsonpath "$.filters.period" not exists
jsonpath "$.columns[0].key" == "level"
jsonpath "$.columns[1].key" == "classes"
jsonpath "$.columns[2].opens" == true

POST {{base_url}}/saved-reports/preview/rows/{{group}}?gender=1&figure=mcqPending
Authorization: {{auth_r2_gadmin}}
Content-Type: application/json
{"columns": ["mcqPending"], "groupBy": "level"}
HTTP 200
[Asserts]
jsonpath "$.figure" == "MCQs pending"
jsonpath "$.columns" count == 4
jsonpath "$.rows" count == {{classes}}

POST {{base_url}}/saved-reports/preview/rows/0?figure=mcqPending
Authorization: {{auth_r2_gadmin}}
Content-Type: application/json
{"columns": ["mcqPending"], "groupBy": "level"}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Group not found"
