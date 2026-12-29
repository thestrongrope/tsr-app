# /admin/competitions contract: preparing a quiz of our own (capabilities/quiz-competition.md). The new API only: PHP has no such routes.
# Variables: base_url and auth_sheets_<alias> (tools/contract-sheets.sh). Fixtures: db/synthetic/sheets-fixtures.sql (923005 holds quiz:admin).
# Each run makes its own quizzes and reads only those, so it can run again.

# 1. Who may not: signed out, a plain member, quiz:reset alone, a revoked quiz:admin; refused before anything is read
GET {{base_url}}/admin/competitions
HTTP 401

GET {{base_url}}/admin/competitions
Authorization: {{auth_sheets_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

POST {{base_url}}/admin/competitions
Authorization: {{auth_sheets_reset}}
{"kind": "grand"}
HTTP 403

GET {{base_url}}/admin/competitions/999999999
Authorization: {{auth_sheets_revoked}}
HTTP 403

PUT {{base_url}}/admin/competitions/999999999
Authorization: {{auth_sheets_plain}}
{}
HTTP 403

POST {{base_url}}/admin/competitions/999999999/copy
Authorization: {{auth_sheets_plain}}
{}
HTTP 403

GET {{base_url}}/admin/competitions/999999999/episodes/1/questions
Authorization: {{auth_sheets_plain}}
HTTP 403

PUT {{base_url}}/admin/competitions/999999999/episodes/1/questions
Authorization: {{auth_sheets_plain}}
{}
HTTP 403

# 2. A new Grand quiz: one episode, testing, and what it lacks
POST {{base_url}}/admin/competitions
Authorization: {{auth_sheets_quiz}}
{"kind": "other"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "kind must be grand or mega"

POST {{base_url}}/admin/competitions
Authorization: {{auth_sheets_quiz}}
{"kind": "grand"}
HTTP 200
[Captures]
grand: jsonpath "$.id"
episode: jsonpath "$.episodes[0].id"
[Asserts]
jsonpath "$.state" == "testing"
jsonpath "$.version" == 1
jsonpath "$.passing_percent" == 100
jsonpath "$.colors.sub_heading" == "#510d25"
jsonpath "$.episodes" count == 1
jsonpath "$.missing" count == 5

# 3. Save every setting
PUT {{base_url}}/admin/competitions/{{grand}}
Authorization: {{auth_sheets_quiz}}
{
  "version": 1, "title": "Synthetic Grand", "series": "S1", "banner_url": "https://example.invalid/b.png", "winners_frame_url": null,
  "colors": {"heading": "#112233", "sub_heading": "#445566", "odd": "#f2f2f2", "even": "#ffffff", "background": "#ffffff", "text": "#000000", "heading_text": "#ffffff"},
  "registration_at": "2027-01-01T09:00:00+05:30", "ends_at": "2027-01-02T22:00:00+05:30", "leaves_home_at": "2027-01-05T00:00:00+05:30",
  "passing_percent": 80, "prizes": [{"label": "First", "winners": 1}], "excluded_countries": ["Atlantis"], "minimum_episodes": null,
  "episodes": [{"id": {{episode}}, "starts_at": "2027-01-02T21:00:00+05:30"}]
}
HTTP 200
[Asserts]
jsonpath "$.version" == 2
jsonpath "$.ends_at" == "2027-01-02T22:00:00+05:30"
jsonpath "$.excluded_countries[0]" == "Atlantis"
jsonpath "$.prizes[0].winners" == 1
jsonpath "$.missing" count == 1
jsonpath "$.missing[0]" == "Add at least one question."

# 4. A save at an old version
PUT {{base_url}}/admin/competitions/{{grand}}
Authorization: {{auth_sheets_quiz}}
{"version": 1, "colors": {"heading": "#112233", "sub_heading": "#445566", "odd": "#f2f2f2", "even": "#ffffff", "background": "#ffffff", "text": "#000000", "heading_text": "#ffffff"}, "passing_percent": 80, "episodes": [{"id": {{episode}}}]}
HTTP 409

# 5. Questions: the correct option is named, and only this route sends it
PUT {{base_url}}/admin/competitions/{{grand}}/episodes/1/questions
Authorization: {{auth_sheets_quiz}}
{"version": 2, "questions": [{"text": "Which?", "options": ["This", "That"]}]}
HTTP 422
[Asserts]
jsonpath "$.detail" == "questions[0].correct_option must be the number of one of its options"

PUT {{base_url}}/admin/competitions/{{grand}}/episodes/1/questions
Authorization: {{auth_sheets_quiz}}
{"version": 2, "questions": [{"text": "Which?", "options": ["This", "That"], "correct_option": 2}]}
HTTP 200
[Asserts]
jsonpath "$.version" == 3

GET {{base_url}}/admin/competitions/{{grand}}/episodes/1/questions
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.questions[0].correct_option" == 2
jsonpath "$.questions[0].options" count == 2

GET {{base_url}}/admin/competitions/{{grand}}
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.missing" count == 0
jsonpath "$.episodes[0].question_count" == 1
body not contains "correct_option"

# 6. A Mega quiz takes several episodes; a copy has the settings and no dates
POST {{base_url}}/admin/competitions
Authorization: {{auth_sheets_quiz}}
{"kind": "mega"}
HTTP 200
[Captures]
mega: jsonpath "$.id"

PUT {{base_url}}/admin/competitions/{{mega}}
Authorization: {{auth_sheets_quiz}}
{
  "version": 1, "title": "Synthetic Mega",
  "colors": {"heading": "#112233", "sub_heading": "#445566", "odd": "#f2f2f2", "even": "#ffffff", "background": "#ffffff", "text": "#000000", "heading_text": "#ffffff"},
  "passing_percent": 60, "ends_at": "2027-02-10T21:00:00+05:30", "minimum_episodes": 2,
  "episodes": [{"starts_at": "2027-02-01T21:00:00+05:30"}, {"starts_at": "2027-02-02T21:00:00+05:30"}]
}
HTTP 200
[Asserts]
jsonpath "$.episodes" count == 2
jsonpath "$.episodes[1].number" == 2
jsonpath "$.minimum_episodes" == 2

POST {{base_url}}/admin/competitions/{{mega}}/copy
Authorization: {{auth_sheets_quiz}}
{}
HTTP 200
[Asserts]
jsonpath "$.title" == "Synthetic Mega"
jsonpath "$.passing_percent" == 60
jsonpath "$.ends_at" == null
jsonpath "$.episodes" count == 2
jsonpath "$.episodes[0].starts_at" == null

# 7. The list is newest first, a page at a time
GET {{base_url}}/admin/competitions?pageSize=1
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.items" count == 1
jsonpath "$.hasNext" == true

GET {{base_url}}/admin/competitions/999999999
Authorization: {{auth_sheets_quiz}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Quiz not found"
