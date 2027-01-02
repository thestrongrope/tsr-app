# A Grand quiz of our own run in testing: taking part, the rules, the draw, publishing and clearing (capabilities/quiz-competition.md). The new API only: PHP has no such routes.
# Variables: base_url and auth_sheets_<alias> (tools/contract-sheets.sh). Fixtures: db/synthetic/sheets-fixtures.sql (923005 holds quiz:admin, 923006 quiz:admin and quiz:reset).
# The quiz never goes live, and its registration day is far off, so no other file sees it on Home. Each run makes its own quiz and clears its entries.

# 1. Who may not
GET {{base_url}}/admin/competitions/999999999/run
HTTP 401

GET {{base_url}}/admin/competitions/999999999/run
Authorization: {{auth_sheets_plain}}
HTTP 403

POST {{base_url}}/admin/competitions/999999999/state
Authorization: {{auth_sheets_plain}}
{}
HTTP 403

POST {{base_url}}/admin/competitions/999999999/draw
Authorization: {{auth_sheets_plain}}
{}
HTTP 403

PUT {{base_url}}/admin/competitions/999999999/left-out/923001
Authorization: {{auth_sheets_plain}}
{}
HTTP 403

GET {{base_url}}/competitions/999999999/episodes/1
HTTP 401

GET {{base_url}}/competitions/999999999/rules
HTTP 404
[Asserts]
jsonpath "$.detail" == "Quiz not found"

# 2. A quiz in testing that is open now
POST {{base_url}}/admin/competitions
Authorization: {{auth_sheets_quiz}}
{"kind": "grand"}
HTTP 200
[Captures]
quiz: jsonpath "$.id"
episode: jsonpath "$.episodes[0].id"

PUT {{base_url}}/admin/competitions/{{quiz}}
Authorization: {{auth_sheets_quiz}}
{
  "version": 1, "title": "Synthetic run",
  "registration_at": "2098-01-01T09:00:00+05:30", "ends_at": "2099-12-31T22:00:00+05:30", "leaves_home_at": null,
  "passing_percent": 50, "prizes": [{"label": "First", "winners": 1}], "excluded_countries": [], "minimum_episodes": null,
  "recent_winner_episodes": 0, "rules_text": "Synthetic words.",
  "episodes": [{"id": {{episode}}, "starts_at": "2026-01-02T21:00:00+05:30"}]
}
HTTP 200

PUT {{base_url}}/admin/competitions/{{quiz}}/episodes/1/questions
Authorization: {{auth_sheets_quiz}}
{"version": 2, "questions": [{"text": "Which?", "options": ["This", "That"], "correct_option": 2}]}
HTTP 200
[Captures]
question: jsonpath "$.questions[0].id"
[Asserts]
jsonpath "$.entries" == 0

# 3. Members do not see it
GET {{base_url}}/competitions/{{quiz}}/episodes/1
Authorization: {{auth_sheets_plain}}
HTTP 404

GET {{base_url}}/competitions/{{quiz}}/rules
HTTP 404

GET {{base_url}}/competitions/{{quiz}}/rules
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.title" == "Rules of TEST, prizes are not real: Synthetic run"
jsonpath "$.added_text" == "Synthetic words."

# 4. No correct option before entering; an entry is scored; a second send answers with the first
GET {{base_url}}/competitions/{{quiz}}/episodes/1
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.state" == "open"
jsonpath "$.questions" count == 1
jsonpath "$.result" == null
body not contains "correct_option"

POST {{base_url}}/competitions/{{quiz}}/episodes/1/entry
Authorization: {{auth_sheets_quiz}}
{"answers": [{"question_id": {{question}}, "option": 3}]}
HTTP 422

POST {{base_url}}/competitions/{{quiz}}/episodes/1/entry
Authorization: {{auth_sheets_quiz}}
{"answers": [{"question_id": {{question}}, "option": 2}]}
HTTP 200
[Asserts]
jsonpath "$.state" == "entered"
jsonpath "$.result.correct" == 1
jsonpath "$.result.passed" == true
jsonpath "$.result.answers[0].correct_option" == 2

POST {{base_url}}/competitions/{{quiz}}/episodes/1/entry
Authorization: {{auth_sheets_quiz}}
{"answers": [{"question_id": {{question}}, "option": 1}]}
HTTP 200
[Asserts]
jsonpath "$.result.correct" == 1

# 5. Going live and drawing are refused while it has test entries and has not ended
POST {{base_url}}/admin/competitions/{{quiz}}/state
Authorization: {{auth_sheets_quiz}}
{"state": "live", "version": 3}
HTTP 409
[Asserts]
jsonpath "$.detail" == "Clear the test entries first."

POST {{base_url}}/admin/competitions/{{quiz}}/draw
Authorization: {{auth_sheets_quiz}}
{"again": false}
HTTP 409

PUT {{base_url}}/admin/competitions/{{quiz}}/left-out/999999999
Authorization: {{auth_sheets_quiz}}
{"left_out": true}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No member has this number."

