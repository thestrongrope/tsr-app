# Video guides

Owner domain: `content` · Status: built

## 1. Purpose
A member finds the how-to videos meant for them. Which videos exist, and who sees each, changes with a server release, not a store release.

## 2. Actors and scope
- **Actors:** member, teacher, class admin, CC admin, super admin.
- **In scope:** the list, who sees each entry.
- **Out of scope:** uploading or editing on a screen, watch records, notices about a new video, the website and Publications.

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| VID-R1 | The system SHALL keep, for each video guide, a title, a one-line description, an address and the groups that may see it: all members, teachers, class admins, CC admins. Super admins see every guide. | One list | Must | Test: `api/domain/VideoGuides.Tests.cs`, `db/tests/VideoGuidesTests.cs` |
| VID-R2 | WHEN a member asks for the video guides THEN the system SHALL list only the guides for a group they belong to. | The server decides | Must | Test: `VideoGuidesTests.Each_group_gets_its_own` |
| VID-R3 | IF a person is not signed in, or is a guest, THEN the system SHALL give them no guide, title or link. | Members only | Must | Test: `VideoGuidesTests.A_signed_out_caller_and_a_guest_get_no_guide`, `spec/tests/video-guides.hurl` |
| VID-R4 | IF a guide names no group, or a group that does not exist, THEN the system SHALL refuse it before release. | A typing mistake must not ship | Must | Test: `VideoGuides.Tests.cs` `A_faulty_entry_is_refused_and_named` |
| VID-R5 | WHEN a member searches in the app THEN the system SHALL include the guides they may see, and no others. | Found by name | Must | Test: `hosts/app/test/features/search/global_search_screen_test.dart`; Patrol: `hosts/app/integration_test/personas/persona_ladies_teacher_video_guides_test.dart`, `persona_member_video_guides_test.dart` |
| VID-R6 | IF a member may see no guide THEN the app SHALL NOT show the Video guides link. | No empty page | Must | Test: `hosts/app/test/features/home/home_screen_test.dart`, `hosts/app/test/features/video_guides/video_guides_test.dart`; Patrol: `persona_member_video_guides_test.dart`, `persona_coordinator_video_guides_test.dart`, `persona_ladies_teacher_video_guides_test.dart` |
| VID-R7 | WHEN a guide is added, changed or removed THEN the installed apps SHALL show the change without a store release. | Reason for the list | Must | Test: `VideoGuides.Tests.cs` (the released list) |
| VID-R8 | WHEN a member stops being a teacher, class admin or CC admin THEN the system SHALL stop listing the guides of that group for them. | Current role only | Must | Test: `VideoGuidesTests.Leaving_a_group_takes_its_guides_away_on_the_next_request` |
| VID-R9 | IF the list cannot be fetched THEN the app SHALL say so and offer to try again. | No silent failure | Must | Test: `video_guides_test.dart` `a failure offers to try again`; Patrol: `persona_ladies_teacher_video_guides_test.dart` |
| VID-R10 | A video guide SHALL NOT appear on the website or on Publications. | For certain roles only | Must | Test: `api/tests/ContentGuardTests.cs`, `hosts/site/tests/PublicationsTests.cs` |

## 5. Rules and permissions
No permission of its own. Teacher: teaches an active class. Class admin: marked as one in an active class they do not teach. CC admin: role 5. Super admin: role 1.

## 6. Interfaces
- **App:** the page `/video-guides` (`hosts/app/lib/features/video_guides/`); a "Video guides" link on Home, a row on Me and a search group, each only when the list is not empty. A video opens outside the app.
- **API:** `GET /video-guides` (`spec/api.yaml`, `spec/tests/video-guides.hurl`).
- **List:** `api/video-guides.json`, built into the API; adding one: `docs/deployment.md`, "Media that is not in the repository".

## 7. Data
No tables and no member data.

## 9. Known limitations, gaps and open questions
- When the list cannot be fetched, Home and Me show no link; search names the video guides as not searched.
- App builds up to 2.1.0 show three Home buttons with rules of their own.
