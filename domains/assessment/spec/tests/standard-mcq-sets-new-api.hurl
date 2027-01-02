# The MCQ page (MCQT-R9, R14, R15): refusals, a new lesson, a save, putting in use, the history, the list and paste. New API only.
# Variables: base_url and auth_sheets_<alias> (tools/contract-sheets.sh). Fixtures: db/synthetic/sheets-fixtures.sql, which removes the HURL-MCQ lessons this file makes.
# This file is the only one that reaches the standard MCQ lock (5001); Hurl runs files in parallel.

# 1. Without sign-in: 401; without the permission: 403
GET {{base_url}}/standard-mcqs/sets
HTTP 401

GET {{base_url}}/standard-mcqs/sets
Authorization: {{auth_sheets_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

POST {{base_url}}/standard-mcqs/paste
Authorization: {{auth_sheets_revoked}}
Content-Type: application/json
{"language": "en", "level": 2, "text": "x", "preview": true}
HTTP 403

# 2. A new lesson, a draft
POST {{base_url}}/standard-mcqs/sets
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"code": "EN-HURL-MCQ-01", "levels": [2], "topic": "Aqaed", "subject": "Hurl book", "lesson": "1", "name": "One", "questions": [{"question": "Q1", "answer": "A1", "option1": "b"}]}
HTTP 201
[Captures]
set_id: jsonpath "$.id"

POST {{base_url}}/standard-mcqs/sets
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"code": "HURL-MCQ-01", "levels": [2], "topic": "Aqaed", "questions": []}
HTTP 409
[Asserts]
jsonpath "$.detail" == "A lesson with this code already exists"

# 3. A translation, and a save with an old version
PUT {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/ur
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"version": 0, "topic": "Aqaed", "subject": "Hurl kitab", "lesson": "1", "name": "Ek", "questions": [{"question": "S1", "answer": "J1"}]}
HTTP 200
[Asserts]
jsonpath "$.version" == 1
jsonpath "$.state" == "draft"

PUT {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/en
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"version": 0, "topic": "Aqaed", "questions": []}
HTTP 409
[Asserts]
jsonpath "$.detail" == "Someone else saved this MCQ since you opened it. Open it again."

# 4. In use, the history and the lesson
POST {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/en/approve
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"version": 1}
HTTP 200
[Asserts]
jsonpath "$.state" == "in_use"

GET {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/en/history
Authorization: {{auth_sheets_mcq}}
HTTP 200
[Asserts]
jsonpath "$.history" count == 2
jsonpath "$.history[0].action" == "approved"
jsonpath "$.history[0].before.name" == "One"

GET {{base_url}}/standard-mcqs/sets/{{set_id}}
Authorization: {{auth_sheets_mcq}}
HTTP 200
[Asserts]
jsonpath "$.code" == "HURL-MCQ-01"
jsonpath "$.texts" count == 2
jsonpath "$.texts[0].code" == "EN-HURL-MCQ-01"
jsonpath "$.texts[1].code" == "UR-HURL-MCQ-01"

GET {{base_url}}/standard-mcqs/sets?q=hurl-mcq-01
Authorization: {{auth_sheets_mcq}}
HTTP 200
[Asserts]
jsonpath "$.sets" count == 1
jsonpath "$.sets[0].en" == "in_use"
jsonpath "$.sets[0].ur" == "draft"
jsonpath "$.levels" count == 3

# Taking out of use (MCQT-R22): only with the permission, only what is in use, at the version read
POST {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/en/withdraw
Authorization: {{auth_sheets_revoked}}
Content-Type: application/json
{"version": 1}
HTTP 403

POST {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/ur/withdraw
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"version": 1}
HTTP 409
[Asserts]
jsonpath "$.detail" == "This MCQ is not in use."

POST {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/en/withdraw
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"version": 9}
HTTP 409

POST {{base_url}}/standard-mcqs/sets/{{set_id}}/texts/en/withdraw
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"version": 1}
HTTP 200
[Asserts]
jsonpath "$.state" == "draft"

GET {{base_url}}/standard-mcqs/sets/{{set_id}}
Authorization: {{auth_sheets_mcq}}
HTTP 200
[Asserts]
jsonpath "$.texts[0].inUse" == false

GET {{base_url}}/standard-mcqs/sets/0
Authorization: {{auth_sheets_mcq}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Standard MCQ not found"

# 5. Paste: a preview saves nothing, a faulty row refuses the save
POST {{base_url}}/standard-mcqs/paste
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"language": "en", "level": 3, "text": "EN-HURL-MCQ-02\tAqaed\tHurl book\t2\tTwo\t\"line one\nline two\"\tA\tb\nEN-HURL-MCQ-03\tAqaed\tHurl book\t3\tThree\t\tA", "preview": true}
HTTP 200
[Asserts]
jsonpath "$.saved" == false
jsonpath "$.lessons" count == 2
jsonpath "$.lessons[0].change" == "new"
jsonpath "$.lessons[0].version" == 0
jsonpath "$.lessons[0].questionsNow" == null
jsonpath "$.lessons[0].addsLevel" == null
jsonpath "$.faults[0].row" == 2
jsonpath "$.faults[0].fault" == "The question is empty"

POST {{base_url}}/standard-mcqs/paste
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"language": "en", "level": 3, "text": "EN-HURL-MCQ-03\tAqaed\tHurl book\t3\tThree\t\tA", "preview": false}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Row 1: The question is empty"

POST {{base_url}}/standard-mcqs/paste
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"language": "en", "level": 3, "text": "EN-HURL-MCQ-02\tAqaed\tHurl book\t2\tTwo\tQ2\tA2\tb", "preview": false}
HTTP 200
[Asserts]
jsonpath "$.saved" == true

# The same save again, without the version the lesson now has: someone else's save since the preview looks like this
POST {{base_url}}/standard-mcqs/paste
Authorization: {{auth_sheets_mcq}}
Content-Type: application/json
{"language": "en", "level": 3, "text": "EN-HURL-MCQ-02\tAqaed\tHurl book\t2\tTwo\tQ2\tA2\tb", "preview": false}
HTTP 409
[Asserts]
jsonpath "$.detail" == "Someone else saved this MCQ since you opened it. Open it again."

GET {{base_url}}/standard-mcqs/sets?q=hurl-mcq-02
Authorization: {{auth_sheets_mcq}}
HTTP 200
[Asserts]
jsonpath "$.sets[0].en" == "draft"
