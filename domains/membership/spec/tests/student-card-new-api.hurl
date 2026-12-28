# GET /students/{token}: the year of birth and the teacher's card (issue 410), and rows on its classes (issue 542). New API only (PHP has no birthYear and no card for a teacher). Variables: base_url and auth_<alias>.
# Fixtures (db/synthetic/membership-card-fixtures.sql): 901201 teaches 99301 (CARD-G-01), 901202 is a classmate, 901203 is the student, born 2018. 901107 (b4b_card_admin) is a super admin; 901172 (B4b) has no year.

# 1. The class's teacher, a plain member otherwise: the card and the year
GET {{base_url}}/students/901203
Authorization: {{auth_card_teacher}}
HTTP 200
[Asserts]
jsonpath "$.birthYear" == 2018
jsonpath "$.classes" count == 1
jsonpath "$.classes[0].code" == "CARD-G-01"
jsonpath "$.classes[0].rows" == "own"
jsonpath "$.classes[0].gender" not exists
jsonpath "$.mobile" not exists

# 2. An administrator: the year; a student with none recorded has the key with null
GET {{base_url}}/students/901203
Authorization: {{auth_b4b_card_admin}}
HTTP 200
[Asserts]
jsonpath "$.birthYear" == 2018
jsonpath "$.classes[0].rows" == "report"
jsonpath "$.classes[0].gender" == 1

GET {{base_url}}/students/901172
Authorization: {{auth_b4b_card_admin}}
HTTP 200
[Asserts]
jsonpath "$.birthYear" == null

# 3. A classmate gets no card, so no year
GET {{base_url}}/students/901203
Authorization: {{auth_card_classmate}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Person not found"
jsonpath "$.birthYear" not exists

# 4. The teacher sees nothing of a student of a class they do not teach
GET {{base_url}}/students/901172
Authorization: {{auth_card_teacher}}
HTTP 404
