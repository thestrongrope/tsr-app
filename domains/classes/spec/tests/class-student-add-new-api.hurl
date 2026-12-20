# POST /classes/{class_id}/students, a teacher of an open level (issue 390, TADD-R1 to R3, R5, R6; the new API only: PHP lets only students:enrol add). Same ENROLMENT fixtures as class-student-add.hurl
# (tools/classes-contract.sh): 900511 teaches class 9422 (level SALMAN) and class 9423 (level MIQDAD); 900512 teaches the ladies class 9414 and nothing in 9423; 900582 is a free gents member.

# 1. A teacher of a SALMAN class is refused, and nothing is added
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

# 3. A teacher of a MIQDAD class adds a member of its gender: on the roster, with the contact details blanked (the caller may not update the class)
POST {{base_url}}/classes/9423/students
Authorization: {{auth_en_teacher}}
{"token": 900582}
HTTP 200
[Asserts]
jsonpath "$.students[?(@.token==900582)].name" == "En Member 900582"
jsonpath "$.students[?(@.token==900582)].email" == null

# 4. Adding the same member again changes nothing
POST {{base_url}}/classes/9423/students
Authorization: {{auth_en_teacher}}
{"token": 900582}
HTTP 200
[Asserts]
jsonpath "$.students[?(@.token==900582)].name" == "En Member 900582"

# 5. The same checks as for a coordinator: a ladies member of a gents class is refused
POST {{base_url}}/classes/9423/students
Authorization: {{auth_en_teacher}}
{"token": 900542}
HTTP 422
[Asserts]
jsonpath "$.detail" matches /gender does not match/

# 6. The roster read says so: the teacher may change the students of 9423 and not of 9422
GET {{base_url}}/classes/9423/students
Authorization: {{auth_en_teacher}}
HTTP 200
[Asserts]
jsonpath "$.canChangeStudents" == true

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

# 7. A teacher of the open-level class is still refused restore, a transfer and a bulk add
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
