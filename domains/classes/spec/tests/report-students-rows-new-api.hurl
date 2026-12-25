# GET /reports/students/{token}/rows: the sessions, MCQs and recitation behind one student's figures on the student performance report, and the report's classId and recitationOpens. New API only (PHP has no such route).
# Fixtures and members: report-students.hurl (db/synthetic/classes-b5c-fixtures.sql). 901921 in 9564: sessions held on 2, 6, 13, 27 October and 3 November 2025, not held on 20 October (which still carries recitation).

# 1. Refusals: 401, 403, then 422, then 404 whether the student is missing or out of reach
GET {{base_url}}/reports/students/901921/rows?class_id=9564
HTTP 401

GET {{base_url}}/reports/students/901921/rows?class_id=9564&from=2025-10-06&to=2025-10-27
Authorization: {{auth_outsider}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/reports/students/901921/rows?from=2025-10-06&to=2025-10-27
Authorization: {{auth_rc_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "class_id must be a class"

GET {{base_url}}/reports/students/901921/rows?class_id=9564&from=2014-01-01&to=2025-10-27
Authorization: {{auth_rc_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The range can cover at most 10 years"

# 901928 is in 9566, outside the coordinator's classes
GET {{base_url}}/reports/students/901928/rows?class_id=9566&from=2025-10-06&to=2025-10-27
Authorization: {{auth_rc_coord}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No record of this student in this class for these dates"

# 901923 left 9564
GET {{base_url}}/reports/students/901923/rows?class_id=9564&from=2025-10-06&to=2025-10-27
Authorization: {{auth_rc_coord}}
HTTP 404

# No attendance mark in the period: the report leaves the student out, so there is no page
GET {{base_url}}/reports/students/901921/rows?class_id=9564&from=2025-12-01&to=2025-12-05
Authorization: {{auth_rc_coord}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No record of this student in this class for these dates"

# 2. The same period as the figure: both edge days in, the day outside each edge out
GET {{base_url}}/reports/students/901921/rows?class_id=9564&from=2025-10-06&to=2025-10-27
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.token" == "901921"
jsonpath "$.name" == "Rc Member 901921"
jsonpath "$.classId" == 9564
jsonpath "$.class" == "RC-G-564"
jsonpath "$.level" == "MIQDAD"
jsonpath "$.from" == "2025-10-06"
jsonpath "$.to" == "2025-10-27"
jsonpath "$.countedFrom" == "2025-10-06"
jsonpath "$.summary.sessions" == 3
jsonpath "$.summary.present" == 2
jsonpath "$.summary.attendance" == 67
jsonpath "$.summary.mcqs" == 2
jsonpath "$.summary.mcqsAnswered" == 2
jsonpath "$.summary.mcqAttempted" == 100
jsonpath "$.summary.correct" == 4
jsonpath "$.summary.questions" == 5
jsonpath "$.summary.mcqScore" == 80
jsonpath "$.sessions" count == 3
jsonpath "$.sessions[0].date" == "2025-10-27"
jsonpath "$.sessions[0].present" == false
jsonpath "$.sessions[2].date" == "2025-10-06"
jsonpath "$.sessions[2].present" == true
jsonpath "$.sessions[2].recitation" == 2000
jsonpath "$.mcqs" count == 2
jsonpath "$.mcqs[0].publishedOn" == "2025-10-20"
jsonpath "$.mcqs[0].answered" == true
jsonpath "$.mcqs[1].quizId" == 961401
jsonpath "$.mcqs[1].correct" == 2
jsonpath "$.mcqs[1].questions" == 3
jsonpath "$.recited" count == 2
jsonpath "$.recited[0].date" == "2025-10-20"
jsonpath "$.recited[0].class" == "RC-G-564"
jsonpath "$.recited[0].recitation" == 100000
jsonpath "$.recited[1].recitation" == 2000
jsonpath "$.taught" == null

# 3. A member whose own gender is not the report's has no recitation figure, so no recitation rows
GET {{base_url}}/reports/students/901926/rows?class_id=9567&gender=2&from=2025-10-01&to=2025-11-05
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.summary.sessions" == 1
jsonpath "$.recited" == null

# 4. The report names each row's class and says whether the recitation opens
GET {{base_url}}/reports/students?from=2025-10-01&to=2025-11-05
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.students[0].token" == "901921"
jsonpath "$.students[0].classId" == 9564
jsonpath "$.students[0].recitationOpens" == true
jsonpath "$.students[3].token" == "901924"
jsonpath "$.students[3].recitationOpens" == false
