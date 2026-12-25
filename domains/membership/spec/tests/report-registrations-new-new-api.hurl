# GET /reports/registrations/newly-registered contract (issue 391; new API only): the waiting people who have never been in a class.
# Variables: base_url and auth_<alias> (db/synthetic/membership-regcat-fixtures.sql). The database holds other people too, so every case looks at the fixture members only.

# 1. Without sign-in: 401; without registrations:read: 403
GET {{base_url}}/reports/registrations/newly-registered
HTTP 401

GET {{base_url}}/reports/registrations/newly-registered
Authorization: {{auth_regcat_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

# 2. Never placed is listed; anyone who was ever in a class is not
GET {{base_url}}/reports/registrations/newly-registered
Authorization: {{auth_regcat_admin}}
HTTP 200
[Asserts]
jsonpath "$.gender" == 1
jsonpath "$.complete" == true
jsonpath "$.registrants[?(@.token==906111)].requestedClass" == "RGC-G-91"
jsonpath "$.registrants[?(@.token==906111)].registeredOn" == "2025-04-01"
jsonpath "$.registrants[?(@.token==906113)]" not exists
jsonpath "$.registrants[?(@.token==906112)]" not exists

# 3. Gender: a gender administrator keeps their own whatever they ask for; a coordinator of gents sees gents
GET {{base_url}}/reports/registrations/newly-registered?gender=1
Authorization: {{auth_regcat_ladies_admin}}
HTTP 200
[Asserts]
jsonpath "$.gender" == 2
jsonpath "$.registrants[?(@.token==906112)]" exists
jsonpath "$.registrants[?(@.token==906111)]" not exists

GET {{base_url}}/reports/registrations/newly-registered?gender=2
Authorization: {{auth_regcat_gents_admin}}
HTTP 200
[Asserts]
jsonpath "$.gender" == 1
jsonpath "$.registrants[?(@.token==906112)]" not exists

GET {{base_url}}/reports/registrations/newly-registered
Authorization: {{auth_regcat_coord}}
HTTP 200
[Asserts]
jsonpath "$.registrants[?(@.token==906111)]" exists
