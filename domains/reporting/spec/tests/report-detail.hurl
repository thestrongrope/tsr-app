# GET /saved-reports/{key}/rows/{id}?figure&gender contract (new API only). Run by tools/contract-reports2.sh test. Fixtures: see report-run.hurl.
# TC-REP-R9-01: 98101 has M1 (subject B, conducted), M2 (subject A, no sort order, pending) and M3 (subject A, skipped: a deactivated copy); M4 is deleted.

# 1. Sign-in, access (TC-REP-R18-01)
GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=expected
HTTP 401

GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=expected
Authorization: {{auth_r2_nobody}}
HTTP 403

GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=expected
Authorization: {{auth_r2_teacher}}
HTTP 403

GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=expected
Authorization: {{auth_r2_mcq}}
HTTP 403

# 2. Exactly the MCQs each figure counts, by name
GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=expected
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.title" == "R2-G-101"
jsonpath "$.figure" == "Expected"
jsonpath "$.columns" count == 5
jsonpath "$.columns[3].key" == "name"
jsonpath "$.rows" count == 3
jsonpath "$.rows[0].cells[3]" == "R2 MCQ two"
jsonpath "$.rows[0].cells[4]" == "Pending"
jsonpath "$.rows[1].cells[3]" == "R2 MCQ three"
jsonpath "$.rows[1].cells[4]" == "Skipped"
jsonpath "$.rows[2].cells[3]" == "R2 MCQ one"
jsonpath "$.rows[2].cells[4]" == "Conducted"

GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=conducted
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].cells[3]" == "R2 MCQ one"

GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=pending
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].cells[3]" == "R2 MCQ two"

GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=skipped
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 1
jsonpath "$.rows[0].cells[3]" == "R2 MCQ three"

GET {{base_url}}/saved-reports/mcq-adherence/rows/98104?figure=adherence&gender=2
Authorization: {{auth_r2_coord}}
HTTP 200
[Asserts]
jsonpath "$.title" == "R2-L-104"
jsonpath "$.rows" count == 3

# 3. A class out of reach, of the other gender, closed or a word is 404; an unknown figure, or a field, is 422
GET {{base_url}}/saved-reports/mcq-adherence/rows/98103?figure=expected
Authorization: {{auth_r2_coord}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Class not found"

GET {{base_url}}/saved-reports/mcq-adherence/rows/98104?figure=expected
Authorization: {{auth_r2_coord}}
HTTP 404

GET {{base_url}}/saved-reports/mcq-adherence/rows/98105?figure=expected
Authorization: {{auth_r2_super}}
HTTP 404

GET {{base_url}}/saved-reports/mcq-adherence/rows/abc?figure=expected
Authorization: {{auth_r2_coord}}
HTTP 404

GET {{base_url}}/saved-reports/mcq-adherence/rows/98101?figure=teacher
Authorization: {{auth_r2_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Unknown figure"

GET {{base_url}}/saved-reports/mcq-adherence/rows/98101
Authorization: {{auth_r2_coord}}
HTTP 422
