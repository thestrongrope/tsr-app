# (PHP trim() strips NUL, so a level of only NUL means no level.)
# GET /reports/pending, cases only the new API answers well (PHP is not run on this file): a NUL byte in any text is never a 500 (PostgreSQL text cannot hold NUL; none of these reach SQL).
GET {{base_url}}/reports/pending?from=10-2025&to=10-2025&level=%00
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.teachers" count == 1

GET {{base_url}}/reports/pending?from=%00&to=10-2025
Authorization: {{auth_rc_coord}}
HTTP 422

GET {{base_url}}/reports/pending?from=10-2025&to=10-2025&gender=%00
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.gender" == 1

# Forms not filled are the dates with no form of their own and no held (or explained) form in their week (issue 381), over the months' own days. PHP's figures are slots minus sessions over whole weeks, so they are here only.
# 9564 (Tuesdays and Fridays) has a held or explained form in every week of October 2025; 9565 (Wednesdays) misses 1, 22 and 29 October.
GET {{base_url}}/reports/pending?from=10-2025&to=10-2025
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.teachers[0].notFilled" == 3
jsonpath "$.teachers[0].classes[0].notFilled" == 3
jsonpath "$.teachers[0].classes[0].dates" count == 3
jsonpath "$.teachers[0].classes[0].dates[0]" == "2025-10-01"
jsonpath "$.teachers[0].classes[0].dates[1]" == "2025-10-22"
jsonpath "$.teachers[0].classes[0].dates[2]" == "2025-10-29"
jsonpath "$.teachers[0].classes[1].notFilled" == 0
jsonpath "$.teachers[0].classes[1].dates" count == 0
jsonpath "$.periodFrom" == "2025-10-01"
jsonpath "$.periodTo" == "2025-10-31"

GET {{base_url}}/reports/pending?from=10-2025&to=11-2025&gender=2
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.teachers[0].notFilled" == 7
jsonpath "$.teachers[0].classes[0].notFilled" == 7

GET {{base_url}}/reports/pending?from=10-2025&to=10-2025&level=MIQDAD
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.teachers[0].notFilled" == 0

GET {{base_url}}/reports/pending?from=11-2024&to=10-2025
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.teachers[0].notFilled" == 117
jsonpath "$.teachers[0].classes[0].notFilled" == 41
jsonpath "$.teachers[0].classes[1].notFilled" == 76

GET {{base_url}}/reports/pending?from=10-2025&to=10-2025%0A
Authorization: {{auth_rc_coord}}
HTTP 200
[Asserts]
jsonpath "$.teachers[0].notFilled" == 3

GET {{base_url}}/reports/pending?from=10-2025&to=10-2025&gender=2
Authorization: {{auth_en_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.teachers[?(@.teacherToken==901911)].classes[?(@.classId==9564)].notFilled" == 0
