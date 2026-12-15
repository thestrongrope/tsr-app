# Video script: How to fill the Class form

Request: GitHub issue 340 (replaces the older "How to fill class forms (Video)" linked from Home).

- **Audience:** volunteer teachers and class admins. Not technical.
- **Target length:** about 3 minutes (the table adds up to about 3 minutes 20 seconds; the Not Conducted shot and the two "different way in" shots can be cut to reach 3).
- **After watching, the viewer can:** open the form from Home or from the class, set the date, say if the class was held, set the duration, pick the subjects and topics, mark who was present, save the form, and see which forms are still pending.
- **Who does this:** teacher and class admin both. The app calls the class admin an "MCQ admin" on the student list. Both hold the permission "Record conduction for own classes" (`sessions:create:own`, `PermissionSets.Own`). The two Home shortcuts "Record conduction" and "Class announcement" are for the teacher only (`teaching_shortcuts.dart` lists only classes the member is conducting). A class admin reaches the form from the class page.

## Before recording

1. **Record ONLY on a stack with synthetic demo data (the demo cohort).** Never record on production or on the dev stack, and never with real members' names, tokens or phone numbers on screen. Check the Home header name and every student row before you start.
2. Sign in once as a **teacher** of a synthetic class (shots 1 to 14). If you want to show the class admin way in, sign in a second time as a synthetic **class admin** (a student of the class who is marked "MCQ admin") and re-record shots 4 and 5 only. The form itself is the same for both.
3. Data that must exist:
   - A class with at least 8 synthetic students (names obviously fake, such as "Demo Student 01") and one "Extra Student".
   - At least 2 past class dates with no form, inside the last 15 days, so Home shows a reminder like "<class code>: 2 forms pending".
   - The class level has a syllabus so the "Topic" and "Sub-topic" pickers show (otherwise a free text box "Topic covered (required)..." shows; both are fine, say which you filmed).
   - No unfinished draft card on the Class Conduction screen.
4. Phone: portrait, do not disturb on, battery and clock tidy, screen recording with touches shown.

## Shot table

| # | Screen (exact name) | Action (exact taps) | Voice-over | On-screen caption or highlight | Sec |
|---|---|---|---|---|---|
| 1 | Home | Show the Home tab, scroll to the "My Classes" section. | "After every class, the teacher or class admin fills a form. Here is how." | Title card: "How to fill the Class form" | 8 |
| 2 | Home | Point at the highlighted reminder row under the "My Classes" header, for example "<class code>: 2 forms pending". | "On Home, a highlighted line tells you which classes have forms waiting. It counts classes from the last 15 days." | Highlight the reminder row | 12 |
| 3 | Home, then Class Conduction | Tap the reminder row. | "Tap it and you land on the Class Conduction screen of that class." | Caption: "Tap the reminder" | 8 |
| 4 | Classes, then the class page | Go back. Tap the "Classes" tab. The screen title is "My Classes". Tap your class (with one class it opens straight to the class page). | "You can also start from the Classes tab. Open your class." | Caption: "Another way in: Classes tab" | 10 |
| 5 | Class page (Quick Actions) | Tap the card "Class Conduction" (it says "Manage attendance & session records"). | "Under Quick Actions, tap Class Conduction." | Highlight the card | 8 |
| 6 | Class Conduction | Show the list of past records (each shows the date, "Conducted" or "Not Conducted", "Tap to edit" or "Tap for details"). Tap the green button "Add Record". | "Here are the earlier records. Tap Add Record." | Highlight "Add Record" | 10 |
| 7 | Add Conduction | Show the green class card at the top (class code, teacher, number of students). Under "Session Date" tap the date. Pick the class date. | "Choose the date of the class. If a record already exists for this date, the app warns you in red." | Caption: "Pick the class date" | 14 |
| 8 | Add Conduction, "Class Status" | Tap "Conducted". | "Under Class Status, choose Conducted." | Highlight "Conducted" | 6 |
| 9 | Add Conduction, "Duration (minutes)" | Under "Hours" tap 1. Under "Minutes" tap 30. | "Set how long the class ran: hours and minutes." | Caption: "1 hour 30 minutes" | 8 |
| 10 | Add Conduction, "Quran Recitation" | Open "Surah" and pick one. Type a number in "Verse / Ayah number". | "If you recited Quran in class, choose the Surah and the Ayah number. Leave it if not." | Caption: "Optional" | 10 |
| 11 | Add Conduction, "Subjects Covered" | Tick "Arabic" (or any of "Aqaed (Beliefs)", "Ahkam (Rulings)", "Akhlaq (Ethics)", "Other"). Pick a "Topic" and a "Sub-topic" (or type under "Topic covered (required)..."). | "Tick each subject you taught and say the topic. You must tick at least one, and give its topic." | Caption: "At least one subject, with its topic" | 18 |
| 12 | Attendance sheet | Scroll to the "Attendance" card ("0 / 8 present"). Tap "Select All". Then tap the green circle at the left of two students to mark them absent. Show "6 / 8 present". | "Now attendance. Tap Select All, then tap the circle of anyone who was absent. Each student shows a token number, so two students with the same name are easy to tell apart." | Highlight the counter "6 / 8 present" and "Token" text | 24 |
| 13 | Attendance sheet | On one present student tap the "Para 0" chip. In the box "Quran Recitation" type 3. Tap "Set Recitation". | "For a student who recited, tap the Para chip and set the number." | Caption: "Recitation (optional)" | 12 |
| 14 | Attendance sheet | Type a name in "Search students..." to jump to one student, then clear it. Scroll to "Extra Students" if present. | "Use the search box to find a student. Extra students are listed at the bottom." | Caption: "Search, and extra students" | 10 |
| 15 | Add Conduction | Scroll to the bottom. Tap the green button "Save Conduction" (the "Save" button at the top right does the same). Show the message "Conduction saved successfully". | "When all is right, tap Save Conduction. You will see a green message." | Highlight "Save Conduction" | 10 |
| 16 | Class Conduction | Show the new card at the top of the list. Point at "Tap to edit". | "Your record is saved. For a limited time you can still tap it and fix mistakes." | Caption: "Tap a record to edit it" | 8 |
| 17 | Add Conduction, "Class Status" | Tap "Add Record" again. Tap "Not Conducted". Show "Reason for Not Conducting". Type "Demo reason". | "If there was no class, choose Not Conducted and write the reason. It is required." | Caption: "No class? Give the reason" | 14 |
| 18 | Home | Back to Home. Show that the reminder row now shows fewer forms, or is gone. Tap the "Guide" button on the class card. | "Back on Home the reminder shrinks. For more help, open the level Guide from the class." | Caption: "Need help? Tap Guide" | 10 |

