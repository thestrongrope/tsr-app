# GET /calendar contract (issue 407): the last accepted list of TSR events and Hijri month starts, every field. Any signed-in member, no permission.
# The new API only. Variables: base_url, auth_edge_plain. db/synthetic/event-calendar-fixtures.sql stores the invented list this asserts.

# 1. Without sign-in: 401
GET {{base_url}}/calendar
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. A plain member gets the whole list
GET {{base_url}}/calendar
Authorization: {{auth_edge_plain}}
HTTP 200
[Asserts]
header "Content-Type" startsWith "application/json"
jsonpath "$.*" count == 2
jsonpath "$.monthStarts" count == 2
jsonpath "$.monthStarts[0].year" == 1448
jsonpath "$.monthStarts[0].month" == 11
jsonpath "$.monthStarts[0].startsOn" == "2027-04-08"
jsonpath "$.monthStarts[1].month" == 12
jsonpath "$.monthStarts[1].startsOn" == "2027-05-08"
jsonpath "$.events" count == 2
jsonpath "$.events[0].id" == "example-occasion-a"
jsonpath "$.events[0].title" == "Example occasion A"
jsonpath "$.events[0].kind" == "occasion"
jsonpath "$.events[0].date" == "2027-04-20"
jsonpath "$.events[0].hijri.year" == 1448
jsonpath "$.events[0].hijri.month" == 11
jsonpath "$.events[0].hijri.day" == 13
jsonpath "$.events[0].sources" count == 2
jsonpath "$.events[0].sources[0].name" == "Example calendar one"
jsonpath "$.events[0].sources[0].dates[0]" == "2027-04-20"
jsonpath "$.events[0].sources[1].name" == "Example calendar two"
jsonpath "$.events[0].sources[1].dates[0]" == "2027-04-21"
jsonpath "$.events[1].kind" == "quiz"
jsonpath "$.events[1].sources" count == 0
