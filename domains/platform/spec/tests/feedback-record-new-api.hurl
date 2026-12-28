# Recording a WhatsApp request as a member's feedback (issue 460): POST /admin/feedback and GET /admin/feedback/members. New API only.
# Run by tools/contract-edge.sh test, after feedback-state-new-api.hurl (the member has signed in there, so they have an account).
# Variables: base_url, auth_edge_fb_admin (super admin 927013), auth_edge_fb_sender (member 927017), auth_edge_plain (a member without the permission).

# 1. No sign-in, no permission
POST {{base_url}}/admin/feedback
{"clientId": "{{newUuid}}", "memberToken": 927017, "text": "Please add a calendar"}
HTTP 401
[Asserts]
jsonpath "$.detail" exists

GET {{base_url}}/admin/feedback/members?q=927017
HTTP 401

POST {{base_url}}/admin/feedback
Authorization: {{auth_edge_plain}}
{"clientId": "{{newUuid}}", "memberToken": 927017, "text": "Please add a calendar"}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/admin/feedback/members?q=927017
Authorization: {{auth_edge_plain}}
HTTP 403

# 2. The member is found by number: name and number only
GET {{base_url}}/admin/feedback/members?q=927017
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.*" count == 1
jsonpath "$.members" count == 1
jsonpath "$.members[0].*" count == 2
jsonpath "$.members[0].token" == 927017
jsonpath "$.members[0].name" == "Edge Member 927017"

# 3. Recorded
POST {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
{"clientId": "{{newUuid}}", "memberToken": 927017, "text": "  Please add a calendar  ", "operational": true}
HTTP 201
[Captures]
feedback_id: jsonpath "$.item.id"
[Asserts]
jsonpath "$.*" count == 2
jsonpath "$.tellResult" == null
jsonpath "$.item.text" == "Please add a calendar"
jsonpath "$.item.state" == "received"
jsonpath "$.item.sender.token" == 927017
jsonpath "$.item.recordedBy.token" == 927013
jsonpath "$.item.isOperational" == true
jsonpath "$.item.toldAt" == null

# 4. The member sees it in their own list and has one message
GET {{base_url}}/feedback
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.items[0].*" count == 6
jsonpath "$.items[0].releasedVersion" == null
jsonpath "$.items[0].id" == {{feedback_id}}
jsonpath "$.items[0].state" == "received"

GET {{base_url}}/user/notifications
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.notifications[0].title" == "Your request to TSR"
jsonpath "$.notifications[0].body" == "We have recorded your request from WhatsApp: \"Please add a calendar\". You can follow it in the app under My feedback."

# 5. A retry answers the stored item; the same id with other words is refused
POST {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
{"clientId": "record-{{feedback_id}}", "memberToken": 927017, "text": "Asked once"}
HTTP 201
[Captures]
retried_id: jsonpath "$.item.id"

POST {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
{"clientId": "record-{{feedback_id}}", "memberToken": 927017, "text": "Asked once"}
HTTP 201
[Asserts]
jsonpath "$.item.id" == {{retried_id}}

POST {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
{"clientId": "record-{{feedback_id}}", "memberToken": 927017, "text": "Asked twice"}
HTTP 409
[Asserts]
jsonpath "$.detail" == "This request was already recorded with other details. Look for it in the list before you record it again."

# 6. Nobody to record for, and a malformed body
POST {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
{"clientId": "{{newUuid}}", "memberToken": 927999, "text": "Please add a calendar"}
HTTP 404
[Asserts]
jsonpath "$.detail" == "There is no member with this number."

POST {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
{"clientId": "{{newUuid}}", "text": "Please add a calendar"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "memberToken must be a member number"

# 7. Handled with a note: the member still hears
POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
{"tellSender": true, "note": "It is in the app."}
HTTP 200
[Asserts]
jsonpath "$.tellResult" == "told"
jsonpath "$.item.recordedBy.token" == 927013

GET {{base_url}}/user/notifications
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.notifications[0].title" == "Your feedback to TSR"
