# GET /classes: the new mcqAdmin field, on the NEW API only (tools/classes-contract.sh skips files named *-new-api.hurl on the PHP side; PHP's item has no mcqAdmin).
# Variables: base_url and auth_<alias>. Fixtures: class 9301 (student 900311 attends with no flag; teacher 900301). The true case is in db/tests/ClassReadFieldsTests.cs.

GET {{base_url}}/classes
Authorization: {{auth_student_g}}
HTTP 200
[Asserts]
jsonpath "$[0].id" == 9301
jsonpath "$[0].role" == "attending"
jsonpath "$[0].mcqAdmin" == false

GET {{base_url}}/classes
Authorization: {{auth_teacher_g}}
HTTP 200
[Asserts]
jsonpath "$[0].role" == "conducting"
jsonpath "$[0].mcqAdmin" == false
