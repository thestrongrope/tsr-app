# The Student Matrix cases that run on the new API only (tools/contract-matrix.sh skips this file on PHP).
# Variables: base_url, auth_<alias>, mx_today, mx_from12.
# Issue 330: the teacher cases live here (PHP gives a teacher 403; the new API gives the rows of the classes they teach).

# MATRIX-D7: a months[] key is refused whatever follows it (PHP: 6 months when a plain months= comes last)
GET {{base_url}}/reports/student-matrix?months%5B%5D=3&months=6
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

# TC-MATRIX-R29-01: an administrator's pdf (PHP's Dompdf can run out of memory on the whole synthetic database)
GET {{base_url}}/reports/student-matrix/download?format=pdf
Authorization: {{auth_mx_super}}
HTTP 200
Content-Type: application/pdf
Content-Disposition: attachment; filename="Student-matrix-{{mx_from12}}-to-{{mx_today}}.pdf"
[Asserts]
bytes startsWith hex,25504446;

# TC-MATRIX-R30-01: a teacher (mx_teacher11 teaches MX-G-2 and MX-G-10) sees only the students of those classes
GET {{base_url}}/reports/student-matrix?months=12
Authorization: {{auth_mx_teacher11}}
HTTP 200
[Asserts]
jsonpath "$.rows[?(@.class=='MX-G-2')]" exists
jsonpath "$.rows[?(@.class=='MX-G-10')]" exists
jsonpath "$.rows[?(@.class!='MX-G-2' && @.class!='MX-G-10')]" not exists

# TC-MATRIX-R31-02: the download obeys the same filter and the months
GET {{base_url}}/reports/student-matrix/download?format=xlsx&months=3
Authorization: {{auth_mx_teacher11}}
HTTP 200
Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet

GET {{base_url}}/reports/student-matrix?months=7
Authorization: {{auth_mx_teacher11}}
HTTP 422

# TC-MATRIX-R33-02: a class admin who teaches nothing is refused, screen and download
GET {{base_url}}/reports/student-matrix
Authorization: {{auth_mx_classadmin}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/reports/student-matrix/download?format=xlsx
Authorization: {{auth_mx_classadmin}}
HTTP 403

# TC-MATRIX-R35-02: a teacher is refused every other report
GET {{base_url}}/reports/students
Authorization: {{auth_mx_teacher11}}
HTTP 403

GET {{base_url}}/reports/pending
Authorization: {{auth_mx_teacher11}}
HTTP 403

# TC-MATRIX-R37-02: a coordinator keeps the coordinator's reach (mx_coord teaches nothing here: the rows are the existing ten)
GET {{base_url}}/reports/student-matrix?months=12
Authorization: {{auth_mx_coord}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 10

# TC-MATRIX-R30-04: a teacher of a MIQDAD class (mx_teacher = 929023 leads MX-G-3) sees its students at any level
GET {{base_url}}/reports/student-matrix?months=12
Authorization: {{auth_mx_teacher}}
HTTP 200
[Asserts]
jsonpath "$.rows[?(@.class=='MX-G-3')]" exists
jsonpath "$.rows[?(@.class!='MX-G-3')]" not exists

# TC-MATRIX-R41-04: students=own is for whoever teaches: a coordinator and a super administrator who teach nothing, and a class admin, are refused
GET {{base_url}}/reports/student-matrix?students=own
Authorization: {{auth_mx_coord}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/reports/student-matrix?students=own
Authorization: {{auth_mx_super}}
HTTP 403

GET {{base_url}}/reports/student-matrix/download?format=xlsx&students=own
Authorization: {{auth_mx_classadmin}}
HTTP 403

# TC-MATRIX-R41-01, R41-02: a teacher's own, screen and file
GET {{base_url}}/reports/student-matrix?students=own
Authorization: {{auth_mx_teacher11}}
HTTP 200
[Asserts]
jsonpath "$.rows[?(@.class=='MX-G-2')]" exists
jsonpath "$.rows[?(@.class!='MX-G-2' && @.class!='MX-G-10')]" not exists

GET {{base_url}}/reports/student-matrix/download?format=xlsx&students=own
Authorization: {{auth_mx_teacher11}}
HTTP 200
Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet

# TC-MATRIX-R41-05: any other value, a repeated or a students[] key is 422 before the period; an empty one is as absent (TC-MATRIX-R37-03)
GET {{base_url}}/reports/student-matrix?students=all&months=7
Authorization: {{auth_mx_teacher11}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "students must be own"

GET {{base_url}}/reports/student-matrix?students=OWN
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "students must be own"

GET {{base_url}}/reports/student-matrix?students=own&students=own
Authorization: {{auth_mx_teacher11}}
HTTP 422

GET {{base_url}}/reports/student-matrix/download?format=xlsx&students%5B%5D=own
Authorization: {{auth_mx_teacher11}}
HTTP 422

GET {{base_url}}/reports/student-matrix?students=all
Authorization: {{auth_mx_plain}}
HTTP 403

GET {{base_url}}/reports/student-matrix?students=&months=12
Authorization: {{auth_mx_coord}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 10
