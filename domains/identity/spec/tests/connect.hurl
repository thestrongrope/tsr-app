# The sign-in of connected AI apps (issue 535), as an app and a member's browser go through it. New in this API: nothing to compare with PHP.
# Needs the connector on with claude-code and base_url as its address, which tools/test-stack.sh does. Invented data only; never dev or production.
# Variables: base_url, and emulator_url, project_id, emulator_password as written by tools/dev-auth/mint-token.sh (build/test*/token.vars).
# It signs in the synthetic super admin (member 900003) at the Auth emulator itself.
# The verifier and challenge are the example of RFC 7636, appendix B.

# 0. The super admin of the synthetic seed. The account may exist already (400), which is fine.
POST {{emulator_url}}/projects/{{project_id}}/accounts
Authorization: Bearer owner
Content-Type: application/json
{"email": "super.admin@example.invalid", "password": "{{emulator_password}}", "emailVerified": true}
HTTP *

POST {{emulator_url}}/accounts:signInWithPassword?key=local
Content-Type: application/json
{"email": "super.admin@example.invalid", "password": "{{emulator_password}}", "returnSecureToken": true}
HTTP 200
[Captures]
super_token: jsonpath "$.idToken" redact

# 1. The two documents
GET {{base_url}}/.well-known/oauth-protected-resource/mcp
HTTP 200
[Asserts]
jsonpath "$.resource" == "{{base_url}}/mcp"
jsonpath "$.authorization_servers[0]" == "{{base_url}}"

GET {{base_url}}/.well-known/oauth-authorization-server
HTTP 200
[Asserts]
jsonpath "$.issuer" == "{{base_url}}"
jsonpath "$.code_challenge_methods_supported[0]" == "S256"

# 2. An app that is not on the list is refused and nothing is redirected
GET {{base_url}}/oauth/authorize
[QueryStringParams]
response_type: code
client_id: https://stranger.invalid/client
redirect_uri: https://stranger.invalid/callback
HTTP 400
[Asserts]
header "Location" not exists

# 3. Claude Code starts a sign-in and the browser is sent to the Allow page
GET {{base_url}}/oauth/authorize
[QueryStringParams]
response_type: code
client_id: https://claude.ai/oauth/claude-code-client-metadata
redirect_uri: http://localhost:53101/callback
code_challenge: E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM
code_challenge_method: S256
state: hurl-state
resource: {{base_url}}/mcp
HTTP 302
[Captures]
request: header "Location" regex "/#/connect\\?request=([A-Za-z0-9_-]{43})$"

# 4. The page needs a signed-in member
GET {{base_url}}/connected-apps/requests/{{request}}
HTTP 401

GET {{base_url}}/connected-apps/requests/{{request}}
Authorization: Bearer {{super_token}}
HTTP 200
[Asserts]
jsonpath "$.app" == "Claude Code"

POST {{base_url}}/connected-apps/requests/{{request}}/allow
Authorization: Bearer {{super_token}}
Content-Length: 0
HTTP 200
[Captures]
code: jsonpath "$.redirect" regex "[?&]code=([A-Za-z0-9_-]{43})&state=hurl-state&iss="

# 5. The code and the verifier give the app its keys
POST {{base_url}}/oauth/token
[FormParams]
grant_type: authorization_code
client_id: https://claude.ai/oauth/claude-code-client-metadata
code: {{code}}
code_verifier: dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk
redirect_uri: http://localhost:53101/callback
HTTP 200
[Captures]
access: jsonpath "$.access_token" redact
renewal: jsonpath "$.refresh_token" redact
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.token_type" == "Bearer"
jsonpath "$.expires_in" == 3600

# 6. The key opens no member route
GET {{base_url}}/me
Authorization: Bearer {{access}}
HTTP 401

# 7. It renews
POST {{base_url}}/oauth/token
[FormParams]
grant_type: refresh_token
client_id: https://claude.ai/oauth/claude-code-client-metadata
refresh_token: {{renewal}}
HTTP 200
[Captures]
renewal2: jsonpath "$.refresh_token" redact

# 8. The member sees the connection and disconnects it; renewal is then refused
GET {{base_url}}/connected-apps
Authorization: Bearer {{super_token}}
HTTP 200
[Captures]
connection: jsonpath "$.apps[0].id"
[Asserts]
jsonpath "$.canConnect" == true
jsonpath "$.address" == "{{base_url}}/mcp"
jsonpath "$.apps[0].app" == "Claude Code"
jsonpath "$.students" == true
jsonpath "$.apps[0].studentsAllowed" == false

# The member allows student data to this connection, sees it, and takes it back (issue 535, REP-R118)
PUT {{base_url}}/connected-apps/{{connection}}/students
Authorization: Bearer {{super_token}}
Content-Length: 0
HTTP 204

GET {{base_url}}/connected-apps
Authorization: Bearer {{super_token}}
HTTP 200
[Asserts]
jsonpath "$.apps[0].studentsAllowed" == true

DELETE {{base_url}}/connected-apps/{{connection}}/students
Authorization: Bearer {{super_token}}
HTTP 204

PUT {{base_url}}/connected-apps/0/students
Authorization: Bearer {{super_token}}
Content-Length: 0
HTTP 404

PUT {{base_url}}/connected-apps/{{connection}}/students
Content-Length: 0
HTTP 401

DELETE {{base_url}}/connected-apps/{{connection}}
Authorization: Bearer {{super_token}}
HTTP 204

POST {{base_url}}/oauth/token
[FormParams]
grant_type: refresh_token
client_id: https://claude.ai/oauth/claude-code-client-metadata
refresh_token: {{renewal2}}
HTTP 400
[Asserts]
jsonpath "$.error" == "invalid_grant"

# 9. The code a second time is refused
POST {{base_url}}/oauth/token
[FormParams]
grant_type: authorization_code
client_id: https://claude.ai/oauth/claude-code-client-metadata
code: {{code}}
code_verifier: dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk
redirect_uri: http://localhost:53101/callback
HTTP 400
[Asserts]
jsonpath "$.error" == "invalid_grant"
