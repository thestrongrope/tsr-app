# Translating and reviewing the standard MCQs (MCQT-R3, R8, R17, R19, R20): assigning, a reviewer's reach, the terms and putting a translation in use. New API only.
# Variables: base_url and auth_sheets_<alias> (tools/contract-sheets.sh). Fixtures: db/synthetic/sheets-fixtures.sql, which removes the HURL-MCQ lessons and the Hurl terms.
# It reaches the standard MCQ lock (5001), so the script runs it alone.

# 1. Without sign-in: 401; without either permission: 403; without reviews the answer is empty
GET {{base_url}}/me/mcq-reviews
HTTP 401

GET {{base_url}}/standard-mcqs/reviewers
Authorization: {{auth_sheets_plain}}
HTTP 403

GET {{base_url}}/standard-mcqs/terms?language=gu
Authorization: {{auth_sheets_plain}}
HTTP 403

GET {{base_url}}/me/mcq-reviews
Authorization: {{auth_sheets_plain}}
HTTP 200
[Asserts]
jsonpath "$.toCheck" == 0
jsonpath "$.items" count == 0

# 2. An English lesson in use, and the agreed name of its subject
POST {{base_url}}/standard-mcqs/sets
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"code": "EN-HURL-MCQ-R1", "levels": [3], "topic": "Aqaed", "subject": "Hurl review book", "lesson": "1", "name": "One", "questions": [{"question": "Q1", "answer": "A1", "option1": "b"}]}
HTTP 201
[Captures]
set_id: jsonpath "$.id"

POST {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/en/approve
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"version": 1}
HTTP 200

PUT {{base_url}}/standard-mcqs/terms
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"language": "gu", "kind": "subject", "english": "Hurl review book", "text": "Hurl kitab"}
HTTP 200

# 3. Assigned to a reviewer, who finds it; only a holder of the permission can be named
POST {{base_url}}/standard-mcqs/assign
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"language": "gu", "ids": [{{set_id}}], "token": 923001}
HTTP 422
[Asserts]
jsonpath "$.detail" == "This member does not have the permission to review MCQs."

GET {{base_url}}/standard-mcqs/reviewers
Authorization: {{auth_sheets_mcq}}
HTTP 200
[Asserts]
jsonpath "$.reviewers[?(@.token == 923009)]" exists

POST {{base_url}}/standard-mcqs/assign
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"language": "gu", "ids": [{{set_id}}], "token": 923009}
HTTP 200
[Asserts]
jsonpath "$.assigned" == 1

GET {{base_url}}/me/mcq-reviews
Authorization: {{auth_sheets_reviewer}}
HTTP 200
[Asserts]
jsonpath "$.toDraft" == 1
jsonpath "$.items[0].code" == "GU-HURL-MCQ-R1"
jsonpath "$.items[0].state" == "missing"

# 4. The reviewer's reach: this language of this MCQ, not the list or assigning
GET {{base_url}}/standard-mcqs/sets
Authorization: {{auth_sheets_reviewer}}
HTTP 404

POST {{base_url}}/standard-mcqs/assign
Authorization: {{auth_sheets_reviewer}}
Content-Type: application/json
{"language": "gu", "ids": [{{set_id}}], "token": 923009}
HTTP 404

PUT {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/ur
Authorization: {{auth_sheets_reviewer}}
Content-Type: application/json
{"version": 0, "topic": "x", "subject": "x", "lesson": "1", "name": "Ek", "questions": [{"question": "S1", "answer": "J1", "option1": "d"}]}
HTTP 404

# 5. The reviewer writes it and puts it in use; the subject comes from the term
PUT {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/gu
Authorization: {{auth_sheets_reviewer}}
Content-Type: application/json
{"version": 0, "topic": "x", "subject": "x", "lesson": "1", "name": "Ek", "questions": [{"question": "S1", "answer": "J1", "option1": "d"}]}
HTTP 200

GET {{base_url}}/standard-mcqs/sets/{{set_id}}
Authorization: {{auth_sheets_reviewer}}
HTTP 200
[Asserts]
jsonpath "$.texts" count == 2
jsonpath "$.texts[?(@.language == 'gu')].subject" == "Hurl kitab"

POST {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/gu/approve
Authorization: {{auth_sheets_reviewer}}
Content-Type: application/json
{"version": 1}
HTTP 200

GET {{base_url}}/me/mcq-reviews
Authorization: {{auth_sheets_reviewer}}
HTTP 200
[Asserts]
jsonpath "$.toCheck" == 0
jsonpath "$.items" count == 0
