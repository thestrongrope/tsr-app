# PUT /classes/{class_id}/students/{token}: a NUL character in a field is a 422 (PostgreSQL cannot store it; PHP stores it). New API only. Fixtures as class-student-edit.hurl.
PUT {{base_url}}/classes/9433/students/900622
Authorization: {{auth_en_gadmin}}
{"notes": "a\u0000b"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "notes must be text of at most 500 characters"

# The year of birth of an extra student (not PHP, issue 410). Class 9454 (BULK fixtures) is written by this file alone; the bulk add is the only way a contract run can make an extra student (bk_adm_f: 1 call).
# A bulk line takes the year as a third item, with or without a mobile; a bad year rejects that line.
POST {{base_url}}/classes/9454/students/bulk
Authorization: {{auth_bk_adm_f}}
{"lines": ["Year Extra,, 2014", "Year Refused,, 1899"]}
HTTP 200
[Captures]
extra: jsonpath "$.roster.students[0].token"
[Asserts]
jsonpath "$.added" == 1
jsonpath "$.lines[1].status" == "rejected"
jsonpath "$.lines[1].reason" == "The year of birth is not valid."
jsonpath "$.roster.students" count == 1
jsonpath "$.roster.students[0].extraStudent" == true
jsonpath "$.roster.students[0].birthYear" == 2014

# The class's teacher may read the roster but not edit it: no year, and no write
GET {{base_url}}/classes/9454/students
Authorization: {{auth_bk_teacher}}
HTTP 200
[Asserts]
jsonpath "$.students[0].birthYear" == null

PUT {{base_url}}/classes/9454/students/{{extra}}
Authorization: {{auth_bk_teacher}}
{"birthYear": 2000}
HTTP 403

# An edit without the key keeps the year (store-live builds)
PUT {{base_url}}/classes/9454/students/{{extra}}
Authorization: {{auth_bk_adm_f}}
{"name": "Year Extra"}
HTTP 200
[Asserts]
jsonpath "$.students[0].birthYear" == 2014

# Out of range, or a year as text: 422, nothing saved
PUT {{base_url}}/classes/9454/students/{{extra}}
Authorization: {{auth_bk_adm_f}}
{"name": "Must Not Save", "birthYear": 9999}
HTTP 422
[Asserts]
jsonpath "$.detail" matches /^The year of birth must be a whole year from 1900 to 2\d{3}$/

PUT {{base_url}}/classes/9454/students/{{extra}}
Authorization: {{auth_bk_adm_f}}
{"name": "Must Not Save", "birthYear": "2014"}
HTTP 422

PUT {{base_url}}/classes/9454/students/{{extra}}
Authorization: {{auth_bk_adm_f}}
{"name": "Year Extra", "birthYear": 2015}
HTTP 200
[Asserts]
jsonpath "$.students[0].name" == "Year Extra"
jsonpath "$.students[0].birthYear" == 2015

# Empty text clears it
PUT {{base_url}}/classes/9454/students/{{extra}}
Authorization: {{auth_bk_adm_f}}
{"name": "Year Extra", "birthYear": ""}
HTTP 200
[Asserts]
jsonpath "$.students[0].birthYear" == null

# A member who is not an extra student is given no year
PUT {{base_url}}/classes/9433/students/900622
Authorization: {{auth_en_gadmin}}
{"birthYear": 2014}
HTTP 422
[Asserts]
jsonpath "$.detail" == "A year of birth can only be recorded for an extra student"
