# Re-link and log out on a stack whose notifier runs with WhatsApp off: each of the first six attempts answers 200 {"ok":true}, and the shared limit is 6 a minute per member (429 on the 7th and 8th). Cache-Control: no-store throughout.
# NEW API ONLY: PHP's two routes die with "Call to undefined function api_log_admin_action()" (lib/audit.php is not loaded by that routes file; a PHP bug, see docs/specs/initial-build/test-edge-notes.md).
# The 502 path (no notifier or a refusing one: "Re-link failed. The link is unchanged; please try again.") is proved in db/tests/TestEdgeWhatsappTests.cs, not here. The admin audit row each attempt writes is proved there too.
# Do not run twice within a minute: the limit is per member and per minute.
# Variables: base_url, auth_edge_wa_change (super admin, used by this file only).

POST {{base_url}}/admin/whatsapp/link/relink
Authorization: {{auth_edge_wa_change}}
Content-Type: application/json
{}
HTTP 200
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.ok" == true

POST {{base_url}}/admin/whatsapp/link/logout
Authorization: {{auth_edge_wa_change}}
Content-Type: application/json
{}
HTTP 200
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.ok" == true

POST {{base_url}}/admin/whatsapp/link/relink
Authorization: {{auth_edge_wa_change}}
Content-Type: application/json
{}
HTTP 200
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.ok" == true

POST {{base_url}}/admin/whatsapp/link/logout
Authorization: {{auth_edge_wa_change}}
Content-Type: application/json
{}
HTTP 200
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.ok" == true

POST {{base_url}}/admin/whatsapp/link/relink
Authorization: {{auth_edge_wa_change}}
Content-Type: application/json
{}
HTTP 200
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.ok" == true

POST {{base_url}}/admin/whatsapp/link/logout
Authorization: {{auth_edge_wa_change}}
Content-Type: application/json
{}
HTTP 200
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.ok" == true

POST {{base_url}}/admin/whatsapp/link/relink
Authorization: {{auth_edge_wa_change}}
Content-Type: application/json
{}
HTTP 429
[Asserts]
header "Cache-Control" == "no-store"

POST {{base_url}}/admin/whatsapp/link/logout
Authorization: {{auth_edge_wa_change}}
Content-Type: application/json
{}
HTTP 429
[Asserts]
header "Cache-Control" == "no-store"
