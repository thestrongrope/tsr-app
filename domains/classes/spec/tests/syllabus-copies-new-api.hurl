# Syllabus hard copies (issue 400, SYLREQ-R1 to R14): the teacher's three routes and the desk's two. New API only: PHP has no such routes.
# Variables: base_url and auth_<alias>. Fixtures: db/synthetic/classes-syllabus-copies-fixtures.sql: hc_teacher teaches the gents class 9861 (two active students), hc_lteacher the ladies class 9862,
# hc_handler handles the gents classes of Hcville. Items of the level: 9302 'Cls syllabus a', 9301 'Cls syllabus b'; 9303 is hidden. Other fixtures' requests are never listed: asserts name this file's own.

# 1. The teacher's form: one copy for each active student, the active items in their order, no request yet
GET {{base_url}}/classes/9861/syllabus-copies
Authorization: {{auth_hc_teacher}}
HTTP 200
[Asserts]
jsonpath "$.defaultCopies" == 2
jsonpath "$.items[0].id" == 9302
jsonpath "$.items[0].subject" == "Cls syllabus a"
jsonpath "$.items[1].id" == 9301
jsonpath "$.items[?(@.id == 9303)]" not exists
jsonpath "$.requests" count == 0

# 2. Refused: signed out, another class's teacher, a handler who does not teach it, an unknown class
GET {{base_url}}/classes/9861/syllabus-copies
HTTP 401

GET {{base_url}}/classes/9861/syllabus-copies
Authorization: {{auth_hc_lteacher}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

POST {{base_url}}/classes/9861/syllabus-copies
Authorization: {{auth_hc_handler}}
{"syllabusId": 9301, "copies": 5}
HTTP 403

GET {{base_url}}/classes/99999999/syllabus-copies
Authorization: {{auth_hc_teacher}}
HTTP 403

# 3. A body that is not a request, and an item that cannot be asked for
POST {{base_url}}/classes/9861/syllabus-copies
Authorization: {{auth_hc_teacher}}
{"syllabusId": 9301, "copies": 0}
HTTP 422
[Asserts]
jsonpath "$.detail" == "copies must be a whole number from 1 to 500"

POST {{base_url}}/classes/9861/syllabus-copies
Authorization: {{auth_hc_teacher}}
{"syllabusId": 9303, "copies": 5}
HTTP 422
[Asserts]
jsonpath "$.detail" == "That subject is not in this class's syllabus"

# 4. A request is recorded
POST {{base_url}}/classes/9861/syllabus-copies
Authorization: {{auth_hc_teacher}}
{"syllabusId": 9301, "copies": 12, "note": "  Before the exam "}
HTTP 201
[Captures]
first: jsonpath "$.requests[0].id"
[Asserts]
jsonpath "$.requests" count == 1
jsonpath "$.requests[0].classId" == 9861
jsonpath "$.requests[0].classCode" == "HC-G-861"
jsonpath "$.requests[0].subject" == "Cls syllabus b"
jsonpath "$.requests[0].copies" == 12
jsonpath "$.requests[0].note" == "Before the exam"
jsonpath "$.requests[0].status" == "open"
jsonpath "$.requests[0].requestedBy" == "Hc Member 903701"
jsonpath "$.requests[0].requestedAt" matches /Z$/
jsonpath "$.requests[0].closedAt" == null

# 5. A second open one for the same subject is refused; another subject is not
POST {{base_url}}/classes/9861/syllabus-copies
Authorization: {{auth_hc_teacher}}
{"syllabusId": 9301, "copies": 3}
HTTP 409
[Asserts]
jsonpath "$.detail" == "A request for that subject is already open"

POST {{base_url}}/classes/9861/syllabus-copies
Authorization: {{auth_hc_teacher}}
{"syllabusId": 9302, "copies": 3}
HTTP 201
[Captures]
second: jsonpath "$.requests[0].id"
[Asserts]
jsonpath "$.requests" count == 2

POST {{base_url}}/classes/9862/syllabus-copies
Authorization: {{auth_hc_lteacher}}
{"syllabusId": 9301, "copies": 4}
HTTP 201
[Captures]
ladies: jsonpath "$.requests[0].id"

# 6. The desk lists the classes in reach only, and a teacher has no desk
GET {{base_url}}/admin/syllabus-copies?status=open
Authorization: {{auth_hc_handler}}
HTTP 200
[Asserts]
jsonpath "$.complete" == true
jsonpath "$.requests[?(@.classId == 9861)]" count == 2
jsonpath "$.requests[?(@.classId == 9862)]" not exists

GET {{base_url}}/admin/syllabus-copies
Authorization: {{auth_hc_teacher}}
HTTP 403

GET {{base_url}}/admin/syllabus-copies?status=lost
Authorization: {{auth_hc_handler}}
HTTP 422

# 7. Closing: an outcome is needed, a request out of reach is refused, the first outcome is kept
POST {{base_url}}/admin/syllabus-copies/{{first}}/close
Authorization: {{auth_hc_handler}}
{"status": "open"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "status must be fulfilled or declined"

POST {{base_url}}/admin/syllabus-copies/{{ladies}}/close
Authorization: {{auth_hc_handler}}
{"status": "fulfilled"}
HTTP 403

POST {{base_url}}/admin/syllabus-copies/{{first}}/close
Authorization: {{auth_hc_handler}}
{"status": "fulfilled", "note": "Left at the hall"}
HTTP 200
[Asserts]
jsonpath "$.status" == "fulfilled"

POST {{base_url}}/admin/syllabus-copies/{{first}}/close
Authorization: {{auth_hc_handler}}
{"status": "declined"}
HTTP 409
[Asserts]
jsonpath "$.detail" == "That request is no longer open"

POST {{base_url}}/admin/syllabus-copies/99999999/close
Authorization: {{auth_hc_handler}}
{"status": "declined"}
HTTP 404

# 8. The teacher cancels an open one, not a closed one, and reads what became of both
POST {{base_url}}/classes/9861/syllabus-copies/{{second}}/cancel
Authorization: {{auth_hc_teacher}}
{}
HTTP 200
[Asserts]
jsonpath "$.requests[0].status" == "cancelled"
jsonpath "$.requests[1].status" == "fulfilled"
jsonpath "$.requests[1].closingNote" == "Left at the hall"
jsonpath "$.requests[1].closedBy" == "Hc Member 903703"

POST {{base_url}}/classes/9861/syllabus-copies/{{first}}/cancel
Authorization: {{auth_hc_teacher}}
{}
HTTP 409

POST {{base_url}}/classes/9861/syllabus-copies/{{ladies}}/cancel
Authorization: {{auth_hc_teacher}}
{}
HTTP 404
