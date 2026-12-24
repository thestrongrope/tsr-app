# Standard MCQs in the admin reports

Owner domain: `classes` · Status: live

## 1. Purpose
The four admin reports that count MCQs count the standard MCQs of the syllabus a class conducted, not every MCQ it published, so the figures show whether classes follow the syllabus (issue 371, the owner's decision of 19 Dec 2026).

## 2. Actors and scope
- **Actors:** the readers of each report (its own permission; unchanged).
- **In scope:** MCQ Summary (`/reports/mcq-summary`, `/{class_id}`, `/download-all`, `/{class_id}/download`), Students (`/reports/students`, `/download`), Student Matrix (`/reports/student-matrix`, `/download`), TSR at a Glance (`/reports/tsr`, `/download`).
- **Out of scope:** a class's student performance, a member's and a child's performance, Home's pending MCQs (they count every MCQ of the class); Pending Work and MCQ Adherence (built on standard MCQs, one row per standard MCQ per class).

Words: *a standard MCQ of a class* (a class's copy of a standard MCQ: the quiz carries the standard MCQ's code); *live* (not deactivated); *a counted MCQ* (a live standard MCQ of the class published in the report's range or window).

## 3. Requirements (current behaviour)
Tests: **DB** = `db/tests/TestReports2Tests.cs`, `ReportsB5bTests.cs`, `StudentMatrixTests.cs`; **Hurl** = `domains/classes/spec/tests/report-mcq-summary*.hurl`, `report-students*.hurl`, `report-student-matrix*.hurl`, `report-tsr*.hurl`.

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| STDMCQ-R1 | The MCQ Summary SHALL take its MCQ count, each topic's maximum, and each student's attempted, pending and correct figures from counted MCQs only | Must | Test: DB `TC_STDMCQ_R1_01`; Hurl |
| STDMCQ-R2 | IF a class published no counted MCQ in the range THEN the MCQ Summary SHALL NOT list it, even when it published other MCQs | Must | Test: DB `TC_STDMCQ_R1_01` |
| STDMCQ-R3 | The Students report SHALL take total MCQs, MCQs attempted and MCQ performance, and so the TSR score, from counted MCQs only | Must | Test: DB `TC_STDMCQ_R3_01`; Hurl |
| STDMCQ-R4 | The Student Matrix SHALL take MCQs attempted % and MCQ score % from counted MCQs only | Must | Test: DB `TC_STDMCQ_R4_01`; Hurl |
| STDMCQ-R5 | TSR at a Glance SHALL count a class as having set an MCQ, and give its last MCQ time, from counted MCQs only | Must | Test: DB `TC_STDMCQ_R5_01`; Hurl |
| STDMCQ-R6 | IF an MCQ is not a standard MCQ, or is deactivated, THEN none of the four reports SHALL count it or a student's answers to it | Must | Test: DB `TC_STDMCQ_R1_01`, `R3_01`, `R4_01`, `R5_01` |
| STDMCQ-R7 | WHERE a class holds two live copies of one standard MCQ, each copy SHALL count | Could | Test: DB `TC_STDMCQ_R7_01` |
| STDMCQ-R8 | The system SHALL keep the shape of every answer and file of the four reports | Must | Test: Hurl; the reports' existing DB tests |
| STDMCQ-R9 | The system SHALL leave the screens and reports out of scope as they are | Must | Test: their existing DB and Hurl tests |

## 4. Data
`assessment.v_quizzes.mcq_code` and `assessment.v_quiz_results.mcq_code`, `.deactivated_at` (migration `StandardMcqColumns`); the reports read assessment through these views only.

## 5. Decisions in force
| ID | Decision | Why |
|---|---|---|
| STDMCQ-D1 | A quiz with a code counts as standard even when that standard MCQ was later deleted or belongs to another level | the copy was conducted; Adherence, not these reports, checks the syllabus of the level |
| STDMCQ-D2 | Two live copies of one standard MCQ in a class are two MCQs | 2 such pairs in 5137 MCQs (Dec 2026); collapsing needs a rule for whose answers count |
| STDMCQ-D3 | These four reports no longer match PHP's figures | PHP stopped at the cut-over of 13 Dec 2026 |
