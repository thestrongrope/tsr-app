# POST /registration by a member who is already in a class (SPROF-R4): behaviour only the new API has (PHP raises a Pending request).
# Variables: base_url and auth_<alias>. b4b_enrolled (901116) is in the live class 9561 (db/synthetic/membership-b4b-fixtures.sql) and has no saved form.

POST {{base_url}}/registration
Authorization: {{auth_b4b_enrolled}}
Content-Type: application/json
{"preferredLocation": "Pune", "birthYear": 1990, "islamicStudyYears": 2, "education": "Doctorate (PhD / DPhil)"}
HTTP 200
[Asserts]
jsonpath "$.success" == true

# The form reads back what was saved, and it is not a waiting request
GET {{base_url}}/registration
Authorization: {{auth_b4b_enrolled}}
HTTP 200
[Asserts]
jsonpath "$.registration.preferredLocation" == "Pune"
jsonpath "$.registration.education" == "Doctorate (PhD / DPhil)"
jsonpath "$.registration.status" == "Accepted"

# A second save keeps the changes and the status
POST {{base_url}}/registration
Authorization: {{auth_b4b_enrolled}}
Content-Type: application/json
{"preferredLocation": "Mumbai", "birthYear": 1990, "islamicStudyYears": 2}
HTTP 200

GET {{base_url}}/registration
Authorization: {{auth_b4b_enrolled}}
HTTP 200
[Asserts]
jsonpath "$.registration.preferredLocation" == "Mumbai"
jsonpath "$.registration.status" == "Accepted"
