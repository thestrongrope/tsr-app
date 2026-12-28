# GET /me/permissions for the gents and ladies admins on the new API: the number of permissions and the end of the list, which has saved-reports:create:all.
# The rest of the answer is asserted in me-permissions.hurl. Runs on the new API only (tools/access-contract.sh dev|test). Variables as me-permissions.hurl.
# Gents admin, role 3
POST {{emulator_url}}/projects/{{project_id}}/accounts
Authorization: Bearer owner
Content-Type: application/json
{"email": "{{gentsadmin_email}}", "password": "{{emulator_password}}", "emailVerified": true}
HTTP *

POST {{emulator_url}}/accounts:signInWithPassword?key=local
Content-Type: application/json
{"email": "{{gentsadmin_email}}", "password": "{{emulator_password}}", "returnSecureToken": true}
HTTP 200
[Captures]
gentsadmin_token: jsonpath "$.idToken"

GET {{base_url}}/me/permissions
Authorization: Bearer {{gentsadmin_token}}
HTTP 200
[Asserts]
jsonpath "$.permissions" count == 42
jsonpath "$.permissions[33]" == "saved-reports:create:all"
jsonpath "$.permissions[34]" == "sessions:create:gender"
jsonpath "$.permissions[35]" == "sessions:read:enrolled"
jsonpath "$.permissions[36]" == "sessions:update:gender"
jsonpath "$.permissions[37]" == "students:enrol:gender"
jsonpath "$.permissions[38]" == "students:link:gender"
jsonpath "$.permissions[39]" == "syllabus:read:all"
jsonpath "$.permissions[40]" == "teachers:lookup:gender"
jsonpath "$.permissions[41]" == "teachers:read:gender"

# Ladies admin, role 4
POST {{emulator_url}}/projects/{{project_id}}/accounts
Authorization: Bearer owner
Content-Type: application/json
{"email": "{{ladiesadmin_email}}", "password": "{{emulator_password}}", "emailVerified": true}
HTTP *

POST {{emulator_url}}/accounts:signInWithPassword?key=local
Content-Type: application/json
{"email": "{{ladiesadmin_email}}", "password": "{{emulator_password}}", "returnSecureToken": true}
HTTP 200
[Captures]
ladiesadmin_token: jsonpath "$.idToken"

GET {{base_url}}/me/permissions
Authorization: Bearer {{ladiesadmin_token}}
HTTP 200
[Asserts]
jsonpath "$.permissions" count == 42
jsonpath "$.permissions[33]" == "saved-reports:create:all"
jsonpath "$.permissions[34]" == "sessions:create:gender"
jsonpath "$.permissions[35]" == "sessions:read:enrolled"
jsonpath "$.permissions[36]" == "sessions:update:gender"
jsonpath "$.permissions[37]" == "students:enrol:gender"
jsonpath "$.permissions[38]" == "students:link:gender"
jsonpath "$.permissions[39]" == "syllabus:read:all"
jsonpath "$.permissions[40]" == "teachers:lookup:gender"
jsonpath "$.permissions[41]" == "teachers:read:gender"
