# Connector

Owner domain: `reporting` · Status: partial: the reading tools are built; connecting (identity) is being built beside it; making reports is not built

## 1. Purpose
A member connects their own AI app (Claude, Claude Code, ChatGPT) to TSR and asks it about the reports. The app answers from live figures, within what that member may see. TSR runs no AI.

## 2. Actors and scope
- **Actors:** a member who may open reports, through their AI app; holders of `saved-reports:create` also ask new questions.
- **In scope:** listing, running, opening a figure, asking a question; the limits and the record of requests.
- **Out of scope:** making, changing, sharing or deleting a report; messages; students, phone numbers, emails, member numbers. Signing in, the list of apps, disconnecting and switching the connector off are identity's.

## 3. Requirements (current behaviour)
"DB" is `db/tests/ConnectorTests.cs`. Until identity's sign-in is in, its tests set the caller and the app with a test header.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| REP-R37 | WHERE a person connects their own AI app, the system SHALL let it list, run and ask for reports as that person | Questions from live figures | Must | Test: DB `TC_REP_R37_01...` |
| REP-R88 | The system SHALL apply the same access checks to every request as the app does, and give the same numbers | One truth | Must | Test: DB `TC_REP_R88_01...`, `TC_REP_R88_02...` |
| REP-R91 | IF a request asks for something the system does not have THEN it SHALL say what, by name, and SHALL NOT answer the rest as if whole | The rest looks whole | Must | Test: DB `TC_REP_R91_01...` |
| REP-R92 | Each answer SHALL state its period, filters and conditions, and what each figure means | An AI may explain a right number wrongly | Must | Test: DB `TC_REP_R92_01...`; `ToolAnswers.Tests.cs` |
| REP-R93 | IF an answer is longer than 200 rows THEN the system SHALL say how many rows there are and where the next part starts | Never cut silently | Must | Test: DB `TC_REP_R93_01...` |
| REP-R94 | The connector SHALL offer no students, phone numbers, emails, member numbers, messages, sharing or deleting | What leaves TSR stays out of TSR | Must | Test: DB `TC_REP_R94_01...` |
| REP-R95 | The system SHALL record each tool call with who, which app, which report, when and how many rows, never the rows or a search text | To see what is used | Must | Test: DB `TC_REP_R95_01...` |
| REP-R96 | IF a person has made 30 requests in a minute or 500 in a day THEN the system SHALL refuse the next one and say how long to wait | A looping AI app must not slow TSR | Must | Test: DB `TC_REP_R96_01...` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| REP-Q4 | Security | An unexpected failure answers one fixed text; its detail goes to the server log only | Nothing of the system reaches an outside app | Must | Test: DB `A_failure_the_tool_did_not_expect...` |

## 5. Rules and permissions
- Every call asks `ClassReports.MayReadAsync`; `list_figures` and `ask` also `saved-reports:create`. Then each tool runs the code behind the route of the same report, so the gender lock, assigned classes and report limits are those of the app ([saved-reports.md](saved-reports.md)).
- A refusal is a tool error with the route's text.
- A period is refused for a report whose period cannot be chosen; the screen ignores it.
- Who made another's report is not told: it is "Shared by staff".
- Limits are held in memory, for each API process.

## 6. Interfaces
- **API:** `POST /mcp` (Model Context Protocol, stateless). identity's `RequireConnection` sets the caller and the app.

| Tool | Arguments | Answer |
|---|---|---|
| `list_reports` | | reports by group (key, title, description), `canAsk` |
| `run_report` | key, gender, level, country, city, search, from, to, offset | title, period, filters with choices, conditions, columns with meaning, rows (`row`, cells), `totalRows`, `nextOffset` |
| `open_figure` | key, row, figure, and the filters of the run | what the figure counts, the same parts |
| `list_figures` | | fields, figures with rules, groupings, periods |
| `ask` | columns, conditions, groupBy, orderBy, descending, gender, days; level, country, city, search, from, to, offset | as `run_report` |

All are marked read-only. Cells are text that members typed; the tool descriptions say they are data.

## 7. Data
`platform.report_runs`, with `app` (null for the member's own runs); kinds `list`, `view`, `detail`, `figures`, `ask`. A refused call is a row with 0 rows and gender 0; one refused by the limits is not recorded. Rows with an app are deleted after 12 months, by the first tool call of a day in each process; account deletion removes a member's rows.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| REP-D9 | The connector is a slice of reporting over the code of the routes | One path, the same numbers |
| REP-D10 | Tools are given by handlers with source-generated JSON | The API is a native build |

## 9. Known limitations, gaps and open questions
- The answer of `ask` cannot be opened with `open_figure`: it has no key.
- A figure of a report that is not grouped opens one class; level, country, city and search are not applied to it.
- **Test gaps:** REP-R86 through the connector (the next request follows a disconnect, a lost role, a deletion) and `spec/tests/connector.hurl` wait for identity's sign-in.
