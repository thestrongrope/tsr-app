# GET /classes/{class_id}/conduction on the NEW API only (issue 402; PHP has none of this): conductedRecords counts the conducted sessions of the whole class, as totalRecords counts all of them, whatever page is read; from, to and conducted.
# Variables: base_url and auth_<alias>. CONDUCTION fixtures: class 9471 (teacher 900801 "cd_teacher") has three sessions, one of them not held, and it is not the newest.

GET {{base_url}}/classes/9471/conduction?page=1&pageSize=1
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.sessions" count == 1
jsonpath "$.totalRecords" == 3
jsonpath "$.conductedRecords" == 2

# A period narrows the list and the counts, both ends included (the three sessions are 2025-09-06, 2025-09-13 not held, 2025-09-20).
GET {{base_url}}/classes/9471/conduction?from=2025-09-13&to=2025-09-20
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.sessions" count == 2
jsonpath "$.totalRecords" == 2
jsonpath "$.conductedRecords" == 1
jsonpath "$.listedRecords" not exists

# conducted narrows the list and its pages only.
GET {{base_url}}/classes/9471/conduction?conducted=0&pageSize=1
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.sessions" count == 1
jsonpath "$.sessions[0].conductedOn" == "2025-09-13"
jsonpath "$.totalRecords" == 3
jsonpath "$.conductedRecords" == 2
jsonpath "$.listedRecords" == 1
jsonpath "$.totalPages" == 1.0

GET {{base_url}}/classes/9471/conduction?from=2025-09-20&to=2025-09-06
Authorization: {{auth_cd_teacher}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "from and to must be dates as YYYY-MM-DD, from not after to"

GET {{base_url}}/classes/9471/conduction?conducted=2
Authorization: {{auth_cd_teacher}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "conducted must be 1 or 0"
