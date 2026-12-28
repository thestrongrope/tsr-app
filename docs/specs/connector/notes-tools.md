# Connector: notes on tasks 2 and 3 (reporting), 28 Dec 2026

## Decisions made here
- `open_figure` also takes the run's filters and `offset` (the plan named key, row, figure): without gender and dates a ladies' row or a chosen period could not be opened with the same numbers.
- `from`, `to`, `days` are refused for a report whose period cannot be chosen (the route ignores them), REP-R91.
- A condition with a property there is not (`negate`) is refused by name by the connector; `POST /saved-reports/preview` still ignores it.
- Another maker's name is not told: "Shared by staff".
- Log: a refused call is a row (rows 0, gender 0, key only when the report was found); a call refused by the limits is not, so a loop cannot fill the table. `rows` is the report's total, not the part answered.
- The 12 month clean-up runs at the first tool call of a day in each process (`DeleteOldConnectedRunsAsync`, at most 10,000 rows); identity does not call it.
- The library sets no body limit of its own: Kestrel's 2 MiB holds (413). It checks no Host or Origin: the key is a bearer header, never a cookie, and no CORS header is sent without `TSR_CORS`.
- `/mcp` is routed in `hosts/gateway/default.conf`, and is auth kind `connection` in the route catalog.
- Host tests changed: the catalog test knows `connection` and trims the slash the library puts on `/mcp/`; two container tests register `IHostApplicationLifetime`, which every host has and the library needs.

## Checks
- `dotnet build TsrApp.slnx`: 0 warnings, 0 errors.
- reporting 73/73, platform 438/438, hosts/api 365/365, shared/api 177/177.
- db/tests, filter Report, ConnectorTests, Migration, Schema: 346/346 (ConnectorTests: 35, red before `/mcp` existed).
- One earlier run: `A_dataset_that_is_not_whole...` got 503 (time limit) while other test runs loaded this Mac; passed alone and in the full filter after.
- Native publish of hosts/api (osx-arm64, `TrimmerSingleWarn=false`): 0 IL warnings. The binary: initialize and tools/list answer as event-stream; tools/call without a connection says "Sign in required"; GET, DELETE 405.

## Not done
- TC_REP_R86_01 and `domains/reporting/spec/tests/connector.hurl`: need identity's sign-in (R37-01's Hurl half too). `ConnectAsync` in ConnectorTests is what to swap.
- No tool has answered data in the native binary (no sign-in yet): answer types are written with reflection off in `ToolAnswers.Tests.cs`. Try by hand with Claude Code after the join.
- The linux image (hosts/api/Dockerfile) was not built.
- Before identity's middleware is merged `/mcp` answers `initialize` and `tools/list` to anyone (tool calls are refused). Do not release the one without the other.
- `ask`'s answer has no key, so `open_figure` cannot open it.
