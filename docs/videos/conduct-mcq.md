# Video script: How to conduct an MCQ

Request: GitHub issue 340 (replaces the older "How to conduct MCQs (Video)" linked from Home).

- **Audience:** volunteer teachers and class admins. Not technical.
- **Target length:** 4 to 5 minutes (the table adds up to about 4 minutes 40 seconds; shots 12 and 17 are optional).
- **After watching, the viewer can:** create an MCQ (from the Standard MCQs library or from scratch), add questions, publish it so students are notified, share its link, see who attempted and the scores, open one student's answers, and use the Home reminder to chase students who have not attempted.
- **Who does this:** teacher and class admin both. Both hold "Manage MCQs for own classes" (`mcqs:manage:own`, `PermissionSets.Own`). The class admin is a student of the class with the class admin mark; the app calls this "MCQ admin" on the student list. Nothing in this video is teacher-only.

## Before recording

1. **Record ONLY on a stack with synthetic demo data (the demo cohort).** Never on production or on the dev stack. No real members' names, tokens or phone numbers on screen. When you share the link (shot 11), paste it only into a demo chat, never into a real WhatsApp group.
2. Sign in as a synthetic **teacher** (or class admin) of a class that has at least 6 synthetic students with obviously fake names (such as "Demo Student 01").
3. Data that must exist:
   - The class has no MCQ yet, or only a few, so "Class Quizzes" is not crowded.
   - Standard MCQs exist for the class level (so the library shows topics). Also be ready to film the empty case: "No standard MCQs available".
   - A second, already published MCQ of the class with attempts by 3 of the 6 students (published in the last 8 days, 3 students not attempted), so the Scores screen and the Home reminder show data. Make some answers wrong on purpose.
   - Install on a phone with the same synthetic account, so the push notification can be shown if you want it.
4. Phone: portrait, do not disturb on, screen recording with touches shown.

## Shot table

| # | Screen (exact name) | Action (exact taps) | Voice-over | On-screen caption or highlight | Sec |
|---|---|---|---|---|---|
| 1 | Home | Show Home. | "An MCQ is a short multiple choice quiz for your class. Let us see how to set one, share it, and read the scores." | Title card: "How to conduct an MCQ" | 8 |
| 2 | Classes, then the class page | Tap the "Classes" tab. Tap your class. Under Quick Actions tap the card "MCQ Management" (it says "Create, publish & track class quizzes"). | "Open your class, then tap MCQ Management." | Highlight the card | 12 |
| 3 | MCQ Management | Show the header "Class Quizzes" and the cards. Point at one card: its status (Draft, Published or Deactivated), "N Qs", "N submitted" and the buttons along the bottom: "Edit", "Scores", "Offline", "Copy link", "Publish" or "Deactivate". | "Every MCQ is a card. The tag shows if it is a Draft or Published. The buttons at the bottom are your tools." | Caption: "Draft, Published, Deactivated" | 16 |
| 4 | MCQ Management | Tap the green button "New MCQ". | "To make a new one, tap New MCQ." | Highlight "New MCQ" | 4 |
| 5 | Standard MCQs | Show the header "Standard MCQs Library" ("Ready-made quizzes, copy one into your class"). Type in "Search by topic, subject or lesson…". Tap a topic chip (or "All"). | "First look in the library. These are ready made. Search by topic, subject or lesson." | Caption: "Ready-made MCQs" | 14 |
| 6 | Standard MCQs | Tap "Copy" on one MCQ. Show the message "<name> copied to your class". The "Edit Quiz" screen opens. | "Tap Copy. The MCQ is now in your class as a draft, and it opens so you can check or change it." | Caption: "Copy, then check it" | 12 |
| 7 | Edit Quiz | Scroll the questions: "Question 1", "Question 2"... Change one word in a "Question *" field. Tap "Save Changes". | "Read the questions. Change what you like, then tap Save Changes." | Highlight "Save Changes" | 12 |
| 8 | Standard MCQs (back) | Go back to MCQ Management, tap "New MCQ", then tap the small link "Cannot find one? Create a custom MCQ". | "Cannot find one that fits? Make your own. Tap Cannot find one, create a custom MCQ." | Caption: "Or write your own" | 8 |
| 9 | New Quiz | Under "Quiz Details" type "Demo quiz" in "Quiz Name *". Type "Aqaid" in "Topic *". Show the switch "Restrict to this class" and its text "Off = open to all TSR subscribers". Leave it on. | "Give it a name and a topic. Keep Restrict to this class on, so only your students see it." | Caption: "Name and topic first" | 16 |
| 10 | New Quiz | Tap "Add Question". Type in "Question *". Type the right answer in "Correct Answer *". Type wrong ones in "Option 2", "Option 3" (up to "Option 5"). Tap "Add Question" for a second one. | "Tap Add Question. Type the question. Type the correct answer first, then the wrong options. The app mixes them for students." | Highlight "Correct Answer *" | 30 |
| 11 | New Quiz | Show the count "2 questions". Tap the green button "Create Quiz". Show "Quiz created successfully". | "When you have all questions, tap Create Quiz." | Highlight "Create Quiz" | 8 |
| 12 | MCQ Management | Find the new card tagged "Draft". Tap "Publish". Read the box "Publish Quiz?" (it says all students of the class are notified with a push notification). Tap "Publish". Show "Quiz published & students notified". | "A draft is not seen by students. Tap Publish, then Publish again. Your students get a notification." | Caption: "Publish = students are notified" | 18 |
| 13 | MCQ Management | On the published card tap "Copy link". Show "Link copied". Switch to a demo chat and paste. | "You can also copy the link and send it in your class group." | Caption: "Share the link" | 12 |
| 14 | MCQ Management, then Offline answers | Tap "Offline" on the published card. Show the screen "Offline answers" (list of students, switch "Show all students": "Otherwise only students without a phone"). Go back. | "A student with no phone? Use Offline. Choose the student, tick who answered each question correctly, and submit." | Caption: "For students without a phone" | 14 |
| 15 | Quiz Scores | On the card that has attempts tap "Scores". Show the green header with the quiz name, "3 submitted" and "N% avg". Show the rows: name, "Submitted <date>", score like "2/3" and percent. | "Tap Scores. At the top you see how many students answered and the average. Below, each student with the score. Green is good, orange middling, red needs help." | Highlight the header numbers | 22 |
| 16 | Student answers | Tap one student row. Show name, "Token", the quiz name and "Score 2/3". Scroll: each card says "Question 2: Wrong", with "Student answered" and "Correct answer". | "Tap a student to see each answer, right or wrong, and the correct one. This shows where the student needs help." | Caption: "Tap a student" | 22 |
| 17 | Home | Go to the Home tab. Show the highlighted row under "My Classes": "<class code>: <MCQ name>: 3 students have not attempted". Tap it. It opens "Quiz Scores". | "On Home, a highlighted line tells you how many students have not yet answered a recent MCQ. Tap it to see the scores, then remind them." | Highlight the reminder row | 20 |
| 18 | MCQ Management | (Optional) On a published card tap "Deactivate". Read "Deactivate Quiz?". Tap "Cancel" (or deactivate a spare MCQ; later the button reads "Activate"). | "To stop an MCQ, tap Deactivate. You can bring it back with Activate." | Caption: "You can switch it off" | 10 |
| 19 | Home, class card | Tap the "Guide" button on the class card on Home. | "For help, open the Guide for your level. Thank you." | Caption: "Need help? Guide" | 8 |

