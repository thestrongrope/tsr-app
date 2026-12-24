# The days the Class summary counts (issue 416), new API only. Variables: base_url and auth_<alias>. B5A fixtures (see report-conduction.hurl).

# 1. The months widened to whole weeks
GET {{base_url}}/reports/summary?from=11-2025&to=11-2025
Authorization: {{auth_rp_coord}}
HTTP 200
[Asserts]
jsonpath "$.periodFrom" == "2025-10-26"
jsonpath "$.periodTo" == "2025-12-06"
jsonpath "$.from" == "11-2025"
