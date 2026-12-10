# The six /admin/whatsapp/* routes that read and write this side's tables (reminders, runs, the test message), on the new API's synthetic test stack or lane.
# NEW API ONLY (PHP proxies these to the old notifier). The gateway there runs with WhatsApp OFF (NOTIFIER_DISABLE_WHATSAPP), so a real send answers 409 "WhatsApp not connected"; nothing is ever sent.
# No worker runs on that stack: "Run now" only records a queued run, which the app shows as running. tools/contract-edge.sh loads db/synthetic/edge-fixtures.sql first, which resets every row this file reads or changes
# (reminders "Edge Fixture Gents" and "Edge Fixture Off", their runs, and any run asked for by an edge member), so the file can be run again. Run it with: tools/contract-edge.sh test (TSR_STACK=n for a lane).
# The test message comes before "Run now": a queued run blocks the test message (409 "a run is already in progress"). The behaviour behind each answer is proved in db/tests/TestWhatsAppRoutesTests.cs.
# Variables: base_url, auth_edge_wa_new (super admin, used by this file only).

# The reminders: the two fixtures, picked by name (the synthetic seed has reminders of its own); the first is the one this file changes
GET {{base_url}}/admin/whatsapp/reminders
Authorization: {{auth_edge_wa_new}}
HTTP 200
[Captures]
reminder_id: jsonpath "$.reminders[?(@.name=='Edge Fixture Gents')].id"
off_id: jsonpath "$.reminders[?(@.name=='Edge Fixture Off')].id"
[Asserts]
jsonpath "$.reminders[?(@.name=='Edge Fixture Gents')].city" == "Edgeville"
jsonpath "$.reminders[?(@.name=='Edge Fixture Gents')].country" == null
jsonpath "$.reminders[?(@.name=='Edge Fixture Gents')].sendTime" == "18:00:00"
jsonpath "$.reminders[?(@.name=='Edge Fixture Gents')].enabled" == true
jsonpath "$.reminders[?(@.name=='Edge Fixture Gents')].updatedAt" == "2026-11-01T10:00:00Z"
jsonpath "$.reminders[?(@.name=='Edge Fixture Off')].enabled" == false

# An edit: only what is sent changes; the answer is the reminder as it now is
PUT {{base_url}}/admin/whatsapp/reminders/{{reminder_id}}
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"leewayDays": 4, "sendTime": "9:30"}
HTTP 200
[Asserts]
jsonpath "$.reminder.leewayDays" == 4
jsonpath "$.reminder.sendTime" == "09:30:00"
jsonpath "$.reminder.city" == "Edgeville"
jsonpath "$.reminder.updatedAt" matches /Z$/

PUT {{base_url}}/admin/whatsapp/reminders/{{reminder_id}}
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"leewayDays": 3, "sendTime": "18:00"}
HTTP 200
[Asserts]
jsonpath "$.reminder.leewayDays" == 3

# A value the rules refuse: 400 with their words, nothing saved
PUT {{base_url}}/admin/whatsapp/reminders/{{reminder_id}}
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"gender": "men"}
HTTP 400
[Asserts]
jsonpath "$.detail" == "gender must be one of gents, ladies"

PUT {{base_url}}/admin/whatsapp/reminders/{{reminder_id}}
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"city": null}
HTTP 400
[Asserts]
jsonpath "$.detail" == "a reminder needs a city or a country"

PUT {{base_url}}/admin/whatsapp/reminders/99999999
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"enabled": true}
HTTP 404
[Asserts]
jsonpath "$.detail" == "reminder not found"

PUT {{base_url}}/admin/whatsapp/reminders/0
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"enabled": true}
HTTP 400
[Asserts]
jsonpath "$.detail" == "missing or invalid id"

# The test message (WhatsApp is off on this gateway, so nothing is sent). Its 422 cases are in whatsapp-new-api.hurl
POST {{base_url}}/admin/whatsapp/test
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"mobile": 5, "message": ["x"]}
HTTP 400
[Asserts]
jsonpath "$.detail" == "mobile and message are required"

