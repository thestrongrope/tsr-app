> **Carried over from tsr-account (19 Dec 2026).** This is the write-up of that repository's spike 1170, unchanged below this note. It was read from the PHP-era code on 25 Nov 2026: `mobile/` is now `hosts/app/`, the PHP files it cites (`web/...`, `migrations/...`) are in the archived repository, and `#1169` is now issue 35 here. Plugin versions and line numbers may have moved; check before relying on one.

# Spike #1170: desktop sign-in, notifications, super admin screens

Part of #1169. Read-only spike, 2026-11-25. Read from code on `develop` (b2a5fc70), the locked
plugin versions in `mobile/pubspec.lock` and their sources in the local pub cache, plus Firebase and
FlutterFire docs. No desktop build was run (see "Not verified").

## 1. Signing in on Windows and macOS

**Today's provider.** Firebase Auth (`docs/dev/identity.md`). The app offers Google
(`google_sign_in` 7.2.0 → `signInWithCredential`), email and password, and Apple on iOS only
(`mobile/lib/features/auth/providers/auth_provider.dart:630-735`). After any of them it sends the
Firebase ID token to `POST /auth/link`. The server only checks `iss`/`aud`/signature for the project
(`web/firebase-id-token-verifier.php`), so **any client that ends up with a Firebase ID token for the
project works with no server change.** No phone auth.

