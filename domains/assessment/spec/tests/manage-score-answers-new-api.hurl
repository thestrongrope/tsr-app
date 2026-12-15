# GET /mcq/manage/{quiz_id}/scores/{token} contract: one student's answers to a quiz beside the correct answers (the class's managers only). New API only (PHP has no such route).
# Variables: base_url and auth_quizwrites_<alias> (tools/contract-quizwrites.sh). Fixtures: db/synthetic/quizwrites-fixtures.sql. Quiz 9720001 (class 98201, 3 questions): 922003 answered 2 right of 3, 922021 (a "Qw Twin") 0 of 1.
# Writes nothing.

# 1. Without sign-in: 401
GET {{base_url}}/mcq/manage/9720001/scores/922003
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. A missing quiz and a closed class are 404 before any permission check
GET {{base_url}}/mcq/manage/99999999/scores/922003
Authorization: {{auth_quizwrites_student}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Quiz not found"

GET {{base_url}}/mcq/manage/9720012/scores/922003
Authorization: {{auth_quizwrites_student}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Class not found"

# 3. Refused, and no answer in the refusal: a plain student (the one whose answers they are), a teacher of another class, a member of no class
GET {{base_url}}/mcq/manage/9720001/scores/922003
Authorization: {{auth_quizwrites_student}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to manage MCQs for this class"
body not contains "Right a"

GET {{base_url}}/mcq/manage/9720001/scores/922003
Authorization: {{auth_quizwrites_other_teacher}}
HTTP 403
[Asserts]
body not contains "Right a"

GET {{base_url}}/mcq/manage/9720001/scores/922003
Authorization: {{auth_quizwrites_nobody}}
HTTP 403

# 4. The class teacher reads one student's answers with the key, in question order; no contact
GET {{base_url}}/mcq/manage/9720001/scores/922003
Authorization: {{auth_quizwrites_teacher}}
HTTP 200
[Asserts]
jsonpath "$.quiz.id" == 9720001
jsonpath "$.quiz.name" == "Qw Scores"
jsonpath "$.quiz.topic" == "Qw topic scores"
jsonpath "$.quiz.classCode" == "QW-G-201"
jsonpath "$.student.token" == 922003
jsonpath "$.student.name" == "Qw Member 922003"
jsonpath "$.total" == 3
jsonpath "$.answered" == 3
jsonpath "$.correct" == 2
jsonpath "$.responses" count == 3
jsonpath "$.responses[0].questionText" == "Qw score q1"
jsonpath "$.responses[0].selectedText" == "Right a"
jsonpath "$.responses[0].correctText" == "Right a"
jsonpath "$.responses[0].isCorrect" == 1
jsonpath "$.responses[1].selectedText" == "Wrong y"
jsonpath "$.responses[1].correctText" == "Right x"
jsonpath "$.responses[1].isCorrect" == 0
body not contains "@"
body not contains "mobile"

# 5. A twin has an answer sheet of its own
GET {{base_url}}/mcq/manage/9720001/scores/922021
Authorization: {{auth_quizwrites_admin}}
HTTP 200
[Asserts]
jsonpath "$.student.name" == "Qw Twin"
jsonpath "$.student.token" == 922021
jsonpath "$.answered" == 1
jsonpath "$.correct" == 0
jsonpath "$.responses" count == 1

# 6. No answer by that student (a member who did not take it, an unknown token, a non-numeric one): 404
GET {{base_url}}/mcq/manage/9720001/scores/922010
Authorization: {{auth_quizwrites_teacher}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No attempt found"

GET {{base_url}}/mcq/manage/9720001/scores/99999999
Authorization: {{auth_quizwrites_teacher}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No attempt found"

GET {{base_url}}/mcq/manage/9720001/scores/abc
Authorization: {{auth_quizwrites_teacher}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No attempt found"
