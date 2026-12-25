# Submit feedback (screen: "Send feedback")

Owner domain: `platform` · Status: live (sample slice; review built, issue 168)

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
A signed-in member sends a short message to the TSR team from the app. Each message is stored once, even
when the app has to resend it because a reply was lost, so the team sees every message exactly once.
A reviewer reads the messages, unhandled first, and marks each one handled or unhandled. When marking one handled, the reviewer can tell the
sender, with a note: the sender gets one message in the app. A reviewer can also say that work on an item has started. The member reads all their own
feedback in "My feedback", with its state: Received, In progress or Closed.

## 2. Actors and scope
- **Actors:** member (sends), the app (resends safely), reviewer (reads the queue and marks items; section 3, FEEDBACK-R20 to R34), the sender (is told: FEEDBACK-R35 to R44; follows their feedback: R55 to R66).
- **In scope:** sending one message; safe resend; limits and errors; reviewing: the list, the two marks, and saying that work has started; telling the sender that their feedback is handled; a member's own list with its states.
- **Out of scope:** attachments; a conversation (the member cannot answer the message, but can send new feedback); taking back a message; assigning an item; exporting; an alert for each new message.

## 3. Requirements (current behaviour)
Locations: `C` = `spec/tests/SubmitFeedbackContractTests.cs`, `U` = `api/domain/<Name>.Tests.cs`,
`A` = `app/test/submit_feedback_view_model_test.dart`, `D` = `db/tests/FeedbackReviewTests.cs`, `H` = `spec/tests/feedback-review.hurl` (run by `tools/contract-edge.sh test` and `parity`),
`P` = `domains/access/api/domain/PermissionsSnapshot.Tests.cs`. For telling the sender: `T` = `db/tests/FeedbackToldTests.cs`, `N` = `spec/tests/feedback-told-new-api.hurl` (new API only),
`W` = `hosts/app/test/features/admin/feedback_review_test.dart`, `I` = `hosts/app/test/features/notifications/inbox_reload_test.dart`,
`E` = `hosts/app/integration_test/personas/persona_super_admin_feedback_handled_test.dart` (Patrol). For the states and the member's own list: `S` = `db/tests/FeedbackStateTests.cs`, `K` = `spec/tests/feedback-state-new-api.hurl` (new API only),
`G` = `api/domain/FeedbackState.Tests.cs`, `M` = `hosts/app/test/features/feedback/my_feedback_screen_test.dart`, `F` = `hosts/app/integration_test/personas/persona_super_admin_my_feedback_test.dart` (Patrol).

**API**

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| FEEDBACK-R1 | WHEN a permitted member sends a valid client id and text THEN the system SHALL store the message and return 201 with its id | the core action | Must | Test: C `A_member_sends_feedback_and_gets_201_with_an_id` |
| FEEDBACK-R2 | WHEN the same member sends again with a client id already stored for them THEN the system SHALL return 201 with the stored id and SHALL NOT store a second message | a lost reply must not duplicate a message | Must | Test: C `A_replay_with_the_same_clientId_returns_the_same_id` |
| FEEDBACK-R3 | WHEN a resend carries different text THEN the system SHALL keep the stored text and ignore the new text | the first stored version is the message | Should | Test: none yet (section 9) |
| FEEDBACK-R4 | WHEN a different member sends a client id that another member already used THEN the system SHALL store a new message for them | client ids are unique per member, not globally | Must | Test: none yet (section 9) |
| FEEDBACK-R5 | IF the caller is not signed in THEN the system SHALL return 401 with a `{"detail"}` body | the app shows one error shape | Must | Test: C `Without_sign_in_it_is_401_with_a_detail` |
| FEEDBACK-R6 | IF the caller lacks `feedback:create:self` THEN the system SHALL return 403 with a `{"detail"}` body | permissions go through `access` | Must | Test: none yet (section 9) |
| FEEDBACK-R7 | IF the client id is missing, or after trimming is not 1-36 of `[A-Za-z0-9-]`, THEN the system SHALL return 422 with detail "clientId is required" | the id must be usable as a stored key | Must | Test: C `A_missing_clientId_is_422`; U `ClientId` `Other_ids_are_refused`, `Uuid_like_ids_are_accepted` |
| FEEDBACK-R8 | IF the text is empty or only spaces after trimming THEN the system SHALL return 422 and store nothing | an empty message has no value | Must | Test: C `Empty_text_is_422`; U `FeedbackText` `Empty_text_is_refused` |
| FEEDBACK-R9 | IF the text after trimming is longer than 2000 characters, counted per FEEDBACK-D1, THEN the system SHALL return 422 | bounded storage and review effort | Must | Test: C `Text_over_2000_characters_is_422`; U `FeedbackText` `Exactly_the_limit_is_accepted`, `One_over_the_limit_is_refused`, `Arabic_marks_count_as_code_points_like_php`, `An_emoji_counts_once` |
| FEEDBACK-R10 | The system SHALL store the text with surrounding spaces trimmed | stray spaces are not content | Should | Test: U `FeedbackText` `Text_is_trimmed` |
| FEEDBACK-R11 | IF a resend carries invalid text THEN the system SHALL return 422, even though the client id is already stored | validation runs before the stored-message lookup | Could | Test: none yet (section 9) |
| FEEDBACK-R12 | WHEN a new message is stored THEN the system SHALL publish `platform.feedback_submitted` | other domains react without reading this table | Must | Test: none yet (section 9) |
| FEEDBACK-R13 | WHEN a resend returns a stored message THEN the system SHALL NOT publish an event | one event per message | Must | Test: none yet (section 9) |

