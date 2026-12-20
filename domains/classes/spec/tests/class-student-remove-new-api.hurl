# POST /classes/{class_id}/students/{token}/remove, the case PHP gets wrong (the new API only): a NUL byte in the reason is a 422, not stored text. Same fixtures as class-student-remove.hurl;
# it removes nobody (the student 900532 of class 9412 stays).
POST {{base_url}}/classes/9412/students/900532/remove
Authorization: {{auth_wr_admin}}
Content-Type: application/json
{"reason": "bad \u0000 reason"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "reason is required and must be at most 500 characters"

GET {{base_url}}/classes/9412/students
Authorization: {{auth_wr_admin}}
HTTP 200
[Asserts]
jsonpath "$.students[?(@.token==900532)].name" == "En Member 900532"

# A teacher of an open level (issue 390, TADD-R7, R2, R3; the new API only: PHP lets only students:enrol remove). ENROLMENT fixtures: 900511 teaches class 9422 (level SALMAN, student 900581) and
# class 9423 (level MIQDAD, student 900583); 900512 teaches nothing in either. The Add file (class-student-add-new-api.hurl) uses the same classes and keeps 900582, so this file touches 900583 only.

# A teacher of a SALMAN class is refused, and the student stays
POST {{base_url}}/classes/9422/students/900581/remove
Authorization: {{auth_en_teacher}}
{"reason": "x"}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to change this class's students"

# A teacher of a class they do not teach is refused
POST {{base_url}}/classes/9423/students/900583/remove
Authorization: {{auth_en_lteacher}}
{"reason": "x"}
HTTP 403

# A teacher of a MIQDAD class removes a student, as a coordinator does: the roster no longer lists them
POST {{base_url}}/classes/9423/students/900583/remove
Authorization: {{auth_en_teacher}}
{"reason": "Invented reason"}
HTTP 200
[Asserts]
jsonpath "$.students[?(@.token==900583)]" not exists
jsonpath "$.removedStudents[?(@.token==900583)].removedReason" == "Invented reason"
