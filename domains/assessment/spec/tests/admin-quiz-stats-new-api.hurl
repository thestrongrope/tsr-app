# GET /admin/quiz/stats and /admin/quiz/stats/members contract: the participation statistics by city. New API only: PHP shows this as a page (score/stats.php), not as a route.
# Variables: base_url and auth_sheets_<alias> (tools/contract-sheets.sh). Fixtures: db/synthetic/sheets-fixtures.sql (the super admin role holds quiz:admin).
# Reads only, takes no lock. No cycle data is loaded here, so the figures are empty; what a downloaded cycle shows is proved by db/tests/QuizStatsTests.cs.

# 1. Without sign-in: 401
GET {{base_url}}/admin/quiz/stats
HTTP 401
[Asserts]
jsonpath "$.detail" == "Not authenticated"

GET {{base_url}}/admin/quiz/stats/members?city=winners
HTTP 401

# 2. Who may not: no grant, a gender admin, quiz:reset alone, a revoked quiz:admin
GET {{base_url}}/admin/quiz/stats
Authorization: {{auth_sheets_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/admin/quiz/stats
Authorization: {{auth_sheets_gents}}
HTTP 403

GET {{base_url}}/admin/quiz/stats
Authorization: {{auth_sheets_reset}}
HTTP 403

GET {{base_url}}/admin/quiz/stats/members?city=winners
Authorization: {{auth_sheets_plain}}
HTTP 403

GET {{base_url}}/admin/quiz/stats/members?city=winners
Authorization: {{auth_sheets_revoked}}
HTTP 403

# 3. A quiz admin with no cycle data: empty figures
GET {{base_url}}/admin/quiz/stats
Authorization: {{auth_sheets_super}}
HTTP 200
[Asserts]
jsonpath "$.quiz_day" == 0
jsonpath "$.stats_as_of" == null
jsonpath "$.city_count" == 0
jsonpath "$.cities" count == 0
jsonpath "$.totals.participants.total" == 0
jsonpath "$.totals.valid.total" == 0
jsonpath "$.totals.winners.total" == 0

GET {{base_url}}/admin/quiz/stats?only_winners=1&only_students=1&max=0
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.cities" count == 0

# 4. Members: a city is required (422); an unknown city and the winners of an empty cycle are empty lists
GET {{base_url}}/admin/quiz/stats/members
Authorization: {{auth_sheets_super}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "city is required"

GET {{base_url}}/admin/quiz/stats/members?city=Nowhere
Authorization: {{auth_sheets_super}}
HTTP 200
[Asserts]
jsonpath "$.total" == 0
jsonpath "$.page" == 1
jsonpath "$.pageSize" == 20
jsonpath "$.hasNext" == false
jsonpath "$.items" count == 0

GET {{base_url}}/admin/quiz/stats/members?city=winners&pageSize=5
Authorization: {{auth_sheets_super}}
HTTP 200
[Asserts]
jsonpath "$.items" count == 0
jsonpath "$.pageSize" == 5
