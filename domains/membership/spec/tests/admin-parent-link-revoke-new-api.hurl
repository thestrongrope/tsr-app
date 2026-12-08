# DELETE /admin/parent-links/{id} contract: staff end one active link (PHP web/parent_links.php, GuardiansModel::adminRevoke). New API only: PHP serves this as a web page.
# Variables: base_url and auth_<alias>. Fixtures (db/synthetic/membership-b4b-fixtures.sql, reset on each run): parent 901191 has 951251 (child 901192), 951252 (child 901193, ladies),
# 951253 (child 901194), 951254 (child 901195, already revoked); 901101 is a super admin, 901109 a gents admin, 901110 a plain member. This file revokes 951251 and 951253.

# 1. Without sign-in: 401
DELETE {{base_url}}/admin/parent-links/951251
HTTP 401

# 2. A plain member is refused, whatever the id
DELETE {{base_url}}/admin/parent-links/951251
Authorization: {{auth_b4b_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

# 3. A gents admin may not end a ladies child's link
DELETE {{base_url}}/admin/parent-links/951252
Authorization: {{auth_b4b_gents_admin}}
HTTP 403

# 4. An unknown id and a link already revoked are 404, each with its own text
DELETE {{base_url}}/admin/parent-links/999999999
Authorization: {{auth_b4b_invite_admin}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Link not found"

DELETE {{base_url}}/admin/parent-links/951254
Authorization: {{auth_b4b_invite_admin}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Active link not found"

# 5. A super admin ends an active link: 204, and the list shows it revoked by them
DELETE {{base_url}}/admin/parent-links/951251
Authorization: {{auth_b4b_invite_admin}}
HTTP 204

GET {{base_url}}/admin/parent-links?token=901192
Authorization: {{auth_b4b_invite_admin}}
HTTP 200
[Asserts]
jsonpath "$.total" == 1
jsonpath "$.items[0].status" == "revoked"
jsonpath "$.items[0].revoked_by_name" == "B4B Member 901101"
jsonpath "$.items[0].revoked_at" matches /^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d$/

# 6. Ending it again is 404 "Active link not found"
DELETE {{base_url}}/admin/parent-links/951251
Authorization: {{auth_b4b_invite_admin}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Active link not found"

# 7. A gents admin ends a gents child's link
DELETE {{base_url}}/admin/parent-links/951253
Authorization: {{auth_b4b_gents_admin}}
HTTP 204
