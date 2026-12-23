# GET /reports/conduction: the fields the app has and PHP does not (rows, periodFrom, periodTo), so new API only. Variables: base_url and auth_<alias>. B5A REPORT fixtures (classes-b5a-fixtures.sql): the window of
# week 45 of 2025 is 26 October to 6 December (six weeks); rp_coord is assigned 9582 (ABUZAR, one session) and 9581 (MIQDAD, six sessions in four of the weeks, two weeks holding two).

# 1. Every week row behind the figures, in the order of the classes, and the days counted. The coordinator may update both classes, so a session whose stored attendance
# equals its present marks offers its names (a session not held stores none here, so offers nothing)
GET {{base_url}}/reports/conduction?year=2025&week=45
Authorization: {{auth_rp_coord}}
HTTP 200
[Captures]
session: jsonpath "$.rows[2].attendanceSessionId"
[Asserts]
jsonpath "$.periodFrom" == "2025-10-26"
jsonpath "$.periodTo" == "2025-12-06"
jsonpath "$.rows" count == 14
jsonpath "$.rows[0].classId" == 9582
jsonpath "$.rows[0].status" == "Not Filled"
jsonpath "$.rows[0].from" == "2025-10-26"
jsonpath "$.rows[0].to" == "2025-11-01"
jsonpath "$.rows[0].attendanceSessionId" == null
jsonpath "$.rows[2].conductedOn" == "2025-11-11"
jsonpath "$.rows[2].attendanceSessionId" == 958201
jsonpath "$.rows[7].conductedOn" == "2025-11-03"
jsonpath "$.rows[7].attendanceSessionId" == null

# 2. The offered session is one the names route answers, with as many present as the figure: one
# (Hurl gives a single match as the value itself, and two or more as a list, so this holds for exactly one)
GET {{base_url}}/classes/9582/conduction/{{session}}
Authorization: {{auth_rp_coord}}
HTTP 200
[Asserts]
jsonpath "$.attendance[?(@.present == true)].present" == true

# 3. level narrows the rows as it narrows the classes
GET {{base_url}}/reports/conduction?year=2025&week=45&level=MIQDAD
Authorization: {{auth_rp_coord}}
HTTP 200
[Asserts]
jsonpath "$.classes" count == 1
jsonpath "$.rows" count == 8
jsonpath "$.rows[0].classId" == 9581
jsonpath "$.rows[7].classId" == 9581
