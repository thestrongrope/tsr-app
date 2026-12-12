# Check 4: Patrol on iOS

What was run, on which stack, and what it showed. The plan is `plan.md`; this is its check 4.

## How it is run

```
TSR_STACK=n TSR_PATROL_PLATFORM=ios TSR_IOS_SIMULATOR=<name or UDID> tools/patrol-lane.sh run            # reviewer journeys
TSR_STACK=n TSR_PATROL_PLATFORM=ios TSR_IOS_SIMULATOR=<name or UDID> tools/patrol-lane.sh run-personas   # persona journeys
```

A lane is a synthetic stack; Patrol never runs on the dev stack. The simulator shares the machine's loopback, so the app is
given the lane's own ports and nothing is forwarded. Every simulator and the Android emulator use Patrol's ports 8081 and 8082,
so one run at a time on the machine. A run in which no test started (`Total: 0`, exit 0: the app crashed at launch) is reported
as a failure.

## Result (6 Dec 2026, iOS 27.2 simulator, lanes 5 and 6, the build of PR 215)

Without PR 215 (the UIScene life cycle) the app does not launch on iOS 27 and no journey runs.

| Set | Ran | Passed |
|---|---|---|
| Reviewer journeys | 20 | 15 |
| Persona journeys | 39 (the optional WhatsApp link journey is not run) | 31 |

The 13 that fail, by cause:

| Cause | Journeys | Next |
|---|---|---|
| The simulator has no airplane mode | `reviewer_conduction_offline` | Cannot pass on a simulator; needs a device or another way to cut the network |
| A Patrol action that iOS does not have (`UnimplementedError`), or the share sheet is not detected | `reviewer_teacher_screens`, `persona_coordinator_claim_link`, `persona_member_notification_open`, `persona_gents_admin` | The journeys need an iOS branch for these steps |
| The app has no notification permission on the simulator (`UNErrorDomain` 2003 from `zonedSchedule`), though the journey's permission step reports success | `reviewer_class_reminders` | The harness must grant notifications on iOS |
| The journey stops after opening a link | `guest_article_link`, `reviewer_article_link`, `persona_member_claim_link`, `persona_member_guide_link`, `persona_member_parent_invite` | **Traced and fixed, 8 Dec 2026.** The iOS app did not register the link scheme `thestrongrope://`, which the Android manifest declares and the journeys open: the system answered "no registered handler for URL scheme thestrongrope" and the test run was ended. (The join journey opens an https link, which is why it passed; the article journey's first step only seemed to pass, because the newest article's title is also on the signed-out screen.) `hosts/app/ios/Runner/Info.plist` now registers the scheme. Two of the five then stopped one step later, waiting for the form's Sign In button to be visible when on an iPhone it is under the fold: they now wait for it to exist. All five pass on iOS 27.2 |
| Cannot scroll to the City field | `persona_super_admin_manage_class` | **Traced and fixed, 8 Dec 2026**, both in the journey: its scroll dragged the first scrollable of the screen, the tab view's sideways pager, so a field outside the list's built range was never reached (the journey now names the tab's list); and it waited for the app to settle with the remove dialog open, which never happens on iOS while a field has the focus (the cursor's fade is an animation without end): it now waits for the field. Passes on iOS 27.2 |
| The journey is out of date on both platforms: it expects no "Delete all quiz data", and a super admin holds `quiz:reset:all` since PR 209 | `persona_super_admin_quiz_admin` | Corrected: it now expects the button; passes on Android (6 Dec 2026), not run again on iOS |

After 8 Dec 2026, by single runs of the six journeys above on the same simulator (not a full run): reviewer 17 of 20, personas 35 of 39 would pass; the seven left are the first three causes of the table (one, four and one journeys) and `persona_super_admin_quiz_admin`, not run again on iOS.

`reviewer_send_feedback` failed once with a 401 (the lane's sign-in emulator did not answer in time while the machine was busy) and
passed when run again.

## Full run (11 and 12 Dec 2026, iOS 27.2 simulator, lanes 5 and 6, `develop` at `0151a31`)

The first full run since the fixes of 8 Dec.

| Set | Ran | Passed |
|---|---|---|
| Reviewer journeys | 21 | 18 |
| Persona journeys | 44 | 41 (40 in the run, and `persona_super_admin_parent_links` after its fix, run alone) |

The six that fail are the first three causes of the table above:

- `reviewer_conduction_offline`: the simulator has no airplane mode.
- `reviewer_teacher_screens`, `persona_coordinator_claim_link`, `persona_member_notification_open` (`UnimplementedError`) and
  `persona_gents_admin` ("the share sheet never opened").
- `reviewer_class_reminders`: "No class reminders were registered". The lane's `GET /classes` returns both classes with their
  `schedules`, so the API is not the cause. `UNErrorDomain` is not in this run's log, so the permission cause of 6 Dec is likely
  but not confirmed. Class reminders on iOS are not proven anywhere; that needs a real device.

`persona_super_admin_quiz_admin` passed, so it is proven on iOS too.

`persona_super_admin_parent_links` (added 8 Dec, its first iOS run) failed in the full run: the active link's card ended below
the visible list and the journey tapped Revoke without scrolling to it. The journey now scrolls the list first and passes, run
alone on lane 6. The app's button is reachable; the fault was the journey's.

## Not done

- Android's last full run is 3 Dec 2026 (reviewer 20 of 20, personas 39 of 39), before PR 209. On 6 Dec three journeys ran on Android with
  the changed runner and passed: `reviewer_class_roster`, `guest_join_link`, `persona_super_admin_quiz_admin`.
- The second half of the check, every journey against the loaded copy, is not started: the loaded copy holds real data, and
  the journeys write. It needs the owner's decision on which copy and which journeys.
- No real device.
