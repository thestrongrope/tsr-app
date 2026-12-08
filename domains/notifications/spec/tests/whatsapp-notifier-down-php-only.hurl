# The link routes when the notifier cannot be reached: 503, never cached. PHP's parity network has no notifier. PHP ONLY: the new API's test stack runs the gateway (WhatsApp off), where these answer from it;
# the new API's answers are proved in db/tests/TestEdgeWhatsappTests.cs. Variables: base_url, auth_edge_wa_down (super admin, used by this file only).

GET {{base_url}}/admin/whatsapp/link
Authorization: {{auth_edge_wa_down}}
HTTP 503
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.detail" == "The reminder service cannot be reached right now. Trying again."

GET {{base_url}}/admin/whatsapp/link/qr
Authorization: {{auth_edge_wa_down}}
HTTP 503
[Asserts]
header "Cache-Control" == "no-store"
jsonpath "$.detail" == "The reminder service cannot be reached right now. Trying again."
