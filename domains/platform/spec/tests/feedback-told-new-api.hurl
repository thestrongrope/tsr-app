# Telling a member that their feedback is handled (issue 437): POST /admin/feedback/{id}/handle with {tellSender, note, releasedVersion}. New API only: PHP marks and sends nothing.
# Run by tools/contract-edge.sh test, after feedback-review.hurl (that file counts the whole queue, so this one adds its item after it). Sends nothing: a queued push waits for a worker no test stack runs.
# Variables: base_url, auth_edge_fb_admin (super admin), auth_edge_fb_sender (member 927017, two devices, an empty inbox).

# 1. The member sends feedback
POST {{base_url}}/feedback
Authorization: {{auth_edge_fb_sender}}
{"clientId": "{{newUuid}}", "text": "I would like an Islamic calendar"}
HTTP 201
[Captures]
feedback_id: jsonpath "$.id"

# 2. A note that is too long, or a body that is not JSON: 422 and the item stays unhandled
POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
{"tellSender": "yes"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "tellSender must be true or false"

POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
`{`
HTTP 422
[Asserts]
jsonpath "$.detail" == "Invalid JSON body"

POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
{"releasedVersion": "v2.0"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "releasedVersion must be a version like 2.0.4"

# 3. Without a body (an app that does not ask): handled, nothing sent
POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.tellResult" == "not_asked"
jsonpath "$.item.isHandled" == true
jsonpath "$.item.toldAt" == null
jsonpath "$.item.releasedVersion" == null

GET {{base_url}}/user/notifications
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.total" == 0

POST {{base_url}}/admin/feedback/{{feedback_id}}/unhandle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.tellResult" == null

# 4. Telling the sender: one message, with the reviewer's note and no link
POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
{"tellSender": true, "note": " It is in the app from version 2.0.3. "}
HTTP 200
[Asserts]
jsonpath "$.tellResult" == "told"
jsonpath "$.item.isHandled" == true
jsonpath "$.item.toldAt" matches /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d$/
jsonpath "$.item.toldNote" == "It is in the app from version 2.0.3."
jsonpath "$.item.senderHasAccount" == true

GET {{base_url}}/user/notifications
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.total" == 1
jsonpath "$.unread_count" == 1
jsonpath "$.notifications[0].title" == "Your feedback to TSR"
jsonpath "$.notifications[0].body" == "Thank you for your feedback: \"I would like an Islamic calendar\". It is in the app from version 2.0.3."
jsonpath "$.notifications[0].actionLink" == null

# 5. Handled again, and unhandled then handled again: no second message
POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
{"tellSender": true}
HTTP 200
[Asserts]
jsonpath "$.tellResult" == "already_handled"

POST {{base_url}}/admin/feedback/{{feedback_id}}/unhandle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.item.toldAt" != null

POST {{base_url}}/admin/feedback/{{feedback_id}}/handle
Authorization: {{auth_edge_fb_admin}}
{"tellSender": true, "note": "another note", "releasedVersion": " 2.0.4 "}
HTTP 200
[Asserts]
jsonpath "$.tellResult" == "already_told"
jsonpath "$.item.releasedVersion" == "2.0.4"
jsonpath "$.item.toldNote" == "It is in the app from version 2.0.3."

GET {{base_url}}/user/notifications
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.total" == 1

# The member reads the version on the closed item
GET {{base_url}}/feedback
Authorization: {{auth_edge_fb_sender}}
HTTP 200
[Asserts]
jsonpath "$.items[0].releasedVersion" == "2.0.4"

# 6. A sender with no account: handled, nothing sent (927003 has no user)
POST {{base_url}}/admin/feedback/927003/handle
Authorization: {{auth_edge_fb_admin}}
{"tellSender": true}
HTTP 200
[Asserts]
jsonpath "$.tellResult" == "no_account"
jsonpath "$.item.isHandled" == true
jsonpath "$.item.senderHasAccount" == false
