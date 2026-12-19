# GET /classes/{class_id}/mcq/manage: each quiz's source (issue 373), the new API only (PHP never answered it; tools/assessment-contract.sh skips *-new-api.hurl on PHP).
# Variables: base_url and auth_qm_<alias> (tools/assessment-contract.sh). Fixtures: db/synthetic/assessment-a2-fixtures.sql: 963401 written by hand, 963408 a copy of the standard MCQ A2S-1.
# "copied" (a copy of another class's quiz) is made by a write: db/tests/TestQuizwritesTests.cs TC_MCQSRC_R1_01.

# TC-MCQSRC-R2-02: the list names each quiz's source, after the fields it always had
GET {{base_url}}/classes/9631/mcq/manage
Authorization: {{auth_qm_teacher}}
HTTP 200
[Asserts]
jsonpath "$.items" count == 12
jsonpath "$.items[?(@.id == 963401)].source" nth 0 == "own"
jsonpath "$.items[?(@.id == 963408)].source" nth 0 == "standard"
jsonpath "$.items[*].source" not contains "copied"
jsonpath "$.items[11].link" == null
