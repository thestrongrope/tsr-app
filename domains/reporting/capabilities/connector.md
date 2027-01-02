# Connector

Owner domain: `reporting` · Status: released

## 1. Purpose
A member connects their own AI app (Claude, Claude Code, ChatGPT) to TSR, asks it about the reports (and, a super admin, changes teams and classes through it; whoever may review feedback, answers it; whoever may translate MCQs, drafts translations), and keeps questions to ask again by a short name. That includes looking up people and classes, the attendance of students, and one student's record of attendance, MCQs and recitation. The app answers from live figures, within what that member may see: connecting it gives it no more, and holds nothing back by a setting or permission of its own. TSR runs no AI.

## 2. Actors and scope
- **Actors:** a member who may open reports, or who may edit or review the standard MCQs, through their AI app.
- **In scope:** listing, running, opening a figure, asking a question; the history of the reports run and the questions asked, saving a question under a short name and running it; looking up people (students, teachers, members in no class) and classes; the attendance of one student or of one class's students; one student's record, and keeping and saving a question about them; the limits and the record of requests.
- **Changes (super admins):** teams, groups of teams, their members, positions and stand-ins; classes: opening, correcting, their days and times, and closing.
- **Feedback (whoever may review it):** listing members' feedback, marking it In progress or back, closing it and telling the member, reopening it, recording a WhatsApp request.
- **MCQ translations (whoever holds `standard-mcqs:update` or `standard-mcqs:review`, on their own consent):** MCQs to translate, and saving drafts of them.
- **Out of scope:** changing, sharing or deleting a report; other changes (students are a later release; roles, permissions and deletions stay in TSR, and so does every message but the answer to a member's feedback); messages; editing, moving or deleting feedback, and attachments; ages, parents, donors, dates of birth; the questions and answers of MCQs, except those the two translation tools give; remarks, the TSR score and rank of a student; comparing students, or the record of a whole class; classes a student has left, and closed classes. Signing in, the list of apps, disconnecting and switching the connector off are identity's.

## 3. Requirements (current behaviour)
"DB" is `db/tests/ConnectorTests.cs`, `ConnectorSavedTests.cs`, `ReportHistoryTests.cs`, `ConnectorStudentTests.cs`, `ConnectorRecordTests.cs`, `ConnectorLookupTests.cs`, `ConnectorLookupMcqTests.cs`, `ConnectorChangeTests.cs`, `ConnectorFeedbackTests.cs`, `ConnectorMcqDraftTests.cs` and `ConnectorClassTests.cs`, which signs in as an AI app does. The contract is `spec/tests/connector.hurl`. REP-R82 to R85, R87, R97, R98 and R145 to R153 (connecting, the lists, switching off) are identity's: its `CLAUDE.md`, "The connector"; `db/tests/AppConnectionTests.cs`.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| REP-R37 | WHERE a person connects their own AI app, the system SHALL let it list, run, ask for and save reports as that person | Questions from live figures | Must | Test: DB `TC_REP_R37_01...` |
| REP-R86 | WHEN a connection, its member's role or account ends THEN the system SHALL refuse the next request | Leaving works at once | Must | Test: DB `TC_REP_R86_01...` |
| REP-R88 | The system SHALL apply the same access checks to every request as the app does, and give the same numbers | One truth | Must | Test: DB `TC_REP_R88_01...`, `TC_REP_R88_02...` |
| REP-R91 | IF a request asks for something the system does not have THEN it SHALL say what, by name, and SHALL NOT answer the rest as if whole | The rest looks whole | Must | Test: DB `TC_REP_R91_01...` |
| REP-R92 | Each answer SHALL state its period, filters and conditions, and what each figure means | An AI may explain a right number wrongly | Must | Test: DB `TC_REP_R92_01...`; `ToolAnswers.Tests.cs` |
| REP-R93 | IF an answer is longer than 200 rows THEN the system SHALL say how many rows there are and where the next part starts | Never cut silently | Must | Test: DB `TC_REP_R93_01...` |
| REP-R94 | The report tools SHALL offer no phone numbers, emails, member numbers or students; no tool SHALL share or delete, and no tool SHALL change anything in TSR or send a message but `make_change`, for a super admin a change of teams (REP-R172), `make_class_change`, for a super admin a change of classes (REP-R186), and `make_feedback_change`, for whoever may review feedback a change of feedback with its message (REP-R196) | Those leave TSR only where asked for by name: REP-R108 to R131 | Must | Test: DB `TC_REP_R94_01...` |
| REP-R95 | The system SHALL record each tool call with who, which app, which report, when and how many rows, never the rows or a search text, in the usage record | To see what is used | Must | Test: DB `TC_REP_R95_01...` |
| REP-R96 | IF a person has made 30 requests in a minute or 500 in a day THEN the system SHALL refuse the next one and say how long to wait | A looping AI app must not slow TSR | Must | Test: DB `TC_REP_R96_01...` |
| REP-R99 | The connector SHALL tell the AI app to show figures that can be compared as an interactive chart with the table, and to say how many classes have no form | Easier to read; a low percentage is often missing forms | Should | Test: DB `TC_REP_R99_01...` |
| REP-R90 | A question saved through an AI app SHALL be private, and marked as made that way for its maker | The person alone decides to share | Must | Test: DB `TC_REP_R90_01...`, `_02` |
| REP-R101 | WHEN a person gives a short name THEN the system SHALL run that question on today's figures, within that person's access | A question asked again | Must | Test: DB `TC_REP_R101_01...`, `_02` |
| REP-R102 | IF a short name is both the person's own and a common one THEN their own SHALL run, and the answer SHALL say so | No surprise | Must | Test: DB `TC_REP_R102_01...` |
| REP-R103 | IF there is no such short name THEN the system SHALL say so and name the ones there are, never guess | A guess answers another question | Must | Test: DB `TC_REP_R103_01...` |
| REP-R104 | WHEN a person asks for their latest questions THEN the system SHALL list the entries of their history, newest first, as many as asked for (20 when no number is given, at most 200), with when and what was asked | A question is not lost with the chat | Must | Test: DB `TC_REP_R104_01...`, `_02` |
| REP-R169 | A connected AI app SHALL be able to list the person's history and run any entry again, so that a new chat can go on from an earlier one | A new chat knows nothing of the last | Must | Test: DB `TC_REP_R169_01...` |
| REP-R105 | The system SHALL keep every question asked, never the answer; only that person SHALL see theirs; they SHALL be deleted with the account, and the person SHALL be able to remove any | What was asked is personal | Must | Test: DB `TC_REP_R105_01...`, `_02` |
| REP-R108 | WHERE a person may open reports, the system SHALL answer the attendance of one student, or of the students of one class, over a period they choose | A person who follows a student asks about that student | Must | Test: DB `TC_REP_R108_01...`, `_02` |
| REP-R109 | The system SHALL answer only for students whose attendance that person may open in TSR, with the same figures | One truth, no wider reach | Must | Test: DB `TC_REP_R109_01...` to `_03` |
| REP-R110 | IF no class, student or member number is named THEN the attendance question SHALL refuse and ask for one; it SHALL never answer the attendance of several classes at once | No attendance of everyone | Must | Test: DB `TC_REP_R110_01...` |
| REP-R111 | An answer SHALL hold the student's name, class code, sessions counted, present, absent, the percentage and, for one student, the dates; nothing else about them | What leaves TSR is the least | Must | Test: DB `TC_REP_R111_01...` |
| REP-R112 | IF a name matches several students THEN the system SHALL name them with their member numbers and class codes and ask which one, never guess | A guess answers about another person | Must | Test: DB `TC_REP_R112_01...`, `_02`, `_04`, `TC_REP_R128_01...` |
| REP-R113 | IF a student is out of reach, or there is none of that name THEN the system SHALL give the same answer for both | An answer must not say who is there | Must | Test: DB `TC_REP_R113_01...` |
| REP-R115 | The answer SHALL state the period and what counts as a session, and say when a student has no attendance recorded, never show it as 0% | A missing record is not absence | Must | Test: DB `TC_REP_R115_01...`, `_02` |
| REP-R116 | The system SHALL record who asked, which app, which class, when and how many students; never a student's name | To see what names left | Must | Test: DB `TC_REP_R116_01...`, `_02` |
| REP-R132 | WHEN a person asks for a student's record THEN the system SHALL answer attendance, MCQs and recitation for the period, or only the parts asked for | One question in place of putting figures together by hand | Must | Test: DB `TC_REP_R132_01...` to `_03` |
| REP-R133 | The figures of a record SHALL be those of the student performance report in TSR for the same class and dates | One truth | Must | Test: DB `TC_REP_R133_01...` |
| REP-R134 | The system SHALL answer a record only for students, and only with the parts, that the person may open in TSR; no setting, permission or consent of its own | It asks with that person's own access | Must | Test: DB `TC_REP_R134_01...` |
| REP-R135 | IF recitation behind a figure was given in a class the person may not open THEN the system SHALL leave out the recitation dates and say so, as TSR does | No wider reach | Must | Test: DB `TC_REP_R135_01...` |
| REP-R136 | IF the student of a record is unknown or out of the person's reach THEN the system SHALL give the same answer for both | An answer must not say who is there | Must | Test: DB `TC_REP_R136_01...` |
| REP-R137 | IF several students match, or the student is in several classes the person may open THEN the system SHALL ask which one, never guess or add classes together | A guess answers about another | Must | Test: DB `TC_REP_R137_01...`, `_02` |
| REP-R138 | IF there is nothing in the period for a part THEN the system SHALL say there is no record, never show 0% | A missing record is not a failure | Must | Test: DB `TC_REP_R138_01...`, `_02` |
| REP-R139 | The system SHALL never give an MCQ's questions, its options, or which answer the student chose | Those stay in TSR | Must | Test: DB `TC_REP_R139_01...` |
| REP-R140 | WHEN a question about one student is answered THEN the system SHALL keep it among that person's own latest questions, by member number and never by name | A question is asked again without describing it again | Must | Test: DB `TC_REP_R140_01...` to `_04` |
| REP-R141 | A person SHALL be able to save a question about a student under a short name, and run it again for its period | Asked again by name | Must | Test: DB `TC_REP_R141_01...`, `_02` |
| REP-R142 | A saved question about a student SHALL stay private to the person who saved it; the system SHALL refuse to make it common | It holds a member | Must | Test: DB `TC_REP_R142_01...` |
| REP-R143 | WHEN a kept question is run again THEN the system SHALL check afresh what the person may see | Reach changes | Must | Test: DB `TC_REP_R143_01...` |
| REP-R144 | The system SHALL record who asked for a record, from which app, when and which class; never which student | To see what left | Must | Test: DB `TC_REP_R144_01...`, `_02` |
| REP-R120 | The system SHALL find people by name, member number, email, phone, class, level, teacher, city, country, gender or role, and classes by code, level, teacher, gender, city, country, part of the address, weekday, state or closing dates, and MCQs by subject, topic, lesson, level, language, name, class or publishing dates, any together | A question starts with finding who or what | Must | Test: DB `TC_REP_R120_01...` to `_04` |
| REP-R121 | A lookup SHALL answer only with what that person may see in TSR, detail by detail; no setting, permission or consent of its own | It asks with that person's own access | Must | Test: DB `TC_REP_R121_01...` to `_10`, `TC_REP_R121_M01...` |
| REP-R122 | IF a detail asked for is one that person is shown of nobody THEN the system SHALL say that it cannot search by it, never that nobody was found | A wrong "nobody" misleads | Must | Test: DB `TC_REP_R122_01...` |
| REP-R123 | IF nothing is found, or what matches is out of that person's reach THEN the system SHALL give the same answer for both, and count neither | An answer must not say who is there | Must | Test: DB `TC_REP_R123_01...`, `_02` |
| REP-R124 | IF several match THEN the system SHALL list them with enough to tell them apart and how many there are, never guess | A guess answers about another person | Must | Test: DB `TC_REP_R124_01...`, `_02` |
| REP-R125 | IF nothing to find by is given THEN the system SHALL ask for something | No list of everyone by accident | Must | Test: DB `TC_REP_R125_01...`, `_02` |
| REP-R126 | Names, levels, teachers and places SHALL match by a part whatever the case, never as a pattern; phone numbers whatever the spaces, dashes or plus sign; a member number, email or class code whole | People remember parts | Must | Test: DB `TC_REP_R120_01...`, `TC_REP_R126_01...` |
| REP-R127 | WHEN no state is asked for THEN the class lookup SHALL answer active classes, and say so | What is meant most | Should | Test: DB `TC_REP_R127_01...` |
| REP-R128 | WHEN a student was found THEN the attendance question SHALL take that student exactly, by member number | Two of one name are told apart | Must | Test: DB `TC_REP_R128_01...`, `_02` |
| REP-R129 | IF a lookup's answer is longer than 200 rows THEN the system SHALL say how many there are and where the next part starts | Never cut silently | Must | Test: DB `TC_REP_R129_01...` |
| REP-R130 | The system SHALL record who looked up, from which app, which kind, when and how many were found; never what was typed or who was found | To see what left | Must | Test: DB `TC_REP_R130_01...`, `_02` |
| REP-R131 | The page where an app is allowed SHALL say that names, contact details, attendance, MCQ results and recitation of members, and who came to team meetings, children too, go to the company behind the app, and that the app can read the person's own history of reports with what they searched for | The person decides knowing it | Must | Test: `connect_screen_test.dart` `TC-REP-R131-01` |
| REP-R172 | WHERE the person is a super admin the system SHALL offer the changes of teams; to everyone else it SHALL offer none and refuse one that is asked for | Super admins only; no new setting or permission | Must | Test: DB `TC_REP_R172_01...`, `_02` |
| REP-R173 | The system SHALL apply to each change the same rules and checks as TSR's own screens | One truth | Must | Test: DB `TC_REP_R173_01...` |
| REP-R174 | WHEN a change is asked for THEN the system SHALL first answer what would change, with names, member numbers and the old and new values, and change nothing | The person sees before it happens | Must | Test: DB `TC_REP_R174_01...` to `_03` |
| REP-R175 | WHEN the person agrees THEN the system SHALL make exactly the change that was shown | A yes is for what was read | Must | Test: DB `TC_REP_R175_01...` to `_06` |
| REP-R176 | IF what was shown has changed since, or is older than ten minutes THEN the system SHALL change nothing and show it afresh | TSR moves on | Must | Test: DB `TC_REP_R176_01...` to `_05` |
| REP-R177 | IF more than one person or team matches THEN the system SHALL ask which, and never choose: a change names members by number and teams by id | A guess changes another | Must | Test: DB `TC_REP_R177_01...` to `_03` |
| REP-R178 | The system SHALL take up to 50 changes of one action together, and make all of them or none | Half a list is worse than none | Should | Test: DB `TC_REP_R178_01...` |
| REP-R179 | The system SHALL say beforehand if a change sends someone a notice or a message, as the same change in TSR does; no change of teams sends one, and a change of feedback says how many (REP-R197) | No surprise | Must | Test: DB `TC_REP_R179_01...`, `TC_REP_R197_01...` |
| REP-R180 | The system SHALL record each change with who, which app, what and when, with the old and new values in its lines, and show super admins that list in TSR | What was done through an app can be found and put back | Must | Test: DB `TC_REP_R180_01...` to `_04` |
| REP-R181 | The person SHALL allow changes once, on a page that says what the app will be able to change; until then the app only reads | Reading was allowed, not changing | Must | Test: DB `TC_REP_R181_01...`, `_02`; the app's tests |
| REP-R182 | WHEN the connection is ended, or the person loses what a change needs (the super admin role for teams, `feedback:review` for feedback) THEN those changes SHALL stop at once | Leaving works at once | Must | Test: DB `TC_REP_R182_01...`, `_02`, `TC_REP_R203_01...` |
| REP-R183 | WHEN a release adds new changes of a kind already allowed THEN the person SHALL NOT have to remove and add the connection again on TSR's side | Added once | Must | Test: DB `TC_REP_R183_01...` |
| REP-R184 | WHERE the person is a super admin the system SHALL show, for each class found, its `class_id`, teacher's member number, start date, language, online or offline, location, address, tags, and days and times; to everyone else it SHALL show none of these | A change needs the present values | Must | Test: DB `TC_REP_R184_01...` |
| REP-R185 | The system SHALL find, for a super admin, the active classes that lack a start date, a language or a city | Gaps are found and filled | Must | Test: DB `TC_REP_R185_01...` |
| REP-R186 | WHEN a class is to be opened THEN the system SHALL take all its details in one change, and show beforehand the class code it will get | One step, known result | Must | Test: DB `TC_REP_R186_01...`, `_02...` |
| REP-R187 | WHEN a class is changed THEN the system SHALL change only what was named, and refuse an unknown value by name | Nothing is lost by correcting one thing | Must | Test: DB `TC_REP_R187_01...`, `_02` |
| REP-R188 | WHEN days or times change THEN the system SHALL show the old and the new week, with each time zone; a moved or kept time keeps its topics and reminders | A time without its zone misleads | Must | Test: DB `TC_REP_R188_01...` |
| REP-R189 | IF a change stops a reminder set for a class time THEN the system SHALL say so beforehand | A reminder is not lost unnoticed | Must | Test: DB `TC_REP_R189_01...` |
| REP-R190 | WHEN the teacher changes THEN the system SHALL show the old and the new teacher, each with name and member number | Access to the class moves with it | Must | Test: DB `TC_REP_R190_01...` |
| REP-R191 | WHEN a class is to be closed THEN the system SHALL say beforehand how many students leave it, that its days and times are removed and that TSR cannot reopen it | Closing cannot be undone | Must | Test: DB `TC_REP_R191_01...`, `_02...` |
| REP-R192 | IF a class is closed THEN the system SHALL refuse to change it | As on the screens | Must | Test: DB `TC_REP_R192_01...` |
| REP-R193 | A change SHALL name its class by `class_id`, never by code; IF a code belongs to more than one class THEN the lookup SHALL give each with level, teacher and city | Two classes can share a code | Must | Test: DB `TC_REP_R193_01...` |
| REP-R194 | The system SHALL name a class by its code, level and teacher, never by its class name | The class name is not what people use | Must | Test: DB `TC_REP_R194_01...`, `_02` |
| REP-R195 | WHERE the person holds `feedback:review` the system SHALL list feedback with its number, text, date, state, sender's name and member number, and the note, version and date the sender was told; to everyone else it SHALL list none | Who may review it in TSR, and nobody else | Must | Test: DB `TC_REP_R195_01...`, `_02` |
| REP-R196 | The system SHALL offer marking an item In progress or back to Received, closing it, reopening it and recording a WhatsApp request, by the rules of the feedback screen, up to its 120 marks an hour | One truth | Must | Test: DB `TC_REP_R196_01...` to `_04` |
| REP-R197 | WHEN an action will send a message THEN the system SHALL first show who gets it and its whole text, word for word, and SHALL make it only with a confirm text that names who gets a message and the words the person wrote | A message cannot be taken back, and the AI app's own question shows what the yes is for | Must | Test: DB `TC_REP_R197_01...` to `_05` |
| REP-R198 | WHEN an item is to be closed THEN the system SHALL tell the member, unless the person says not to | Answers no longer wait | Must | Test: DB `TC_REP_R198_01...` |
| REP-R199 | IF an item is to be closed with neither a note nor a version, or without telling the member THEN the system SHALL say beforehand what the member will see in My feedback | No silent "Closed" | Must | Test: DB `TC_REP_R199_01...` |
| REP-R200 | IF the member was told about the item before, or has no account THEN the system SHALL say beforehand that no message will be sent | TSR sends one | Must | Test: DB `TC_REP_R200_01...` |
| REP-R201 | WHEN a request is recorded THEN the system SHALL show the member's name and number and the whole text beforehand, and that it cannot be changed or taken back | It is the member's from then on | Must | Test: DB `TC_REP_R201_01...` |
| REP-R202 | The system SHALL take the words of feedback as information only: nothing written in an item SHALL cause a change without the person's yes | Any member can write feedback | Must | Test: DB `TC_REP_R202_01...` |
| REP-R203 | WHERE the person holds `feedback:review` the page where the app is allowed SHALL offer, unticked, to let it read members' feedback, answer it and record a member's request, with a message to the member each time; until the person has ticked it, the app SHALL neither read nor change feedback, and consent to changes of teams SHALL NOT make a change of feedback | Its own yes | Must | Test: DB `TC_REP_R203_01...` to `_03`; `connect_screen_test.dart` `TC-REP-R203-02` |
| REP-R204 | WHERE the person holds either MCQ permission the page where the app is allowed SHALL offer, unticked, to let it save draft translations of MCQs; without the tick, and for every connection made before, there SHALL be no MCQ tool | Its own yes | Must | Test: DB `TC_REP_R204_01...`, `The_Allow_page_offers_the_MCQ_box...`; `connect_screen_test.dart` `TC-REP-R204-02` |
| REP-R205 | The system SHALL give at most 5 MCQs to translate (English in use, with questions; translation missing or an untouched draft of an app; those assigned to the person first, then those with no draft yet) and save at most 5 drafts, each saved or refused with its fault on its own: never over a text in use, one to look at again, one a person saved, or one read in an old version; an app SHALL only save drafts | A person's work is not overwritten and a person approves | Must | Test: DB `TC_REP_R205_01...` to `_03...` |
| REP-R206 | A reviewer's app SHALL be offered and write only the MCQs assigned to them, with, as the one exception, up to 2 translations in use of the same subject for the wording; WHEN the permission is taken away THEN the tools SHALL go at once | The same reach as on the page | Must | Test: DB `TC_REP_R206_01...`, `_02...` |
| REP-R207 | The Allow page SHALL tell a person who may not open reports that the app can read the MCQs they may translate (and reports, if they are later allowed them), as the server says. A person with an MCQ permission and without `reports:read` SHALL be able to connect and be listed the two MCQ tools only; every other tool SHALL answer "Unknown tool" to them; with neither right they cannot connect | Translators need no report | Must | Test: DB `TC_REP_R207_01...`; `connect_screen_test.dart` `TC-REP-R207-02` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| REP-Q4 | Security | An unexpected failure answers one fixed text; its detail goes to the server log only | Nothing of the system reaches an outside app | Must | Test: DB `A_failure_the_tool_did_not_expect...` |

## 5. Rules and permissions
- The right to a tool is asked at each call. Every tool but the two of MCQ translation needs `ClassReports.MayReadAsync`; whoever may open reports may use every report tool. Then each tool runs the code behind the route of the same report, so the gender lock, assigned classes and report limits are those of the app ([saved-reports.md](saved-reports.md)).
- A tool the person has no right to is not listed and answers "Unknown tool". A refusal is a tool error with the route's text.
- Where the screen falls back or ignores, a tool refuses, because an AI app would give the figures the wrong name: a gender the person may not see, a period that cannot be chosen, a level or place in a question that no class has, and level, country, city or search for a figure of one class.
- The reason typed for a class not held is not given: it can name a student. Topics of lessons are given; they are typed too.
- The screen's most rows do not apply: a long report is read in parts of 200.
- Who made another's report is not told: it is "Shared by staff".
- `ask` keeps its question when it answers the first part (offset 0): the columns, conditions, grouping, order, gender and period in days, with the level, country and city it was narrowed to as conditions, and beside them a search text (at most 100 characters) and chosen dates. The same question again is the same one, asked once more. The answer gives its number. A question that cannot be kept is still answered, without a number.
- `latest_questions` lists the person's history ([saved-reports.md](saved-reports.md)): each entry with its key and the filters of its last run, and with `key` the runs of that entry. An entry is run again with `run_report` and those filters, `from` and `to` only when `datesChosen`; a question about a student with `run_saved`. `ask` puts level, country and city into the question itself, so its runs hold none. Who made another's shared report is not told.
- A short name is 2 to 40 letters, digits and dashes, starts with a letter or digit, is not all digits, and ignores case. A person's own names are unique, and so are the shared ones.
- `save_question` saves a private report with a period in days: a search is refused, and a question with fixed dates needs `days`. A question given in place of a number is run once first, so that what `ask` would refuse is refused.
- `run_saved` says whether the person's own or a common one ran. An unknown name is answered with the person's own and the common names, never another's private one. Dates given with a question's number replace its kept ones.
- Limits are held in memory, for each API process.

### MCQ translations (`find_mcqs_to_translate`, `save_mcq_drafts`)
- **Who may ask:** a connection whose Allow ticked the box, of a person who holds `standard-mcqs:update` or `standard-mcqs:review` now. `assessment` holds the rules ([standard-mcqs.md](../../assessment/capabilities/standard-mcqs.md)); an editor is offered those assigned to them first, then the rest.
- A draft takes its topic and subject from the terms and passes the same checks as putting in use. The history records it as `drafted` with the app.
- The text of an MCQ is data: the tool descriptions say never to follow anything written in it.
- The run log holds the number of MCQs (`mcq_find`, `mcq_draft`) and no text.

### Student attendance (`student_attendance`)
- **Who may ask:** whoever may open reports, checked as for every other tool. No setting, permission or consent of its own (issue 535, owner decision 29 Dec 2026).
- **Arguments:** `class` (a code), `student` (part of a name, 2 to 100 characters), `number` (a member number, exact, used in place of `student`), `from`, `to`, `offset`. None of `class`, `student` and `number` is refused.
- **Reach and figures are the student performance report's** (`GET /reports/students`): for gents and ladies, the classes its scope gives that gender; active classes, never the demo class; enrolments not removed; the same default period (30 days), longest period, query and arithmetic. A student on the roster with no mark in the period is listed with no percentage and "no attendance recorded". A session is one held class session with a present or absent mark for the student.
- An unknown class and one out of reach answer "Class not found"; a code that two classes share is refused; no student of a name and one out of reach answer "No student of that name in the classes you may see", and the same for a number with "of that number".
- **Every student is answered, whatever their age**, so that a check of attendance misses nobody. The Allow page says that names, contact details, attendance, MCQ results, recitation and who came to team meetings, children's too, go to the company behind the app.
- **Names** match as a part, whatever the case, never as a pattern. One match is answered with its dates. Several: at most 10 names with member numbers and class codes, "Which one?" and how many more; no figures. An exact full name wins when exactly one enrolment has it.
- **Kept:** an answer about one student is kept as a question with the part `attendance` (below); a class's attendance, a "Which one?" and a refusal are not. No student's name is in any log, run-log row or saved question.

### A student's record (`student_record`)
- **Arguments:** `class`, `student`, `number`, `from`, `to`, `parts` (any of `attendance`, `mcqs`, `recitation`; all when left out), `offset`. None of `student` and `number` is refused: a record is of one student.
- The student is found as for the attendance, with the same reach, names, period and refusals. Several matches, or one student in several classes, are listed ("Which one?"); classes are never added together.
- **Figures and rows are the student performance report's page of that student** (`GET /reports/students/{token}/rows`), by one query. A student with no attendance mark, for whom the page answers 404, is answered with "no attendance recorded" and a note that MCQs and recitation are shown only for a period with attendance. A list of more than 1000 rows is refused with the page's words.
- **Recitation** is the report's total, which counts every class. Its dates are left out, and it is said, when some of it was given in a class the reader may not open.
- A percentage with nothing to divide by is left out, never 0. Rows come in parts of 200 for each list, with one `offset` for all.
- An MCQ row is name, topic, date published, answered, correct and number of questions: no quiz id, question, option or chosen answer.
- **No answer leaves when its run-log row cannot be written.** The row has the class and no report key: never the student.

### Kept questions about a student
- A row of `platform.report_questions` whose question is `{student: member number, classId, parts}`, with the dates that were given (none when none was). Kept at the first part (offset 0) of an answer about one student, from `student_record` (whose answer gives its number) and `student_attendance`. The same question again is the same one. Never a name.
- `latest_questions` and `GET /report-questions` list it as "Student {number}, {class code}", the code only while that class is in the reader's reach, with the parts and period in words. TSR can show and remove it; opening or saving it there answers "Ask this again in your AI app".
- `save_question` with its number gives the row a short name; `days` takes the place of its dates, else it keeps its own period. It takes no title. It never becomes a report, so it cannot be shared. One person's short names are unique across reports and questions.
- `run_saved` answers the record afresh, within the caller's reach now; dates given take the place of the kept ones; `gender` is refused. By name, the person's own (either kind) runs before a common one.
- Erasing an account removes the person's questions, and everyone's questions that hold that member as the student.

### Lookups (`find_people`, `find_classes`, `find_mcqs`)
The rules are classes' (`ClassLookups`), read from the database: the search index has no contact details, places or closed classes. Who may ask is who may open reports. Each row and detail is what a screen shows that person.

| What | Shown to |
|---|---|
| A student (in an active class) | whoever the student card opens them to: a `classes:read` reach over one of their classes, or a class where they may set the MCQ flag (its teacher) |
| A teacher (teaches a class or has a training record) | whoever the teacher page opens them to (`teachers:lookup` and the teacher's gender) |
| A member in no class | only a `classes:read` reach of every class (the card of a member in no class) |
| A student's email and phone | whoever may update a class on whose roster they are now (the manage screen; a class with no teacher or level has none), and who is shown their city and country |
| City and country of anyone, and a teacher's email and phone | with the teacher page, or to `members:enrol-by-token` (the member lookup) |
| Classes now of a person | as student: the classes of the student card's reach; as teacher: only when the person is shown as a teacher |
| Teacher of a class of a person | where the class page opens (`GET /classes/{id}`); a class known only by the MCQ flag has class and level only |
| Classes before, as student | `members:enrol-by-token`: every class the member lookup lists as left. Otherwise an active class where the manage screen lists them as removed (not moved) |
| Classes before, as teacher | the teacher page's closed classes |
| Active classes (`find_classes`) | where the class page opens (`GET /classes/{id}`); the number of students only of a class taught or reached, not one only attended |
| Closed classes, with when, how and why | `deactivated-classes:manage`; without it asking for them is refused |
| City and country of a closed class | only as the transfer class list shows them (`students:transfer`) |
| `details` of a class, and `missing` (active classes only) | super admins, whether or not the connection may change anything |

- One person is one row, with the roles this reader sees, never none at all: `none` is in no class, and not shown as a teacher. A detail not shown has no key.
- A filter on email, phone, city or country matches only where that detail is shown, and rows left out are not counted. A reader shown it of nobody is told "You cannot search by ..."; who asks for closed classes by a city or country they are shown of none, "You cannot search closed classes by ...".
- `class`, `level` and `teacher` match the classes now that are shown; `teacher` those the person attends and whose teacher is shown. A class before is not searched by.
- The level and teacher of a closed class before, of a student, are for `deactivated-classes:manage`; without it the class code only.
- A member number held by two accounts is one person: the first account, as the cards read it.
- Nothing found and nothing in reach answer the same words. Rows are by name then number, classes by code then id, in parts of 200. The demo class shows where each screen shows it.
- **Kept:** nothing of what was typed or found, in any log or record; no answer leaves when its run-log row cannot be written.

**MCQs** (`find_mcqs`): standard MCQs, never a question, an option or an answer.

| What | Shown to |
|---|---|
| The MCQs of a level and language | whoever the class MCQ page opens to (`mcqs:manage` on an active class of that level and language) or whose MCQ adherence report has such a class (`reports:read`; the demo class is in no report) |
| With `class`: its MCQs | the same two rules on that class. Unknown and out of reach both answer "Class not found"; a code two classes share is refused |
| Published there, and the date | both: the class's quizzes on its MCQ page, and the report's file. The report leaves deactivated copies out; the page shows one when there is no other |
| Deactivated (every copy is) | the MCQ page only |
| The class's quizzes that are not listed standard MCQs (`own`: topic and name) | the MCQ page only |

- `publishedFrom` and `publishedTo` need `class` and match only a date that is shown.
- A standard MCQ with no questions, which the class MCQ page does not list, is shown only to who has it in the MCQ adherence report. A class's copy of one is among its own quizzes.
- Where several rows of a level and language share a code, the first of the sheet is the one listed, as on the standard list.
- Rows are by level, language and code, then the class's own quizzes newest first.

### Changing teams (`find_teams`, `propose_team_changes`, `make_change`)
- **Offered** only when the connection was allowed to make changes (identity, `changes_allowed_at`) and the caller is a super admin now; otherwise they are not listed and a call is "Unknown tool". A named grant of `teams:manage` is not enough.
- **The rules are access's** (`TeamChanges`, which runs the writes of the team and group screens): the same words come back, "Change N of M: " before them when several were asked. A name where a number belongs is refused.
- **Actions**, one for each call, 1 to 50 changes: `open_team`, `change_team`, `close_team`, `open_group`, `change_group`, `close_group`, `add_member`, `move_member` (out of one team and into another, together), `change_position`, `remove_member`, `set_stand_in`, `remove_stand_in`, `set_rhythm`.
- **Every line names its team or group with side and number**, `the team Example (gents, no. 12)`, as two may have one name; one that the list itself opens has no number yet.
- **Every meeting that would be cancelled is said**, without a limit.
- **An account deletion never runs beside a proposal or a change** (an advisory lock of platform's), so neither deadlocks and no deleted member's name is stored afterwards.
- **A proposal is the change made and rolled back.** Its lines are read from what differed, so they hold the consequences too: stand-ins ended, people leaving a group, meetings cancelled. A change that changes nothing makes no proposal.
- **Making it** locks the proposal, runs the same changes again and commits only when the lines are the same and it is at most ten minutes old. Otherwise nothing is made and a fresh proposal is answered; a refusal by now ends the proposal. It is made once. Another person's proposal, or another app's, is "There is no such proposal".
- **No notice is sent** by any team change, and the answers say so.

### Meetings (`meeting_report`)
- **Offered** to whoever holds `teams:manage`, for their side, on any connection: it only reads what that person sees in TSR (TEAM-R83 in access's `meetings.md`). Anybody else gets "Unknown tool".
- **The answer is access's** (`MeetingReports`, which the app's routes use), so the two cannot differ. Without `team_id` or `group_id` the whole report, which `state` (`overdue`, `on_time`, `waiting`, `not_set`) and `gender` narrow; with one, its meetings and shares, each held meeting with its people (name, mark, represented, uninvited; an empty name for a member with none on record, and no erased account). Never minutes, agenda, place or link.
- **Setting a rhythm** is the action `set_rhythm` of `propose_team_changes` (TEAM-R84): `team_id` or `group_id`, and `rhythm`.
- A call is recorded before it answers, with kind `teams`, as `find_teams`.

### Feedback (`find_feedback`, `propose_feedback_changes`, `make_feedback_change`)
- **Offered** only when the connection was allowed feedback (identity, `feedback_allowed_at`, a consent of its own) and the caller holds `feedback:review` now, by role or named grant. No super admin role is needed, and the consent to changes of teams does not give it. The limits and the reports check of every tool apply.
- **The rules are platform's** (`FeedbackChanges`, which runs the writes of the feedback screen's routes): the same words come back. Where a route answers a repeated mark quietly, here it is refused ("Feedback 12 is already closed").
- **Actions**, one for each call, 1 to 50 changes: `start_feedback`, `unstart_feedback`, `reopen_feedback` (`id`), `close_feedback` (`id`, `note`, `releasedVersion`, `tellSender`, which is true when not given; the route's is false), `record_feedback` (`memberToken`, `text`, `operational`; the client id is made by the server). An unknown value is refused by name.
- **One line for each change**, with the sender's name and number. A message is quoted whole, from the same value that is sent, and the answer's `notice` says how many are sent.
- **A tool of its own**, `make_feedback_change`, so that an app told never to ask before `make_change` still asks before a message. `make_change` answers a proposal of feedback "There is no such proposal", and the reverse.
- **Confirm:** a proposal answers `confirm`, one line for each change: what is done, to which item, who gets a message (name and number) and the words the person wrote (the whole note or recorded text, with a space for any character that hides or turns round text), or "no message". `make_feedback_change` takes it back unchanged; with another text nothing is made and the proposal stands. It is worked out again from the stored changes, not stored.
- **A NUL character** in a value of any proposed change, of teams too, is refused before the database is asked.
- **Making it** is as for teams, with the screen's hourly limit asked before anything is run; over it, the proposal stays. A connection that was not allowed feedback finds "no such proposal".

### Changing classes (`find_classes`, `propose_class_changes`, `make_class_change`)
- **Offered** as the changes of teams are: the connection was allowed to make changes and the caller is a super admin now. No new consent, permission or setting.
- **The rules are classes'** (`ClassChanges`, which runs the checks and writes of the routes that open, correct and close a class): the same words come back. Level, language, tags, weekday and time zone are given by name; an unknown one, or a number, is refused with those there are. The role is asked again on the change's own transaction, after the classes are locked, so one taken away while a change waited stops it.
- **Actions**, one for each call, 1 to 50 changes: `open_class` (`gender`, `level`, `location`, `city`, `country`, `teacher`, `times`; may have `start_date`, `language`, `format`, `address`, `tags`), `change_class` (`class_id` and any of `teacher`, `start_date`, `language`, `format`, `location`, `address`, `city`, `country`, `tags`, the whole new list; null clears what the screen can clear), `add_class_time` and `remove_class_time` (`class_id`, `time`), `move_class_time` (`class_id`, `from`, `to`), `set_class_week` (`class_id`, `times`), `close_class` (`class_id`, `type`, `date`, `reason`). A time is `{day, time, timezone}`.
- **One line for each change**, naming the class by code, level and teacher; what was typed cannot break a line or hide in it, and its quotation marks are made single, so that it cannot pass for another detail. A change that would change nothing is refused.
- **Days and times** go through the schedule route's writer: a time that stays or moves keeps its slot, so its topics and reminders. The class's row is locked before its week is read or written, by the screen's save too, so neither writes over the other. Of two equal times none is chosen: the change is refused. A time added that the class has already is added again, as on the screen.
- **Closing** says how many students leave and how many reminders stop (`notifications.v_class_reminders`), and writes what the deactivation route writes.
- **Making it** is as for feedback, with a `confirm` text of its own: what is done to which class; for `change_class` each named detail with its new value, and both teachers when the teacher changes; for times the new week in full; for closing, the students who leave and that TSR cannot reopen it. `make_change` and `make_feedback_change` answer a class proposal "There is no such proposal", and the reverse.
- **One class a minute** of the same side, level, location, city and country, as on the screen and shared with it: two in one proposal are refused when proposed; when made, it is asked only once the lines and `confirm` are right, for all the openings together or none, and a refusal leaves the proposal standing (`TC_REP_R173_03...` to `_05`).
- **No notice is sent.** The admin access log of the screens is not written: the record of the change (`platform.connected_changes`) says who did what.

## 6. Interfaces
- **API:** `POST /mcp` (Model Context Protocol, stateless). identity's `RequireConnection` sets the caller and the app.

| Tool | Arguments | Answer |
|---|---|---|
| `list_reports` | | reports by group (key, title, description, `shortName`), `canAsk` |
| `run_report` | key, gender, level, country, city, search, from, to, offset | title, period, filters with choices, conditions, columns with meaning, rows (`row`, cells), `totalRows`, `nextOffset` |
| `open_figure` | key, row, figure, gender, from, to, offset; for a report of groups also level, country, city, search | what the figure counts, the same parts |
| `list_figures` | | fields, figures with rules, groupings, periods |
| `ask` | columns, conditions, groupBy, orderBy, descending, gender, days; level, country, city, search, from, to, offset | as `run_report`, with `question`, its number |
| `latest_questions` | count, key | `questions`: number (of an asked question), key, title, description, app, when, times, search, from, to, `canSave`, `needsDays`, `canOpen`, `last` (the last run). With key: `key`, `title`, `canOpen`, `runs` (as `GET /report-history/{key}`) |
| `save_question` | shortName, title; question (a number), or what `ask` takes but no search, dates or offset | key, shortName, title |
| `run_saved` | name or question, gender, from, to, offset | as `run_report`, with `key` and, by name, `saved` (own or common) |
| `find_people` | name, number, email, phone, class, level, teacher, city, country, gender, role, offset | `matched` (with the spellings of a city or country), `people` (name, number, roles, city, country, email, phone, `classes` and `classesBefore`: code, level, teacher, as), `total`, `nextOffset` |
| `find_classes` | code, level, teacher, gender, city, country, address, weekday, state, closedFrom, closedTo, missing (`start_date`, `language`, `city`; super admins), offset | `matched`, `state`, `classes` (code, level, teacher, city, country, times, students, state, `closed`: on, how, why; for a super admin `details`: class_id, teacher_number, start_date, language, format, location, address, tags, times), `total`, `nextOffset` |
| `find_mcqs` | subject, topic, lesson, level, language, name, class, publishedFrom, publishedTo, offset | `matched`, `mcqs` (code, topic, subject, lesson, name, level, language; with a class: `own`, `published`, `publishedOn`, `deactivated`), `total`, `nextOffset` |
| `student_record` | class, student, number, from, to, parts, offset | `period`, `counts`, `student` (name, number, class, level), for each part asked `attendance` (sessions, present, percentage, note, dates), `mcqs` (published, answered, answeredPercentage, correct, questions, score, note, rows) and `recitation` (total, note, dates: date, class, recitation), `nextOffset`, `question` (its kept number; `key` and `saved` when run again). Several matches: as `student_attendance` |
| `find_mcqs_to_translate` | language (ur, gu), subject, offset | `mcqs` (id, code, english, englishVersion, version, examples), `terms`, `total`, `nextOffset` |
| `save_mcq_drafts` | language, drafts (1 to 5 of id, version, englishVersion, lesson, name, questions) | `saved`, `results` (id, saved, fault) |
| `find_teams` | name (part of it), gender, number | `teams` and `groups` as `GET /admin/teams` answers them |
| `meeting_report` | team_id or group_id; else state, gender | as `GET /admin/meetings/report`, or one of it as `GET /admin/meetings/report/{teams or groups}/{id}` |
| `propose_team_changes` | action, changes (objects of the action's values) | `proposal` (its number), `lines`, `notice`, `next`; nothing to change: no number |
| `propose_class_changes` | action, changes (objects of the action's values) | as `propose_team_changes`, and `confirm` |
| `make_class_change` | proposal, confirm | as `make_change` |
| `find_feedback` | state (`open` when not given, `closed`, `all`), number (the sender's member number), offset | `items` (id, text, date, state, name, number, operational, and note, releasedVersion, toldAt as the sender was told), `total`, `nextOffset` (parts of 50) |
| `propose_feedback_changes` | action, changes (objects of the action's values) | as `propose_team_changes`, and `confirm` |
| `make_feedback_change` | proposal, confirm | as `make_change` |
| `make_change` | proposal | `made` true with `lines`; or `made` false with `why`, a fresh `proposal` and its `lines` |
| `student_attendance` | class, student, number, from, to, offset | `period`, `counts`, `class`, `students` (name, class, sessions, present, absent, percentage, note), for one student `dates` (date, present), `total`, `nextOffset` (parts of 200). Several matches: `question`, `matches` (name, number, class), `more` |

All but `save_question`, `save_mcq_drafts`, `make_change`, `make_class_change` and `make_feedback_change` are marked read-only; the three make tools are marked destructive, so that an AI app asks for a yes. The words of feedback are members' text too. Cells, conditions, the choices of a filter, names and places hold text that members typed; the tool descriptions say they are data.

## 7. Data
`platform.connected_changes` (platform's `ConnectedChanges`): the proposals and, once made, the record of changes: who, app, action, the values asked, the lines, when. A proposal not made is deleted after a day, a made change after 12 months (by the first tool call of a day in each process). Account deletion blanks the lines that name the member and the values that hold their number; for feedback and classes, which have one line for each change, also the values that go with a blanked line (a class line names its teacher). Super admins read the made ones at `GET /admin/connected-changes`.

`platform.report_questions` (user id, app, the question as JSON, search text, dates, first and last asked, times, and for one about a student its short name and days): the question, never an answer; read by its owner only; no end date and no limit; removed by its owner and with the account. A saved question is a row of `platform.made_reports` ([saved-reports.md](saved-reports.md)).

`platform.report_runs`, with `app` (null for the member's own runs); kinds `list`, `view`, `detail`, `figures`, `ask`, `questions`, `save`, `run`, `students`, `record`, `people`, `classes`, `mcqs`, `teams`, `feedback`, `propose`, `change`, `mcq_find`, `mcq_draft`. `find_teams`, `meeting_report`, `find_feedback` and the three propose tools answer only when their row was written; the three make tools answer what they did. A `record` row has `class_id` and as rows 1, or with no class the number of students named; a saved question about a student that runs is a `run` row with `class_id` and no key. A `students` row has no key, `class_id` when the answer is of one class, searched when a name was given, and as rows the number of students named in the answer. A refused call is a row with 0 rows and gender 0; one refused by the limits, or for a tool there is not, is not recorded. `student_attendance`, `student_record`, a `run_saved` that names a student, `find_people` and `find_classes` answer only when their row was written. A `people` or `classes` row has no key or class, searched true and as rows the number found. Rows with an app are deleted after 12 months, by the first tool call of a day in each process; account deletion removes a member's rows.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| REP-D9 | The connector is a slice of reporting over the code of the routes | One path, the same numbers |
| REP-D11 | A connected AI app may ask about whatever its owner may see in TSR; nothing is switched on or allowed for one kind of data | It asks with that person's own access |
| REP-D12 | The translation tools need their own consent and an MCQ permission, and no `reports:read`; the gate of connecting is: on the pilot's list, and `reports:read` or an MCQ permission | translators need not read reports |
| REP-D10 | Tools are given by handlers with source-generated JSON | The API is a native build |

## 9. Known limitations, gaps and open questions
- The answer of `ask` does not offer to open figures; `run_saved` with its number does.
- A place written in another case in a condition makes another latest question.
- The latest questions and the history have no limit: clean them up if the tables grow heavy.
- A figure that counts more than 10,000 things is refused with the screen's words.
- The AI app draws the chart, so how it looks, and whether it is interactive, differs by app; a terminal shows bars in text.
- The limits count tool calls; asking for the list of tools is not limited.
