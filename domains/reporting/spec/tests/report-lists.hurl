# Class sessions, Subjects taught and Active teachers as saved reports (new API only). Run by tools/contract-reports2.sh test.
# Fixtures db/synthetic/saved-reports-fixtures.sql (classes 98111 to 98116, dates relative to today); r2_week reaches exactly those. A form on the Monday of nine weeks; 98111 and 98116 have none in the last completed week.

# 1. TC-REP-R14-05: access
GET {{base_url}}/saved-reports/class-sessions
HTTP 401

GET {{base_url}}/saved-reports/subjects-taught
Authorization: {{auth_r2_nobody}}
HTTP 403

GET {{base_url}}/saved-reports/active-teachers
Authorization: {{auth_r2_teacher}}
HTTP 403

# 2. TC-REP-R54-02: every session and those of the period
GET {{base_url}}/saved-reports/class-sessions
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.title" == "Class sessions"
jsonpath "$.filters.period.canChange" == true
jsonpath "$.columns" count == 12
jsonpath "$.columns[3].opens" == false
jsonpath "$.columns[4].key" == "period"
jsonpath "$.columns[4].opens" == true
jsonpath "$.columns[5].kind" == "date"
jsonpath "$.rows" count == 6
jsonpath "$.rows[0].id" == 98111
jsonpath "$.rows[0].cells[3]" == 8
jsonpath "$.rows[1].cells[3]" == 9
jsonpath "$.rows[0].message" not exists

# 3. TC-REP-R54-03: the sessions behind the period
GET {{base_url}}/saved-reports/class-sessions/rows/98112?figure=period
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.title" == "R2W-112"
jsonpath "$.columns" count == 8
jsonpath "$.rows[0].cells[1]" == "Not held"
jsonpath "$.rows[0].cells[7]" == "R2 holiday"

GET {{base_url}}/saved-reports/class-sessions/rows/98112?figure=sessions
Authorization: {{auth_r2_week}}
HTTP 422

# 4. TC-REP-R55-02: a row for each class and week
GET {{base_url}}/saved-reports/subjects-taught?search=R2W-114
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.columns" count == 10
jsonpath "$.columns[3].key" == "week"
jsonpath "$.columns[4].kind" == "date"
jsonpath "$.rows" count >= 3
jsonpath "$.rows[0].id" == 98114
jsonpath "$.rows[0].cells[5]" == "Conducted"
jsonpath "$.rows[0].cells[9]" == null

GET {{base_url}}/saved-reports/subjects-taught?from=2024-01-01&to=2026-01-01
Authorization: {{auth_r2_week}}
HTTP 422

# 5. TC-REP-R56-02: a teacher once, no field for the member number; the ladies member who teaches a gents class is not among the gents
GET {{base_url}}/saved-reports/active-teachers
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.filters.period" not exists
jsonpath "$.columns[0].key" == "teacher"
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98111
jsonpath "$.rows[0].cells[2]" == 5
jsonpath "$.rows[0].cells[3]" contains "R2W-115"
jsonpath "$.rows[0].token" not exists

# 6. TC-REP-R56-03: a filter on one of the classes keeps the teacher whole
GET {{base_url}}/saved-reports/active-teachers?search=r2w-113
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
jsonpath "$.rows[0].cells[2]" == 5

# 7. TC-REP-R8-05: the file
GET {{base_url}}/saved-reports/active-teachers/download?format=xlsx
Authorization: {{auth_r2_week}}
HTTP 200
[Asserts]
header "Content-Disposition" contains "Active-teachers.xlsx"
