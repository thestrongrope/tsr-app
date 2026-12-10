# Layout by window width (the app's frame)

Owner domain: `platform` · Status: partly built (epic 271: the frame, and the card lists of My Classes, Manage and Reports; other screens follow)

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
The member app is one code base for phones, the web and desktop. On a wide window of the web or a desktop app it should
use the width; on a phone or a tablet it must look as it always has.

## 2. Actors and scope
- **Actors:** anyone using the app.
- **In scope:** the width classes, where the tabs are shown, and the columns of the card lists.
- **Out of scope (not built yet):** how the other kinds of screen use the width (epic 271, the rest of feature 2 and features 3 to 5). Presentation
  only: no rule and no data depends on the width.

## 3. Requirements (current behaviour)
`W` = `hosts/app/test/core/layout/width_class_test.dart`; `S` = `hosts/app/test/core/widgets/bottom_nav_scaffold_test.dart`;
`C` = `hosts/app/test/core/layout/card_columns_test.dart`; `L` = `hosts/app/test/core/layout/card_list_screens_test.dart`.

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| LAYOUT-R1 | WHILE the window is 1200 logical pixels wide or more, on the web or a desktop app, the app SHALL show its tabs as a side navigation with their names and give the rest of the width to the open screen | a bottom tab bar wastes a wide window | Must | Test: S `shows the tabs at the side, with their names`, `a side tab opens its tab, and the open one returns to its start` |
| LAYOUT-R2 | WHILE the window is narrower than 1200, or the app runs on a phone or a tablet at any width, the app SHALL show the bottom tab bar | phones and tablets must not change | Must | Test: S `a narrow window keeps the bottom bar`, `a tablet keeps the bottom bar at any width` |
| LAYOUT-R3 | WHEN the window is resized across 1200, the app SHALL change between the two without losing the open tab or the screen open in it | a browser window is resized often | Must | Test: S `resizing keeps the open screen (LAYOUT-R3)` |
| LAYOUT-R4 | The app SHALL take its width classes from one definition: compact under 600, medium 600 to 1199, wide 1200 to 1799, extra wide 1800 and above | one place to change; screens stay consistent | Must | Test: W |
| LAYOUT-R5 | WHILE the wide layout is on (LAYOUT-R1), My Classes, Manage and Reports SHALL lay the cards of each group in equal columns, each at least 400 pixels wide, to at most four, read left to right and then down; headers, the search field and totals stay full width | uses the width without stretching a card | Must | Test: C `a wide window lays the cards in columns, left to right`, `a last row with fewer cards keeps the column width`; L `a wide window shows ...` for each screen |
| LAYOUT-R5a | WHILE the wide layout is off, the same screens SHALL show one column, and My Classes SHALL keep its 840-pixel centred column | phones and tablets must not change | Must | Test: C and L `a narrow window keeps one column`, `a phone or a tablet keeps one column at any width` |
| LAYOUT-R5c | The app SHALL take the number of columns from one definition (`cardColumnsFor`) | one place to change | Must | Test: C `columns are at least 400 wide, from one to four` |

## 4. Not built yet
- The rest of LAYOUT-R5: Home, the Library tab and its lists (articles, publications), whose sections are of different kinds or load page by page.
- LAYOUT-R6 to R9 of epic 271: full-width tables, reading width for forms, keyboard and zoom checks.
- Screens that are not adapted keep today's layout: six are held at 840 pixels, centred; the rest stretch.
- Scroll position and typed text across a resize are not tested; only the open tab and screen are.