GET {{base_url}}/admin/competitions/{{quiz}}/run
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.entries" == 1
jsonpath "$.passed" == 1
jsonpath "$.draw_offered" == false
jsonpath "$.can_reset" == false

# 6. Clearing needs quiz:reset too
POST {{base_url}}/admin/competitions/{{quiz}}/test-entries/clear
Authorization: {{auth_sheets_quiz}}
{}
HTTP 403

POST {{base_url}}/admin/competitions/{{quiz}}/test-entries/clear
Authorization: {{auth_sheets_quizreset}}
{}
HTTP 200
[Asserts]
jsonpath "$.entries" == 0

# 7. The list of episodes, and closing all entries
GET {{base_url}}/competitions/{{quiz}}
HTTP 401

GET {{base_url}}/competitions/{{quiz}}
Authorization: {{auth_sheets_plain}}
HTTP 404

GET {{base_url}}/competitions/{{quiz}}
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.kind" == "grand"
jsonpath "$.episodes[0].state" == "open"
jsonpath "$.can_answer" == 1

POST {{base_url}}/admin/competitions/{{quiz}}/entries
Authorization: {{auth_sheets_plain}}
{}
HTTP 403

GET {{base_url}}/admin/competitions/{{quiz}}/run
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Captures]
version: jsonpath "$.version"

POST {{base_url}}/admin/competitions/{{quiz}}/entries
Authorization: {{auth_sheets_quiz}}
{"open": false, "version": {{version}}}
HTTP 200
[Captures]
closed: jsonpath "$.version"
[Asserts]
jsonpath "$.entries_closed" == true
jsonpath "$.draw_offered" == true

GET {{base_url}}/competitions/{{quiz}}/episodes/1
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.state" == "closed"
jsonpath "$.questions" == null

POST {{base_url}}/competitions/{{quiz}}/episodes/1/entry
Authorization: {{auth_sheets_quiz}}
{"answers": []}
HTTP 409
[Asserts]
jsonpath "$.detail" == "This quiz has closed."

POST {{base_url}}/admin/competitions/{{quiz}}/entries
Authorization: {{auth_sheets_quiz}}
{"open": true, "version": {{closed}}}
HTTP 200
[Asserts]
jsonpath "$.entries_closed" == false
[Captures]
reopened: jsonpath "$.version"

# 8. Publishing the winners: nothing is shown before; a quiz in testing shows its page to quiz admins only
POST {{base_url}}/admin/competitions/999999999/publish
{}
HTTP 401

POST {{base_url}}/admin/competitions/999999999/publish
Authorization: {{auth_sheets_plain}}
{}
HTTP 403

POST {{base_url}}/competitions/{{quiz}}/episodes/1/entry
Authorization: {{auth_sheets_quiz}}
{"answers": [{"question_id": {{question}}, "option": 2}]}
HTTP 200

POST {{base_url}}/admin/competitions/{{quiz}}/publish
Authorization: {{auth_sheets_quiz}}
{"latest_winner": 0}
HTTP 409
[Asserts]
jsonpath "$.detail" == "There are no new winners to publish."

POST {{base_url}}/admin/competitions/{{quiz}}/entries
Authorization: {{auth_sheets_quiz}}
{"open": false, "version": {{reopened}}}
HTTP 200

POST {{base_url}}/admin/competitions/{{quiz}}/draw
Authorization: {{auth_sheets_quiz}}
{"again": false}
HTTP 200
[Captures]
latest_winner: jsonpath "$.latest_winner"
[Asserts]
jsonpath "$.unpublished" == 1

GET {{base_url}}/competitions/{{quiz}}/winners
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.prizes" count == 0

POST {{base_url}}/admin/competitions/{{quiz}}/publish
Authorization: {{auth_sheets_quiz}}
{"latest_winner": 0}
HTTP 409
[Asserts]
jsonpath "$.detail" == "The winners were drawn again. Refresh, check them, and publish then."

POST {{base_url}}/admin/competitions/{{quiz}}/publish
Authorization: {{auth_sheets_quiz}}
{"latest_winner": {{latest_winner}}}
HTTP 200
[Asserts]
jsonpath "$.unpublished" == 0

GET {{base_url}}/competitions/{{quiz}}/winners
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.prizes[0].label" == "First"
jsonpath "$.prizes[0].winners" count == 1
jsonpath "$.prizes[0].winners[0].name" exists
jsonpath "$.prizes[0].winners[0].token" not exists
jsonpath "$.episodes" count == 0
jsonpath "$.mega_winner" == null

GET {{base_url}}/competitions/{{quiz}}/winners
HTTP 404

POST {{base_url}}/admin/competitions/{{quiz}}/test-entries/clear
Authorization: {{auth_sheets_quizreset}}
{}
HTTP 200

GET {{base_url}}/competitions/{{quiz}}/winners
Authorization: {{auth_sheets_quiz}}
HTTP 200
[Asserts]
jsonpath "$.prizes" count == 0
