# Connector, identity part (issue 535, PR 536, task 1): notes

## Decisions made while building
- The connection is created at Allow, so it is listed (never used) before the app exchanges its code.
- Completing an account deletion anonymises the `users` row and keeps it, so the planned cascade never fires: the connections are deleted explicitly. The cascade covers a removed row.
- Both SHA-256 values (keys, PKCE challenge) are hex in citext columns: `Sql` takes no bytes, and hex is exact in a case-blind column.
- `claude` in TSR_CONNECTOR_APPS stops the start until `ClaudeWebClientId` (`domain/ConnectedApps.cs`) is filled in.
- Of two exchanges of one code at once, one gets 200; the other is a second use, which ends the connection (RFC 6749 4.1.2), so the winner's keys die too.
- Renewal does not count as use: only a request on `/mcp` sets `last_used_at`.
- Refuse (Cancel) does not require the right to connect.
- Limits by address, a minute: documents 120, authorize 30, token 60 (429; the token route answers `slow_down`).
- Keys long over (a day past expiry) are removed, 500 at a time, when a sign-in starts.
- Super admin means role id 1.

## Files outside the brief's list
- `hosts/gateway/default.conf`: the dev and test gateway forwards the new paths (GatewayTests requires it).
- `tools/test-stack.sh`: switches the connector on for the synthetic stacks (`connect.hurl` needs it). The all-files Hurl run in `docs/testing.md` needs no new variable.

## Checks (28 Dec 2026)
- `dotnet build TsrApp.slnx`: `0 Warning(s) 0 Error(s)`
- identity unit tests: `Failed: 0, Passed: 135`; shared: `Passed: 177`; hosts/api: `Passed: 365`
- db/tests, filter AppConnectionTests, Identity, Deletion: `Failed: 0, Passed: 137`
- Lane 5 (native build): `connect.hurl` 16 requests, `Succeeded files: 1`, run twice; lane removed.

## Not done
- Deleting `report_runs` rows with an app older than 12 months when a connection is made: needs a command in `domains/platform` (with the `app` column), which this task did not touch.
- Not run: the other db tests, SchemaGuardTests and MigrationTests among them (the brief limited the run).
- Claude on the web and ChatGPT are untried; no security review yet.
