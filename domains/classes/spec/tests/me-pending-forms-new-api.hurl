# GET /me/pending-forms contract (issue 329): Home's reminder, the caller's own classes with conduction forms not filed in the 28 days before today (the dates, issue 381), and their MCQs published in the last 7 days that some current students have not attempted (mcqs, newest first). New API only (PHP has no route).
# Fixtures: db/synthetic/classes-pending-forms-fixtures.sql, dates relative to today. 9841 (teacher pf_teacher, no record) 28 pending; 9842 (class admin pf_admin; its teacher has held records 1 to 3 days ago, each covering its week) 19 to 25 by the weekday. 9843 (pf_teacher) all filed. 9841's MCQs: see the fixtures (two listed, three left out: old, all attempted, deactivated).

# 1. Without sign-in: 401
GET {{base_url}}/me/pending-forms
HTTP 401

# 2. The teacher sees the class with forms pending, with its dates, and not the class with everything filed
GET {{base_url}}/me/pending-forms
Authorization: {{auth_pf_teacher}}
HTTP 200
[Asserts]
jsonpath "$.items" count == 1
jsonpath "$.items[0].classId" == 9841
jsonpath "$.items[0].code" == "PF-G-841"
jsonpath "$.items[0].levelName" == "MIQDAD"
jsonpath "$.items[0].formsPending" == 28
jsonpath "$.items[0].dates" count == 28
jsonpath "$.mcqs" count == 2
jsonpath "$.mcqs[0].classId" == 9841
jsonpath "$.mcqs[0].code" == "PF-G-841"
jsonpath "$.mcqs[0].quizId" == 984102
jsonpath "$.mcqs[0].name" == "Pf MCQ Yesterday"
jsonpath "$.mcqs[0].notAttempted" == 2
jsonpath "$.mcqs[1].quizId" == 984101
jsonpath "$.mcqs[1].notAttempted" == 1

# 3. The class admin sees the class they attend
GET {{base_url}}/me/pending-forms
Authorization: {{auth_pf_admin}}
HTTP 200
[Asserts]
jsonpath "$.items" count == 1
jsonpath "$.items[0].classId" == 9842
jsonpath "$.items[0].formsPending" >= 19
jsonpath "$.items[0].formsPending" <= 25
jsonpath "$.mcqs" count == 0

# 4. A plain student and a member with no class get an empty list, not another class's figures
GET {{base_url}}/me/pending-forms
Authorization: {{auth_pf_student}}
HTTP 200
[Asserts]
jsonpath "$.items" count == 0
jsonpath "$.mcqs" count == 0

GET {{base_url}}/me/pending-forms
Authorization: {{auth_pf_nobody}}
HTTP 200
[Asserts]
jsonpath "$.items" count == 0
jsonpath "$.mcqs" count == 0
