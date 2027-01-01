# Student performance

Owner domain: `classes` · Status: live

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
A coordinator or admin sees how each student in reach is doing over a period: attendance, MCQs, recitation and the TSR score. The period can cover a student's whole time with TSR (issue 434).

## 2. Actors and scope
- **Actors:** anyone with `reports:read` for the gender.
- **In scope:** the period and what it counts. The class's own Student Performance page (section 3, PERFSORT). The rows behind a figure: `figures-open-rows.md`. Which MCQs count: `standard-mcqs-in-reports.md`.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| PERF-R1 | The report and its shared file SHALL accept a period of up to ten years (ten times 366 days), and count every day of it | Must | Test: DB `TC_PERF_R1_01`; Unit `ReportDates.Tests.cs`; App `student_performance_screen_test.dart` (`TC-PERF-R1-03`); Hurl `report-students-new-api.hurl` |
| PERF-R2 | WHEN a person opens the rows behind a figure THEN the system SHALL show every row counted in the period, or refuse (FIG-Q1), never a part | Must | Test: DB `TC_PERF_R1_01`; App `student_rows_screen_test.dart` (`TC-PERF-R2-02`) |
| PERF-R3 | IF a period cannot be answered THEN the system SHALL say why and what to change | Must | Test: DB `TC_FIG_R6_02`, `TC_FIG_R1_03`; App `student_performance_screen_test.dart` |
| PERF-R4 | The system SHALL list only students of classes in the caller's reach, whatever the period | Must | Test: DB `TC_PERF_R4_01` |

The class's own page, opened from the class, has a tab each for attendance, MCQ and recitation (test: App `class_student_figures_test.dart`; Patrol `reviewer_class_figures_sorted_test.dart`):

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| PERFSORT-R1 | The Attendance tab SHALL list students by attendance percentage, highest first | Must | Test |
| PERFSORT-R2 | The MCQ tab SHALL list students by the marks of all their MCQs, highest first | Must | Test |
| PERFSORT-R3 | The Recitation tab SHALL list students by recitation, highest first | Must | Test |
| PERFSORT-R4 | IF two students have the same figure THEN the system SHALL list them by name, then token | Must | Test |
| PERFSORT-R5 | The MCQ order SHALL be the same in marks and in percentages | Must | Test |
| PERFSORT-R6 | A student with no class to attend, or no MCQ answered, SHALL be listed after those with a figure | Should | Test |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement | Priority | Verification |
|---|---|---|---|---|
| PERF-Q1 | Performance | The report over the longest period SHALL answer within 5 seconds, after which the database stops the query | Should | Analysis, 24 Dec 2026: the queries took 0.41 s for five years at production's volumes |

## 5. Rules and permissions
`reports:read` for the gender, and the classes in the caller's reach. Without dates the period is the last 30 days.

## 6. Interfaces
- **Screen:** the class's own page: `hosts/app/lib/features/classes/screens/class_student_figures_screen.dart`. Reports, Student performance (`hosts/app/lib/features/reports/screens/student_performance_screen.dart`); its date picker starts at November 2021.
- **API:** `GET /reports/students`, `/reports/students/download`, `/reports/students/{token}/rows` (`spec/api.yaml`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| PERF-D1 | Ten years, where PHP's API allows one | the owner's decision of 24 Dec 2026: a student's whole time with TSR; TSR's first sessions are of 2021 |
| PERF-D2 | The other reports keep their own limits, the Student Matrix included | nobody has asked for more |

## 9. Known limitations, gaps and open questions
- Recitation is read from the first 1,000 ranks of the leaderboard; at most 284 students of one gender had any over all years (24 Dec 2026).
- A student's MCQ figures count every MCQ of the class in the period, those published before they joined too, as PHP does. Over years this weighs on the MCQ percentage and TSR score of anyone who joined late.
