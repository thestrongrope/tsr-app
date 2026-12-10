# Layout by window width (the app's frame)

Owner domain: `platform` · Status: partly built (epic 271: the frame, and the card lists, the sections of Home and the Library, and the three tables; other screens follow)

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
The member app is one code base for phones, the web and desktop. On a wide window of the web or a desktop app it should
use the width; on a phone or a tablet it must look as it always has.

## 2. Actors and scope
- **Actors:** anyone using the app.
- **In scope:** the width classes, where the tabs are shown, the columns of the card lists, and the columns of sections on Home and the Library.
- **Out of scope (not built yet):** how the other kinds of screen use the width (epic 271, two paged lists of feature 2 and features 3 to 5). Presentation
  only: no rule and no data depends on the width.

## 3. Requirements (current behaviour)
`W` = `hosts/app/test/core/layout/width_class_test.dart`; `S` = `hosts/app/test/core/widgets/bottom_nav_scaffold_test.dart`;
`C` = `hosts/app/test/core/layout/card_columns_test.dart`; `L` = `hosts/app/test/core/layout/card_list_screens_test.dart`;
`N` = `hosts/app/test/core/layout/section_columns_test.dart`; `H` = `hosts/app/test/features/home/home_screen_test.dart`;
`B` = `hosts/app/test/features/wordpress/library_screen_test.dart`; `P` = `hosts/app/test/features/wordpress/publications_list_screen_test.dart`;
`T` = `hosts/app/test/core/layout/table_scroll_test.dart`.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| LAYOUT-R1 | WHILE the window is 1200 logical pixels wide or more, on the web or a desktop app, the app SHALL show its tabs as a side navigation with their names and give the rest of the width to the open screen | a bottom tab bar wastes a wide window | Must | Test: S `shows the tabs at the side, with their names`, `a side tab opens its tab, and the open one returns to its start` |
| LAYOUT-R2 | WHILE the window is narrower than 1200, or the app runs on a phone or a tablet at any width, the app SHALL show the bottom tab bar | phones and tablets must not change | Must | Test: S `a narrow window keeps the bottom bar`, `a tablet keeps the bottom bar at any width` |
| LAYOUT-R3 | WHEN the window is resized across 1200, the app SHALL change between the two without losing the open tab or the screen open in it | a browser window is resized often | Must | Test: S `resizing keeps the open screen (LAYOUT-R3)` |
| LAYOUT-R4 | The app SHALL take its width classes from one definition: compact under 600, medium 600 to 1199, wide 1200 to 1799, extra wide 1800 and above | one place to change; screens stay consistent | Must | Test: W |
| LAYOUT-R5 | WHILE the wide layout is on (LAYOUT-R1), My Classes, Manage, Reports and Publications SHALL lay the cards of each group in equal columns, each at least 400 pixels wide, to at most four, read left to right and then down; headers, the search field and totals stay full width | uses the width without stretching a card | Must | Test: C `a wide window lays the cards in columns, left to right`, `a last row with fewer cards keeps the column width`; L `a wide window shows ...` for each screen; P `a wide window shows the publications side by side` |
| LAYOUT-R5a | WHILE the wide layout is off, the same screens SHALL show one column, and My Classes SHALL keep its 840-pixel centred column | phones and tablets must not change | Must | Test: C and L `a narrow window keeps one column`, `a phone or a tablet keeps one column at any width` |
| LAYOUT-R5d | WHILE the window is 1200 to 1799 wide and the wide layout is on, Home SHALL show the member's sections in one column and the latest articles and videos in a second, and the Library SHALL show the latest articles in one column and the featured video and publications in a second | sections of different kinds cannot share a grid | Must | Test: N `a wide window has two columns: the first group, then the rest`; H `the articles and videos sit beside the member's sections`; B `the video and publications sit beside the articles` |
| LAYOUT-R5e | WHILE the window is 1800 wide or more and the wide layout is on, Home and the Library SHALL show three columns: on Home the member's sections, the articles, the videos; in the Library the articles, the video, the publications | a large monitor has room for each | Must | Test: N `an extra wide window has a column for each group`; H `an extra wide window gives the videos a third column`; B `an extra wide window gives each section a column` |
| LAYOUT-R5f | WHILE the wide layout is off, Home and the Library SHALL stack their sections in today's order, and Home SHALL keep its 840-pixel centred column | phones and tablets must not change | Must | Test: N `a narrow window stacks every group in order`; H `a window under 1200 keeps the one capped column`, `on a ... tablet the content is capped and centred`; B `a tablet keeps one column at any width` |
| LAYOUT-R6 | WHILE the wide layout is on, the tables of the Student Matrix, Quiz statistics and a class's student figures SHALL be at least as wide as their place, the columns sharing the spare width, and SHALL still scroll sideways when the columns need more | a small table should not sit at the left of a wide window | Must | Test: T `a wide window stretches a small table across it`, `a table wider than a wide window still scrolls sideways`; `a wide window stretches ...` in `student_matrix_screen_test.dart`, `quiz_stats_screen_test.dart` and `class_student_figures_test.dart` |
| LAYOUT-R6a | WHILE the wide layout is off, those tables SHALL keep their own width | phones and tablets must not change | Must | Test: T `a narrow window leaves the table at its own width`, `a phone or a tablet leaves the table at its own width` |
| LAYOUT-R6b | WHILE the wide layout is on, fourteen report screens SHALL lay the cards of each group in columns as LAYOUT-R5 does, and WHILE it is off SHALL keep one column: Active teachers, Class sessions (the classes and a class's sessions), Conduction (this week and overall), MCQ adherence (the classes and a class's MCQs), MCQ summary (the classes and a class's students), Pending, Quran leaderboard, Registrations (a card that opens its details stretches its row), Student performance, Subject conduction, Summary, This week (each stage), TSR report (its four sections) and Weekly | a report's cards should not each stretch across a wide window | Must | Test: `a wide window ...` and `a tablet keeps ...` in the `*_screen_test.dart` file of each screen in `hosts/app/test/features/reports/` (helpers in `card_columns_expect.dart`) |
| LAYOUT-R6c | The name column of a class's student figures SHALL stay in view at every width | a wide table must not lose who a row is about | Must | Test: `class_student_figures_test.dart` `a table wider than the screen scrolls with the name kept`, `a wide window stretches the figures to its right edge` |
| LAYOUT-R5c | The app SHALL take the number of columns from one definition (`cardColumnsFor`) | one place to change | Must | Test: C `columns are at least 400 wide, from one to four` |

## 4. Not built yet
- The rest of LAYOUT-R5: the two lists that load page by page (all articles, and the articles hub), which stay one column.
- Crossing 1200 or 1800 on Home or the Library moves sections to another column, which rebuilds them; what that does to a half-scrolled row inside a section is not tested.
- The Search report keeps its two lists (most searched, found nothing) stacked in a wide window: they are different lists and a short one would change width on a phone.
- LAYOUT-R7 to R9 of epic 271: reading width for forms, keyboard and zoom checks.
- Screens that are not adapted keep today's layout: five are held at 840 pixels, centred; the rest stretch.
- Scroll position and typed text across a resize are not tested; only the open tab and screen are.
