# POST /classes/{class_id}/extra-students/migrate: PHP serves this only as a page action (web/edit_class.php), so the file runs on the new API only. EXTRA-MIGRATE fixtures
# (db/synthetic/classes-extra-migrate-fixtures.sql, reset by tools/classes-contract.sh; the members a run creates are deleted first): gents class 9831 holds "Ali Khan, +910000000011" and "Sara Noor" with attendance
# of both in two sessions (4 rows), gents class 9832 holds no text, ladies class 9833 holds one name; gents admin em_admin (902701), member with no role em_plain (902702); the class's teacher em_teacher (902703) reads the roster.

# Every call sends the body {} (the host answers 400 to a POST with no body; the slice reads none).

# 1. Without sign-in: 401
POST {{base_url}}/classes/9831/extra-students/migrate
{}
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. Unknown class: 404
POST {{base_url}}/classes/999999/extra-students/migrate
Authorization: {{auth_em_admin}}
{}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Class not found"

# 3. A member with no permission, and an admin of the other gender: 403, nothing changes
POST {{base_url}}/classes/9831/extra-students/migrate
Authorization: {{auth_em_plain}}
{}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to manage this class"

POST {{base_url}}/classes/9833/extra-students/migrate
Authorization: {{auth_em_admin}}
{}
HTTP 403

GET {{base_url}}/classes/9831/students
Authorization: {{auth_em_teacher}}
HTTP 200
[Asserts]
jsonpath "$.students" count == 0

# 4. A manager migrates: two members, 4 attendance rows (2 each), PHP's answer
POST {{base_url}}/classes/9831/extra-students/migrate
Authorization: {{auth_em_admin}}
{}
HTTP 200
[Asserts]
jsonpath "$.success" == true
jsonpath "$.message" == "Successfully migrated 2 student(s) with 4 attendance records"
jsonpath "$.data.success" == 2
jsonpath "$.data.errors" count == 0
jsonpath "$.data.attendance_migrated" == 4
jsonpath "$.data.students" count == 2
jsonpath "$.data.students[0].name" == "Ali Khan"
jsonpath "$.data.students[0].mobile" == "+910000000011"
jsonpath "$.data.students[0].attendance_records" == 2
jsonpath "$.data.students[1].name" == "Sara Noor"
jsonpath "$.data.students[1].mobile" == ""
jsonpath "$.data.students[1].email" matches /^[0-9]+@thestrongrope\.com$/

# 5. They are on the roster
GET {{base_url}}/classes/9831/students
Authorization: {{auth_em_teacher}}
HTTP 200
[Asserts]
jsonpath "$.students" count == 2
jsonpath "$.students[*].name" includes "Ali Khan"
jsonpath "$.students[*].name" includes "Sara Noor"

# 6. A second call finds no text: PHP's answer, nothing changes
POST {{base_url}}/classes/9831/extra-students/migrate
Authorization: {{auth_em_admin}}
{}
HTTP 200
[Asserts]
jsonpath "$.success" == false
jsonpath "$.message" == "No students migrated: No extra students to migrate"

# 7. A class with no text
POST {{base_url}}/classes/9832/extra-students/migrate
Authorization: {{auth_em_admin}}
{}
HTTP 200
[Asserts]
jsonpath "$.success" == false
jsonpath "$.message" == "No students migrated: No extra students to migrate"
