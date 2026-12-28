# Connector

Owner domain: `reporting` · Status: built; saved questions and student attendance not yet released

## 1. Purpose
A member connects their own AI app (Claude, Claude Code, ChatGPT) to TSR, asks it about the reports, and keeps questions to ask again by a short name. A person allowed to by name also asks about the attendance of students. The app answers from live figures, within what that member may see. TSR runs no AI.

## 2. Actors and scope
- **Actors:** a member who may open reports, through their AI app.
- **In scope:** listing, running, opening a figure, asking a question; the latest questions, saving one under a short name and running it; the attendance of one student or of one class's students; the limits and the record of requests.
- **Out of scope:** changing, sharing or deleting a report; messages; phone numbers, emails, member numbers, ages, parents; MCQ scores, recitation and the TSR score of a student; comparing all students. Signing in, the list of apps, disconnecting, the consent to student data and switching the connector off are identity's.

## 3. Requirements (current behaviour)
"DB" is `db/tests/ConnectorTests.cs`, `ConnectorSavedTests.cs` and `ConnectorStudentTests.cs`, which signs in as an AI app does. The contract is `spec/tests/connector.hurl`. REP-R82 to R85, R87, R97 and R98 (connecting, the lists, switching off) are identity's: its `CLAUDE.md`, "The connector"; `db/tests/AppConnectionTests.cs`. REP-R118 and R119 (consent and the switch) are identity's too; their tests are with the student ones.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| REP-R37 | WHERE a person connects their own AI app, the system SHALL let it list, run, ask for and save reports as that person | Questions from live figures | Must | Test: DB `TC_REP_R37_01...` |
| REP-R86 | WHEN a connection, its member's role or account ends THEN the system SHALL refuse the next request | Leaving works at once | Must | Test: DB `TC_REP_R86_01...` |
| REP-R88 | The system SHALL apply the same access checks to every request as the app does, and give the same numbers | One truth | Must | Test: DB `TC_REP_R88_01...`, `TC_REP_R88_02...` |
| REP-R91 | IF a request asks for something the system does not have THEN it SHALL say what, by name, and SHALL NOT answer the rest as if whole | The rest looks whole | Must | Test: DB `TC_REP_R91_01...` |
| REP-R92 | Each answer SHALL state its period, filters and conditions, and what each figure means | An AI may explain a right number wrongly | Must | Test: DB `TC_REP_R92_01...`; `ToolAnswers.Tests.cs` |
| REP-R93 | IF an answer is longer than 200 rows THEN the system SHALL say how many rows there are and where the next part starts | Never cut silently | Must | Test: DB `TC_REP_R93_01...` |
| REP-R94 | The connector SHALL offer no phone numbers, emails, member numbers, messages, sharing, changing or deleting, and no students except the attendance of REP-R108 to R117 | What leaves TSR stays out of TSR | Must | Test: DB `TC_REP_R94_01...` |
| REP-R95 | The system SHALL record each tool call with who, which app, which report, when and how many rows, never the rows or a search text | To see what is used | Must | Test: DB `TC_REP_R95_01...` |
| REP-R96 | IF a person has made 30 requests in a minute or 500 in a day THEN the system SHALL refuse the next one and say how long to wait | A looping AI app must not slow TSR | Must | Test: DB `TC_REP_R96_01...` |
| REP-R99 | The connector SHALL tell the AI app to show figures that can be compared as an interactive chart with the table, and to say how many classes have no form | Easier to read; a low percentage is often missing forms | Should | Test: DB `TC_REP_R99_01...` |
| REP-R90 | A question saved through an AI app SHALL be private, and marked as made that way for its maker | The person alone decides to share | Must | Test: DB `TC_REP_R90_01...`, `_02` |
| REP-R101 | WHEN a person gives a short name THEN the system SHALL run that question on today's figures, within that person's access | A question asked again | Must | Test: DB `TC_REP_R101_01...`, `_02` |
| REP-R102 | IF a short name is both the person's own and a common one THEN their own SHALL run, and the answer SHALL say so | No surprise | Must | Test: DB `TC_REP_R102_01...` |
| REP-R103 | IF there is no such short name THEN the system SHALL say so and name the ones there are, never guess | A guess answers another question | Must | Test: DB `TC_REP_R103_01...` |
| REP-R104 | WHEN a person asks for their latest questions THEN the system SHALL list them, newest first, as many as asked for (20 when no number is given, at most 200), with when and what was asked, and run any again | A question is not lost with the chat | Must | Test: DB `TC_REP_R104_01...`, `_02` |
| REP-R105 | The system SHALL keep every question asked, never the answer; only that person SHALL see theirs; they SHALL be deleted with the account, and the person SHALL be able to remove any | What was asked is personal | Must | Test: DB `TC_REP_R105_01...`, `_02` |

