# POST /classes/{class_id}/students by a teacher: refused on every level, because the teacher's right (issue 390) is switched off (capabilities/teacher-enrol.md). The new API only. Same ENROLMENT fixtures as class-student-add.hurl
# (tools/classes-contract.sh): 900511 teaches class 9422 (level SALMAN) and class 9423 (level MIQDAD); 900512 teaches the ladies class 9414 and nothing in 9423; 900582 is a free gents member.

# 1. A teacher of a SALMAN class is refused
POST {{base_url}}/classes/9422/students
Authorization: {{auth_en_teacher}}
{"token": 900582}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to change this class's students"

# 2. A teacher of a class they do not teach is refused, whatever its level
POST {{base_url}}/classes/9423/students
Authorization: {{auth_en_lteacher}}
{"token": 900582}
HTTP 403

# 3. A teacher of a MIQDAD class is refused too, and nothing is added
POST {{base_url}}/classes/9423/students
Authorization: {{auth_en_teacher}}
{"token": 900582}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to change this class's students"

# 4. The roster read says so: the teacher may change the students of neither class, an administrator may
GET {{base_url}}/classes/9423/students
Authorization: {{auth_en_teacher}}
HTTP 200
[Asserts]
jsonpath "$.canChangeStudents" == false
jsonpath "$.students[?(@.token==900582)]" not exists

GET {{base_url}}/classes/9422/students
Authorization: {{auth_en_teacher}}
HTTP 200
[Asserts]
jsonpath "$.canChangeStudents" == false

GET {{base_url}}/classes/9422/students
Authorization: {{auth_wr_admin}}
HTTP 200
[Asserts]
jsonpath "$.canChangeStudents" == true

# 5. The teacher is refused restore, a transfer and a bulk add
POST {{base_url}}/classes/9423/students/900583/restore
Authorization: {{auth_en_teacher}}
{}
HTTP 403

POST {{base_url}}/classes/9423/students/900583/transfer
Authorization: {{auth_en_teacher}}
{"toClassId": 9422}
HTTP 403

POST {{base_url}}/classes/9423/students/bulk
Authorization: {{auth_en_teacher}}
{"lines": ["Nobody"]}
HTTP 403
