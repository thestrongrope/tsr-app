# GET /saved-reports/{key}?gender&level&search contract (new API only; PHP has no saved reports). Run by tools/contract-reports2.sh test.
# Variables: base_url and auth_r2_<alias>. REPORTS2 fixtures (db/synthetic/reports2-fixtures.sql): r2_coord reaches the gents classes 98101 (33.3), 98102 (50), 98106 (100, a teacher with no member row),
# 98107 (0) and the ladies class 98104 (66.7); NOT 98103 (SALMAN) or the closed 98105. r2_one and r2_grant reach 98101 only. r2_teacher teaches and r2_mcq is a student with the MCQ flag.

# 1. TC-REP-R18-01: sign-in (401), no access (403: a plain member, a named grant only, a teacher, a student with the MCQ flag), unknown report (404)
GET {{base_url}}/saved-reports/mcq-adherence
HTTP 401

GET {{base_url}}/saved-reports/mcq-adherence
Authorization: {{auth_r2_nobody}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/saved-reports/mcq-adherence
Authorization: {{auth_r2_named}}
HTTP 403

GET {{base_url}}/saved-reports/mcq-adherence
Authorization: {{auth_r2_teacher}}
HTTP 403

GET {{base_url}}/saved-reports/mcq-adherence
Authorization: {{auth_r2_mcq}}
HTTP 403

GET {{base_url}}/saved-reports/no-such-report
Authorization: {{auth_r2_coord}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Report not found"

# 2. TC-REP-R14-02 and TC-REP-R12-01: a coordinator's classes, worst first; every figure has its rule; one-decimal numbers keep their point
GET {{base_url}}/saved-reports/mcq-adherence
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.key" == "mcq-adherence"
jsonpath "$.version" == 1
jsonpath "$.title" == "MCQ adherence"
jsonpath "$.scopeNote" == "Only the classes you may see"
jsonpath "$.filters.gender.value" == 1
jsonpath "$.filters.level.value" == null
jsonpath "$.filters.level.choices" count == 2
jsonpath "$.filters.level.choices[0]" == "ABUZAR"
jsonpath "$.filters.level.choices[1]" == "MIQDAD"
jsonpath "$.filters.search" == null
jsonpath "$.columns" count == 8
jsonpath "$.columns[0].key" == "class"
jsonpath "$.columns[0].kind" == "text"
jsonpath "$.columns[0].opens" == false
jsonpath "$.columns[3].key" == "expected"
jsonpath "$.columns[3].kind" == "number"
jsonpath "$.columns[3].opens" == true
jsonpath "$.columns[3].rule" == "Every standard MCQ of the class's level and language."
jsonpath "$.columns[4].rule" isString
jsonpath "$.columns[5].rule" isString
jsonpath "$.columns[6].rule" isString
jsonpath "$.columns[7].kind" == "percent"
jsonpath "$.columns[7].rule" isString
jsonpath "$.rows" count == 4
jsonpath "$.rows[0].id" == 98107
jsonpath "$.rows[1].id" == 98101
jsonpath "$.rows[1].cells[0]" == "R2-G-101"
jsonpath "$.rows[1].cells[1]" == "MIQDAD"
jsonpath "$.rows[1].cells[2]" == "R2 Member 921011"
jsonpath "$.rows[1].cells[3]" == 3
jsonpath "$.rows[1].cells[4]" == 1
jsonpath "$.rows[1].cells[5]" == 1
jsonpath "$.rows[1].cells[6]" == 1
jsonpath "$.rows[1].cells[7]" == 33.3
jsonpath "$.rows[2].id" == 98102
jsonpath "$.rows[3].id" == 98106
jsonpath "$.rows[3].cells[2]" == null
body contains ",0.0]}"
body contains ",100.0]}"

# 3. The other readers: one class only; a super admin's and the gender administrators' classes, by id
GET {{base_url}}/saved-reports/mcq-adherence
Authorization: {{auth_r2_one}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98101

GET {{base_url}}/saved-reports/mcq-adherence
Authorization: {{auth_r2_grant}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98101

# 4. TC-REP-R3-01: a gents administrator who asks for ladies gets gents and one choice; a super admin gets both
GET {{base_url}}/saved-reports/mcq-adherence?gender=2
Authorization: {{auth_r2_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.filters.gender.value" == 1
jsonpath "$.filters.gender.choices" count == 1
jsonpath "$.rows[?(@.id == 98101)]" count == 1
jsonpath "$.rows[?(@.id == 98103)]" count == 1
jsonpath "$.rows[?(@.id == 98104)]" count == 0
jsonpath "$.rows[?(@.id == 98105)]" count == 0

GET {{base_url}}/saved-reports/mcq-adherence?gender=1
Authorization: {{auth_r2_ladmin}}
HTTP 200
[Asserts]
jsonpath "$.filters.gender.value" == 2
jsonpath "$.filters.gender.choices" count == 1
jsonpath "$.rows[?(@.id == 98104)]" count == 1
jsonpath "$.rows[?(@.id == 98101)]" count == 0

GET {{base_url}}/saved-reports/mcq-adherence?gender=2
Authorization: {{auth_r2_super}}
HTTP 200
[Asserts]
jsonpath "$.filters.gender.value" == 2
jsonpath "$.filters.gender.choices" count == 2
jsonpath "$.rows[?(@.id == 98104)]" count == 1

# 5. TC-REP-R3-02: a level and a search narrow the classes and keep every level choice; an unknown level is 422
GET {{base_url}}/saved-reports/mcq-adherence?level=MIQDAD
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.filters.level.value" == "MIQDAD"
jsonpath "$.filters.level.choices" count == 2
jsonpath "$.rows" count == 2
jsonpath "$.rows[0].id" == 98101
jsonpath "$.rows[1].id" == 98106

GET {{base_url}}/saved-reports/mcq-adherence?search=g-102
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.filters.search" == "g-102"
jsonpath "$.filters.level.choices" count == 2
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].id" == 98102

GET {{base_url}}/saved-reports/mcq-adherence?search=member%20921011&level=ABUZAR
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 2
jsonpath "$.rows[0].id" == 98107
jsonpath "$.rows[1].id" == 98102

GET {{base_url}}/saved-reports/mcq-adherence?level=SALMAN
Authorization: {{auth_r2_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Unknown level"

# 6. TC-REP-R2-01: parameters that are not filters change nothing
GET {{base_url}}/saved-reports/mcq-adherence?columns=class&order=teacher&version=9
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.columns" count == 8
jsonpath "$.rows" count == 4
jsonpath "$.rows[0].id" == 98107
jsonpath "$.rows[3].id" == 98106

# 7. NUL bytes are never a 500
GET {{base_url}}/saved-reports/mcq-adherence?gender=%00&search=%00
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.filters.gender.value" == 1
jsonpath "$.rows" count == 0
