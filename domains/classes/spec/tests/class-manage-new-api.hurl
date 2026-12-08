# GET /classes/{class_id}/manage: the new fields, on the NEW API only (tools/classes-contract.sh skips files named *-new-api.hurl on the PHP side; PHP's class object has no extraStudents).
# Variables: base_url and auth_<alias>. Fixtures: class 9301 and 9302 hold no legacy extra-student text (the text and white-space cases are in db/tests/ClassReadFieldsTests.cs).

GET {{base_url}}/classes/9301/manage
Authorization: {{auth_admin}}
HTTP 200
[Asserts]
jsonpath "$.class.extraStudents" exists
jsonpath "$.class.extraStudents" == null
