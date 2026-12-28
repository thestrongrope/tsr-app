# The connector: what a member's AI app reads at /mcp (issue 535, new API only). Run by tools/contract-reports2.sh test; the sign-in itself is domains/identity/spec/tests/connect.hurl.
# Variables: base_url and auth_r2_<alias> (see report-run.hurl). Needs the connector on with claude-code and student data on, as tools/test-stack.sh starts it. Answers are event streams, so they are checked as text.

# 1. Without a key: where to sign in, and nothing else. A member's own sign-in is not a key.
POST {{base_url}}/mcp
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
HTTP 401
[Asserts]
header "WWW-Authenticate" contains "{{base_url}}/.well-known/oauth-protected-resource/mcp"

POST {{base_url}}/mcp
Authorization: {{auth_r2_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
HTTP 401
[Asserts]
body not contains "list_reports"

# 2. Two members connect an app: a gents admin, and a coordinator.
GET {{base_url}}/oauth/authorize
[QueryStringParams]
response_type: code
client_id: https://claude.ai/oauth/claude-code-client-metadata
redirect_uri: http://localhost:53101/callback
code_challenge: E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM
code_challenge_method: S256
HTTP 302
[Captures]
request: header "Location" regex "request=([A-Za-z0-9_-]{43})$"

POST {{base_url}}/connected-apps/requests/{{request}}/allow
Authorization: {{auth_r2_gadmin}}
Content-Length: 0
HTTP 200
[Captures]
code: jsonpath "$.redirect" regex "[?&]code=([A-Za-z0-9_-]{43})" redact

POST {{base_url}}/oauth/token
[FormParams]
grant_type: authorization_code
client_id: https://claude.ai/oauth/claude-code-client-metadata
code: {{code}}
code_verifier: dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk
redirect_uri: http://localhost:53101/callback
HTTP 200
[Captures]
key_gadmin: jsonpath "$.access_token" redact

GET {{base_url}}/oauth/authorize
[QueryStringParams]
response_type: code
client_id: https://claude.ai/oauth/claude-code-client-metadata
redirect_uri: http://localhost:53101/callback
code_challenge: E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM
code_challenge_method: S256
HTTP 302
[Captures]
request: header "Location" regex "request=([A-Za-z0-9_-]{43})$"

POST {{base_url}}/connected-apps/requests/{{request}}/allow
Authorization: {{auth_r2_coord}}
Content-Length: 0
HTTP 200
[Captures]
code: jsonpath "$.redirect" regex "[?&]code=([A-Za-z0-9_-]{43})" redact

POST {{base_url}}/oauth/token
[FormParams]
grant_type: authorization_code
client_id: https://claude.ai/oauth/claude-code-client-metadata
code: {{code}}
code_verifier: dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk
redirect_uri: http://localhost:53101/callback
HTTP 200
[Captures]
key_coord: jsonpath "$.access_token" redact

# An answered request is gone, for anyone.
GET {{base_url}}/connected-apps/requests/{{request}}
Authorization: {{auth_r2_nobody}}
HTTP 404

# 3. The tools: only save_question is not read-only
POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
HTTP 200
[Asserts]
body contains "list_reports"
body contains "run_report"
body contains "open_figure"
body contains "list_figures"
body contains "\"name\":\"ask\""
body contains "latest_questions"
body contains "save_question"
body contains "run_saved"
body contains "\"readOnlyHint\":false"

# 4. TC-REP-R37-01: list, run, ask
POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "list_reports", "arguments": {}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "class-summary"
body not contains "layout"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "run_report", "arguments": {"key": "class-summary"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "totalRows"
body contains "conditions"
body not contains "canOpen"
body not contains "@example"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "ask", "arguments": {"columns": ["class", "level"]}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "totalRows"

# 5. REP-R91: what is not known is refused by name
POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "run_report", "arguments": {"key": "class-summary", "sort": "level"}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "Unknown argument: sort"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "ask", "arguments": {"columns": ["phone"]}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body not contains "totalRows"

# 6. TC-REP-R89-01 and R100-01: a coordinator asks, keeps the question under a short name, runs it by that name, and removes it
POST {{base_url}}/mcp
Authorization: Bearer {{key_coord}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "ask", "arguments": {"columns": ["class"]}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "u0022question"

POST {{base_url}}/mcp
Authorization: Bearer {{key_coord}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "latest_questions", "arguments": {}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "asked-"

POST {{base_url}}/mcp
Authorization: Bearer {{key_coord}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "save_question", "arguments": {"shortName": "contract-mine", "columns": ["class"]}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "made-"

POST {{base_url}}/mcp
Authorization: Bearer {{key_coord}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "run_saved", "arguments": {"name": "contract-mine"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "Your own saved question"

POST {{base_url}}/mcp
Authorization: Bearer {{key_coord}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "run_saved", "arguments": {"name": "contract-none"}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "contract-mine"

GET {{base_url}}/report-questions
Authorization: {{auth_r2_coord}}
HTTP 200
[Captures]
asked: jsonpath "$.questions[0].key"
[Asserts]
jsonpath "$.questions[0].app" == "Claude Code"

GET {{base_url}}/saved-reports/{{asked}}
Authorization: {{auth_r2_coord}}
HTTP 200

DELETE {{base_url}}/report-questions/{{asked}}
Authorization: {{auth_r2_coord}}
HTTP 204

# The saved one goes too, so that the file runs again.
GET {{base_url}}/saved-reports
Authorization: {{auth_r2_coord}}
HTTP 200
[Captures]
mine: jsonpath "$.groups[0].reports[?(@.shortName == 'contract-mine')].key"

DELETE {{base_url}}/saved-reports/{{mine}}
Authorization: {{auth_r2_coord}}
HTTP 204

# 7. Student attendance (REP-R108 to R119): a permission by name and a consent of the connection, then one class at a time. The super admin holds the permission; the gents admin does not.
GET {{base_url}}/oauth/authorize
[QueryStringParams]
response_type: code
client_id: https://claude.ai/oauth/claude-code-client-metadata
redirect_uri: http://localhost:53101/callback
code_challenge: E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM
code_challenge_method: S256
HTTP 302
[Captures]
request: header "Location" regex "request=([A-Za-z0-9_-]{43})$"

POST {{base_url}}/connected-apps/requests/{{request}}/allow
Authorization: {{auth_r2_super}}
Content-Length: 0
HTTP 200
[Captures]
code: jsonpath "$.redirect" regex "[?&]code=([A-Za-z0-9_-]{43})" redact

POST {{base_url}}/oauth/token
[FormParams]
grant_type: authorization_code
client_id: https://claude.ai/oauth/claude-code-client-metadata
code: {{code}}
code_verifier: dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk
redirect_uri: http://localhost:53101/callback
HTTP 200
[Captures]
key_super: jsonpath "$.access_token" redact

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "student_attendance", "arguments": {"class": "R2-G-101", "from": "2019-01-01", "to": "2019-12-31"}}}
HTTP 200
[Asserts]
body contains "You do not have permission to do that"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "student_attendance", "arguments": {"class": "R2-G-101", "from": "2019-01-01", "to": "2019-12-31"}}}
HTTP 200
[Asserts]
body contains "Allow it on TSR"

GET {{base_url}}/connected-apps
Authorization: {{auth_r2_super}}
HTTP 200
[Captures]
connection: jsonpath "$.apps[0].id"

PUT {{base_url}}/connected-apps/{{connection}}/students
Authorization: {{auth_r2_super}}
Content-Length: 0
HTTP 204

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "student_attendance", "arguments": {"class": "R2-G-101", "from": "2019-01-01", "to": "2019-12-31"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "leftOut"
body contains "percentage"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "student_attendance", "arguments": {}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "never listed across classes"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "student_attendance", "arguments": {"class": "R2-G-105"}}}
HTTP 200
[Asserts]
body contains "Class not found"

DELETE {{base_url}}/connected-apps/{{connection}}
Authorization: {{auth_r2_super}}
HTTP 204

# 8. TC-REP-R86-01: disconnected, the next request is refused
GET {{base_url}}/connected-apps
Authorization: {{auth_r2_gadmin}}
HTTP 200
[Captures]
connection: jsonpath "$.apps[0].id"

DELETE {{base_url}}/connected-apps/{{connection}}
Authorization: {{auth_r2_gadmin}}
HTTP 204

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
HTTP 401
[Asserts]
header "WWW-Authenticate" exists

GET {{base_url}}/connected-apps
Authorization: {{auth_r2_coord}}
HTTP 200
[Captures]
connection: jsonpath "$.apps[0].id"

DELETE {{base_url}}/connected-apps/{{connection}}
Authorization: {{auth_r2_coord}}
HTTP 204

POST {{base_url}}/mcp
Authorization: Bearer {{key_coord}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
HTTP 401
[Asserts]
header "WWW-Authenticate" exists
