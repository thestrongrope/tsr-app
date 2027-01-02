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
jsonpath "$.colors" not exists
jsonpath "$.banner_url" == null
jsonpath "$.episodes" count == 1
jsonpath "$.missing" count == 5

# 3. Save every setting
PUT {{base_url}}/admin/competitions/{{grand}}
Authorization: {{auth_sheets_quiz}}
{
  "version": 1, "title": "Synthetic Grand",
  "registration_at": "2097-01-01T09:00:00+05:30", "ends_at": "2097-01-02T22:00:00+05:30", "leaves_home_at": "2097-01-05T00:00:00+05:30",
  "passing_percent": 80, "recent_winner_episodes": 2, "prizes": [{"label": "First", "winners": 1}], "excluded_countries": ["Cuba"], "minimum_episodes": null,
  "episodes": [{"id": {{episode}}, "starts_at": "2097-01-02T21:00:00+05:30"}]
}
HTTP 200
[Asserts]
jsonpath "$.version" == 2
jsonpath "$.ends_at" == "2097-01-02T22:00:00+05:30"
jsonpath "$.excluded_countries[0]" == "Cuba"
jsonpath "$.prizes[0].winners" == 1
jsonpath "$.missing" count == 1
jsonpath "$.missing[0]" == "Add at least one question."

# 4. A save at an old version
PUT {{base_url}}/admin/competitions/{{grand}}
Authorization: {{auth_sheets_quiz}}
{"version": 1, "passing_percent": 80, "recent_winner_episodes": 2, "episodes": [{"id": {{episode}}}]}
HTTP 409

# 5. Questions: the correct option is named, and only this route sends it
PUT {{base_url}}/admin/competitions/{{grand}}/episodes/1/questions
Authorization: {{auth_sheets_quiz}}
{"version": 2, "questions": [{"text": "Which?", "options": ["This", "That"]}]}
HTTP 422
[Asserts]
jsonpath "$.detail" == "Question 1: mark the correct option."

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

# 5a. The banner: quiz:admin only; a picture told by its content; served to anyone at an address that goes with the picture
PUT {{base_url}}/admin/competitions/{{grand}}/pictures/banner
Authorization: {{auth_sheets_plain}}
base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAABCAIAAAB2XpiaAAAADUlEQVR4nGNYZ+QERwAfMQSJrHH31AAAAABJRU5ErkJggg==;
HTTP 403

DELETE {{base_url}}/admin/competitions/{{grand}}/pictures/banner
HTTP 401

PUT {{base_url}}/admin/competitions/{{grand}}/pictures/banner
Authorization: {{auth_sheets_quiz}}
Content-Type: application/octet-stream
base64,bm8gcGljdHVyZQ==;
HTTP 422
[Asserts]
jsonpath "$.detail" == "The banner must be a JPG or PNG picture."

PUT {{base_url}}/admin/competitions/{{grand}}/pictures/banner
Authorization: {{auth_sheets_quiz}}
Content-Type: application/octet-stream
base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAABCAIAAAB2XpiaAAAADUlEQVR4nGNYZ+QERwAfMQSJrHH31AAAAABJRU5ErkJggg==;
HTTP 200
[Captures]
banner: jsonpath "$.url"

GET {{base_url}}{{banner}}
HTTP 200
[Asserts]
header "Content-Type" == "image/png"
header "X-Content-Type-Options" == "nosniff"
header "Cache-Control" == "public, max-age=31536000, immutable"
bytes count == 70

GET {{base_url}}/competitions/{{grand}}/rules
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.banner_url" == "{{banner}}"

DELETE {{base_url}}/admin/competitions/{{grand}}/pictures/banner
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.url" == null

GET {{base_url}}{{banner}}
HTTP 404

# 5b. Themes: quiz:admin only; a quiz that picks one takes copies, and is asked before anything of its own is replaced
GET {{base_url}}/admin/competition-themes
Authorization: {{auth_sheets_plain}}
HTTP 403

POST {{base_url}}/admin/competition-themes
Authorization: {{auth_sheets_quiz}}
{"name": "Synthetic theme {{grand}}", "rules_text": "Theme rules."}
HTTP 200
[Captures]
theme: jsonpath "$.id"
[Asserts]
jsonpath "$.version" == 1
jsonpath "$.banner_url" == null
jsonpath "$.frame_url" == null

