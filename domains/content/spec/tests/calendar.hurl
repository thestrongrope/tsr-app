# GET /calendar contract (issue 407): the last accepted list of calendars with their month starts and events, every field. Any signed-in member, no permission.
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
jsonpath "$.calendars" count == 3
jsonpath "$.calendars[0].id" == "tsr"
jsonpath "$.calendars[0].name" == "TSR"
jsonpath "$.calendars[0].kind" == "tsr"
jsonpath "$.calendars[0].followedByDefault" == true
jsonpath "$.calendars[0].monthStarts" count == 0
jsonpath "$.calendars[1].id" == "example-one"
jsonpath "$.calendars[1].name" == "Example calendar one"
jsonpath "$.calendars[1].kind" == "printed"
jsonpath "$.calendars[1].followedByDefault" == true
jsonpath "$.calendars[1].monthStarts" count == 2
jsonpath "$.calendars[1].monthStarts[0].year" == 1448
jsonpath "$.calendars[1].monthStarts[0].month" == 11
jsonpath "$.calendars[1].monthStarts[0].startsOn" == "2027-04-08"
jsonpath "$.calendars[1].monthStarts[1].month" == 12
jsonpath "$.calendars[1].monthStarts[1].startsOn" == "2027-05-08"
jsonpath "$.calendars[2].id" == "example-two"
jsonpath "$.calendars[2].followedByDefault" == false
jsonpath "$.calendars[2].monthStarts" count == 0
jsonpath "$.events" count == 2
jsonpath "$.events[0].id" == "example-occasion-a"
jsonpath "$.events[0].title" == "Example occasion A"
jsonpath "$.events[0].kind" == "occasion"
jsonpath "$.events[0].mark" == "celebration"
jsonpath "$.events[0].hijri.year" == 1448
jsonpath "$.events[0].hijri.month" == 11
jsonpath "$.events[0].hijri.day" == 13
jsonpath "$.events[0].dates" count == 2
jsonpath "$.events[0].dates[0].calendar" == "example-one"
jsonpath "$.events[0].dates[0].date" == "2027-04-20"
jsonpath "$.events[0].dates[1].calendar" == "example-two"
jsonpath "$.events[0].dates[1].date" == "2027-04-21"
jsonpath "$.events[1].kind" == "quiz"
jsonpath "$.events[1].mark" not exists
jsonpath "$.events[1].hijri" == null
jsonpath "$.events[1].dates" count == 1
jsonpath "$.events[1].dates[0].calendar" == "tsr"
jsonpath "$.events[1].dates[0].date" == "2027-04-20"
