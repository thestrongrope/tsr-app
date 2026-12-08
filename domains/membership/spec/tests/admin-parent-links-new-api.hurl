# GET /admin/parent-links contract: the parent-child links of every member, newest id first (PHP web/parent_links.php). New API only: PHP serves this as a web page, not an API route.
# Variables: base_url and auth_<alias>. Fixtures (db/synthetic/membership-b4b-fixtures.sql): parent 901121 has links 951201 (child 901131), 951202 (901132), 951203 (901133, gender Male = 0),
# 951204 (901134, revoked by 901134); 901109 is a gents admin (role 3), 901101 a super admin, 901110 a plain member. Nothing here changes a row.

# 1. Without sign-in: 401
GET {{base_url}}/admin/parent-links
HTTP 401

# 2. A plain member is refused
GET {{base_url}}/admin/parent-links
Authorization: {{auth_b4b_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

# 3. A super admin filtering by parent token sees all four links, newest id first, with PHP's columns
GET {{base_url}}/admin/parent-links?token=901121
Authorization: {{auth_b4b_invite_admin}}
HTTP 200
[Asserts]
jsonpath "$.total" == 4
jsonpath "$.page" == 1
jsonpath "$.pageSize" == 50
jsonpath "$.items" count == 4
jsonpath "$.items[0].id" == 951204
jsonpath "$.items[3].id" == 951201
jsonpath "$.items[0].status" == "revoked"
jsonpath "$.items[0].child_token" == 901134
jsonpath "$.items[0].child_name" == "B4B Member 901134"
jsonpath "$.items[0].child_gender" == 1
jsonpath "$.items[0].parent_token" == 901121
jsonpath "$.items[0].parent_name" == "B4B Member 901121"
jsonpath "$.items[0].relationship" == "father"
jsonpath "$.items[0].source" == "token_entry"
jsonpath "$.items[0].created_at" == "2026-01-10 09:00:00"
jsonpath "$.items[0].created_by_name" == "B4B Member 901101"
jsonpath "$.items[0].revoked_at" == "2026-01-11 09:00:00"
jsonpath "$.items[0].revoked_by_name" == "B4B Member 901134"
jsonpath "$.items[1].child_gender" == 0
jsonpath "$.items[1].revoked_at" == null
jsonpath "$.items[1].revoked_by_name" == null

# 4. A gents admin sees only gents children: the child whose gender is Male (0) is left out
GET {{base_url}}/admin/parent-links?token=901121
Authorization: {{auth_b4b_gents_admin}}
HTTP 200
[Asserts]
jsonpath "$.total" == 3
jsonpath "$.items" count == 3
jsonpath "$.items[*].child_gender" not includes 0

# 5. The filter matches the child token too
GET {{base_url}}/admin/parent-links?token=901132
Authorization: {{auth_b4b_invite_admin}}
HTTP 200
[Asserts]
jsonpath "$.total" == 1
jsonpath "$.items[0].id" == 951202

# 6. A token that is not a number filters nothing
GET {{base_url}}/admin/parent-links?token=abc&pageSize=100
Authorization: {{auth_b4b_invite_admin}}
HTTP 200
[Asserts]
jsonpath "$.total" >= 8

# 6b. An unused invite is listed with no parent
GET {{base_url}}/admin/parent-links?token=901113
Authorization: {{auth_b4b_invite_admin}}
HTTP 200
[Asserts]
jsonpath "$.total" == 4
jsonpath "$.items[0].parent_token" == null
jsonpath "$.items[0].parent_name" == null
jsonpath "$.items[0].relationship" == null
jsonpath "$.items[0].child_gender" == 1


# 7. Paging: the second page of two, and a page size above 100 reads as 100
GET {{base_url}}/admin/parent-links?token=901121&page=2&pageSize=2
Authorization: {{auth_b4b_invite_admin}}
HTTP 200
[Asserts]
jsonpath "$.total" == 4
jsonpath "$.items" count == 2
jsonpath "$.items[0].id" == 951202

GET {{base_url}}/admin/parent-links?pageSize=100000
Authorization: {{auth_b4b_invite_admin}}
HTTP 200
[Asserts]
jsonpath "$.pageSize" == 100