| REP-R108 | WHERE a person has been allowed student data in AI apps, the system SHALL answer the attendance of one student, or of the students of one class, over a period they choose | A person who follows a student asks about that student | Must | Test: DB `TC_REP_R108_01...`, `_02`, `_03` |
| REP-R109 | The system SHALL answer only for students whose attendance that person may open in TSR, with the same figures | One truth, no wider reach | Must | Test: DB `TC_REP_R109_01...` to `_03` |
| REP-R110 | IF no class or student is named THEN the system SHALL refuse and ask for one; it SHALL never list the students of several classes | No list of everyone | Must | Test: DB `TC_REP_R110_01...` |
| REP-R111 | An answer SHALL hold the student's name, class code, sessions counted, present, absent, the percentage and, for one student, the dates; nothing else about them | What leaves TSR is the least | Must | Test: DB `TC_REP_R111_01...` |
| REP-R112 | IF a name matches several students THEN the system SHALL name them with their class codes and ask which one, never guess | A guess answers about another person | Must | Test: DB `TC_REP_R112_01...` to `_04` |
| REP-R113 | IF a student is out of reach, or there is none of that name THEN the system SHALL give the same answer for both | An answer must not say who is there | Must | Test: DB `TC_REP_R113_01...` |
| REP-R114 | The system SHALL leave out students known to be under 18, and say how many were left out | Children's names do not go to an AI company | Must | Test: DB `TC_REP_R114_01...`, `_02` |
| REP-R115 | The answer SHALL state the period and what counts as a session, and say when a student has no attendance recorded, never show it as 0% | A missing record is not absence | Must | Test: DB `TC_REP_R115_01...`, `_02` |
| REP-R116 | The system SHALL record who asked, which app, which class, when and how many students; never a student's name | To see what names left | Must | Test: DB `TC_REP_R116_01...`, `_02` |
| REP-R117 | A question about students SHALL NOT be kept among the latest questions, saved or made common | Names are not kept | Must | Test: DB `TC_REP_R117_01...` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| REP-Q4 | Security | An unexpected failure answers one fixed text; its detail goes to the server log only | Nothing of the system reaches an outside app | Must | Test: DB `A_failure_the_tool_did_not_expect...` |

## 5. Rules and permissions
- Every call of the report tools asks `ClassReports.MayReadAsync`; whoever may open reports may use every one of them. Then each tool runs the code behind the route of the same report, so the gender lock, assigned classes and report limits are those of the app ([saved-reports.md](saved-reports.md)).
- A refusal is a tool error with the route's text.
- Where the screen falls back or ignores, a tool refuses, because an AI app would give the figures the wrong name: a gender the person may not see, a period that cannot be chosen, a level or place in a question that no class has, and level, country, city or search for a figure of one class.
- The reason typed for a class not held is not given: it can name a student. Topics of lessons are given; they are typed too.
- The screen's most rows do not apply: a long report is read in parts of 200.
- Who made another's report is not told: it is "Shared by staff".
- `ask` keeps its question when it answers the first part (offset 0): the columns, conditions, grouping, order, gender and period in days, with the level, country and city it was narrowed to as conditions, and beside them a search text (at most 100 characters) and chosen dates. The same question again is the same one, asked once more. The answer gives its number.
- A short name is 2 to 40 letters, digits and dashes, starts with a letter or digit, is not all digits, and ignores case. A person's own names are unique, and so are the shared ones.
- `save_question` saves a private report with a period in days: a search is refused, and a question with fixed dates needs `days`. A question given in place of a number is run once first, so that what `ask` would refuse is refused.
- `run_saved` says whether the person's own or a common one ran. An unknown name is answered with the person's own and the common names, never another's private one. Dates given with a question's number replace its kept ones.
- Limits are held in memory, for each API process.

