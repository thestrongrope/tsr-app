# lastRecitation on GET /classes/{class_id} and GET /classes/{class_id}/conduction/new: where the recitation stopped. New API only (PHP sends neither).
# Variables: base_url and auth_<alias>. CONDUCTION fixtures: class 9471 (its newest conducted session that records a surah is 2025-09-06, surah 2 verse 5; the later held session records none), class 9476 (no session).

# 1. The teacher: the surah, its name and the verse, on the class and on the new form (latestSurah stays)
GET {{base_url}}/classes/9471
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.lastRecitation.surah" == 2
jsonpath "$.lastRecitation.surahName" isString
jsonpath "$.lastRecitation.surahName" matches /\S/
jsonpath "$.lastRecitation.verse" == 5

GET {{base_url}}/classes/9471/conduction/new
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.latestSurah" == 2
jsonpath "$.lastRecitation.surah" == 2
jsonpath "$.lastRecitation.surahName" matches /\S/
jsonpath "$.lastRecitation.verse" == 5

# 2. No conducted session records a surah: null
GET {{base_url}}/classes/9476
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.lastRecitation" == null

GET {{base_url}}/classes/9476/conduction/new
Authorization: {{auth_cd_teacher}}
HTTP 200
[Asserts]
jsonpath "$.lastRecitation" == null

# 3. A student of the class does not get it
GET {{base_url}}/classes/9471
Authorization: {{auth_cd_student}}
HTTP 200
[Asserts]
jsonpath "$.lastRecitation" == null
