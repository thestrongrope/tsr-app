# GET /classes/{class_id}/mcq/standard: the two facts the class form uses (issue 513). New API only: PHP never had them.
# Variables and fixtures: as manage-standard.hurl.

# 1. TC-MCQFORM-R7-02: every topic says its subject of the class form; one the server does not know says null
GET {{base_url}}/classes/9631/mcq/standard
Authorization: {{auth_qm_teacher}}
HTTP 200
[Asserts]
jsonpath "$.topics[0].formSubject" == null
jsonpath "$.topics[1].formSubject" == null
# 2. TC-MCQFORM-R8-01: the book of the class's newest quiz made from a standard MCQ
jsonpath "$.lastBook.topic" == "A2 Topic Beta"
jsonpath "$.lastBook.subject" exists

# 3. A class with none
GET {{base_url}}/classes/9637/mcq/standard
Authorization: {{auth_qm_teacher}}
HTTP 200
[Asserts]
jsonpath "$.lastBook" == null