**App**

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| FEEDBACK-R14 | IF the text is empty THEN the app SHALL NOT send it | save a pointless round trip | Should | Test: A `empty text cannot be sent and never reaches the API` |
| FEEDBACK-R15 | IF the text is over the limit (FEEDBACK-R9) THEN the app SHALL NOT send it | immediate feedback to the member | Should | Test: A `text over the limit cannot be sent` |
| FEEDBACK-R16 | WHEN a send gets no answer and the member retries THEN the app SHALL reuse the same client id | makes the retry a safe resend (FEEDBACK-R2) | Must | Test: A `a retry after no answer reuses the same client id, so it is a safe replay` |
| FEEDBACK-R17 | WHEN a message is sent THEN the app SHALL clear the text and thank the member | confirms success | Should | Test: A `a sent message clears the text and thanks the member` |
| FEEDBACK-R18 | WHEN a message is sent THEN the app SHALL use a new client id for the next message | the next message is a new message | Must | Test: A `the next message after a sent one gets a new client id` |
| FEEDBACK-R19 | WHEN the API refuses a message THEN the app SHALL show the API's detail | the member sees why | Should | Test: A `a refusal shows the API detail` |

**Review (issue 168; routes `GET /admin/feedback`, `POST /admin/feedback/{id}/handle` and `/unhandle`)**

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| FEEDBACK-R20 | IF the caller is not signed in, or is signed in without the feedback review permission, THEN the system SHALL refuse to list or mark feedback, show no item and change nothing | the messages are members' own words | Must | Test: H "no sign-in", "without feedback:review"; D `A_caller_without_feedback_review_changes_nothing_and_leaves_no_audit_row`, `The_list_needs_a_sign_in`, `A_mark_needs_a_sign_in` |
| FEEDBACK-R21 | WHEN a reviewer asks for a page of the list THEN the system SHALL answer the items of that page, each with its text, when it was sent, the sender's name and member number, whether it is handled, when and by which reviewer, whether the sender has an account, when and with what note the sender was told, and its state | a reviewer sees who said what and what is done | Must | Test: H "the page fields"; D `The_list_carries_each_field_with_html_decoded_text_and_the_sender` |
| FEEDBACK-R22 | The system SHALL order the list: unhandled items first, newest sent first; then handled items, most recently handled first; equal items by sent time, newest first, and then the newer item first | one list a reviewer works down | Must | Test: H "the order"; D `Unhandled_items_come_first_newest_first_then_handled_items_newest_handled_first`, `Equal_times_are_ordered_by_id_newest_first` |
| FEEDBACK-R23 | WHEN a reviewer asks for a page THEN the system SHALL answer the number of unhandled items and the number of handled items in the whole list, and the page number and page size it used | the screen shows what is left | Must | Test: H "counts and paging"; D `Paging_and_counts_cover_the_whole_queue` |
| FEEDBACK-R24 | The system SHALL use a page size of 50 when none is asked for, SHALL bring a page size below 1 up to 1 and one above 100 down to 100, and SHALL read a page number below 1 as page 1 | a bad number must not fail the list | Must | Test: U `FeedbackReview` `Paging_reads_query_values_as_php`, `The_offset_of_a_huge_page_does_not_overflow`; H "bad paging numbers" |
| FEEDBACK-R25 | WHEN a reviewer marks an unhandled item handled THEN the system SHALL record it as handled, with the time and the reviewer, and answer the item | the item moves below the unhandled ones | Must | Test: H "handle"; D `Handling_stores_the_time_and_the_reviewers_user_id` |
| FEEDBACK-R26 | WHEN a reviewer marks a handled item unhandled THEN the system SHALL clear its handled time, its reviewer and that work had started, keep when and with what note the sender was told, and answer the item | a mark made by mistake is undone | Must | Test: H "unhandle"; D `Unhandling_clears_the_time_and_the_reviewer` |
| FEEDBACK-R27 | WHEN a reviewer marks an item that is already in the state asked for THEN the system SHALL change nothing and answer the item as it is | a repeated tap is harmless | Must | Test: H "repeat marks"; D `A_repeated_mark_changes_nothing_and_logs_nothing`, `Two_reviewers_marking_at_once_log_one_change` |
| FEEDBACK-R28 | WHILE an item has no sender account, a sender with no member number, a sender with no name, or a sender whose account deletion is complete, the system SHALL answer "Former member" as the name and no member number | a deleted account leaves its feedback | Must | Test: H "former members"; U `FeedbackReview` `IsFormerMember_follows_php`; D `A_missing_sender_a_blank_name_and_a_completed_deletion_all_read_as_a_former_member` |
| FEEDBACK-R29 | IF the item named does not exist, or its number is not a positive whole number of at most 18 digits, THEN the system SHALL answer that the item was not found and change no item. A number that is not well formed is refused before anything is recorded or counted; a well-formed number of an item that does not exist is recorded and counted as PHP does | a stale list or a bad link | Must | Test: H "not found"; U `FeedbackReview` `IdOf_accepts_1_to_18_ascii_digits_above_0`; D `A_malformed_id_records_nothing_and_a_missing_one_records_only_the_audit_row`, `A_missing_id_uses_up_one_of_the_120_marks_and_a_malformed_one_uses_none` |
| FEEDBACK-R30 | IF one reviewer asks for the list more than 120 times in an hour, or marks, starts or unstarts more than 120 times in an hour (the list counted separately), THEN the system SHALL refuse the request and change nothing | a runaway client must not hammer the list | Should | Test: D `The_list_allows_120_calls_an_hour_per_reviewer`, `Marks_allow_120_calls_an_hour_across_handle_and_unhandle`; S `The_four_marks_share_120_calls_an_hour` |
| FEEDBACK-R31 | IF the list cannot be read or a mark cannot be saved THEN the system SHALL say that something went wrong and leave every item as it was | no half-saved mark | Must | Test: D `A_list_that_cannot_be_read_answers_500`, `A_mark_that_cannot_be_saved_answers_500_and_changes_nothing` |
| FEEDBACK-R32 | WHEN a reviewer reads the list, or marks, starts or unstarts an item THEN the system SHALL record the admin action under the rule every admin action follows, and for a mark SHALL also record which item, which reviewer and, on unhandling, who had handled it and when | a mark can be traced | Must | Test: D `A_super_admins_list_writes_an_audit_row_and_a_named_reviewer_leaves_none`, `A_super_admins_marks_each_write_an_audit_row_and_a_named_reviewer_leaves_none`, `A_first_handle_logs_one_line_with_the_item_and_the_reviewer`, `Marks_log_the_item_the_reviewer_and_the_previous_handler`; S `Starting_and_unstarting_change_the_state_once_log_no_text_and_send_nothing` |
| FEEDBACK-R33 | WHILE a person holds the feedback review permission and no other admin permission, the system SHALL still tell the app to show them the Manage tab | otherwise a reviewer who is given only this permission has no way to the list (owner's decision, 2 Dec 2026; PHP does not do this) | Must | Test: P `An_admin_module_permission_gives_the_manage_tab_and_three_of_them_only_at_scope_all` (`feedback:review:all`), `There_are_PHPs_18_admin_module_permissions_the_search_report_and_feedback_review` |

**Telling the sender (issue 437)**

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| FEEDBACK-R34 | WHEN a reviewer marks an item handled THEN the app SHALL first ask whether to tell the sender (on by default), with an optional note of at most 500 characters. WHILE the sender has no account, or was told before, the question SHALL say so instead of offering it | the reviewer knows whether there is something to say | Must | Test: W `the question opens with telling on and nothing sent`, `cancelling changes nothing`, `with telling off, no note is asked for or sent`, `a note over 500 code points cannot be sent`, `a sender with no account or told before is not offered`; U `FeedbackReply`; T `A_note_over_500_characters_or_a_malformed_body_is_refused_and_changes_nothing` |
| FEEDBACK-R35 | WHEN a reviewer marks an item handled and chooses to tell the sender THEN the system SHALL put one message in the sender's inbox and queue it for each of their phones | the inbox keeps it for a member who has push turned off | Must | Test: T `Telling_the_sender_puts_one_message_in_their_inbox_and_queues_one_push_for_each_device`, `A_sender_with_no_device_still_finds_the_message_in_their_inbox`; N; E |
| FEEDBACK-R36 | The message SHALL thank the member, say that their feedback was looked at, quote it and carry the reviewer's note when there is one. The phone's notification quotes the first 80 characters, on one line; the inbox quotes the whole | the member must know which feedback is meant; a phone cuts long text | Must | Test: U `FeedbackReply` `The_message_has_the_note_or_says_the_team_looked_at_it`, `The_start_is_one_line_of_at_most_80_characters_and_never_splits_an_emoji` |
| FEEDBACK-R37 | WHEN the member opens the message THEN the app SHALL show their whole feedback and the whole note | as above | Must | Test: T `The_inbox_holds_the_whole_feedback_and_note_with_no_link_and_the_push_only_the_start`; I `a tapped message shows its whole text`; E |
| FEEDBACK-R38 | The message SHALL NOT name the reviewer | the answer is from TSR | Must | Test: T `Nothing_the_member_reads_or_the_queue_holds_names_the_reviewer` |
| FEEDBACK-R39 | IF the item is already handled, or its sender was told before, THEN the system SHALL NOT tell the sender again, and SHALL say so to the reviewer | a repeated tap or a corrected mistake must not send twice | Must | Test: T `A_sender_is_told_once_whether_the_item_is_handled_twice_or_unhandled_and_handled_again`, `A_sender_who_was_not_told_the_first_time_can_be_told_the_second`, `Two_reviewers_telling_at_once_send_one_message`; W `the reviewer is told what the server did`, `the result is shown when the card has left the screen` |
| FEEDBACK-R40 | IF the sender has no account any more THEN the system SHALL mark the item handled, send nothing and tell the reviewer so | the reviewer must not think a message went out | Must | Test: T `An_item_whose_sender_has_no_account_is_handled_and_nothing_is_sent`, `A_sender_with_an_account_and_a_blank_name_is_told`; N; W |
| FEEDBACK-R41 | IF the message cannot be recorded THEN the system SHALL leave the item unhandled and say that something went wrong | an item marked told must have been told | Must | Test: T `A_message_that_cannot_be_recorded_leaves_the_item_unhandled_and_nothing_queued`, `Without_a_supplier_of_the_message_the_item_stays_unhandled`; W `if saving fails, surfaces error and keeps item as it was` |
| FEEDBACK-R42 | The reviewers' list SHALL show, on a handled item, whether the sender was told, when, and the note | another reviewer sees what was said | Should | Test: T `The_list_shows_whether_the_sender_was_told_and_the_note`; W `a handled card shows whether the sender was told and the note` |
| FEEDBACK-R43 | WHEN an app that does not ask marks an item handled THEN the system SHALL mark it and send nothing | older apps do not ask the reviewer | Must | Test: T `A_request_that_does_not_ask_marks_the_item_and_sends_nothing`; N |
| FEEDBACK-R44 | WHEN a member opens the inbox, or taps a notification that leads to it, THEN the app SHALL load the newest messages | a message that has just arrived must be in the list | Must | Test: I `opened again, it loads the first page and shows it once`, `a tapped push reloads an inbox that is already open`, `a push tapped during a load is not lost` |

**States and the member's own list (issue 459)**

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| FEEDBACK-R55 | The system SHALL hold each item in one state: Received, In progress or Closed. An unhandled item is Received until a reviewer marks it In progress; a handled item is Closed | the asker wants to know if it is being worked on | Must | Test: G; S `The_review_list_gives_each_state_and_keeps_in_progress_among_the_unhandled` |
| FEEDBACK-R56 | WHEN a reviewer marks an open item In progress, or back to Received, THEN the system SHALL record the state and send no message | the list shows it; a message for each step is noise | Must | Test: S `Starting_and_unstarting_change_the_state_once_log_no_text_and_send_nothing`, `Without_the_review_permission_or_a_sign_in_nothing_changes`; K; W group `states (#459)`; F |
| FEEDBACK-R57 | WHEN a Closed item is marked unhandled THEN the system SHALL return it to Received | one rule for a corrected mistake; an item that is not handled is unchanged (FEEDBACK-R27) | Must | Test: S `Unhandling_a_closed_item_returns_it_to_received_and_leaves_an_open_one_in_progress`; K |
| FEEDBACK-R58 | WHILE a reviewer uses an older app, the system SHALL let them list, handle and unhandle items as before | installed apps cannot be updated at once | Must | Test: H; W `the state is read, and an older server without one still works` |
| FEEDBACK-R59 | WHEN a member opens "My feedback" THEN the app SHALL list all their feedback, newest first, each with its text, date and state | one place to look | Must | Test: S `A_member_reads_all_their_feedback_newest_first_with_its_state_and_no_reviewer`, `The_list_comes_in_pages_of_50`; K; M; F |
| FEEDBACK-R60 | WHILE an item is Closed and its member was told with a note, the list SHALL show the note on it | the answer stays with the question | Must | Test: S `The_note_shows_only_while_the_item_is_closed`, `An_item_closed_without_a_note_has_none`; K; M; F |
| FEEDBACK-R61 | The system SHALL show a member only their own feedback, and SHALL NOT name any reviewer to them | FEEDBACK-R38 | Must | Test: S `A_member_never_reads_another_members_feedback_whatever_they_ask`, `The_list_needs_a_sign_in_and_the_right_to_send_feedback`; K |
| FEEDBACK-R62 | IF the list cannot be loaded THEN the app SHALL say so and offer to try again, and SHALL NOT show an empty list | "nothing here" would read as "lost" | Must | Test: S `A_list_or_a_start_that_fails_answers_500_and_is_logged`; M |
| FEEDBACK-R63 | WHEN a member has no feedback THEN the app SHALL say so and offer to send some | an empty page should lead somewhere | Should | Test: M |
| FEEDBACK-R65 | IF an item is Closed THEN the system SHALL refuse to mark it In progress until it is marked unhandled | reopening is a deliberate step | Must | Test: S `A_closed_item_can_be_neither_started_nor_unstarted`, `Closing_and_starting_at_once_leave_the_item_closed`; K; W |
| FEEDBACK-R66 | WHILE a reviewer closes an item without a note, or without telling the sender, the app SHALL say that the member will see only "Closed"; for a sender told before with a note, that the member will see that note; for a sender with no account, neither | a request we turn down deserves a reason | Should | Test: W `the question says when the member will see only Closed`, `what the member will see: ...` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| FEEDBACK-Q1 | Security | Checks run in this order: signed in (401), permitted (403), client id valid (422), text valid (422), then lookup or store | no information leaks to unauthorised callers | Must | Inspection: `api/features/submit-feedback/SubmitFeedback.cs` `HandleAsync` |
| FEEDBACK-Q2 | Privacy | The message text never appears in events, logs or telemetry; the event carries only `feedbackId`, `userId`, `submittedAt` | the text is member-written and may hold personal data | Must | Inspection: `SubmitFeedback.cs` `FeedbackSubmitted`; Test: none yet for logs/telemetry (section 9) |
| FEEDBACK-Q3 | Reliability | Two simultaneous sends with the same member and client id store one message | concurrent retries happen on poor networks | Must | Inspection: `SubmitFeedback.cs` `StoreOnceAsync` (unique key plus duplicate-key recovery); Test: none yet (section 9) |
| FEEDBACK-Q4 | Reliability | The event exists if and only if the message was stored (same transaction) | no lost or phantom events | Must | Inspection: `SubmitFeedback.cs` `InsertAsync`, `shared/api/Outbox.cs` |
| FEEDBACK-Q5 | Compatibility | Store-live app builds keep working: no field or route removed or renamed; errors stay `{"detail"}` | installed apps cannot be updated at once | Must | Test: every case in C passes against each release |
| FEEDBACK-Q6 | Compatibility | For the same synthetic data, listing and both marks answer on the new API as on PHP: status, fields, order and messages (excepted: the Manage tab of FEEDBACK-R33, and what issue 437 adds: the fields `toldAt`, `toldNote`, `senderHasAccount` and `tellResult`, and sending; and what issue 459 adds: the field `state`) | the app must not notice which side answers | Must | Test: H, on both sides (`tools/contract-edge.sh test` and `parity`); `hosts/api/tests` (`RouteSurfaceTests`, `GatewayTests`, `SqlBoundaryTests`); `db/tests/PublishedViewsTests.cs` |
| FEEDBACK-Q7 | Privacy | The text of the feedback and the note never appear in logs, events or telemetry | they may hold personal data | Must | Test: T `No_log_line_and_no_event_carries_the_feedback_or_the_note`, `A_message_that_cannot_be_recorded_leaves_the_item_unhandled_and_nothing_queued` |
| FEEDBACK-Q8 | Privacy | Completing an account deletion erases the copies of the member's feedback and the note held in the inbox and the push queue, also when a reviewer marks an item at the same moment | deletion already erases the feedback itself | Must | Test: T `Completing_a_deletion_leaves_no_copy_of_the_members_feedback_or_the_note`, `A_deletion_that_meets_a_mark_in_progress_erases_its_message_too` |
| FEEDBACK-Q9 | Privacy | The send history of notifications leaves out the messages that answer feedback, for every reader | they quote a member's words, and the right to see the history can be held without the right to review feedback | Must | Test: T `The_send_history_leaves_out_the_answers_to_feedback` |


## 5. Rules and permissions
- Sending, and reading one's own feedback, need `feedback:create:self` (held by every registered member).
- Reviewing needs `feedback:review` (action `feedback:review:all`: held by role 1 and by a named grant). A holder gets the Manage tab (FEEDBACK-R33). Only the privileged roles (1, 3, 4, 5, 7) leave an admin access row; a role 0 reviewer with a named grant leaves none, as PHP.

## 6. Interfaces
- **Screens:** Send feedback (the member app's: `hosts/app/lib/features/feedback/screens/send_feedback_screen.dart`; the first sample: `app/lib/features/submit_feedback/`); the review list and its question (`hosts/app/lib/features/admin/`).
- **API:** `POST /feedback` `{clientId, text}` → 201 `{id}`; errors per FEEDBACK-R5 to R9. Contract tests: `spec/tests/`.
- **Review API:** `GET /admin/feedback?page=&pageSize=` → `{items, counts, page, pageSize}`; `POST /admin/feedback/{id}/handle` with the optional body `{tellSender, note}`, and `/unhandle` → `{item, tellResult}` (`told`, `not_asked`, `already_handled`, `already_told`, `no_account`; null for unhandle); errors 401, 403, 404 "Feedback item not found", 422 (handle: a bad body or note), 429, 500. Slices `features/admin-feedback-list` and `features/admin-feedback-mark`; shared reads and rules `api/domain/FeedbackReview.cs`; shapes in `spec/api.yaml`.
- **States API (issue 459):** `POST /admin/feedback/{id}/start` and `/unstart` → the marks' answer; also 409 "This feedback is closed. Mark it unhandled first.". `GET /feedback?page=&pageSize=` → `{items: [{id, text, createdAt, state, note}], total, page, pageSize}`. Slices `features/admin-feedback-start` and `features/my-feedback`. The screen: `hosts/app/lib/features/feedback/screens/my_feedback_screen.dart`, route `/my-feedback`, opened from Me, Send feedback and search.
- **Delivery:** platform's port `IFeedbackNotice`, supplied by notifications (`FeedbackNoticeSupply`), on the mark's own transaction. The push worker sends what is queued.
- **Events:** publishes `platform.feedback_submitted` `{feedbackId, userId, submittedAt}` through the outbox.

## 7. Data
- **Table:** `feedback` (owned by `platform`): `user_id`, `client_id`, `message`, `created_at`, `handled_at`, `handled_by`, `started_at`, `told_at`, `told_note`;
  unique `(user_id, client_id)`.
- **Review reads:** `membership.v_members` (the sender) and `identity.v_completed_deletions` (a completed deletion), views only. A mark sets or clears `handled_at` and `handled_by` (a `users.id`), and unhandling clears `started_at`; start and unstart write only `started_at`. Each is one transaction that locks the row.
- **PII:** `message` is member-written free text and may contain personal data.
- **Copies:** a told member's inbox message (notifications) and queued pushes (`outbound_messages`, dedupe key `feedback-handled:<id>:...`) quote the feedback and the note. No route but the member's own inbox shows the message (FEEDBACK-Q9).
- **Account deletion:** completing one deletes the feedback and empties its pushes (payload and recipient) (`PlatformCommands.EraseFeedbackAsync`), then deletes the messages (`NotificationsErasure.EraseFeedbackNoticesAsync`), in that order:
  the first waits for a mark in progress, so the second sees its message. `user_id` and `handled_by` are plain integers, not foreign keys (a domain never references another domain's tables).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| FEEDBACK-D1 | Text length is counted in Unicode code points | matches PHP `mb_strlen`, so both implementations accept the same messages |
| FEEDBACK-D2 | Resends are recognised by an app-generated client id | the app can resend safely without an extra round trip |
| FEEDBACK-D3 | Missing or malformed fields return 422, never 400 | one error shape for the app |
| FEEDBACK-D4 | The review answers as PHP does (feedback_admin.php, models/feedback.php): the list order ends with the higher id; `text` and `sender.name` are HTML-decoded; times are UTC `yyyy-MM-ddTHH:mm:ss` with no zone; there is no `handledByName`; `handledBy` is the reviewer's `users.id` | the store-live app already reads these shapes |
| FEEDBACK-D5 | Handle, unhandle, start and unstart share one limit of 120 an hour per reviewer (bucket `feedback_toggle`); the list has its own 120 (`feedback_list`). A refused call is not counted. The limit is in memory per API process (PHP keeps it in a file) | as PHP |
| FEEDBACK-D6 | A malformed id is 404 before the audit row and the count; a well-formed id of no item writes the audit row and counts, then 404 | as PHP (it audits before it looks the item up) |
| FEEDBACK-D7 | An empty `pageSize=` reads as 0 and becomes 1, not 50; junk such as `abc` reads as 0; `2abc` reads as 2 | PHP's `(int)` cast |
| FEEDBACK-D8 | A former member is a null or 0 user, a missing or 0 member number, a blank name after PHP's trim, or a completed deletion of the number; "Former member" is enough until erasure of feedback is built (completing a deletion already erases the member's feedback) | as PHP |
| FEEDBACK-D9 | Not PHP, and invisible in a normal run: a mark runs in one transaction with `select ... for update` (two reviewers cannot both log a change); the handled time is the API's clock, not the database's `NOW()`; a page number so large that PHP's offset becomes a float answers an empty page; an empty message text is not mapped to PHP's `0`; an unexpected failure of the list is caught as a database or timeout failure (a mark catches everything, as PHP), logged as `feedback.list_failed` or `feedback.update_failed` and answered 500 | safer; same answers |
| FEEDBACK-D10 | A holder of only `feedback:review` gets `navigation.manage` true (FEEDBACK-R33), and this API sends the permission in the admin module list, which PHP does not | owner's decision, 2 Dec 2026 |
| FEEDBACK-D11 | A member is told once per item: `told_at` stays when the item is marked unhandled. A note is kept only when it was sent | a mistake corrected must not send twice |
| FEEDBACK-D12 | "No account" is no user, no member number or a completed deletion. A member with an account but a blank name is told, although the list calls them "Former member" (FEEDBACK-D8) | they can still read the message |
| FEEDBACK-D13 | The reviewer's words after a mark come from the server's `tellResult`, not from what was asked | a retry after a lost answer must not mislead |
| FEEDBACK-D14 | The state is worked out from `handled_at` and `started_at` and never stored; `handled_at` wins | older apps set only the first, so a stored state could contradict it |
| FEEDBACK-D15 | An item closed with a note, reopened and closed again shows the first note; feedback sent before issue 459 is shown too | a member is told once (FEEDBACK-D11); owner's decision, 25 Dec 2026 |

## 9. Known limitations, gaps and open questions
- **Test gaps:** FEEDBACK-R3, R4, R6, R11, R12, R13; Q2 (automated PII check of logs and telemetry); Q3 (concurrent sends).
- **Review:** the revision header `X-Permissions-Revision` of a member who holds only `feedback:review` differs between PHP and the new API while the gateway splits paths (the app may fetch its permissions again more often). `feedback:review:all` is not in the grantable list (`admin-permission-member.hurl`), so a grant by name needs a direct database insert today. PHP's limit file is hourly: do not run the parity side more than about 10 times an hour.
