# GET /admin/classes/missing-details (issue 389, GAPS-R1 to R3). New API only: PHP has no such route.
# Variables: base_url and auth_<alias>. Fixtures: db/synthetic/classes-missing-details-fixtures.sql (classes 9851 to 9856), admin = a super admin (reach of classes:update: all),
# teacher_g = a teacher with no right to update classes. Other fixtures' classes may be listed too, so each step asserts on its own classes only.

# 1. A super admin lists what each class lacks, in the order startDate, language, city
GET {{base_url}}/admin/classes/missing-details
Authorization: {{auth_admin}}
HTTP 200
[Asserts]
jsonpath "$.classes[?(@.id == 9851)].missing[0]" == "startDate"
jsonpath "$.classes[?(@.id == 9851)].missing[1]" not exists
jsonpath "$.classes[?(@.id == 9852)].missing[0]" == "language"
jsonpath "$.classes[?(@.id == 9853)].missing[0]" == "city"
jsonpath "$.classes[?(@.id == 9854)].missing[0]" == "city"
jsonpath "$.classes[?(@.id == 9855)].missing[3]" not exists
jsonpath "$.classes[?(@.id == 9855)].missing[0]" == "startDate"
jsonpath "$.classes[?(@.id == 9855)].missing[1]" == "language"
jsonpath "$.classes[?(@.id == 9855)].missing[2]" == "city"
jsonpath "$.classes[?(@.id == 9851)].code" == "MD-G-851"
jsonpath "$.classes[?(@.id == 9851)].name" == "Md No Start"
jsonpath "$.classes[?(@.id == 9851)].level" isString
jsonpath "$.classes[?(@.id == 9851)].teacher" isString

# 2. A class with every detail is not listed
GET {{base_url}}/admin/classes/missing-details
Authorization: {{auth_admin}}
HTTP 200
[Asserts]
jsonpath "$.classes[?(@.id == 9856)].id" not exists

# 3. A caller who cannot update classes is refused
GET {{base_url}}/admin/classes/missing-details
Authorization: {{auth_teacher_g}}
HTTP 403
[Asserts]
jsonpath "$.detail" isString

GET {{base_url}}/admin/classes/missing-details
HTTP 401
