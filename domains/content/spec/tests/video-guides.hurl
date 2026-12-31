# GET /video-guides contract: the video guides meant for the caller, in the list's order; the audiences are never sent. A route of the new API only.
# Variables: base_url, auth_edge_plain (a plain member), auth_edge_nogender (a super admin). db/synthetic/edge-fixtures.sql holds them.

# 1. Without sign-in: 401
GET {{base_url}}/video-guides
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. A plain member is in no group of the released list
GET {{base_url}}/video-guides
Authorization: {{auth_edge_plain}}
HTTP 200
[Asserts]
header "Content-Type" startsWith "application/json"
jsonpath "$" count == 0

# 3. A super admin gets every guide, three fields each
GET {{base_url}}/video-guides
Authorization: {{auth_edge_nogender}}
HTTP 200
[Asserts]
jsonpath "$" count == 4
jsonpath "$[0].*" count == 3
jsonpath "$[0].title" == "How to fill class forms"
jsonpath "$[0].description" matches /\S/
jsonpath "$[0].url" == "https://content.thestrongrope.com/video-guides/class-form-guide.mp4"
jsonpath "$[1].title" == "How to conduct MCQs"
jsonpath "$[1].url" == "https://content.thestrongrope.com/video-guides/mcq-conduction-guide.mp4"
jsonpath "$[2].title" == "Class admin tour"
jsonpath "$[2].url" == "https://content.thestrongrope.com/video-guides/class-admin-tour.mp4"
jsonpath "$[3].title" == "CC admin tour"
jsonpath "$[3].url" == "https://content.thestrongrope.com/video-guides/cc-admin-tour.mp4"
