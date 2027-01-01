# The connector: what a member's AI app reads at /mcp (issue 535, new API only). Run by tools/contract-reports2.sh test; the sign-in itself is domains/identity/spec/tests/connect.hurl.
# Variables: base_url and auth_r2_<alias> (see report-run.hurl). Needs the connector on with claude-code, as tools/test-stack.sh starts it. Answers are event streams, so they are checked as text.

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
body contains "find_people"
body contains "find_classes"
body contains "find_mcqs"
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

# 7. Student attendance (REP-R108 to R117), one class at a time, as whoever may open reports: the gents admin's own connection, then the super admin's.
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
body contains "\"isError\":false"
body contains "percentage"

GET {{base_url}}/connected-apps
Authorization: {{auth_r2_super}}
HTTP 200
[Captures]
connection: jsonpath "$.apps[0].id"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "student_attendance", "arguments": {"class": "R2-G-101", "from": "2019-01-01", "to": "2019-12-31"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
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

# The lookups (REP-R120 to R131): only what the reader's screens show.
POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_people", "arguments": {"class": "R2-G-101", "role": "student"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "total"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_classes", "arguments": {"code": "R2-G-101"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "R2-G-101"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_people", "arguments": {}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "Say who to look for"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_classes", "arguments": {}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "Say which classes"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_people", "arguments": {"email": "nobody@example.invalid"}}}
HTTP 200
[Asserts]
body contains "Nobody found among the people you may see"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_classes", "arguments": {"state": "closed"}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "You may not look up closed classes"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_mcqs", "arguments": {}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "Say which MCQs"

POST {{base_url}}/mcp
Authorization: Bearer {{key_super}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_mcqs", "arguments": {"publishedFrom": "2026-01-01"}}}
HTTP 200
[Asserts]
body contains "Publishing dates go with a class"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_mcqs", "arguments": {"class": "R2-NO-SUCH"}}}
HTTP 200
[Asserts]
body contains "Class not found"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_mcqs", "arguments": {"name": "no such mcq anywhere"}}}
HTTP 200
[Asserts]
body contains "No MCQ found among those you may see"

DELETE {{base_url}}/connected-apps/{{connection}}
Authorization: {{auth_r2_super}}
HTTP 204

# Changes to teams (REP-R172 to R181): a super admin allows them. Only a proposal is made here, which changes nothing.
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

GET {{base_url}}/connected-apps/requests/{{request}}
Authorization: {{auth_r2_super}}
HTTP 200
[Asserts]
jsonpath "$.changes" == true

POST {{base_url}}/connected-apps/requests/{{request}}/allow
Authorization: {{auth_r2_super}}
Content-Type: application/json
{"changes": true}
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
key_changes: jsonpath "$.access_token" redact

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
HTTP 200
[Asserts]
body contains "propose_team_changes"
body contains "make_change"
body contains "propose_class_changes"
body contains "make_class_change"
body contains "meeting_report"
body not contains "find_feedback"
body not contains "make_feedback_change"
body contains "\"destructiveHint\":true"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
HTTP 200
[Asserts]
body not contains "make_change"
body not contains "class_change"
body not contains "meeting_report"

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "propose_team_changes", "arguments": {"action": "open_team", "changes": [{"name": "Contract proposal", "gender": 1}]}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "Open the team Contract proposal (gents)"
body contains "No notice is sent."

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_teams", "arguments": {"name": "Contract proposal"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body not contains "Contract proposal"

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "make_change", "arguments": {"proposal": 2000000000}}}
HTTP 200
[Asserts]
body contains "There is no such proposal"

# The meetings report (TEAM R83): what the routes answer, without minutes, agenda, place or link.
POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "meeting_report", "arguments": {"state": "not_set"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "entries"
body not contains "agenda"

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "propose_team_changes", "arguments": {"action": "set_rhythm", "changes": [{"team_id": 2000000000, "rhythm": "weekly"}]}}}
HTTP 200
[Asserts]
body contains "Team not found"

# Changes to classes (REP-R184 to R194): the same consent. Only proposals and refusals, which change nothing.
POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_classes", "arguments": {"code": "R2-G-101"}}}
HTTP 200
[Captures]
class_id: body regex /class_id.{1,7}?:([0-9]+)/
[Asserts]
body contains "\"isError\":false"
body contains "teacher_number"

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_classes", "arguments": {"missing": "start_date"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"

