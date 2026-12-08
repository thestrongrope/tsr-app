# GET /reports/missing-conduction: the notifier's weekly reminder source (PHP web/api_conduction_report.php). The new API only: PHP's synthetic copy has no key to ask it with.
# Fixtures: db/synthetic/missing-conduction-fixtures.sql (city McHurl; the window 2019-03-04 to 2019-03-17, a Monday to a Sunday, every class meets on Mondays).
# The key is the Hurl variable report_key (tools/contract-missing-conduction.sh sends the synthetic value of docker-compose.test.yml). Run only on a synthetic lane.

# No header, a wrong key: 401, no data.
GET {{base_url}}/reports/missing-conduction?from_date=2019-03-04&to_date=2019-03-17&city=McHurl
HTTP 401
[Asserts]
jsonpath "$.detail" == "Invalid API key."
body not contains "teacher"

GET {{base_url}}/reports/missing-conduction?from_date=2019-03-04&to_date=2019-03-17&city=McHurl
X-API-Key: not-the-key-not-the-key-not-the-key-0000
HTTP 401
[Asserts]
jsonpath "$.detail" == "Invalid API key."

# A member's bearer token is not a way in.
GET {{base_url}}/reports/missing-conduction?from_date=2019-03-04&to_date=2019-03-17&city=McHurl
Authorization: Bearer not-a-real-token
HTTP 401

# The right key: one teacher with dates to record, one class up to date (conducted record and a reason in the week).
GET {{base_url}}/reports/missing-conduction?from_date=2019-03-04&to_date=2019-03-17&city=McHurl&lang=english&levels=MIQDAD&leeway=3
X-API-Key: {{report_key}}
HTTP 200
[Asserts]
jsonpath "$.date_range.start" == "2019-03-04"
jsonpath "$.date_range.end" == "2019-03-17"
jsonpath "$.filters.gender" == "gents"
jsonpath "$.filters.lang" == "english"
jsonpath "$.filters.city" == "McHurl"
jsonpath "$.filters.country" == null
jsonpath "$.filters.levels" == "MIQDAD"
jsonpath "$.messages" count == 1
jsonpath "$.messages[0].teacher_name" == "Mc Hurl Teacher 935011"
jsonpath "$.messages[0].teacher_mobile" == "+919000093501"
jsonpath "$.messages[0].total_classes" == 1
jsonpath "$.messages[0].total_missing" == 2
jsonpath "$.messages[0].message" == "Salaamun Alaikum\n\nPending C Form Reminder\n\nClass Number: MC-H-201\nPending C Form(s): 2\nDate(s):\n1. 04-Mar-2019\n2. 11-Mar-2019\n\nLink: https://account.thestrongrope.com\n\nTSR CC Team"
jsonpath "$.summary.total_classes" == 2
jsonpath "$.summary.classes_with_missing_data" == 1
jsonpath "$.summary.classes_up_to_date" == 1
jsonpath "$.summary.teachers_to_contact" == 1
jsonpath "$.classes" not exists
jsonpath "$.levels" not exists

# Ladies: the one ladies class, its teacher's number too short to dial is "".
GET {{base_url}}/reports/missing-conduction?from_date=2019-03-04&to_date=2019-03-17&city=McHurl&gender=ladies
X-API-Key: {{report_key}}
HTTP 200
[Asserts]
jsonpath "$.messages" count == 1
jsonpath "$.messages[0].teacher_mobile" == ""
jsonpath "$.messages[0].total_missing" == 2
jsonpath "$.summary.total_classes" == 1

# Nothing matches: the whole shape, with zeros.
GET {{base_url}}/reports/missing-conduction?from_date=2019-03-04&to_date=2019-03-17&city=NoSuchCity
X-API-Key: {{report_key}}
HTTP 200
[Asserts]
jsonpath "$.messages" count == 0
jsonpath "$.summary.total_classes" == 0
jsonpath "$.summary.teachers_to_contact" == 0

# A date that is not a day is a 422 with a detail.
GET {{base_url}}/reports/missing-conduction?from_date=2019-13-45
X-API-Key: {{report_key}}
HTTP 422
[Asserts]
jsonpath "$.detail" isString
