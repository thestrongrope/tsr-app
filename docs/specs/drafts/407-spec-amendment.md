# Amendment to issue 407: several calendars to follow, a personal moon-sighting shift, and choices kept on the device

Decided by the owner on 22 Dec 2026, after the spec was approved. Everything in the spec that is not named here stands. In CAL-R1 and CAL-R13 to R16, "TSR event" means any event of an offered calendar, occasions included; below, "an event of the TSR calendar" is one of TSR's own.

## What changed and why
- **Before:** TSR published one Hijri reckoning and corrected it after each moon sighting (recommendation 1).
- **Now:** the app offers a list of calendars: each printed Islamic calendar as its own calendar, plus the TSR calendar (quizzes and programmes; later meetings and regional events). A member follows one or more. Occasions show on the dates each followed calendar prints. A member may shift a Hijri month by a day for the sighting in their region; only they see it.
- **Why:** a printed calendar does not change, and sightings differ by region, so no single TSR date is right for everyone.
- **Offered first:** Jaffery Foundation, Anjuman-e-Hussainy Chennai and Imamia Jantri, plus the TSR calendar.
- **Kept on the device only:** what a member follows and shifts, and in phase 2 their personal events and alerts. Seeing the same calendar on phone and desktop comes later, as something the member turns on.
- **Consequence:** recommendation 1 (TSR publishes and corrects one reckoning) and recommendation 2 (personal events on the server) are withdrawn; recommendation 3 stands. TSR holds no member's calendar data.

## Requirements replaced (same IDs)

| ID | Phase | Requirement (EARS) | Rationale | Priority |
|---|---|---|---|---|
| CAL-R2 | 1 | The system SHALL show, for an event, its title, kind, English date and Hijri date and, for an occasion, the date each offered printed calendar gives. | Members compare calendars | Must |
| CAL-R4 | 1 | The system SHALL show one Hijri date for each day, counted from the month starts of the member's main calendar and the member's own adjustments to it. | Two Hijri dates in one day confuse | Must |
| CAL-R5 | 1 | IF the main calendar gives no start for a day's Hijri month, THEN the system SHALL show no Hijri date for that day, SHALL NOT take one from another calendar, and SHALL still show that month's occasions. | No date is better than a mixed or wrong one | Must |
| CAL-R6 | 1 | IF an occasion's own Hijri date differs from the Hijri date shown for the day it falls on, THEN the system SHALL show the occasion's own date and say that calendars can differ by a day. | Two calendars can disagree; some print the night before | Must |
| CAL-R7 | 1 | WHEN TSR adds or withdraws an event, or fixes a mistake made in copying a printed calendar, THEN the system SHALL show the change within 6 hours to a member whose phone is online and who opens the app, without a new release. | Events and mistakes cannot wait for a release. Sightings are no longer a reason | Must |

**Withdrawn:** from CAL-R4 and CAL-R7, the duty of TSR to publish and correct one set of month starts. No ID is withdrawn whole.

## Requirements added

| ID | Phase | Requirement (EARS) | Rationale | Priority |
|---|---|---|---|---|
| CAL-R31 | 1 | The system SHALL offer the list of printed calendars TSR has published and the TSR calendar, by name. | The owner's request | Must |
| CAL-R32 | 1 | WHEN a member chooses which calendars to follow, one at least, THEN the system SHALL show the events of those calendars only. The member's class times always show. | The owner's request | Must |
| CAL-R33 | 1 | IF a member has never chosen, THEN the system SHALL follow the TSR calendar and the one printed calendar TSR marks as the default, and SHALL show the name of the calendar the Hijri date comes from. | The calendar must work before any choice | Must |
| CAL-R34 | 1 | WHERE a member follows more than one printed calendar, the system SHALL let them pick one as the main calendar. IF the main calendar is no longer followed or offered, THEN the first followed printed calendar in the published order SHALL take its place. | One rule for the Hijri date | Must |
| CAL-R35 | 1 | WHERE followed calendars print the same date for an occasion, the system SHALL show it once with their names; otherwise it SHALL show it on each date with the name of the calendar that gives it. | No duplicates, no hidden difference | Must |
| CAL-R36 | 1 | WHEN a member shifts a Hijri month of a followed printed calendar by one day, earlier or later, THEN the system SHALL move that calendar's month start and its occasions of that month by that day, and nothing else: no other month or calendar, no event of the TSR calendar, no class time. | The sighting is local, a quiz date is not | Must |
| CAL-R37 | 1 | WHILE a month is shifted, the system SHALL show the printed date beside the shifted one, say that the member moved it, and offer to undo it. | The printed date does not change | Must |
| CAL-R38 | 1 | The system SHALL keep a member's calendar choices (calendars followed, main calendar, shifts) on the device only, apply them offline, and never apply or show them to another member who signs in there. | The owner's decision; shared phones | Must |
| CAL-R39 | 1 | WHEN a member signs out, THEN the system SHALL keep their calendar choices on that device and apply them when the same member signs in there again. | They are preferences, not private content, and there is no other copy. CAL-R10 still removes the saved calendar and classes | Must |
| CAL-R40 | 1 | WHEN the app learns that a member's account is deleted, THEN the system SHALL delete their calendar choices from that device. | Privacy | Must |
| CAL-R41 | 1 | The system SHALL say, where the choices are made, that they are kept on this device only: another device, a new phone or a reinstall starts from the default. | No surprise later | Must |
| CAL-R42 | 1 | IF a followed printed calendar gives no date in the month shown, or the main calendar gives no Hijri date for the chosen day, THEN the system SHALL say so and name the calendar. | An empty month must not read as "no occasions" | Must |
| CAL-R43 | 2 | The system SHALL fire an alert on an occasion by the date the member sees for it in the calendar the alert was set on, and SHALL move the alert WHEN the member shifts that month. | Alerts follow the member's own sighting | Must |
| CAL-R44 | Later | WHERE a member turns it on, the system SHALL keep their choices and personal events in their TSR account and show them on every device where they sign in. | The same calendar on phone and desktop; opt-in | Could |

