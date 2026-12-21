# Whether a conducted session was in person ("Offline") or online ("Online") (issue 385, MODE-R1 to R5). New API only: PHP has no such field.
# Variables: base_url and auth_<alias>. Fixtures: class 9479 (gents, an Online class, teacher 900801 "cd_teacher", student 900841, one session of 2025-10-06 recorded before the kind existed).

# 1. The class header carries the class's format; a session recorded before the kind has none
GET {{base_url}}/classes/9479/conduction
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.class.format" == "Online"
jsonpath "$.sessions" count == 1
jsonpath "$.sessions[0].sessionKind" == null

GET {{base_url}}/classes/9479/conduction/new
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.class.format" == "Online"

# 2. A request without a kind records the class's format (store apps up to 2.0.2 send none)
POST {{base_url}}/classes/9479/conduction
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-11-17", "duration": 30, "students": [{"token": 900841, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu"}
HTTP 201
[Asserts]
jsonpath "$.sessionKind" == "Online"

# 3. A kind that is sent is kept, and an edit can change it
POST {{base_url}}/classes/9479/conduction
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-11-24", "duration": 30, "students": [{"token": 900841, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu", "sessionKind": "Offline"}
HTTP 201
[Captures]
kind_id: jsonpath "$.id"
[Asserts]
jsonpath "$.sessionKind" == "Offline"

PUT {{base_url}}/classes/9479/conduction/{{kind_id}}
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-11-24", "duration": 30, "students": [{"token": 900841, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu", "sessionKind": "Online"}
HTTP 200
[Asserts]
jsonpath "$.sessionKind" == "Online"

# An edit that sends no kind keeps the stored one, even when it differs from the class's format
PUT {{base_url}}/classes/9479/conduction/{{kind_id}}
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-11-24", "duration": 30, "students": [{"token": 900841, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu", "sessionKind": "Offline"}
HTTP 200
[Asserts]
jsonpath "$.sessionKind" == "Offline"

PUT {{base_url}}/classes/9479/conduction/{{kind_id}}
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-11-24", "duration": 30, "students": [{"token": 900841, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu"}
HTTP 200
[Asserts]
jsonpath "$.sessionKind" == "Offline"

PUT {{base_url}}/classes/9479/conduction/{{kind_id}}
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-11-24", "duration": 30, "students": [{"token": 900841, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu", "sessionKind": "Online"}
HTTP 200
[Asserts]
jsonpath "$.sessionKind" == "Online"

GET {{base_url}}/classes/9479/conduction/{{kind_id}}
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.session.sessionKind" == "Online"
jsonpath "$.class.format" == "Online"

# 4. A session not conducted stores no kind and ignores the field
POST {{base_url}}/classes/9479/conduction
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-12-01", "conducted": false, "nonConductionReason": "Rain", "sessionKind": "Offline"}
HTTP 201
[Asserts]
jsonpath "$.conducted" == false
jsonpath "$.sessionKind" == null

# 5. A wrong kind on a conducted session is refused, on create and on edit
POST {{base_url}}/classes/9479/conduction
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-12-08", "duration": 30, "students": [{"token": 900841, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu", "sessionKind": "Hybrid"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "sessionKind must be Online or Offline"

PUT {{base_url}}/classes/9479/conduction/{{kind_id}}
Authorization: {{auth_cd_teacher}}
{"conductedOn": "2025-11-24", "duration": 30, "students": [{"token": 900841, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu", "sessionKind": 7}
HTTP 422
[Asserts]
jsonpath "$.detail" == "sessionKind must be Online or Offline"
