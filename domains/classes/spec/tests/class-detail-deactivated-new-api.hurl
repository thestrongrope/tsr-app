# GET /classes/{class_id} for a deactivated class (issue 382, DEACT-R1 to R3). New API only: PHP answers 404 to everyone.
# Variables: base_url and auth_<alias>. Fixtures: class 9303 (closed, gents, teacher 900301; the student 900311 was removed from it), admin = a super admin (holds deactivated-classes:manage).

# 1. A holder reads it: the card's shape, status I, no join code, no conduction position
GET {{base_url}}/classes/9303
Authorization: {{auth_admin}}
HTTP 200
[Asserts]
jsonpath "$.id" == 9303
jsonpath "$.code" == "CLS-G-002"
jsonpath "$.status" == "I"
jsonpath "$.name" == "Cls Closed Class"
jsonpath "$.joinUrl" == null
jsonpath "$.teacherMobile" == null
jsonpath "$.lastRecitation" == null

# 2. Anyone else gets the 404 of a class that does not exist (same body)
GET {{base_url}}/classes/9303
Authorization: {{auth_teacher_g}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Class not found"

GET {{base_url}}/classes/9303
Authorization: {{auth_student_g}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Class not found"

GET {{base_url}}/classes/9303
Authorization: {{auth_outsider}}
HTTP 404

# 3. An active class answers as before
GET {{base_url}}/classes/9301
Authorization: {{auth_outsider}}
HTTP 403

# 4. A write on the deactivated class is still refused
PUT {{base_url}}/classes/9303
Authorization: {{auth_admin}}
{"name": "Renamed"}
HTTP 404