PUT {{base_url}}/admin/competition-themes/{{theme}}/pictures/frame
Authorization: {{auth_sheets_quiz}}
Content-Type: application/octet-stream
base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAABCAIAAAB2XpiaAAAADUlEQVR4nGNYZ+QERwAfMQSJrHH31AAAAABJRU5ErkJggg==;
HTTP 200
[Captures]
theme_frame: jsonpath "$.url"

GET {{base_url}}{{theme_frame}}
HTTP 200
[Asserts]
header "Content-Type" == "image/png"

POST {{base_url}}/admin/competitions/{{grand}}/theme
Authorization: {{auth_sheets_quiz}}
{"version": 3, "theme_id": {{theme}}}
HTTP 200
[Asserts]
jsonpath "$.version" == 4
jsonpath "$.series" == "Synthetic theme {{grand}}"
jsonpath "$.rules_text" == "Theme rules."
jsonpath "$.winners_frame_url" contains "/competitions/{{grand}}/pictures/frame/"
jsonpath "$.banner_url" == null

POST {{base_url}}/admin/competitions/{{grand}}/theme
Authorization: {{auth_sheets_quiz}}
{"version": 4, "theme_id": {{theme}}}
HTTP 409

POST {{base_url}}/admin/competitions/{{grand}}/theme
Authorization: {{auth_sheets_quiz}}
{"version": 4, "theme_id": null}
HTTP 200
[Asserts]
jsonpath "$.series" == ""
jsonpath "$.rules_text" == "Theme rules."

DELETE {{base_url}}/admin/competition-themes/{{theme}}
Authorization: {{auth_sheets_quiz}}
HTTP 200

GET {{base_url}}{{theme_frame}}
HTTP 404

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
  "passing_percent": 60, "recent_winner_episodes": 2, "ends_at": "2097-02-10T21:00:00+05:30", "minimum_episodes": 2,
  "episodes": [{"starts_at": "2097-02-01T21:00:00+05:30"}, {"starts_at": "2097-02-02T21:00:00+05:30"}]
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

# 8. Invited members: quiz:admin only; the invited member sees the quiz in testing, marked as a test, until taken off
GET {{base_url}}/admin/competitions/members?q=923001
HTTP 401

GET {{base_url}}/admin/competitions/members?q=923001
Authorization: {{auth_sheets_plain}}
HTTP 403

PUT {{base_url}}/admin/competitions/999999999/invited/923001
{"invited": true}
HTTP 401

PUT {{base_url}}/admin/competitions/999999999/invited/923001
Authorization: {{auth_sheets_plain}}
{"invited": true}
HTTP 403

GET {{base_url}}/admin/competitions/members?q=923001
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.members" count == 1
jsonpath "$.members[0].token" == 923001
jsonpath "$.members[0].name" == "Sh Member 923001"
jsonpath "$.members[0].email" not exists
jsonpath "$.members[0].mobile" not exists

GET {{base_url}}/admin/competitions/members?q=S
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.members" count == 0

GET {{base_url}}/competitions/{{grand}}/rules
Authorization: {{auth_sheets_plain}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "Quiz not found"

PUT {{base_url}}/admin/competitions/999999999/invited/923001
Authorization: {{auth_sheets_quiz}}
{"invited": true}
HTTP 404

PUT {{base_url}}/admin/competitions/{{grand}}/invited/923001
Authorization: {{auth_sheets_quiz}}
{}
HTTP 422
[Asserts]
jsonpath "$.detail" == "invited: true or false"

PUT {{base_url}}/admin/competitions/{{grand}}/invited/999999999
Authorization: {{auth_sheets_quiz}}
{"invited": true}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No member has this number."

PUT {{base_url}}/admin/competitions/{{grand}}/invited/923001
Authorization: {{auth_sheets_quiz}}
{"invited": true}
HTTP 200
[Asserts]
jsonpath "$.invited" count == 1
jsonpath "$.invited[0].token" == 923001
jsonpath "$.invited[0].name" == "Sh Member 923001"

GET {{base_url}}/competitions/{{grand}}/rules
Authorization: {{auth_sheets_plain}}
HTTP 200
[Asserts]
jsonpath "$.title" == "Rules of TEST, prizes are not real: Synthetic Grand"

GET {{base_url}}/admin/competitions/{{grand}}/run
Authorization: {{auth_sheets_plain}}
HTTP 403

PUT {{base_url}}/admin/competitions/{{grand}}/invited/923001
Authorization: {{auth_sheets_quiz}}
{"invited": false}
HTTP 200
[Asserts]
jsonpath "$.invited" count == 0

GET {{base_url}}/competitions/{{grand}}/rules
Authorization: {{auth_sheets_plain}}
HTTP 404
