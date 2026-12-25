# GET /saved-reports/{key}/download?format=xlsx|pdf&gender&level&search contract (new API only). Run by tools/contract-reports2.sh test. Fixtures: see report-run.hurl.
# The format is checked BEFORE the sign-in (422 first). The cells are compared with the screen and the old spreadsheet by db/tests/SavedReportTests.cs.

# 1. A bad format is 422 first, then sign-in (401), access (403, TC-REP-R18-01) and the report (404)
GET {{base_url}}/saved-reports/mcq-adherence/download
HTTP 422
[Asserts]
jsonpath "$.detail" == "format must be xlsx or pdf"

GET {{base_url}}/saved-reports/mcq-adherence/download?format=csv
Authorization: {{auth_r2_coord}}
HTTP 422

GET {{base_url}}/saved-reports/mcq-adherence/download?format=xlsx
HTTP 401

GET {{base_url}}/saved-reports/mcq-adherence/download?format=xlsx
Authorization: {{auth_r2_nobody}}
HTTP 403

GET {{base_url}}/saved-reports/mcq-adherence/download?format=xlsx
Authorization: {{auth_r2_teacher}}
HTTP 403

GET {{base_url}}/saved-reports/mcq-adherence/download?format=xlsx
Authorization: {{auth_r2_mcq}}
HTTP 403

GET {{base_url}}/saved-reports/no-such-report/download?format=xlsx
Authorization: {{auth_r2_coord}}
HTTP 404

# 2. TC-REP-R8-02: both files, the PDF from the real renderer
GET {{base_url}}/saved-reports/mcq-adherence/download?format=xlsx&level=MIQDAD
Authorization: {{auth_r2_coord}}
HTTP 200
Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet
Content-Disposition: attachment; filename="MCQ-adherence.xlsx"
[Asserts]
bytes startsWith hex,504b;

GET {{base_url}}/saved-reports/mcq-adherence/download?format=pdf
Authorization: {{auth_r2_coord}}
HTTP 200
Content-Type: application/pdf
Content-Disposition: attachment; filename="MCQ-adherence.pdf"
[Asserts]
bytes startsWith hex,25504446;

GET {{base_url}}/saved-reports/mcq-adherence/download?format=xlsx&level=NOPE
Authorization: {{auth_r2_coord}}
HTTP 422