POST {{base_url}}/admin/whatsapp/test
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"mobile": "+910000000000", "message": "hello"}
HTTP 409
[Asserts]
jsonpath "$.detail" == "WhatsApp not connected"

POST {{base_url}}/admin/whatsapp/test
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
```
not json
```
HTTP 422

# Run now: a refusal first, then a request that is only recorded
POST {{base_url}}/admin/whatsapp/reminders/{{off_id}}/run
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{}
HTTP 409
[Asserts]
jsonpath "$.detail" == "reminder \"Edge Fixture Off\" is switched off"

POST {{base_url}}/admin/whatsapp/reminders/99999999/run
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{}
HTTP 400
[Asserts]
jsonpath "$.detail" == "reminder_id is required and must name a reminder"

POST {{base_url}}/admin/whatsapp/reminders/{{reminder_id}}/run
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
```
{"dryRun": false
```
HTTP 422

# A malformed or missing dryRun is a dry run
POST {{base_url}}/admin/whatsapp/reminders/{{reminder_id}}/run
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"dryRun": "false"}
HTTP 202
[Captures]
run_id: jsonpath "$.runId"
[Asserts]
jsonpath "$.dryRun" == true

# One run at a time
POST {{base_url}}/admin/whatsapp/reminders/{{reminder_id}}/run
Authorization: {{auth_edge_wa_new}}
Content-Type: application/json
{"dryRun": false}
HTTP 409
[Asserts]
jsonpath "$.detail" == "a run is already in progress"

# The fixture reminder's runs (the synthetic seed has runs of its own, so the list is asked for this reminder): newest first; the queued run is shown as running
GET {{base_url}}/admin/whatsapp/runs?reminderId={{reminder_id}}
Authorization: {{auth_edge_wa_new}}
HTTP 200
[Asserts]
jsonpath "$.runs[0].id" == {{run_id}}
jsonpath "$.runs[0].status" == "running"
jsonpath "$.runs[0].dryRun" == true
jsonpath "$.runs[0].finishedAt" == null
jsonpath "$.runs[0].startedAt" matches /Z$/
jsonpath "$.runs[?(@.startedAt=='2026-11-02T10:00:00Z')].status" == "completed"
jsonpath "$.runs[?(@.startedAt=='2026-11-02T10:00:00Z')].fromDate" == "2026-10-20"
jsonpath "$.runs[?(@.startedAt=='2026-11-02T10:00:00Z')].toDate" == "2026-10-29"
jsonpath "$.runs[?(@.startedAt=='2026-11-02T10:00:00Z')].finishedAt" == "2026-11-02T10:01:00Z"

GET {{base_url}}/admin/whatsapp/runs?limit=1&reminderId={{reminder_id}}
Authorization: {{auth_edge_wa_new}}
HTTP 200
[Asserts]
jsonpath "$.runs" count == 1
jsonpath "$.runs[0].id" == {{run_id}}

# Only digits count in the query
GET {{base_url}}/admin/whatsapp/runs?limit=1%26x%3D1&reminderId=abc
Authorization: {{auth_edge_wa_new}}
HTTP 200
[Asserts]
jsonpath "$.runs" count > 1

GET {{base_url}}/admin/whatsapp/runs/{{run_id}}
Authorization: {{auth_edge_wa_new}}
HTTP 200
[Asserts]
jsonpath "$.run.status" == "running"
jsonpath "$.messages" count == 0

GET {{base_url}}/admin/whatsapp/runs/99999999
Authorization: {{auth_edge_wa_new}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "run not found"

GET {{base_url}}/admin/whatsapp/runs/0
Authorization: {{auth_edge_wa_new}}
HTTP 400
[Asserts]
jsonpath "$.detail" == "missing or invalid id"

GET {{base_url}}/admin/whatsapp/runs/99999999999999999999999999999999999999999999999999999999999999999999999999999999
Authorization: {{auth_edge_wa_new}}
HTTP 404
