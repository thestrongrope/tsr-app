# The WhatsApp routes that refuse before anything is asked: an id of 0 or less is 400 and a body that is not JSON is 422, on both sides. Never a 500.
# The routes that read and write this side's tables (reminders, runs, the test message) are in whatsapp-routes-new-api.hurl; on PHP they still proxy to the notifier (502 when none answers, not asserted here).
# The link routes with no notifier are in whatsapp-notifier-down-php-only.hurl. Runs against any implementation. Variables: base_url, auth_edge_wa_down (super admin, used by this file only).

PUT {{base_url}}/admin/whatsapp/reminders/0
Authorization: {{auth_edge_wa_down}}
Content-Type: application/json
{"enabled": true}
HTTP 400
[Asserts]
jsonpath "$.detail" == "missing or invalid id"

PUT {{base_url}}/admin/whatsapp/reminders/abc
Authorization: {{auth_edge_wa_down}}
Content-Type: application/json
{"enabled": true}
HTTP 400
[Asserts]
jsonpath "$.detail" == "missing or invalid id"

GET {{base_url}}/admin/whatsapp/runs/0
Authorization: {{auth_edge_wa_down}}
HTTP 400
[Asserts]
jsonpath "$.detail" == "missing or invalid id"

GET {{base_url}}/admin/whatsapp/runs/abc
Authorization: {{auth_edge_wa_down}}
HTTP 400
[Asserts]
jsonpath "$.detail" == "missing or invalid id"

# Invalid JSON in a body that is read: 422, nothing sent
POST {{base_url}}/admin/whatsapp/reminders/5/run
Authorization: {{auth_edge_wa_down}}
Content-Type: application/json
```
{"dryRun": false
```
HTTP 422
[Asserts]
jsonpath "$.detail" matches /\S/

POST {{base_url}}/admin/whatsapp/test
Authorization: {{auth_edge_wa_down}}
Content-Type: application/json
```
not json
```
HTTP 422

GET {{base_url}}/admin/whatsapp/runs/1%00
Authorization: {{auth_edge_wa_down}}
HTTP *
[Asserts]
status < 500
