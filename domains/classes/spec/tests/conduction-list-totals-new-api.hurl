# GET /classes/{class_id}/conduction on the NEW API only: conductedRecords counts the conducted sessions of the whole class, as totalRecords counts all of them, whatever page is read (issue 402). PHP has no such field.
# Variables: base_url and auth_<alias>. CONDUCTION fixtures: class 9471 (teacher 900801 "cd_teacher") has three sessions, one of them not held, and it is not the newest.

GET {{base_url}}/classes/9471/conduction?page=1&pageSize=1
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.sessions" count == 1
jsonpath "$.totalRecords" == 3
jsonpath "$.conductedRecords" == 2
