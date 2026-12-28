# GET /me/permissions for the super admin on the new API: the number of permissions and the end of the list, with saved-reports:create:all (issue 526) and
# search-report:read:all (the search report, issue 159) and student-attendance:connect:all (issue 535), which PHP does not have. The rest of the answer is asserted in me-permissions.hurl. Runs on the new API only
# (tools/access-contract.sh dev|test). Variables as me-permissions.hurl.
POST {{emulator_url}}/projects/{{project_id}}/accounts
Authorization: Bearer owner
Content-Type: application/json
{"email": "{{superadmin_email}}", "password": "{{emulator_password}}", "emailVerified": true}
HTTP *

POST {{emulator_url}}/accounts:signInWithPassword?key=local
Content-Type: application/json
{"email": "{{superadmin_email}}", "password": "{{emulator_password}}", "returnSecureToken": true}
HTTP 200
[Captures]
superadmin_token: jsonpath "$.idToken"

GET {{base_url}}/me/permissions
Authorization: Bearer {{superadmin_token}}
HTTP 200
[Asserts]
jsonpath "$.permissions" count == 66
jsonpath "$.permissions[49]" == "saved-reports:create:all"
jsonpath "$.permissions[50]" == "search-report:read:all"
jsonpath "$.permissions[51]" == "sessions:create:all"
jsonpath "$.permissions[52]" == "sessions:read:enrolled"
jsonpath "$.permissions[53]" == "sessions:update:all"
jsonpath "$.permissions[54]" == "spot-quizzes:manage:all"
jsonpath "$.permissions[55]" == "standard-mcqs:update:all"
jsonpath "$.permissions[56]" == "student-attendance:connect:all"
jsonpath "$.permissions[57]" == "students:enrol:all"
jsonpath "$.permissions[58]" == "students:link:all"
jsonpath "$.permissions[59]" == "students:transfer:all"
jsonpath "$.permissions[60]" == "summary-report:read:all"
jsonpath "$.permissions[61]" == "syllabus:read:all"
jsonpath "$.permissions[62]" == "syllabus:update:all"
jsonpath "$.permissions[63]" == "teachers:lookup:all"
jsonpath "$.permissions[64]" == "teachers:read:all"
jsonpath "$.permissions[65]" == "whatsapp:manage:all"