Total about 280 seconds (4 minutes 40).

## Notes for the voice-over

- Say "MCQ" (the screens say MCQ and Quiz; use "MCQ" and say "quiz" once).
- The Home reminder only lists MCQs published in about the last 8 days and still not attempted by at least one student (`home-my-classes.md`, HOME-R11, HOME-R13). Say "a recent MCQ".
- A student who joined after the MCQ was published counts as not attempted.
- The scores screen can be pulled down to refresh.

## Closing shot

Shot 19: Home, the class card, tap "Guide" (tooltip "Read the level guide"). Voice-over: "The Guide has the notes for your level. Thank you."

## To confirm before recording

1. **"Copy" on a published MCQ card (copy to another class)** and its screens "Copy Quiz" / "Copy MCQ" need the permission `mcqs:copy`. It is NOT in the teacher or class admin set (`PermissionSets.Own`, `domains/access/api/domain/PermissionSets.cs`); it is held by coordinator roles (`CatalogFromPhp.cs` roles 1, 3, 4, 5). So this script does not show it. Confirm that is wanted. (The "Copy" button inside the Standard MCQs library is a different button and is available.) Looked in: `mcq_manage_list_screen.dart`, `app_router.dart`.
2. **Whether a class admin may open the Standard MCQs library.** The route guard asks only for `mcqs:manage` (`app_router.dart`); the capability files do not mention it. Test with a class admin account.
3. **"Copy link" shows only when the server sends a link** (`McqManageQuiz.link`, "null until it is released"). Confirm it shows for a just published MCQ on the demo stack. The card also needs the member to hold `mcqs:manage`.
4. **Order of options for students.** Voice-over says the app mixes the options. I did not find this in the code. Remove the sentence unless confirmed (`mcq_edit_screen.dart`, and the student quiz screen `quiz_taking_screen.dart`).
5. **"Add Question" is greyed out until a Topic is typed** (`_hasTopic`, text "Enter a topic above to start adding questions."). The script types the topic first; keep that order.
6. **Colours on the score rows** (green 70 percent and over, orange 40 and over, red below) are from `mcq_scores_screen.dart`; confirm they look as said on the phone.
7. **The Offline flow** is only described, not filmed in detail. If you film it, check the screen text on the phone: "Offline answers", "Choose students", "Question 1 of N", "Who answered correctly?", "Save on this device", "Submit N" (`mcq_offline_screen.dart`).
8. **The push notification the students get** is not filmed. If wanted, use a second synthetic phone and check the title text; I did not find it in the app code.
9. The edit window (can a Published MCQ be edited, and what happens to existing answers) was not read from the API. Do not promise it in the voice-over.