**Plugin support (platforms declared in each locked plugin's pubspec):**

| Plugin | macOS | Windows | Used for |
|---|---|---|---|
| firebase_core 4.15.0, firebase_auth 6.7.0 | yes (beta) | yes, see below | sign-in |
| google_sign_in 7.2.0 | yes (via google_sign_in_ios) | **no** | Google sign-in |
| firebase_messaging 16.7.0 | yes (beta) | **no** | push |
| firebase_crashlytics 5.4.0 | yes | **no** | crashes |
| firebase_analytics 12.6.0 | yes (beta) | **no** | screen views |
| webview_flutter 4.14.1 | yes | **no** | guides, articles, syllabus |
| open_filex 4.7.0 | **no** | **no** | syllabus file open (`syllabus_screen.dart:412`) |
| flutter_local_notifications, flutter_secure_storage, share_plus, path_provider, url_launcher, connectivity_plus, device_info_plus, package_info_plus, flutter_timezone | yes | yes | |

**Windows.** `firebase_auth` on Windows wraps the Firebase C++ SDK.
- Firebase C++ docs, setup page: desktop support is "a **beta** feature... intended only for workflows
  during the development of your game, not for publicly shipping code". The platform table marks
  macOS and Windows "(beta)" and says desktop support "is intended for development purposes".
- `Auth::SignInWithProvider` (C++ reference): "supported only on iOS, tvOS and Android... On other
  platforms this method will return... kAuthErrorUnimplemented". So
  `signInWithProvider(GoogleAuthProvider())`, which the plugin forwards to C++
  (`firebase_auth-6.7.0/windows/firebase_auth_plugin.cpp:810`), fails on Windows.
- `signInWithCredential` and email/password are implemented (`firebase_auth_plugin.cpp:689`);
  email link, phone, password reset and action codes return `unimplemented` (:498-945).
- Google blocks OAuth inside embedded webviews, and `webview_flutter` has no Windows build anyway,
  so a webview sign-in is ruled out.

**Least change for Windows:** Google OAuth in the system browser, using the loopback redirect and PKCE
with a **Desktop** OAuth client in the same Google Cloud project. Then:
- (a) `GoogleAuthProvider.credential(idToken:)` → `signInWithCredential`. This is implemented in the
  plugin but was not run, and it rests on a C++ desktop SDK that Google labels "not for publicly
  shipping code". Email and password on Windows go through the same SDK, with the same caveat.
- (b) Skip the Firebase SDK on Windows. Exchange the Google ID token through the Firebase Auth REST API
  (`accounts:signInWithIdp`) and refresh it through `securetoken.googleapis.com`. firebase_core on
  Windows is the same C++ SDK, so this also means not calling `Firebase.initializeApp` there. Firebase
  Auth is used in 4 files with 27 references: `main.dart`, `api_client.dart` (the 401 refresh,
  :42-45), `auth_provider.dart` and `sign_in_options.dart`. All of them would sit behind one small auth
  interface with a REST implementation for Windows.

Both give the same Firebase ID token, so `/auth/link` and the permission model stay as they are. (b)
avoids the beta SDK and is the safer choice for something we ship. The work is M to L.

**macOS.** `google_sign_in` supports macOS, so the existing Google code path is close to working. What
is missing:
- `mobile/lib/firebase_options.dart` throws for macOS and Windows. It needs `flutterfire configure`
  for an Apple (macOS) app and for Windows. That is client config only, no secrets.
- There is no `macos/Runner/GoogleService-Info.plist`, and the URL scheme in `macos/Runner/Info.plist`
  does **not** match the iOS reversed client id. The macOS bundle id is the same as iOS
  (`com.thestrongrope`), so the iOS OAuth client can probably be reused. Not verified.
- `macos/Runner/*.entitlements` hold `keychain-access-groups` with `$(AppIdentifierPrefix)` and
  `associated-domains`. These need an Apple team and a provisioning profile. Without them, keychain
  access (firebase_auth, flutter_secure_storage, Google sign-in) fails. **So macOS sign-in depends on
  #1169's open question: who holds the Apple developer certificate.** The `*.page.link` and
  `firebaseapp.com` applinks look like Dynamic Links leftovers and can probably be removed. Not
  verified.
- FlutterFire marks firebase_auth on macOS as beta. Unlike Windows, it wraps the native Apple SDK,
  not the C++ desktop SDK.
- `signInWithProvider` (Apple) returns `unsupported-platform` on macOS (FlutterFire error table). Apple
  sign-in stays iOS only, which matches `sign_in_options.dart:37-39`.

**Startup changes needed on both platforms** (the "least change" includes these):
- `main.dart` guards Crashlytics (:79), `GoogleSignIn.instance.initialize()` (:97) and
  `onBackgroundMessage` (:110) only with `!kIsWeb`.
- `FirebaseAnalytics...setAnalyticsCollectionEnabled` (:71) has no guard at all.
- On Windows each of these has no implementation and will likely throw `MissingPluginException`, which
  stops `appInitializationProvider` (expected, not run).
- `_registerDevice()` catches every error and does not rethrow (`auth_provider.dart:859-913`), so a
  failed FCM call does not break sign-in.
- Webview screens (guides, articles) need a fallback on Windows only, such as opening in the browser.
  `open_filex` needs one on both platforms.
- macOS: `MACOSX_DEPLOYMENT_TARGET = 10.14` in `macos/Runner.xcodeproj/project.pbxproj` disagrees with
  the Podfile's `12.0`. Raise it to match.

**Email and password** already work on both platforms, but they are a weak fallback. A super admin who
signs in with Google has no Firebase password until they use a reset flow, and the server refuses an
unverified email that matches an existing member (`subscribers.php:99-104`).

## 2. Notifications on desktop

- **Windows:** FCM is not supported. The C++ docs table lists no desktop Cloud Messaging, and
  FlutterFire marks Windows N/A. Real push would mean WNS, an app identity (MSIX or registration), and
  a second send path beside `web/functions.php`'s FCM sender. That is costly.
- **macOS:** `firebase_messaging` is beta on macOS. It needs APNs, which means a push entitlement and a
  provisioning profile under the same Apple team as above. The send side would be unchanged, since an
  FCM token is an FCM token. Medium cost, and it is blocked on the certificate.
- **Cheap partial option:** while the app is open, poll the existing in-app notifications
  (`notifications:read:self`) and show a local toast through `flutter_local_notifications`, which
  supports both. This gives nothing while the app is closed.
- **Verdict:** neither cheap nor clear. Notifications stay out of scope, as #1169 says.

## 3. Screens only super admins use

**Method.**
- Super admin is `roleid 1`. Their role grant is every `:all` permission except
  `quiz-competition`, `syllabus:read`, `content:read` and `quiz:admin`, plus later grants
  (`migrations/2026_09_27_permissions.sql:140-146` and the later `*_role_grant.sql` files).
- A screen counts as super-admin-only when its gating permission exists only at scope `all` and no
  other role holds it.
- Gates come from `mobile/lib/core/models/permissions_payload.dart:192-305`, the Manage hub
  (`features/admin/screens/admin_screen.dart:108-288`) and the web `verify()` guards.
- A few permissions are also given to named members as `user_permissions` grants. These are named here
  as "user grants" only.

**Super-admin-only screens (the MVP list for #1169):**

| Manage hub group | Screen | Permission |
|---|---|---|
| Monitoring | Access log | `audit-log:read:all` |
| Communication | Notifications (broadcast, history, dashboard) | `notifications:broadcast:all` |
| Communication | Class events | `notifications:send:all` |
| Communication | WhatsApp reminders (list, edit, run, link) | `whatsapp:manage:all` |
| Communication | Feedback review | `feedback:review:all` |
| People | Transfers & Promotions | `students:transfer:all` |
| Content | Syllabus management | `syllabus:update:all` |
| Content | Guides (list, editor) | `guides:manage:all` |
| Content | Update MCQs (Standard MCQs) | `standard-mcqs:update:all` (also user grants) |
| Administration | Access (permission grants) | `permissions:manage:all` |
| Administration | Enrol by token | `members:enrol-by-token:all` |
| Administration | Deactivated classes (and deactivate) | `deactivated-classes:manage:all` |
| Administration | Deletion requests | `deletion-requests:manage:all` |

**Super-admin-only actions inside shared screens:**
- Reject a registration (`registrations:reject:all`, `registrations_screen.dart`).
- The gender pickers on Reports, Registrations, Teachers and the Quran leaderboard (scope `all`).
- Create a class for either gender.
- Manage the MCQs of any class, and set the MCQ flag in any class.
- Link a student (`students:link:all`). The API route exists (`routes/student_link.php`); no app
  screen was found.

**Not super-admin-only, so not in the list:**
- Quiz admin: user grant `quiz:admin:all`, which role 1 does not get. Quiz reset is held by no role.
- Donors: Finance, role 7, also holds it.
- Teachers, Class admins, Copy MCQ, Reports, This week, Registrations and the Quran leaderboard: each
  has a `:gender` or `:assigned` variant.

**Web pages with no app screen:**
- Spot quizzes across classes: `create_spot_quiz.php`, `view_spot_quizzes.php`, `save_`,
  `deactivate_` and `spot_quiz_scores.php`, gated by `spot-quizzes:manage:all`. No mobile API route
  was found.
- `summary_report.php`, gated by `summary-report:read`. It was not checked whether the app's Class
  Summary covers it.
- `api_docs.php`, which stays on the web by design.

**CC admins (roleid 5, scope `assigned`) for large reports.** Role 5 holds every `:assigned`
permission (`2026_09_27_permissions.sql:155-156`). The server narrows report data to their classes
through `MisModel::reachFilter()` (`web/models/mis.php:41-63`, `c.id in (...)`). The methods that
hand-roll their role logic call `reachFilter()` as well (`mis.php:234, 265, 424, 865, 1041, 1840,
1907, 3070`). `quranrecitation.php:55` uses `assignedOnlyIds()`. In the app that
gives them:
- **Reports hub** (`features/reports/screens/reports_screen.dart`), `reports:read:assigned`:
  Conduction, Weekly, Class Summary, Student Performance, TSR at a Glance, Pending Work, Subject
  Conduction, Class Sessions, MCQ Summary, MCQ Adherence, Active Teachers.
- **Registrations**, `registrations:read:assigned`.
- **This week**, `reports:read`.
- **Copy MCQ** (`mcqs:copy:assigned`), and the class dashboards and student lists of their assigned
  classes.
- **Not** the Quran leaderboard, which has no `:assigned` scope.
- Report downloads go through `core/utils/share_bytes.dart` (share_plus). On desktop a "save to file"
  is what large reports need, which belongs in feature 7.

## Not verified

- No macOS or Windows build was run. A first macOS build pulls the Firebase pods (slow) and needs a
  signing team for the keychain entitlement. Windows cannot be built on this Mac.
- Startup failures on Windows (`MissingPluginException`) are expected from the plugin tables, not
  observed.
- Reusing the iOS OAuth client for macOS, and removing the Dynamic Links applinks.
- Google's embedded-webview block is from Google's OAuth policy, not from a doc fetched here.
- The exact meaning of FlutterFire's "(*)" Windows footnote was not retrieved. The Firebase C++ docs
  quoted above are the evidence used.

## Recommendation for #1169

- **Feature 3 (Mac): possible as written.** It needs firebase options for macOS, the Google client
  config, the startup guards, and desktop fallbacks for webview and file open. It is **blocked on the
  Apple developer team and certificate** (open question in #1169), because the keychain entitlement
  needs it.
- **Feature 2 (Windows): possible, but not "as is".** The Google sign-in the app uses does not exist on
  Windows, and the Firebase SDK there is development-only by Google's own wording. Rewrite the feature
  as "sign in with Google in the browser". Plan it at M, preferably with the REST token exchange. The
  server needs no change.
- **Feature 6 (update notice)** does not depend on sign-in or push. `web/data/app_versions.json`,
  served by `GET /app-version`, has top-level `android` and `ios` entries only. Desktop needs
  `windows` and `macos` entries plus a download link instead of a store link. This is an additive
  change to the API. Not investigated further.
- **CC admins** contradict #1169's "First audience: super admins". Their screens (above) are shared
  report screens, so adding them costs little in screens but widens the audience and the outcome
  measure. Recommend the product owner decides this as a separate story, not folded into the epic.
