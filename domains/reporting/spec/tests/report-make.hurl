# The reports people make: save, change, share, delete (new API only). Run by tools/contract-reports2.sh test.
# Variables: base_url and auth_r2_<alias> (see report-run.hurl). The one report saved here is deleted at the end.

# 1. TC-REP-R22-03: sign-in (401), who may not make reports (403), before the body is read
POST {{base_url}}/saved-reports
Content-Type: application/json
{"title": "Low", "columns": ["class"]}
HTTP 401

POST {{base_url}}/saved-reports
Authorization: {{auth_r2_coord}}
Content-Type: application/json
{"columns": []}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/saved-reports/figures
Authorization: {{auth_r2_coord}}
HTTP 403

# 2. What the form offers
GET {{base_url}}/saved-reports/figures
Authorization: {{auth_r2_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.fields[0].key" == "class"
jsonpath "$.groups" count == 2
jsonpath "$.groups[0].figures[0].rule" exists
jsonpath "$.groupings" count == 4
jsonpath "$.places" count == 3
jsonpath "$.days" count == 4

# 3. TC-REP-R23-01 and R71-02: what cannot be saved
POST {{base_url}}/saved-reports
Authorization: {{auth_r2_gadmin}}
Content-Type: application/json
{"title": "By name", "columns": ["class"], "search": "Alif"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "A search is not saved with a report"

POST {{base_url}}/saved-reports
Authorization: {{auth_r2_gadmin}}
Content-Type: application/json
{"title": "Marks", "columns": ["marks"]}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Unknown column: marks"

# 4. TC-REP-R68-01: saved, private
POST {{base_url}}/saved-reports
Authorization: {{auth_r2_gadmin}}
Content-Type: application/json
{"title": "Contract levels", "columns": ["mcqPending"], "groupBy": "level", "gender": 1, "days": 28}
HTTP 201
[Captures]
key: jsonpath "$.key"

GET {{base_url}}/saved-reports/{{key}}
Authorization: {{auth_r2_coord}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Report not found"

GET {{base_url}}/saved-reports/{{key}}
Authorization: {{auth_r2_gadmin}}
HTTP 200
[Captures]
group: jsonpath "$.rows[0].id"
[Asserts]
jsonpath "$.title" == "Contract levels"
jsonpath "$.version" == 1
jsonpath "$.made.mine" == true
jsonpath "$.made.shared" == false
jsonpath "$.canCopy" == true

GET {{base_url}}/saved-reports/{{key}}/rows/{{group}}?figure=classes
Authorization: {{auth_r2_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.figure" == "Classes"
jsonpath "$.rows" count >= 1

# 5. TC-REP-R5-01: a change is a new version
GET {{base_url}}/saved-reports/{{key}}/definition
Authorization: {{auth_r2_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.title" == "Contract levels"
jsonpath "$.definition.groupBy" == "level"
jsonpath "$.definition.columns" count == 1

PUT {{base_url}}/saved-reports/{{key}}
Authorization: {{auth_r2_gadmin}}
Content-Type: application/json
{"title": "Contract classes", "columns": ["class", "mcqPending"], "gender": 1}
HTTP 200
[Asserts]
jsonpath "$.key" == "{{key}}"

# 6. TC-REP-R69-01 and R14-06: shared, listed with its maker, opened by a coordinator
PUT {{base_url}}/saved-reports/{{key}}/sharing
Authorization: {{auth_r2_gadmin}}
Content-Type: application/json
{"shared": true}
HTTP 204

GET {{base_url}}/saved-reports
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.groups[0].title" == "Shared by staff"
jsonpath "$.groups[0].reports[?(@.key == '{{key}}')].description" exists
jsonpath "$.groups[0].reports[0].layout" == "table"

GET {{base_url}}/saved-reports/{{key}}
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.version" == 2
jsonpath "$.made.canChange" == false
jsonpath "$.made.canRemove" == false
jsonpath "$.canCopy" == false

GET {{base_url}}/saved-reports/{{key}}/download?format=xlsx
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
header "Content-Disposition" contains "Contract-classes.xlsx"

# 7. TC-REP-R70-01 and R6-01: who may not
DELETE {{base_url}}/saved-reports/{{key}}
Authorization: {{auth_r2_ladmin}}
HTTP 403

PUT {{base_url}}/saved-reports/{{key}}
Authorization: {{auth_r2_super}}
Content-Type: application/json
{"title": "Not mine", "columns": ["class"]}
HTTP 403

DELETE {{base_url}}/saved-reports/class-summary
Authorization: {{auth_r2_super}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "A ready-made report cannot be changed"

# 8. A super admin deletes a shared one
DELETE {{base_url}}/saved-reports/{{key}}
Authorization: {{auth_r2_super}}
HTTP 204

GET {{base_url}}/saved-reports/{{key}}
Authorization: {{auth_r2_gadmin}}
HTTP 404
