# Video script: Everything a class admin can do

Request: GitHub issue 341 ("A video of all features for class admins").

- **Audience:** volunteer class admins (and teachers who want the full picture). Not technical.
- **Target length:** 6 to 8 minutes (the table adds up to about 6 minutes 50 seconds).
- **After watching, the viewer knows:** every tile and button the app gives a class admin, what each is for, which videos to watch for the forms and the MCQs, and what a class admin cannot do (so they do not look for it).
- **Who a class admin is in the app:** a student of the class who has been marked "MCQ admin" (student list: "Make MCQ admin" / "Remove MCQ admin"). They sit in the "Attending" group on the class list and have no label of their own (`home-my-classes.md`, HOME-D1). Their rights are the "Own" set (`PermissionSets.Own`): record and edit conduction, send class notifications, manage MCQs, read the class students, set the class schedule, add parents. A teacher also holds the "Taught" set: edit class students, add parents directly, and the Student Matrix.

## Before recording

1. **Record ONLY on a stack with synthetic demo data (the demo cohort).** Never on production or the dev stack. No real members' names, tokens or phone numbers on screen. Do not tap any send button on a stack that holds real members.
2. Sign in as a synthetic **class admin**: a synthetic student of a synthetic class, marked "MCQ admin" (a teacher of that class marks them on the class's Students tab). Check that the Home header name is the synthetic name.
3. Data that must exist:
   - The class has a weekly schedule (at least 2 days), 8 or more synthetic students (names like "Demo Student 01") and a level that has a Guide.
   - At least 2 past dates with no form (Home shows "<class code>: 2 forms pending").
   - One published MCQ with 3 attempts and 3 students not attempted, published in the last 8 days (Home MCQ reminder).
   - Some attendance, MCQ and recitation data so "Student performance" is not empty.
   - One scheduled class event, and no real notification is sent.
4. Optional: a second synthetic account as a plain student, only to compare shot 22.
5. Phone: portrait, do not disturb on, screen recording with touches shown.

## Shot table

| # | Screen (exact name) | Action (exact taps) | Voice-over | On-screen caption or highlight | Sec |
|---|---|---|---|---|---|
| 1 | Home | Show the Home tab. | "This video shows everything a class admin can do in The Strong Rope app. A class admin is a student who helps the teacher." | Title card: "Everything a class admin can do" | 10 |
| 2 | Home header | Point at the greeting and name, the "Search" icon and the bell "Notifications". Tap the bell to show the list, go back. | "At the top you see your name, Search, and your Notifications." | Caption: "Search and Notifications" | 12 |
| 3 | Home | Point at the row "My class alerts". Tap it. Show the screen "My class alerts" (a list of class events, each with an alert time or "Off"). Go back. | "My class alerts lists the reminders for your classes. You choose how early your phone reminds you." | Caption: "Your class alerts" | 14 |
| 4 | Home | Scroll to "My Classes". Point at the highlighted reminder rows: "<class code>: 2 forms pending" and "<class code>: <MCQ name>: 3 students have not attempted". | "Two reminders matter for you. Forms waiting to be filled, and MCQs that some students have not attempted. Tap one and it opens the right screen." | Highlight both rows | 16 |
| 5 | Home | Show the two buttons "How to fill class forms (Video)" and "How to conduct MCQs (Video)" under the "My Classes" header. | "These two buttons open the help videos for forms and MCQs." | Caption: "Two help videos" | 8 |
| 6 | Home | Show the class card (code, level, teacher). Tap the "Guide" button on the card. Show the screen "Guide". Go back. Tap "View all" if it shows. | "Each class has a card. The Guide button opens the level guide. View all shows every class." | Highlight "Guide" and "View all" | 14 |
| 7 | Bottom tabs | Point at the tabs "Home", "Library", "Classes", "Me". | "A class admin has four tabs: Home, Library, Classes and Me. The Manage tab is for coordinators." | Caption: "Four tabs" | 8 |
| 8 | My Classes | Tap "Classes". The title is "My Classes". If there is more than one class, show the search box "Search classes..." and the group "Attending" ("Classes you are enrolled in"). Tap your class. | "Classes shows all your classes. As a class admin, yours are under Attending. Tap your class." | Caption: "Open your class" | 12 |
| 9 | Class page | Show the class header card, then the title "Quick Actions". Slowly scroll past all tiles. | "This is the class page. Under Quick Actions are all your tools. We will go through them one by one." | Caption: "The class page" | 10 |
| 10 | Class Conduction | Tap the tile "Class Conduction" ("Manage attendance & session records"). Show the list and the button "Add Record". Go back. | "Class Conduction is where you fill the class form after each class and mark attendance. There is a full video for this." | Caption: "See video: How to fill the Class form" | 20 |
| 11 | MCQ Management | Tap the tile "MCQ Management" ("Create, publish & track class quizzes"). Show the list, the buttons "New MCQ", "Scores", "Publish". Go back. | "MCQ Management is where you create an MCQ, publish it and see the scores. There is a full video for this too." | Caption: "See video: How to conduct an MCQ" | 20 |
| 12 | Send Class Notification | Tap the tile "Class Notification" ("Send push alerts to students of this class"). Show the three choices "Send now", "Schedule", "Reminder". Show "Title *" and "Message Body *". Type a demo title and text. Do NOT tap "Send to Class Students" unless the stack is synthetic. | "Class Notification sends a message to the phones of all students in the class. Type a title and a message, and tap Send. Do it only for real class news." | Caption: "Goes to every student in the class" | 28 |
| 13 | Send Class Notification | Choose "Schedule": show "Repeat weekly", "Date", "Time". Choose "Reminder": show "Class slot *" and "When *" ("15 minutes before", "1 hour before", "1 day before", "15 minutes after"). | "You can send it later, or set a reminder before or after a class slot." | Caption: "Send now, later, or as a reminder" | 20 |
| 14 | Scheduled Notifications | Tap the clock icon at the top right (tooltip "Scheduled notifications"). Show the list ("Nothing scheduled" if empty). Go back twice to the class page. | "Scheduled messages wait here. You can delete one." | Caption: "Scheduled messages" | 10 |
| 15 | Class events | Tap the tile "Class Events" ("Weekly reminders students can keep on their phones"). Show the screen "Class events". Tap "Create event". Show "Message", "Description (optional)", "Link (optional)", weekdays and "Time (HH:MM)". Do not save. Go back. | "Class Events are weekly reminders, for example 'Bring your notebook'. Students keep them on their phones." | Caption: "Weekly class reminders" | 28 |
| 16 | Class Schedule | Tap the tile "Edit class" ("Set the day and time of your class"). Show "Class Schedule", "Add a day", "Save schedule". Do not save. Go back. | "Edit class lets you set the days and times of your class. Tap Save schedule when done." | Caption: "Days and times" | 22 |
| 17 | Class students | Tap the tile "Class Students" ("See who is in this class"). Show the screen "Class students" with the names. Go back. | "Class Students lists everyone in the class. You can look, but only the teacher can change the list." | Caption: "Who is in the class" | 14 |
| 18 | Student performance | Tap the tile "Student Performance" ("Attendance, MCQs and recitation by student"). Show the three tabs "Attendance", "MCQ", "Recitation". Show the date range chip. On the "MCQ" tab tap "%" next to "Absolute". Go back. | "Student Performance shows how each student is doing: attendance, MCQ results and recitation. Choose the dates, and switch between numbers and percent." | Caption: "How each student is doing" | 34 |
| 19 | Class page | Scroll to the row with "Take Quiz" ("Practise a quiz") and "Syllabus" ("Download PDFs"). Tap "Syllabus", show it, go back. | "Because you are also a student, you can take quizzes and download the syllabus." | Caption: "Your own student tools" | 14 |
| 20 | Guide | Tap the tile "Guide" ("Read the level guide"). Show the screen "Guide". Point at the icons "Translate" and "Share guide" in the top bar. Go back. | "The Guide has the notes for your level. You can translate it or share it." | Caption: "Level guide" | 18 |
| 21 | Class page | Scroll to "Performance Overview": "Attendance" and "Quiz Average" with "View all". Then the cards "Class Schedule" (with the bell, tooltip "Reminder Settings") and "Class Details". Tap the bell: show the sheet "Schedule Notifications" with "Class Start Reminder". Close it. | "Further down are your own attendance and quiz average, the class schedule, and the class details. The bell sets a reminder 15 minutes before the class." | Caption: "Your own numbers and reminders" | 28 |
| 22 | Class page | Show a title card, over the class page: "What a class admin does not see: Share Join Link, My students' progress, editing class details or students, the Home shortcuts Record conduction and Class announcement." | "A few things are for the teacher only: the join link, the student progress card, and changing class details or the student list. If you need one, ask your teacher." | Caption list (4 lines) | 20 |
| 23 | Home | Back to Home. Tap the "Guide" button on the class card. | "Thank you. If you are stuck, open the Guide, or watch the two help videos." | Caption: "Need help? Guide" | 8 |

Total about 405 seconds (6 minutes 45).

## Notes for the voice-over

- Say "class admin" always, even though the student list says "MCQ admin".
- Do not read every tile aloud in shots 10 and 11; point to the other videos.
- The Home reminder rows and their wording come from `pending_forms_reminder.dart`.

## Closing shot

Shot 23: Home, the class card, tap "Guide" (tooltip "Read the level guide"). Voice-over: "The Guide, and the two help videos on Home, are always there. Thank you."

## To confirm before recording

1. **Which tiles show for a class admin.** Worked out from the code, not seen on a phone: the tiles "Class Conduction" (`sessions:create`), "MCQ Management" and "Student Performance" (`mcqs:manage`), "Class Notification" and "Class Events" (`notifications:send`), "Edit class" with the subtitle "Set the day and time of your class" (`classes:schedule`, since a class admin lacks `classes:update`), and "Class Students" (`class-students:read`). All of these are in `PermissionSets.Own`. Confirm with a real class admin login on the demo stack. Looked in: `class_dashboard_screen.dart`, `capabilities_classes.dart`, `PermissionSets.cs`.
2. **Teacher only (not shown to a class admin):** "Share Join Link" (the server sends the join link to the class teacher only), "My students' progress" (`student-matrix:read:taught`), the two Home shortcuts "Record conduction" and "Class announcement" (only classes the member is "conducting"). Confirm shot 22 against the account.
3. **Manage tab and Library.** A class admin without extra rights should not see "Manage" (`showManageTab` depends on the server's navigation answer). Confirm the tab list in shot 7.
4. **"Class Conduction Reminder (Teacher & Class Admin)" toggle** in the "Schedule Notifications" sheet: the app code (`remindsConduction`) shows it only for the member's taught classes, so a class admin probably does not see it, though the label names class admins. The script does not mention it. Check and decide. Looked in: `class_notification_settings_sheet.dart`, `permissions_payload.dart`.
5. **"Take Quiz", "Performance Overview" and the class admin.** The class admin is not "staff" in the app, so these student items show (`classModel.isStaff` is false for an attending member). Confirm they show.
6. **"Library" tab** was not read; shot 7 only names it. Add a shot if wanted.
7. **"Class Details" card** is read-only for a class admin (no `classes:update`, so tapping does nothing). Confirm by tapping.
8. **My class alerts** (`calendar_screen.dart`): the exact line items depend on the data; check the text "No class events" and the "Off" choice on the demo stack.
9. **Guide icons.** "Translate" and "Share guide" are tooltips from `guide_content.dart`; confirm they appear on the phone for this account.
10. **Student performance date range chip and "Absolute" / "%" toggle** are from `class_student_figures_screen.dart`; confirm the chip label on screen (the key is `studentFiguresRange`).
11. **The two help-video buttons** on Home open the old videos until `AppConstants.classFormsVideoUrl` and `mcqVideoUrl` change (`core/constants/app_constants.dart`). Update after upload (a code change, not part of these scripts).
12. **Parents.** The Own set also holds `parents:add:own`; I did not find where a class admin uses it in the app. Left out of the tour. Check `manage_students_tab.dart` and `add_parent_dialog.dart` if it should be shown.
13. **Cut-over wording.** Check with the coordinators whether to use the word "class admin" or "MCQ admin" in the captions; the app uses "MCQ admin" on the student list and "class admin" in Home reminders and the docs.
