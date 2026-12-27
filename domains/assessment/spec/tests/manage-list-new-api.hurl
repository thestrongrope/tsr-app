# GET /classes/{class_id}/mcq/manage?q= : searching a class's quizzes by name, topic or class code (MCQLIST-R3 to R6). New API only: PHP has no q.
# Variables: base_url and auth_qm_<alias> (tools/assessment-contract.sh). Fixtures: db/synthetic/assessment-a2-fixtures.sql (class 9631, code A2-G-631).

# TC-MCQLIST-R3-02: part of a name, without regard to case
GET {{base_url}}/classes/9631/mcq/manage?q=QUIZ%20PUBLISHED
Authorization: {{auth_qm_teacher}}
HTTP 200
[Asserts]
jsonpath "$.total" == 1
jsonpath "$.items[0].id" == 963402
jsonpath "$.hasNext" == false

# TC-MCQLIST-R3-03: a topic, with % and _ read as themselves
GET {{base_url}}/classes/9631/mcq/manage?q=100%25%20sure_
Authorization: {{auth_qm_teacher}}
HTTP 200
[Asserts]
jsonpath "$.total" == 1
jsonpath "$.items[0].id" == 963411

GET {{base_url}}/classes/9631/mcq/manage?q=_uiz
Authorization: {{auth_qm_teacher}}
HTTP 200
[Asserts]
jsonpath "$.total" == 0
jsonpath "$.items" count == 0

# TC-MCQLIST-R4-02: the class's own code lists its quizzes
GET {{base_url}}/classes/9631/mcq/manage?q=a2-g-631&pageSize=1
Authorization: {{auth_qm_teacher}}
HTTP 200
[Asserts]
jsonpath "$.total" >= 10
jsonpath "$.hasNext" == true

# TC-MCQLIST-R6-02: a search changes nothing about who may see the list
GET {{base_url}}/classes/9631/mcq/manage?q=A2
Authorization: {{auth_qm_student}}
HTTP 403
