# GET /reports/registrations/newly-registered/download?format=xlsx|pdf&gender contract (issue 391; new API only). The cells are proved by db/tests/RegistrationCategoriesTests.
# Variables: base_url and auth_<alias> (db/synthetic/membership-regcat-fixtures.sql). The file name carries the gender and today's date (UTC).

# 1. A bad format is 422 first, then the sign-in (401) and registrations:read (403)
GET {{base_url}}/reports/registrations/newly-registered/download
HTTP 422
[Asserts]
jsonpath "$.detail" == "format must be xlsx or pdf"

GET {{base_url}}/reports/registrations/newly-registered/download?format=xlsx
HTTP 401

GET {{base_url}}/reports/registrations/newly-registered/download?format=pdf
Authorization: {{auth_regcat_plain}}
HTTP 403

# 2. Both formats; the gender is asked for by the super administrator and locked for a gender administrator
GET {{base_url}}/reports/registrations/newly-registered/download?format=xlsx
Authorization: {{auth_regcat_admin}}
HTTP 200
Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet
[Asserts]
header "Content-Disposition" matches /^attachment; filename="Registrations-new-Gents-[0-9]{8}\.xlsx"$/
bytes startsWith hex,504b;

GET {{base_url}}/reports/registrations/newly-registered/download?format=pdf&gender=2
Authorization: {{auth_regcat_admin}}
HTTP 200
Content-Type: application/pdf
[Asserts]
header "Content-Disposition" matches /^attachment; filename="Registrations-new-Ladies-[0-9]{8}\.pdf"$/
bytes startsWith hex,25504446;

GET {{base_url}}/reports/registrations/newly-registered/download?format=xlsx&gender=2
Authorization: {{auth_regcat_gents_admin}}
HTTP 200
Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet
[Asserts]
header "Content-Disposition" matches /^attachment; filename="Registrations-new-Gents-[0-9]{8}\.xlsx"$/
bytes startsWith hex,504b;
