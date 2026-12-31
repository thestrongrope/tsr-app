# reporting: glossary

| Word | Meaning |
|---|---|
| Saved report | A report held as a definition: its columns, figures, order and filters. |
| Definition | That description, as data. It has a key and a version. |
| Source | The data a domain publishes for one report, already limited to what the reader may see: the classes in reach, those listed, and the items behind them. |
| Run | One answer of a saved report: on screen (`view`), the rows behind a figure (`detail`) or a file (`xlsx`, `pdf`). |
| Figure | A column that counts, divides or words what a report found. It has a rule, one sentence. |
| Rows behind a figure | Exactly the items (dates, weeks, sessions or MCQs) a figure of one class counts. |
| Filters | What may differ between two runs: gender, level, class search, country, city and, where allowed, the period. |
| Period | The days a report covers: the last completed week (fixed) or the last 28 days (choosable). |
| Weekly check | The six reports a coordinator goes through each week. |
| Late form | A class form filled more than 3 days after the class's date. |
| Scope note | "Only the classes you may see": says a total is not the whole of TSR. |
| Opening | A reader pressing "Open WhatsApp" for one class's teacher. Recorded (`platform.report_messages`); never called "sent". |
| Run log (usage record) | Who ran what and when (`platform.report_runs`), and through which AI app; never the search text or the rows. |
| Connector | The way in for a member's own AI app (`/mcp`): it lists, runs and asks, and saves a question for that member; it changes and removes nothing. |
| Saved question | A made report with a short name, run by that name. A common one is shared. |
| Short name | What a person calls a saved question: letters, digits and dashes, case ignored. |
| Latest question | A question a member asked through an AI app (`platform.report_questions`): what was asked, never the answer. |
| History | A person's own list of the reports and questions they ran (`platform.report_history`), in TSR or through an AI app; only they see it. |
| Entry | One report key of the history, with all its runs. |
| Usual period | The period a report takes when no dates are chosen; run again, it is counted from that day. |

For MCQ adherence (per class): **Expected** every standard MCQ of the class's level and language; **Conducted** published; **Pending** copied, not published; **Skipped** no active copy;
**Adherence %** Conducted as a percentage of Expected, one decimal.