POST {{base_url}}/mcp
Authorization: Bearer {{key_gadmin}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_classes", "arguments": {"missing": "start_date"}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "You do not have permission to do that"

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "propose_class_changes", "arguments": {"action": "change_class", "changes": [{"class_id": {{class_id}}, "city": "Contract city"}]}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "Change class R2-G-101"
body contains "No notice is sent."

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_classes", "arguments": {"code": "R2-G-101"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body not contains "Contract city"

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "propose_class_changes", "arguments": {"action": "close_class", "changes": [{"class_id": 2000000000, "type": "completed", "date": "2026-01-01", "reason": "Contract"}]}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "Class #2000000000 not found"

POST {{base_url}}/mcp
Authorization: Bearer {{key_changes}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "make_class_change", "arguments": {"proposal": 2000000000, "confirm": "none"}}}
HTTP 200
[Asserts]
body contains "There is no such proposal"

GET {{base_url}}/admin/connected-changes
Authorization: {{auth_r2_super}}
HTTP 200
[Asserts]
jsonpath "$.page" == 1

GET {{base_url}}/admin/connected-changes
Authorization: {{auth_r2_gadmin}}
HTTP 403

GET {{base_url}}/connected-apps
Authorization: {{auth_r2_super}}
HTTP 200
[Captures]
connection: jsonpath "$.apps[0].id"

DELETE {{base_url}}/connected-apps/{{connection}}
Authorization: {{auth_r2_super}}
HTTP 204

# Feedback (REP-R195 to R203): a consent of its own, here without that of changes. Only refusals and a listing, which change nothing.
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

GET {{base_url}}/connected-apps/requests/{{request}}
Authorization: {{auth_r2_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.feedback" == false

GET {{base_url}}/connected-apps/requests/{{request}}
Authorization: {{auth_r2_super}}
HTTP 200
[Asserts]
jsonpath "$.feedback" == true

POST {{base_url}}/connected-apps/requests/{{request}}/allow
Authorization: {{auth_r2_super}}
Content-Type: application/json
{"feedback": true}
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
key_feedback: jsonpath "$.access_token" redact

POST {{base_url}}/mcp
Authorization: Bearer {{key_feedback}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
HTTP 200
[Asserts]
body contains "find_feedback"
body contains "propose_feedback_changes"
body contains "make_feedback_change"
body not contains "make_change"
body not contains "propose_team_changes"
body not contains "class_change"

POST {{base_url}}/mcp
Authorization: Bearer {{key_feedback}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "find_feedback", "arguments": {"state": "all"}}}
HTTP 200
[Asserts]
body contains "\"isError\":false"
body contains "total"

POST {{base_url}}/mcp
Authorization: Bearer {{key_feedback}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "propose_feedback_changes", "arguments": {"action": "close_feedback", "changes": [{"id": 2000000000}]}}}
HTTP 200
[Asserts]
body contains "\"isError\":true"
body contains "Feedback item not found"

POST {{base_url}}/mcp
Authorization: Bearer {{key_feedback}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "propose_feedback_changes", "arguments": {"action": "record_feedback", "changes": [{"memberToken": 999999999, "text": "Contract proposal"}]}}}
HTTP 200
[Asserts]
body contains "There is no member with this number."

POST {{base_url}}/mcp
Authorization: Bearer {{key_feedback}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "make_feedback_change", "arguments": {"proposal": 2000000000, "confirm": "none"}}}
HTTP 200
[Asserts]
body contains "There is no such proposal"

POST {{base_url}}/mcp
Authorization: Bearer {{key_feedback}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "make_change", "arguments": {"proposal": 2000000000}}}
HTTP 200
[Asserts]
body contains "Unknown tool: make_change"

POST {{base_url}}/mcp
Authorization: Bearer {{key_feedback}}
Accept: application/json, text/event-stream
Content-Type: application/json
{"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": "propose_feedback_changes", "arguments": {"action": "record_feedback", "changes": [{"memberToken": 900001, "text": "a\u0000b"}]}}}
HTTP 200
[Asserts]
body contains "A value must not hold a NUL character"

GET {{base_url}}/connected-apps
Authorization: {{auth_r2_super}}
HTTP 200
[Captures]
connection: jsonpath "$.apps[0].id"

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
