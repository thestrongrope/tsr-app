# The two sheet routes of the standard MCQs: 410, since the MCQ page replaced the sheet (MCQT-R16). New API only.
# Variables: base_url and auth_sheets_<alias> (tools/contract-sheets.sh). Reads and writes nothing.

GET {{base_url}}/standard-mcqs/sources
HTTP 401

POST {{base_url}}/standard-mcqs/update
Content-Type: application/json
{"languages": [1], "levels": [1]}
HTTP 401

GET {{base_url}}/standard-mcqs/sources
Authorization: {{auth_sheets_mcq}}
HTTP 410
[Asserts]
jsonpath "$.detail" == "Standard MCQs are now kept in TSR, on the Standard MCQs page."

POST {{base_url}}/standard-mcqs/update
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"languages": [1], "levels": [1]}
HTTP 410
[Asserts]
jsonpath "$.detail" == "Standard MCQs are now kept in TSR, on the Standard MCQs page."