Total about 200 seconds.

## Notes for the voice-over

- Say "form" or "Class form". The screens are named "Class Conduction" and "Add Conduction"; say both once.
- The form works without internet: the app keeps it on the phone and sends it later (message "Saved on this device. It will be sent when you are online."). Mention this in one sentence at shot 15 if there is time. It is a real behaviour (`conduction_form_screen.dart`) but cannot be filmed easily.
- If you leave the form halfway the app keeps it, and the Class Conduction screen shows a card "Unfinished C-form" to continue.

## Closing shot

Shot 18: Home, "My Classes", tap "Guide" on the class card (tooltip "Read the level guide"). Voice-over: "The Guide has the level notes and, on Home, two help videos. Thank you."

## To confirm before recording

1. **Tapping the attendance row.** `conduction_attendance_sheet.dart` makes only the circle at the left of the row tappable (a `GestureDetector` on the circle); the capability file `attendance-sheet.md` (ATT-R3) says "taps a student's row". The script says "tap the circle". Try it on the phone and fix the words.
2. **Students start absent.** `ConductionStudent.present` defaults to false (`models/conduction.dart`), and saving needs one present student ("At least one student must be marked present"). Confirm that "Select All" is needed on a new form, and that the counter reads "0 / N present" at first.
3. **Quran section only shows when the Surah list loads** (`_holyQuran.isNotEmpty`). Check it shows on the demo stack.
4. **Topic pickers vs free text** depend on the syllabus data of the level (`_hasPickers`). Film whichever the demo class shows.
5. **How long a record stays editable** is decided by the server (`session.editable`). The script says "for a limited time". If you want to say how long, look in `domains/classes` for the edit window.
6. **The 15 day rule** for the Home reminder is from `domains/classes/capabilities/home-my-classes.md` (HOME-R8). Check that the demo class dates fall inside it.
7. The phrase "Class Conduction" tile subtitle and button labels were read from the code on this branch; if the app text changed since, update them.
8. The old video buttons "How to fill class forms (Video)" and "How to conduct MCQs (Video)" on Home open `AppConstants.classFormsVideoUrl` and `mcqVideoUrl` (`core/constants/app_constants.dart`). The new videos replace them: the URLs need updating after upload. That is a code change and not part of this script.
