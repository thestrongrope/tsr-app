# Connector: the contract between its parts (issue 535, PR 536)

The plan and its decisions are in the description of PR 536; the requirements in issue 535. This file only fixes what the parts share while they are built side by side.

## Shared code
`shared/api/ConnectionRoute.cs`: `.RequireConnection()`, `context.GetCaller()`, `context.GetConnectedApp()`. identity's middleware does all of it for `/mcp`: 404 when the connector is off; 401 with `WWW-Authenticate: Bearer resource_metadata="<TSR_CONNECTOR_URL>/.well-known/oauth-protected-resource/mcp", scope="reports"` without a live key; 403 when the person may not connect or not open reports. The handler runs only with a caller and an app name.

Whether a person may open reports is `Permissions.CanAsync(caller, "reports:read", ...)` of access in identity (identity cannot use classes); reporting still asks `ClassReports.MayReadAsync` on each tool.

## Routes the app uses (member sign-in, JSON, errors `{"detail"}`)
| Route | Answer |
|---|---|
| `GET /connected-apps/requests/{id}` | `{"app": "Claude Code"}`; 404 unknown, used or over; 403 may not connect |
| `POST /connected-apps/requests/{id}/allow` | `{"redirect": "<address with code, state, iss>"}` |
| `POST /connected-apps/requests/{id}/refuse` | `{"redirect": "<address with error=access_denied, state, iss>"}` |
| `GET /connected-apps` | `{"canConnect": true, "address": "https://.../mcp", "apps": [{"id": 1, "app": "Claude Code", "connectedAt": "2026-12-28T12:00:00Z", "lastUsedAt": null}]}` |
| `DELETE /connected-apps/{id}` | 204; 404 when not theirs |
| `GET /admin/connected-apps` (super admin) | `{"apps": [{... as above, "person": "<name>"}]}` |
| `DELETE /admin/connected-apps/{id}` (super admin) | 204 |

All of them are 404 while the connector is off; the app then shows no entry to Connected apps.

## The Allow page
`GET /oauth/authorize` sends the browser to `<TSR_CONNECTOR_WEB_URL>/#/connect?request=<id>`. The page survives the sign-in (a signed-out person signs in and comes back to it). After Allow or Cancel the browser goes to `redirect`.