## Phase 2 requirements changed by "on the device only"

| ID | Now |
|---|---|
| CAL-R13 | Reworded: WHEN a member sets, changes or removes an alert on a TSR event, THEN the system SHALL keep that choice on that device. |
| CAL-R17 | Reworded: as before, but shown in their calendar **on that device**. |
| CAL-R19 | Withdrawn: saving needs no connection. |
| CAL-R20 | Reworded: a personal event SHALL NOT leave the device, and no other member who signs in there SHALL see it. |
| CAL-R21 | Reworded: WHEN the app learns that the account is deleted, THEN it SHALL delete the member's personal events and alert choices from that device. |
| CAL-R22 | Reworded, now Must: the form SHALL say that the event is kept on this device only and is lost with a sign-out, a new phone or a reinstall. |
| CAL-R26 | Stands; events added in a browser stay in that browser. |
| CAL-R45 (new, Must) | WHEN a member chooses to sign out and has personal events there, THEN the system SHALL warn that they will be deleted, and delete them only if the member goes on. IF the app signs the member out by itself, THEN it SHALL keep them, hidden, for the same member. |

All other phase 2 requirements stand; CAL-R15 covers a corrected event, CAL-R43 the member's own shift.

## Acceptance examples
- **Replaced, "A moved Hijri date" (now phase 2).** Given a member has an alert on an occasion in Muharram 1449, when they shift that month a day later, then the occasion and its alert move a day, and the alert fires once, for the new date.
- **Two calendars that differ.** Given a member follows Jaffery Foundation and Anjuman-e-Hussainy Chennai, when they look at Ashura 1449, then it shows on 15 Jun 2027 marked Jaffery Foundation and on 16 Jun 2027 marked Anjuman-e-Hussainy Chennai. An occasion both print on one date shows once with both names.
- **A shifted month.** Given the main calendar is Jaffery Foundation, when the member shifts Muharram 1449 a day later, then 7 Jun 2027 is 1 Muharram, its Ashura shows on 16 Jun with "printed 15 Jun", the Chennai Ashura stays on 16 Jun (so it shows once, with both names), and a quiz in that month stays on its date. Another member sees no change.
- **Sign-out.** Given that member signs out and another signs in on the same phone, then the other sees the default calendar and no shift; when the first signs in there again, then their calendars and shift are back.
- **A second device (replaces the spec's example).** Given that member signs in on a tablet, when they open the calendar, then it shows the default, and "My calendars" says choices are kept on each device.
- **A calendar with little data.** Given a member follows only Imamia Jantri, when they open February 2027, then the days show English dates, classes and nothing else, and the screen says "Imamia Jantri has no dates for February 2027".
- **An unknown month.** Given Jaffery Foundation gives no start for Rabi' al-Thani 1449, when its follower opens September 2027, then days past 29 Rabi' al-Awwal show English dates only, also when they follow another calendar that has the start.
- **A new member.** Given a member who has never chosen, when they open the calendar, then they see the TSR calendar's events, their classes, and the default calendar's occasions and Hijri dates under its name.

## Assumptions changed
- **Withdrawn:** that staff confirm month starts by sighting. **Replaced by:** before release, a person checks once, against the printed copies, the month starts worked out from each calendar's occasions. An unchecked month is left out, and CAL-R5 applies.
- **Withdrawn:** that the last save wins between two devices; nothing is shared between devices.
- **Reworded:** every calendar is offered to every signed-in member, because the list is public; what a member sees is what they follow (CAL-R32). A member who has made any choice is not affected by a later change of the default.
- One day either way is enough: a printed calendar is itself within a day of a sighting. Two days can be allowed later without changing saved choices.
- A shift fixes one month only. The month before or after may briefly show 28 days; no day 31 is ever shown.
- The default printed calendar is **Jaffery Foundation**: it has the most dated occasions and its dates agree with one another. TSR can change the default in the published list, without a release.
- **Imamia Jantri is offered with what it has today:** 7 occasions, 1 to 23 Dec 2026. The list of calendars shows the period each one's dates cover. More dates appear without a release once a source is found.
- An occasion has one Hijri date in all calendars; only its English date differs.
- Phase 2 alerts are chosen per event, not for a whole calendar, and are kept on the device like the other choices.

## Size (replaces the table's rows for phases 1 and 2; phase 3 is unchanged)

| Phase | New tables | New routes | New screens | Also |
|---|---|---|---|---|
| 1 | 1 (the published list) | 1 | 1 with an event detail, and 1 to choose and adjust calendars | A regular import; a calendar component; the published list gives calendars, dates per calendar and month starts per calendar |
| 2 | 0 | 0 | 1 form, 1 alert picker | All on the device: alert limits, repeats and sign-out need the most testing |
| Later | 1 to 2 | 2 to 5 | 1 switch | Opt-in sync (CAL-R44): server erasure and a privacy notice come with it |

Compared with phase 1 as first planned: one screen more, no more tables or routes.
