# The states of feedback and a member's own list (issue 459): GET /feedback, POST /admin/feedback/{id}/start and /unstart. New API only.
# Run by tools/contract-edge.sh test, after feedback-told-new-api.hurl (its item is already in the sender's list, so this file looks at the newest item).
# Variables: base_url, auth_edge_fb_admin (super admin), auth_edge_fb_sender (member 927017), auth_edge_plain (another member).

# 1. No sign-in
GET {{base_url}}/feedback
HTTP 401
[Asserts]
jsonpath "$.detail" exists

POST {{base_url}}/admin/feedback/1/start
Content-Length: 0
HTTP 401

# 2. The member sends feedback and sees it as received
POST {{base_url}}/feedback
Authorization: {{auth_edge_fb_sender}}
{"clientId": "{{newUuid}}", "text": "Please sort the list by date"}
HTTP 201
[Captures]
feedback_id: jsonpath "$.id"

GET {{base_url}}/feedback
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.*" count == 4
jsonpath "$.page" == 1
jsonpath "$.pageSize" == 50
jsonpath "$.items[0].*" count == 6
jsonpath "$.items[0].releasedVersion" == null
jsonpath "$.items[0].id" == {{feedback_id}}
jsonpath "$.items[0].text" == "Please sort the list by date"
jsonpath "$.items[0].createdAt" matches /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d$/
jsonpath "$.items[0].state" == "received"
jsonpath "$.items[0].note" == null

# 3. Another member does not see it, and cannot start it
GET {{base_url}}/feedback
Authorization: {{auth_edge_plain}}
HTTP 200
[Asserts]
jsonpath "$.items[?(@.id == {{feedback_id}})]" not exists

POST {{base_url}}/admin/feedback/{{feedback_id}}/start
Authorization: {{auth_edge_plain}}
Content-Length: 0
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

# 4. Started, put back, started again
POST {{base_url}}/admin/feedback/{{feedback_id}}/start
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.item.state" == "in_progress"
jsonpath "$.item.isHandled" == false
jsonpath "$.tellResult" == null

POST {{base_url}}/admin/feedback/{{feedback_id}}/unstart
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.item.state" == "received"

POST {{base_url}}/admin/feedback/{{feedback_id}}/start
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200

GET {{base_url}}/feedback
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.items[0].state" == "in_progress"

# 5. Closed with a note: the member sees both, and it cannot be started
POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
{"tellSender": true, "note": "It is sorted by date now."}
HTTP 200
[Asserts]
jsonpath "$.item.state" == "closed"

GET {{base_url}}/feedback
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.items[0].state" == "closed"
jsonpath "$.items[0].note" == "It is sorted by date now."

POST {{base_url}}/admin/feedback/{{feedback_id}}/start
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 409
[Asserts]
jsonpath "$.detail" == "This feedback is closed. Mark it unhandled first."

# 6. Reopened: received, and no note
POST {{base_url}}/admin/feedback/{{feedback_id}}/unhandle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.item.state" == "received"

GET {{base_url}}/feedback
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.items[0].state" == "received"
jsonpath "$.items[0].note" == null

# 7. An item that does not exist
POST {{base_url}}/admin/feedback/99999999/start
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 404
[Asserts]
jsonpath "$.detail" == "Feedback item not found"
