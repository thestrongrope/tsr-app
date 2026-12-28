# GET /reports/student-matrix/{token}/rows: the sessions, MCQs and sessions taught behind one student's figures on the Student Matrix, and the matrix's classId and conductionOpens. New API only (PHP has no such route).
# Fixtures, members and dates: report-student-matrix.hurl (db/synthetic/matrix-fixtures.sql). Alpha (929021) in 99101 has four held sessions in 12 months (present at two) and has taught in a closed class.

GET {{base_url}}/reports/student-matrix/929021/rows?class_id=99101
HTTP 401

GET {{base_url}}/reports/student-matrix/929021/rows?class_id=99101
Authorization: {{auth_mx_plain}}
HTTP 403

GET {{base_url}}/reports/student-matrix/929021/rows
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "class_id must be a class"

GET {{base_url}}/reports/student-matrix/929021/rows?class_id=99101&from={{mx_today}}&to={{mx_from3}}
Authorization: {{auth_mx_coord}}
HTTP 422

# 929031 is in 99106, outside the coordinator's cities
GET {{base_url}}/reports/student-matrix/929031/rows?class_id=99106
Authorization: {{auth_mx_coord}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No record of this student in this class for these dates"

GET {{base_url}}/reports/student-matrix/929021/rows?class_id=99101&from={{mx_from12}}&to={{mx_today}}
Authorization: {{auth_mx_coord}}
HTTP 200
[Asserts]
jsonpath "$.token" == "929021"
jsonpath "$.name" == "Mx Alpha"
jsonpath "$.classId" == 99101
jsonpath "$.class" == "MX-G-2"
jsonpath "$.level" == "ABUZAR"
jsonpath "$.from" == {{mx_from12}}
jsonpath "$.to" == {{mx_today}}
jsonpath "$.countedFrom" == {{mx_from12}}
jsonpath "$.summary.sessions" == 4
jsonpath "$.summary.present" == 2
jsonpath "$.summary.attendance" == 50
jsonpath "$.summary.mcqs" == 2
jsonpath "$.summary.mcqAttempted" == 100
jsonpath "$.summary.mcqScore" == 40
jsonpath "$.sessions" count == 4
jsonpath "$.mcqs" count == 2
jsonpath "$.recited" == null
jsonpath "$.taught" == null

# A teacher opens their own class, never the sessions the student taught
GET {{base_url}}/reports/student-matrix/929021/rows?class_id=99101&from={{mx_from12}}&to={{mx_today}}
Authorization: {{auth_mx_teacher11}}
HTTP 200
[Asserts]
jsonpath "$.sessions" count == 4
jsonpath "$.taught" == null

GET {{base_url}}/reports/student-matrix
Authorization: {{auth_mx_coord}}
HTTP 200
[Asserts]
jsonpath "$.rows[?(@.token=='929021' && @.class=='MX-G-2')].classId" == 99101
jsonpath "$.rows[?(@.token=='929021' && @.class=='MX-G-2')].conductionOpens" == false

# TC-MATRIX-R41-03: the rows of a teacher's own students; refused to who teaches nothing; another value of students is 422
GET {{base_url}}/reports/student-matrix/929021/rows?class_id=99101&students=own
Authorization: {{auth_mx_teacher11}}
HTTP 200
[Asserts]
jsonpath "$.taught" == null

GET {{base_url}}/reports/student-matrix/929021/rows?class_id=99101&students=own
Authorization: {{auth_mx_coord}}
HTTP 403

GET {{base_url}}/reports/student-matrix/929021/rows?students=all
Authorization: {{auth_mx_teacher11}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "students must be own"