### Student attendance (`student_attendance`)
- **Checks, in this order, at every call:** the setting `TSR_CONNECTOR_STUDENTS` (off: the tool is not listed and a call answers "Unknown tool"), the permission `student-attendance:connect`, the consent of the calling connection (the refusal says to allow it on TSR's Connected apps page), then the arguments. The gate reads connection, role and deletion again each time.
- **Arguments:** `class` (a code), `student` (part of a name, 2 to 100 characters), `from`, `to`, `offset`. Neither `class` nor `student` is refused.
- **Reach and figures are the student performance report's** (`GET /reports/students`): for gents and ladies, the classes its scope gives that gender; active classes, never the demo class; enrolments not removed; the same default period (30 days), longest period, query and arithmetic. A student on the roster with no mark in the period is listed with no percentage and "no attendance recorded". A session is one held class session with a present or absent mark for the student.
- An unknown class and one out of reach answer "Class not found"; no student of a name and one out of reach answer "No student of that name in the classes you may see".
- **Under 18:** only a year of birth is known, so whoever turns 18 this year counts as under 18. The year is the latest of every class request and every profile of the member number (`membership.v_known_birth_years`), so either one leaves the student out. They are removed before the name is looked at. `leftOut` counts those of all the classes searched, whatever name was asked, so it says nothing of one person; a name that matches only such a student answers as no student. A student of no known year is answered.
- **Names** match as a part, whatever the case, never as a pattern. One match is answered with its dates. Several: at most 10 names with class codes, "Which one?" and how many more; no figures. An exact full name wins when exactly one enrolment has it. Matches that are all of one name in one class cannot be told apart, and the answer says to open the report in TSR.
- **Kept:** nothing of the question; no student's name in any log, run-log row or saved question.

## 6. Interfaces
- **API:** `POST /mcp` (Model Context Protocol, stateless). identity's `RequireConnection` sets the caller and the app.

| Tool | Arguments | Answer |
|---|---|---|
| `list_reports` | | reports by group (key, title, description, `shortName`), `canAsk` |
| `run_report` | key, gender, level, country, city, search, from, to, offset | title, period, filters with choices, conditions, columns with meaning, rows (`row`, cells), `totalRows`, `nextOffset` |
| `open_figure` | key, row, figure, gender, from, to, offset; for a report of groups also level, country, city, search | what the figure counts, the same parts |
| `list_figures` | | fields, figures with rules, groupings, periods |
| `ask` | columns, conditions, groupBy, orderBy, descending, gender, days; level, country, city, search, from, to, offset | as `run_report`, with `question`, its number |
| `latest_questions` | count | `questions`: number, key, title, description, app, when, times, search, from, to, `canSave`, `needsDays` |
| `save_question` | shortName, title; question (a number), or what `ask` takes but no search, dates or offset | key, shortName, title |
| `run_saved` | name or question, gender, from, to, offset | as `run_report`, with `key` and, by name, `saved` (own or common) |
| `student_attendance` | class, student, from, to, offset | `period`, `counts`, `class`, `leftOut`, `students` (name, class, sessions, present, absent, percentage, note), for one student `dates` (date, present), `total`, `nextOffset` (parts of 200). Several matches: `question`, `matches` (name, class), `more`, `leftOut`, `note` |

All but `save_question` are marked read-only; none is destructive. Cells, conditions, the choices of a filter and students' names hold text that members typed; the tool descriptions say they are data.

## 7. Data
`platform.report_questions` (user id, app, the question as JSON, search text, dates, first and last asked, times): the question, never an answer; read by its owner only; no end date and no limit; removed by its owner and with the account. A saved question is a row of `platform.made_reports` ([saved-reports.md](saved-reports.md)).

`platform.report_runs`, with `app` (null for the member's own runs); kinds `list`, `view`, `detail`, `figures`, `ask`, `questions`, `save`, `run`, `students`. A `students` row has no key, `class_id` when the answer is of one class, searched when a name was given, and as rows the number of students named in the answer. A refused call is a row with 0 rows and gender 0; one refused by the limits, or for a tool there is not, is not recorded. Rows with an app are deleted after 12 months, by the first tool call of a day in each process; account deletion removes a member's rows.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| REP-D9 | The connector is a slice of reporting over the code of the routes | One path, the same numbers |
| REP-D10 | Tools are given by handlers with source-generated JSON | The API is a native build |

## 9. Known limitations, gaps and open questions
- The answer of `ask` does not offer to open figures; `run_saved` with its number does.
- A place written in another case in a condition makes another latest question.
- The latest questions have no limit: clean them up if the table grows heavy.
- A figure that counts more than 10,000 things is refused with the screen's words.
- The AI app draws the chart, so how it looks, and whether it is interactive, differs by app; a terminal shows bars in text.
- The limits count tool calls; asking for the list of tools is not limited.
- TSR does not know every student's year of birth: leaving out those known to be under 18 does not catch the rest.
