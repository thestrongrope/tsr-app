/*
 * Bismehi Ta'aala Wa Be Zikre Waliyyeh
 *
 * The reviewer demo cohort -- one invented class, ten invented students and
 * the reviewer account that teaches them (#326).
 *
 * WHY THIS EXISTS. Google Play and the App Store both require their reviewers
 * to sign in and exercise the whole app, and Play explicitly refuses to let a
 * reviewer use their own account. Handing over a working account would
 * disclose real members' names, mobiles, gender, age range and location --
 * some of them children's -- to a third party. So the reviewer gets an account
 * that can see a class of people who do not exist.
 *
 * INVENTED, NOT SAMPLED. Every name, address, mobile and city below is a
 * literal written for this file. Nothing was read out of `users` and adapted.
 * Addresses use `.invalid`, which RFC 2606 reserves so nothing sent there can
 * ever be delivered, and mobiles use the UK Ofcom drama range 07700 900xxx,
 * which is reserved for fiction and never allocated to a subscriber.
 *
 * RE-RUNNABLE. Running this again drops the cohort and rebuilds it, so a
 * reviewer who edits a profile, marks attendance or cancels a class leaves no
 * lasting mess.
 *
 * HOW A DEMO ROW IS RECOGNISED, AND WHY IT IS NOT A FLAG COLUMN. The people
 * are the ones whose address ends `@demo.invalid`, and the classes are the ones
 * whose code starts `AYD` -- `AYD1` at AMMAR level and `AYD2` at MIQDAD, the
 * latter because only MIQDAD has a syllabus and therefore topic dropdowns.
 * Nothing outside this cohort uses that prefix. Neither can be edited from the
 * app: PATCH /me writes
 * only name, gender, age_range, mobile, country, state, city, language and
 * zip -- `email` and `roleid` are not in that list -- and the mobile API has
 * no class-edit route at all. So the identification is as tamper-proof as a
 * flag column would be, and it needs no schema change.
 *
 * It is also safer in the one way that matters. A flag is a marker that can be
 * set on the wrong row, and a marker on a real member turns a routine re-run
 * into a deletion of real people. An address cannot be set on a real member by
 * accident, because nothing but this file ever writes one.
 *
 * THE REVIEWER'S TOKEN AND FIREBASE UID SURVIVE A RE-RUN. Play re-reviews
 * every update, so the credentials are permanent infrastructure. Both are read
 * back before the delete and written into the new row, so the Firebase account
 * keeps pointing at the same member and nothing in either console has to
 * change.
 *
 * NO DEVICE TOKENS AND NO CONTACTABILITY. The demo members carry no
 * `user_devices` rows, so `send-notification` can never deliver to them, and
 * they are seeded `sendupdates = 'N'`, `unsubscribe = 'Y'`.
 *
 * WHAT IT DOES NOT DO. It does not create the Firebase user and it does not
 * enable the Email/Password provider. Both are console operations against the
 * live Firebase project. The address below is the one value that must match
 * the console: getOrCreateFromFirebase() looks the row up by email on first
 * sign-in and stamps the firebase_uid onto it.
 *
 * Applied only to a scratch MariaDB by tools/patrol-lane.sh and tools/reviewer-load.sh.
 */

/* ------------------------------------------------------------------ *
 * 1. Who the cohort is, what is there now, and the refusal.
 * ------------------------------------------------------------------ */

SET @reviewer_email  := 'appreview@demo.invalid';
SET @demo_email_like := '%@demo.invalid';
SET @demo_class_like := 'AYD%';

SELECT COUNT(*) AS demo_users_before FROM users WHERE email LIKE @demo_email_like;
SELECT COUNT(*) AS demo_classes_before FROM classes WHERE code LIKE @demo_class_like;

/*
 * THE CAP. This file deletes before it inserts, so it refuses when the counts are not what this
 * cohort is -- eleven people and one class, with room to spare.
 *
 * The subquery below returns two rows, which is a runtime error, and it is
 * only evaluated when the count is out of range. So an unexpected count stops
 * the script here with "Subquery returns more than 1 row" and nothing after
 * this point runs. If you see that error, look at what matches before doing
 * anything else.
 */
SELECT IF(
    (SELECT COUNT(*) FROM users WHERE email LIKE @demo_email_like) > 20
    OR (SELECT COUNT(*) FROM classes WHERE code LIKE @demo_class_like) > 2,
    (SELECT 'REFUSING - more rows match the demo cohort than it has' UNION ALL SELECT 'check before re-running'),
    'guard ok'
) AS guard;

/* ------------------------------------------------------------------ *
 * 2. Remember the reviewer's identity, then drop the cohort.
 * ------------------------------------------------------------------ */

SET @existing_token := (SELECT token FROM users WHERE email = @reviewer_email LIMIT 1);
SET @existing_uid   := (SELECT firebase_uid FROM users WHERE email = @reviewer_email LIMIT 1);

/*
 * A reviewer exercising in-app deletion -- which Apple Guideline 5.1.1(v)
 * requires them to find -- leaves a pending request behind, and the next
 * reviewer would land on the pending screen. Cancel it.
 */
UPDATE account_deletion_requests r
  JOIN users u ON u.token = r.token AND u.email LIKE @demo_email_like
   SET r.status = 'cancelled', r.cancelled_at = NOW()
 WHERE r.status IN ('pending', 'awaiting_prize_delivery');

/*
 * Deletes are JOINs to the matching rows, never `id IN (<list>)`.
 *
 * There is no safe placeholder id in this schema: `users.token` has a shared 0
 * bucket, so falling back to IN (0) when the list is empty would delete rows that
 * are not the cohort's. A join to the cohort is empty when the cohort is empty.
 */
DELETE r FROM spot_quiz_responses r
  JOIN spot_quizzes z ON z.id = r.spot_quiz_id
  JOIN classes c ON c.id = z.class_id AND c.code LIKE @demo_class_like;
DELETE r FROM spot_quiz_responses r JOIN users u ON u.token = r.token AND u.email LIKE @demo_email_like;

DELETE s FROM spot_quiz_submissions s
  JOIN spot_quizzes z ON z.id = s.spot_quiz_id
  JOIN classes c ON c.id = z.class_id AND c.code LIKE @demo_class_like;
DELETE s FROM spot_quiz_submissions s JOIN users u ON u.token = s.token AND u.email LIKE @demo_email_like;

DELETE q FROM spot_quiz_questions q
  JOIN spot_quizzes z ON z.id = q.spot_quiz_id
  JOIN classes c ON c.id = z.class_id AND c.code LIKE @demo_class_like;

DELETE z FROM spot_quizzes z JOIN classes c ON c.id = z.class_id AND c.code LIKE @demo_class_like;

DELETE a FROM class_attendance a
  JOIN class_sessions s ON s.id = a.session_id
  JOIN classes c ON c.id = s.class_id AND c.code LIKE @demo_class_like;
DELETE a FROM class_attendance a JOIN users u ON u.token = a.token AND u.email LIKE @demo_email_like;

DELETE s FROM class_sessions s JOIN classes c ON c.id = s.class_id AND c.code LIKE @demo_class_like;

DELETE cs FROM class_students cs JOIN classes c ON c.id = cs.class_id AND c.code LIKE @demo_class_like;
DELETE cs FROM class_students cs JOIN users u ON u.token = cs.token_no AND u.email LIKE @demo_email_like;

DELETE sch FROM class_schedules sch JOIN classes c ON c.id = sch.class_id AND c.code LIKE @demo_class_like;

DELETE cr FROM class_registrations cr JOIN users u ON u.token = cr.token AND u.email LIKE @demo_email_like;
DELETE d FROM user_devices d JOIN users u ON u.token = d.token AND u.email LIKE @demo_email_like;

DELETE FROM classes WHERE code LIKE @demo_class_like;
DELETE FROM users WHERE email LIKE @demo_email_like;

/* ------------------------------------------------------------------ *
 * 3. Tokens.
 * ------------------------------------------------------------------ */

/*
 * The reviewer keeps the token it already had. Students always get fresh ones
 * from above the high-water mark, and the mark is taken as the greater of the
 * real maximum and the reviewer's own token -- otherwise a preserved reviewer
 * token, which was allocated as max+1 on the first run, is handed straight
 * back out to the first student on the second.
 */
SET @reviewer_token := IFNULL(@existing_token, (SELECT IFNULL(MAX(token), 1000) + 1 FROM users));
SET @base := (SELECT GREATEST(IFNULL(MAX(token), 1000), @reviewer_token) FROM users);

SET @student_1 := @base + 1;
SET @student_2 := @base + 2;
SET @student_3 := @base + 3;
SET @student_4 := @base + 4;
SET @student_5 := @base + 5;
SET @student_6 := @base + 6;
SET @student_7 := @base + 7;
SET @student_8 := @base + 8;
SET @student_9 := @base + 9;
SET @student_10 := @base + 10;

/* ------------------------------------------------------------------ *
 * ZIP IS REQUIRED, NOT DECORATIVE. `User.isProfileComplete` on the client
 * demands name, gender, age_range, mobile, language, country, state, city AND
 * zip, and routes anyone failing it to Complete Your Profile. `zip` was absent
 * from this INSERT, so every demo row defaulted to NULL and the reviewer met
 * the same mandatory form as an unfinished real account -- the second half of
 * the same problem as the age_range labels below. The codes are each city's
 * GPO (Pune 411001, Nashik 422001), consistent with the real state and city
 * already used here; a postcode identifies a district, not a person.
 *
 * AGE_RANGE HOLDS AN ID, NOT A LABEL. `users.age_range` is `varchar(200)`, so
 * it accepts '26 to 40' without complaint -- but every real row holds the
 * numeric `age_ranges.id` as a string ('1'..'4'), and the mobile client parses
 * the field with an int parser. A label therefore reads back as NULL, the app
 * decides the profile is incomplete, and the user is sent to Complete Your
 * Profile instead of the app. For the reviewer account that means a store
 * reviewer meets a mandatory form before seeing anything, which is the one
 * outcome this whole cohort exists to avoid. The ids below are, per
 * `age_ranges`: 1 = Less than 15, 2 = 15 to 25, 3 = 26 to 40, 4 = Above 40.
 *
 * 4. The people. Eleven invented rows, roleid 0 -- the reviewer must
 *    never hold a role, and `send-notification` is roleid 1 only.
 * ------------------------------------------------------------------ */

INSERT INTO users
    (token, email, name, roleid, provider, firebase_uid, mobile, gender, age_range,
     country, state, city, zip, timezone, language, sendupdates, unsubscribe, createdon)
VALUES
    (@reviewer_token, 'appreview@demo.invalid', 'App Review Teacher', 0, 'firebase', @existing_uid, '447700900000', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_1, 'faiz.antaria@demo.invalid', 'Faiz Antaria', 0, 'firebase', NULL, '447700900101', 1, '2',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_2, 'hasan.bhojani@demo.invalid', 'Hasan Bhojani', 0, 'firebase', NULL, '447700900102', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_3, 'imran.chariwala@demo.invalid', 'Imran Chariwala', 0, 'firebase', NULL, '447700900103', 1, '2',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_4, 'kausar.dungarpuri@demo.invalid', 'Kausar Dungarpuri', 0, 'firebase', NULL, '447700900104', 1, '4',
     'India', 'Maharashtra', 'Nashik', '422001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_5, 'mehdi.esmailji@demo.invalid', 'Mehdi Esmailji', 0, 'firebase', NULL, '447700900105', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_6, 'nabeel.fatehi@demo.invalid', 'Nabeel Fatehi', 0, 'firebase', NULL, '447700900106', 1, '2',
     'India', 'Maharashtra', 'Nashik', '422001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_7, 'qasim.ghadiali@demo.invalid', 'Qasim Ghadiali', 0, 'firebase', NULL, '447700900107', 1, '1',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_8, 'rehan.halai@demo.invalid', 'Rehan Halai', 0, 'firebase', NULL, '447700900108', 1, '2',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_9, 'sajjad.idrisi@demo.invalid', 'Sajjad Idrisi', 0, 'firebase', NULL, '447700900109', 1, '3',
     'India', 'Maharashtra', 'Nashik', '422001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@student_10, 'yusuf.jariwala@demo.invalid', 'Yusuf Jariwala', 0, 'firebase', NULL, '447700900110', 1, '4',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW());

/* ------------------------------------------------------------------ *
 * 5. The class. `AYD1`, not `AY99`: ClassesModel::save() generates codes
 *    as the level code followed by a bare integer, so a code with a
 *    letter after it is one the generator can never produce and the demo
 *    class cannot collide with a real one however many are created later.
 *    The name says DEMO in plain sight on purpose.
 *
 *    `link` is not set: classes_before_create, a BEFORE INSERT trigger,
 *    overwrites it with a random unique string, so anything supplied here
 *    is silently discarded.
 * ------------------------------------------------------------------ */

INSERT INTO classes
    (code, name, class_level_id, language_id, gender, teacher, format,
     location, city, country, started_on, status, created_at, created_by)
VALUES
    ('AYD1', 'AMMAR DEMO', 4, 1, 1, @reviewer_token, 'Online',
     'Demo Centre', 'Pune', 'India', DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW(), @reviewer_token);

SET @class_id := LAST_INSERT_ID();

/* Monday 19:30, so the class detail screen shows a schedule and not a blank.
   `day` is an ISO weekday -- 1 = Monday .. 7 = Sunday -- which is what the web
   admin writes (the `weekdays` list in web/edit_class.php) and what the mobile
   reminder scheduler reads. This comment previously said Sunday, which would
   only be right under a 1 = Sunday numbering that nothing in the codebase
   uses; the value is unchanged, because which day the demo class falls on does
   not matter and the applied database would drift from this file if it moved. */
INSERT INTO class_schedules (class_id, day, hour, minute, timezone, created_at, created_by)
VALUES (@class_id, 1, 19, 30, 'Asia/Kolkata', NOW(), @reviewer_token);

/*
 * Enrolments. The reviewer is enrolled as well as teaching, so the
 * student-facing screens are populated too -- it costs nothing, the demo
 * class being the only class the account can see either way.
 */
INSERT INTO class_students (class_id, token_no, joined_on, status, created_at) VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_1, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_2, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_3, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_4, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_5, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_6, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_7, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_8, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_9, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW()),
    (@class_id, @student_10, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW());

/* ------------------------------------------------------------------ *
 * 6. Eight weekly sessions, oldest first. The oldest is recorded as NOT
 *    conducted, so the non-conduction reason has somewhere to show.
 * ------------------------------------------------------------------ */

INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 8 WEEK), 0, 'Teacher travelling',
     NULL, NULL, NULL,
     'Y', NULL, 'Y', NULL,
     'Y', NULL, 'Y', NULL, 'N',
     0, NOW(), @reviewer_token);
SET @session_1 := LAST_INSERT_ID();

INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 7 WEEK), 1, NULL,
     @reviewer_token, 60, 8,
     'Y', 'Surah al-Fatiha, verses 1-7', 'Y', 'Tawheed -- the oneness of Allah',
     'Y', 'Conditions of wudhu', 'Y', 'Truthfulness in speech', 'N',
     0, NOW(), @reviewer_token);
SET @session_2 := LAST_INSERT_ID();

INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 6 WEEK), 1, NULL,
     @reviewer_token, 60, 7,
     'Y', 'Surah al-Fatiha, verses 1-7', 'Y', 'Tawheed -- the oneness of Allah',
     'Y', 'Conditions of wudhu', 'Y', 'Truthfulness in speech', 'N',
     0, NOW(), @reviewer_token);
SET @session_3 := LAST_INSERT_ID();

INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 5 WEEK), 1, NULL,
     @reviewer_token, 60, 9,
     'Y', 'Surah al-Fatiha, verses 1-7', 'Y', 'Tawheed -- the oneness of Allah',
     'Y', 'Conditions of wudhu', 'Y', 'Truthfulness in speech', 'N',
     0, NOW(), @reviewer_token);
SET @session_4 := LAST_INSERT_ID();

INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 4 WEEK), 1, NULL,
     @reviewer_token, 60, 8,
     'Y', 'Surah al-Fatiha, verses 1-7', 'Y', 'Tawheed -- the oneness of Allah',
     'Y', 'Conditions of wudhu', 'Y', 'Truthfulness in speech', 'N',
     0, NOW(), @reviewer_token);
SET @session_5 := LAST_INSERT_ID();

INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 3 WEEK), 1, NULL,
     @reviewer_token, 60, 7,
     'Y', 'Surah al-Fatiha, verses 1-7', 'Y', 'Tawheed -- the oneness of Allah',
     'Y', 'Conditions of wudhu', 'Y', 'Truthfulness in speech', 'N',
     0, NOW(), @reviewer_token);
SET @session_6 := LAST_INSERT_ID();

INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 2 WEEK), 1, NULL,
     @reviewer_token, 60, 8,
     'Y', 'Surah al-Fatiha, verses 1-7', 'Y', 'Tawheed -- the oneness of Allah',
     'Y', 'Conditions of wudhu', 'Y', 'Truthfulness in speech', 'N',
     0, NOW(), @reviewer_token);
SET @session_7 := LAST_INSERT_ID();

INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 1 WEEK), 1, NULL,
     @reviewer_token, 60, 8,
     'Y', 'Surah al-Fatiha, verses 1-7', 'Y', 'Tawheed -- the oneness of Allah',
     'Y', 'Conditions of wudhu', 'Y', 'Truthfulness in speech', 'N',
     0, NOW(), @reviewer_token);
SET @session_8 := LAST_INSERT_ID();


/* ------------------------------------------------------------------ *
 * 7. Attendance, one row per member per conducted session. Present and
 *    recitation vary per member so the progress and statistics screens
 *    render a spread -- 43% to 100% attendance -- rather than a wall of
 *    identical numbers. The one non-conducted session has no rows.
 * ------------------------------------------------------------------ */

INSERT INTO class_attendance
    (session_id, token, name, extra_student, present, recitation, pages_read, assignments_done, created_at)
VALUES
    (@session_2, @student_1, 'Faiz Antaria', 0, 1, 6, 0, 0, NOW()),
    (@session_2, @student_2, 'Hasan Bhojani', 0, 1, 11, 0, 0, NOW()),
    (@session_2, @student_3, 'Imran Chariwala', 0, 1, 16, 0, 0, NOW()),
    (@session_2, @student_4, 'Kausar Dungarpuri', 0, 1, 7, 0, 0, NOW()),
    (@session_2, @student_5, 'Mehdi Esmailji', 0, 1, 12, 0, 0, NOW()),
    (@session_2, @student_6, 'Nabeel Fatehi', 0, 1, 3, 0, 0, NOW()),
    (@session_2, @student_7, 'Qasim Ghadiali', 0, 0, 0, 0, 0, NOW()),
    (@session_2, @student_8, 'Rehan Halai', 0, 1, 13, 0, 0, NOW()),
    (@session_2, @student_9, 'Sajjad Idrisi', 0, 0, 0, 0, 0, NOW()),
    (@session_2, @student_10, 'Yusuf Jariwala', 0, 1, 9, 0, 0, NOW()),
    (@session_3, @student_1, 'Faiz Antaria', 0, 1, 9, 0, 0, NOW()),
    (@session_3, @student_2, 'Hasan Bhojani', 0, 1, 14, 0, 0, NOW()),
    (@session_3, @student_3, 'Imran Chariwala', 0, 1, 5, 0, 0, NOW()),
    (@session_3, @student_4, 'Kausar Dungarpuri', 0, 1, 10, 0, 0, NOW()),
    (@session_3, @student_5, 'Mehdi Esmailji', 0, 1, 15, 0, 0, NOW()),
    (@session_3, @student_6, 'Nabeel Fatehi', 0, 0, 0, 0, 0, NOW()),
    (@session_3, @student_7, 'Qasim Ghadiali', 0, 0, 0, 0, 0, NOW()),
    (@session_3, @student_8, 'Rehan Halai', 0, 1, 16, 0, 0, NOW()),
    (@session_3, @student_9, 'Sajjad Idrisi', 0, 0, 0, 0, 0, NOW()),
    (@session_3, @student_10, 'Yusuf Jariwala', 0, 1, 12, 0, 0, NOW()),
    (@session_4, @student_1, 'Faiz Antaria', 0, 1, 12, 0, 0, NOW()),
    (@session_4, @student_2, 'Hasan Bhojani', 0, 1, 3, 0, 0, NOW()),
    (@session_4, @student_3, 'Imran Chariwala', 0, 1, 8, 0, 0, NOW()),
    (@session_4, @student_4, 'Kausar Dungarpuri', 0, 1, 13, 0, 0, NOW()),
    (@session_4, @student_5, 'Mehdi Esmailji', 0, 1, 4, 0, 0, NOW()),
    (@session_4, @student_6, 'Nabeel Fatehi', 0, 0, 0, 0, 0, NOW()),
    (@session_4, @student_7, 'Qasim Ghadiali', 0, 1, 14, 0, 0, NOW()),
    (@session_4, @student_8, 'Rehan Halai', 0, 1, 5, 0, 0, NOW()),
    (@session_4, @student_9, 'Sajjad Idrisi', 0, 1, 10, 0, 0, NOW()),
    (@session_4, @student_10, 'Yusuf Jariwala', 0, 1, 15, 0, 0, NOW()),
    (@session_5, @student_1, 'Faiz Antaria', 0, 1, 15, 0, 0, NOW()),
    (@session_5, @student_2, 'Hasan Bhojani', 0, 1, 6, 0, 0, NOW()),
    (@session_5, @student_3, 'Imran Chariwala', 0, 1, 11, 0, 0, NOW()),
    (@session_5, @student_4, 'Kausar Dungarpuri', 0, 0, 0, 0, 0, NOW()),
    (@session_5, @student_5, 'Mehdi Esmailji', 0, 1, 7, 0, 0, NOW()),
    (@session_5, @student_6, 'Nabeel Fatehi', 0, 0, 0, 0, 0, NOW()),
    (@session_5, @student_7, 'Qasim Ghadiali', 0, 1, 3, 0, 0, NOW()),
    (@session_5, @student_8, 'Rehan Halai', 0, 1, 8, 0, 0, NOW()),
    (@session_5, @student_9, 'Sajjad Idrisi', 0, 1, 13, 0, 0, NOW()),
    (@session_5, @student_10, 'Yusuf Jariwala', 0, 1, 4, 0, 0, NOW()),
    (@session_6, @student_1, 'Faiz Antaria', 0, 1, 4, 0, 0, NOW()),
    (@session_6, @student_2, 'Hasan Bhojani', 0, 1, 9, 0, 0, NOW()),
    (@session_6, @student_3, 'Imran Chariwala', 0, 0, 0, 0, 0, NOW()),
    (@session_6, @student_4, 'Kausar Dungarpuri', 0, 0, 0, 0, 0, NOW()),
    (@session_6, @student_5, 'Mehdi Esmailji', 0, 1, 10, 0, 0, NOW()),
    (@session_6, @student_6, 'Nabeel Fatehi', 0, 1, 15, 0, 0, NOW()),
    (@session_6, @student_7, 'Qasim Ghadiali', 0, 1, 6, 0, 0, NOW()),
    (@session_6, @student_8, 'Rehan Halai', 0, 1, 11, 0, 0, NOW()),
    (@session_6, @student_9, 'Sajjad Idrisi', 0, 1, 16, 0, 0, NOW()),
    (@session_6, @student_10, 'Yusuf Jariwala', 0, 0, 0, 0, 0, NOW()),
    (@session_7, @student_1, 'Faiz Antaria', 0, 1, 7, 0, 0, NOW()),
    (@session_7, @student_2, 'Hasan Bhojani', 0, 0, 0, 0, 0, NOW()),
    (@session_7, @student_3, 'Imran Chariwala', 0, 1, 3, 0, 0, NOW()),
    (@session_7, @student_4, 'Kausar Dungarpuri', 0, 1, 8, 0, 0, NOW()),
    (@session_7, @student_5, 'Mehdi Esmailji', 0, 1, 13, 0, 0, NOW()),
    (@session_7, @student_6, 'Nabeel Fatehi', 0, 1, 4, 0, 0, NOW()),
    (@session_7, @student_7, 'Qasim Ghadiali', 0, 1, 9, 0, 0, NOW()),
    (@session_7, @student_8, 'Rehan Halai', 0, 1, 14, 0, 0, NOW()),
    (@session_7, @student_9, 'Sajjad Idrisi', 0, 0, 0, 0, 0, NOW()),
    (@session_7, @student_10, 'Yusuf Jariwala', 0, 1, 10, 0, 0, NOW()),
    (@session_8, @student_1, 'Faiz Antaria', 0, 1, 10, 0, 0, NOW()),
    (@session_8, @student_2, 'Hasan Bhojani', 0, 1, 15, 0, 0, NOW()),
    (@session_8, @student_3, 'Imran Chariwala', 0, 1, 6, 0, 0, NOW()),
    (@session_8, @student_4, 'Kausar Dungarpuri', 0, 1, 11, 0, 0, NOW()),
    (@session_8, @student_5, 'Mehdi Esmailji', 0, 1, 16, 0, 0, NOW()),
    (@session_8, @student_6, 'Nabeel Fatehi', 0, 1, 7, 0, 0, NOW()),
    (@session_8, @student_7, 'Qasim Ghadiali', 0, 1, 12, 0, 0, NOW()),
    (@session_8, @student_8, 'Rehan Halai', 0, 0, 0, 0, 0, NOW()),
    (@session_8, @student_9, 'Sajjad Idrisi', 0, 0, 0, 0, 0, NOW()),
    (@session_8, @student_10, 'Yusuf Jariwala', 0, 1, 13, 0, 0, NOW());

/* ------------------------------------------------------------------ *
 * 8. Two published quizzes of five questions each.
 *
 *    `code` is deliberately not set: a BEFORE INSERT trigger,
 *    spot_quizzes_before_insert, overwrites it with a random unique
 *    string, exactly as classes_before_create does for classes.link.
 *    Supplying one here would be silently discarded.
 * ------------------------------------------------------------------ */

INSERT INTO spot_quizzes
    (name, topic, class_id, language_id, level_id, restrict_to_class,
     published_at, published_by, created_by, created_at)
VALUES
    ('Demo quiz 1 -- Aqaed', 'Tawheed', @class_id, 1, 4, 1,
     DATE_SUB(NOW(), INTERVAL 2 WEEK), @reviewer_token, @reviewer_token, NOW());
SET @quiz_1 := LAST_INSERT_ID();

INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_1, 0, 'How many Usool ad-Deen are there?',
        'Three', 'Four', 'Five', 'Six', 3, NOW());
SET @q1_1 := LAST_INSERT_ID();
INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_1, 0, 'Which Usool ad-Deen concerns the oneness of Allah?',
        'Adl', 'Tawheed', 'Nubuwwah', 'Imamah', 2, NOW());
SET @q1_2 := LAST_INSERT_ID();
INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_1, 0, 'Adl refers to which attribute of Allah?',
        'Mercy', 'Power', 'Justice', 'Knowledge', 3, NOW());
SET @q1_3 := LAST_INSERT_ID();
INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_1, 0, 'Nubuwwah is belief in what?',
        'Angels', 'Prophethood', 'The Day of Judgement', 'Scripture', 2, NOW());
SET @q1_4 := LAST_INSERT_ID();
INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_1, 0, 'Qiyamah refers to what?',
        'The call to prayer', 'The Day of Judgement', 'Fasting', 'Pilgrimage', 2, NOW());
SET @q1_5 := LAST_INSERT_ID();

INSERT INTO spot_quizzes
    (name, topic, class_id, language_id, level_id, restrict_to_class,
     published_at, published_by, created_by, created_at)
VALUES
    ('Demo quiz 2 -- Ahkam', 'Salaah', @class_id, 1, 4, 1,
     DATE_SUB(NOW(), INTERVAL 3 WEEK), @reviewer_token, @reviewer_token, NOW());
SET @quiz_2 := LAST_INSERT_ID();

INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_2, 0, 'How many daily wajib prayers are there?',
        'Three', 'Four', 'Five', 'Six', 3, NOW());
SET @q2_1 := LAST_INSERT_ID();
INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_2, 0, 'How many rakaat are in Fajr?',
        'One', 'Two', 'Three', 'Four', 2, NOW());
SET @q2_2 := LAST_INSERT_ID();
INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_2, 0, 'What must be performed before Salaah?',
        'Wudhu', 'Sawm', 'Zakaat', 'Hajj', 1, NOW());
SET @q2_3 := LAST_INSERT_ID();
INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_2, 0, 'Which direction is faced during Salaah?',
        'North', 'The Qiblah', 'East', 'Any direction', 2, NOW());
SET @q2_4 := LAST_INSERT_ID();
INSERT INTO spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, option3, option4, answer, created_at)
VALUES (@quiz_2, 0, 'How many rakaat are in Maghrib?',
        'One', 'Two', 'Three', 'Four', 3, NOW());
SET @q2_5 := LAST_INSERT_ID();

/*
 * Responses. McqModel::scoreResponse() compares the option TEXT, not the
 * option number, so `response` and `correct_response` hold text and
 * `is_correct` is the comparison already made. Scores run 2 to 5 out of 5
 * and four of the twenty possible attempts were never made, so the
 * manage-scores screen shows a real mix rather than a full column.
 */
INSERT INTO spot_quiz_responses
    (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct, created_at)
VALUES
    (@quiz_1, @q1_1, @student_1, 'Five', 'Five', 1, NOW()),
    (@quiz_1, @q1_2, @student_1, 'Tawheed', 'Tawheed', 1, NOW()),
    (@quiz_1, @q1_3, @student_1, 'Justice', 'Justice', 1, NOW()),
    (@quiz_1, @q1_4, @student_1, 'Prophethood', 'Prophethood', 1, NOW()),
    (@quiz_1, @q1_5, @student_1, 'The Day of Judgement', 'The Day of Judgement', 1, NOW()),
    (@quiz_1, @q1_1, @student_2, 'Five', 'Five', 1, NOW()),
    (@quiz_1, @q1_2, @student_2, 'Tawheed', 'Tawheed', 1, NOW()),
    (@quiz_1, @q1_3, @student_2, 'Justice', 'Justice', 1, NOW()),
    (@quiz_1, @q1_4, @student_2, 'Prophethood', 'Prophethood', 1, NOW()),
    (@quiz_1, @q1_5, @student_2, 'The call to prayer', 'The Day of Judgement', 0, NOW()),
    (@quiz_1, @q1_1, @student_3, 'Five', 'Five', 1, NOW()),
    (@quiz_1, @q1_2, @student_3, 'Tawheed', 'Tawheed', 1, NOW()),
    (@quiz_1, @q1_3, @student_3, 'Justice', 'Justice', 1, NOW()),
    (@quiz_1, @q1_4, @student_3, 'Angels', 'Prophethood', 0, NOW()),
    (@quiz_1, @q1_5, @student_3, 'The Day of Judgement', 'The Day of Judgement', 1, NOW()),
    (@quiz_1, @q1_1, @student_5, 'Five', 'Five', 1, NOW()),
    (@quiz_1, @q1_2, @student_5, 'Adl', 'Tawheed', 0, NOW()),
    (@quiz_1, @q1_3, @student_5, 'Power', 'Justice', 0, NOW()),
    (@quiz_1, @q1_4, @student_5, 'Angels', 'Prophethood', 0, NOW()),
    (@quiz_1, @q1_5, @student_5, 'The Day of Judgement', 'The Day of Judgement', 1, NOW()),
    (@quiz_1, @q1_1, @student_6, 'Four', 'Five', 0, NOW()),
    (@quiz_1, @q1_2, @student_6, 'Tawheed', 'Tawheed', 1, NOW()),
    (@quiz_1, @q1_3, @student_6, 'Justice', 'Justice', 1, NOW()),
    (@quiz_1, @q1_4, @student_6, 'Prophethood', 'Prophethood', 1, NOW()),
    (@quiz_1, @q1_5, @student_6, 'The Day of Judgement', 'The Day of Judgement', 1, NOW()),
    (@quiz_1, @q1_1, @student_7, 'Four', 'Five', 0, NOW()),
    (@quiz_1, @q1_2, @student_7, 'Tawheed', 'Tawheed', 1, NOW()),
    (@quiz_1, @q1_3, @student_7, 'Justice', 'Justice', 1, NOW()),
    (@quiz_1, @q1_4, @student_7, 'Prophethood', 'Prophethood', 1, NOW()),
    (@quiz_1, @q1_5, @student_7, 'The call to prayer', 'The Day of Judgement', 0, NOW()),
    (@quiz_1, @q1_1, @student_8, 'Five', 'Five', 1, NOW()),
    (@quiz_1, @q1_2, @student_8, 'Tawheed', 'Tawheed', 1, NOW()),
    (@quiz_1, @q1_3, @student_8, 'Justice', 'Justice', 1, NOW()),
    (@quiz_1, @q1_4, @student_8, 'Prophethood', 'Prophethood', 1, NOW()),
    (@quiz_1, @q1_5, @student_8, 'The Day of Judgement', 'The Day of Judgement', 1, NOW()),
    (@quiz_1, @q1_1, @student_10, 'Five', 'Five', 1, NOW()),
    (@quiz_1, @q1_2, @student_10, 'Adl', 'Tawheed', 0, NOW()),
    (@quiz_1, @q1_3, @student_10, 'Justice', 'Justice', 1, NOW()),
    (@quiz_1, @q1_4, @student_10, 'Prophethood', 'Prophethood', 1, NOW()),
    (@quiz_1, @q1_5, @student_10, 'The Day of Judgement', 'The Day of Judgement', 1, NOW()),
    (@quiz_2, @q2_1, @student_1, 'Five', 'Five', 1, NOW()),
    (@quiz_2, @q2_2, @student_1, 'Two', 'Two', 1, NOW()),
    (@quiz_2, @q2_3, @student_1, 'Wudhu', 'Wudhu', 1, NOW()),
    (@quiz_2, @q2_4, @student_1, 'The Qiblah', 'The Qiblah', 1, NOW()),
    (@quiz_2, @q2_5, @student_1, 'Three', 'Three', 1, NOW()),
    (@quiz_2, @q2_1, @student_2, 'Five', 'Five', 1, NOW()),
    (@quiz_2, @q2_2, @student_2, 'Two', 'Two', 1, NOW()),
    (@quiz_2, @q2_3, @student_2, 'Wudhu', 'Wudhu', 1, NOW()),
    (@quiz_2, @q2_4, @student_2, 'North', 'The Qiblah', 0, NOW()),
    (@quiz_2, @q2_5, @student_2, 'Three', 'Three', 1, NOW()),
    (@quiz_2, @q2_1, @student_4, 'Five', 'Five', 1, NOW()),
    (@quiz_2, @q2_2, @student_4, 'One', 'Two', 0, NOW()),
    (@quiz_2, @q2_3, @student_4, 'Sawm', 'Wudhu', 0, NOW()),
    (@quiz_2, @q2_4, @student_4, 'The Qiblah', 'The Qiblah', 1, NOW()),
    (@quiz_2, @q2_5, @student_4, 'Three', 'Three', 1, NOW()),
    (@quiz_2, @q2_1, @student_5, 'Four', 'Five', 0, NOW()),
    (@quiz_2, @q2_2, @student_5, 'One', 'Two', 0, NOW()),
    (@quiz_2, @q2_3, @student_5, 'Sawm', 'Wudhu', 0, NOW()),
    (@quiz_2, @q2_4, @student_5, 'The Qiblah', 'The Qiblah', 1, NOW()),
    (@quiz_2, @q2_5, @student_5, 'Three', 'Three', 1, NOW()),
    (@quiz_2, @q2_1, @student_6, 'Five', 'Five', 1, NOW()),
    (@quiz_2, @q2_2, @student_6, 'Two', 'Two', 1, NOW()),
    (@quiz_2, @q2_3, @student_6, 'Wudhu', 'Wudhu', 1, NOW()),
    (@quiz_2, @q2_4, @student_6, 'The Qiblah', 'The Qiblah', 1, NOW()),
    (@quiz_2, @q2_5, @student_6, 'Two', 'Three', 0, NOW()),
    (@quiz_2, @q2_1, @student_7, 'Five', 'Five', 1, NOW()),
    (@quiz_2, @q2_2, @student_7, 'Two', 'Two', 1, NOW()),
    (@quiz_2, @q2_3, @student_7, 'Wudhu', 'Wudhu', 1, NOW()),
    (@quiz_2, @q2_4, @student_7, 'North', 'The Qiblah', 0, NOW()),
    (@quiz_2, @q2_5, @student_7, 'Two', 'Three', 0, NOW()),
    (@quiz_2, @q2_1, @student_9, 'Five', 'Five', 1, NOW()),
    (@quiz_2, @q2_2, @student_9, 'One', 'Two', 0, NOW()),
    (@quiz_2, @q2_3, @student_9, 'Sawm', 'Wudhu', 0, NOW()),
    (@quiz_2, @q2_4, @student_9, 'The Qiblah', 'The Qiblah', 1, NOW()),
    (@quiz_2, @q2_5, @student_9, 'Three', 'Three', 1, NOW()),
    (@quiz_2, @q2_1, @student_10, 'Four', 'Five', 0, NOW()),
    (@quiz_2, @q2_2, @student_10, 'Two', 'Two', 1, NOW()),
    (@quiz_2, @q2_3, @student_10, 'Wudhu', 'Wudhu', 1, NOW()),
    (@quiz_2, @q2_4, @student_10, 'The Qiblah', 'The Qiblah', 1, NOW()),
    (@quiz_2, @q2_5, @student_10, 'Three', 'Three', 1, NOW());

INSERT INTO spot_quiz_submissions (spot_quiz_id, token, created_at) VALUES
    (@quiz_1, @student_1, NOW()),
    (@quiz_1, @student_2, NOW()),
    (@quiz_1, @student_3, NOW()),
    (@quiz_1, @student_5, NOW()),
    (@quiz_1, @student_6, NOW()),
    (@quiz_1, @student_7, NOW()),
    (@quiz_1, @student_8, NOW()),
    (@quiz_1, @student_10, NOW()),
    (@quiz_2, @student_1, NOW()),
    (@quiz_2, @student_2, NOW()),
    (@quiz_2, @student_4, NOW()),
    (@quiz_2, @student_5, NOW()),
    (@quiz_2, @student_6, NOW()),
    (@quiz_2, @student_7, NOW()),
    (@quiz_2, @student_9, NOW()),
    (@quiz_2, @student_10, NOW());

/* ------------------------------------------------------------------ *
 * 9. A second class, at MIQDAD level, for the syllabus topic dropdowns.
 *
 *    AYD1 is AMMAR, and AMMAR has no syllabus -- only MIQDAD does. So the
 *    conduction form served that class a free-text topic box, and the topic /
 *    sub-topic dropdowns and the optional detail field (#336, #338) could not
 *    be reached by the one account a reviewer, or anyone testing, can sign in
 *    with. This class is how they are reached.
 *
 *    Codes are `AYD%` from here on, which is what the recognition predicate at
 *    the top of this file now matches. Nothing outside this cohort uses that
 *    prefix.
 *
 *    The topics below are real catalog entries, written in the form the form
 *    itself writes: `Topic :: Sub-topic`, plus an optional third part. The
 *    oldest conducted session deliberately carries free text instead, as rows
 *    stored before the dropdowns do, to show the "Other" fallback.
 * ------------------------------------------------------------------ */

INSERT INTO classes
    (code, name, class_level_id, language_id, gender, teacher, format,
     location, city, country, started_on, status, created_at, created_by)
VALUES
    ('AYD2', 'MIQDAD DEMO', 3, 1, 1, @reviewer_token, 'Online',
     'Demo Centre', 'Pune', 'India', DATE_SUB(CURDATE(), INTERVAL 6 WEEK), 'A', NOW(), @reviewer_token);

SET @miqdad_class_id := LAST_INSERT_ID();

/* Thursday 19:30, so this class is distinguishable from AYD1 at a glance.
   ISO weekday, as above: 4 is Thursday, not Wednesday. */
INSERT INTO class_schedules (class_id, day, hour, minute, timezone, created_at, created_by)
VALUES (@miqdad_class_id, 4, 19, 30, 'Asia/Kolkata', NOW(), @reviewer_token);

INSERT INTO class_students (class_id, token_no, joined_on, status, created_at) VALUES
    (@miqdad_class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 6 WEEK), 'A', NOW()),
    (@miqdad_class_id, @student_1,  DATE_SUB(CURDATE(), INTERVAL 6 WEEK), 'A', NOW()),
    (@miqdad_class_id, @student_2,  DATE_SUB(CURDATE(), INTERVAL 6 WEEK), 'A', NOW()),
    (@miqdad_class_id, @student_3,  DATE_SUB(CURDATE(), INTERVAL 6 WEEK), 'A', NOW()),
    (@miqdad_class_id, @student_4,  DATE_SUB(CURDATE(), INTERVAL 6 WEEK), 'A', NOW()),
    (@miqdad_class_id, @student_5,  DATE_SUB(CURDATE(), INTERVAL 6 WEEK), 'A', NOW());

/*
 * Oldest first, because the newest conducted session is what
 * getLatestTopicsForClass() prefills a new record from -- so the newest is the
 * one that has to be in catalog form for the dropdowns to open populated.
 */

/* Free text, as every row written before the dropdowns existed looks. Opening
 * this one shows the "Other" fallback holding the teacher's own words. */
INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@miqdad_class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 4 WEEK), 1, NULL,
     @reviewer_token, 60, 5,
     'Y', 'UHQI L9 - revision', 'Y', 'Tauheed intro',
     'Y', 'Taqleed - first four rulings', 'Y', 'Patience', 'N',
     0, NOW(), @reviewer_token);
SET @miqdad_session_1 := LAST_INSERT_ID();

/* Catalog form, topic and sub-topic only. */
INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@miqdad_class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 2 WEEK), 1, NULL,
     @reviewer_token, 60, 6,
     'Y', 'Understanding the Holy Quran - Intermediate :: Lesson 1',
     'Y', 'Introduction to Islamic Beliefs :: Lesson 1',
     'Y', 'Taqleed :: Lesson 1', 'Y', 'Gratitude', 'N',
     0, NOW(), @reviewer_token);
SET @miqdad_session_2 := LAST_INSERT_ID();

/* Catalog form with the optional third part, on the sub-topic whose own name
 * contains ' - ' -- the case that proves the separator is not ' - '. */
INSERT INTO class_sessions
    (class_id, teacher, conducted_on, conducted, non_conduction_reason, conducted_by, duration,
     attendance, arabic_conducted, arabic_topic, aqaed_conducted, aqaed_topic,
     ahkam_conducted, ahkam_topic, akhlaq_conducted, akhlaq_topic, other_conducted,
     assignment_count, created_at, created_by)
VALUES
    (@miqdad_class_id, @reviewer_token, DATE_SUB(CURDATE(), INTERVAL 1 WEEK), 1, NULL,
     @reviewer_token, 60, 5,
     'Y', 'Understanding the Holy Quran - Intermediate :: Lesson 2 :: finished the vocabulary list',
     'Y', 'Introduction to Islamic Beliefs :: Lesson 2',
     'Y', 'Tahaarat :: Laws of Urinal - 1', 'Y', 'Keeping a promise', 'N',
     0, NOW(), @reviewer_token);
SET @miqdad_session_3 := LAST_INSERT_ID();

/*
 * Attendance for the three, so the roster is not a wall of absences. Same
 * columns as section 7 -- `token` and a denormalised `name`, not `token_no`.
 */
INSERT INTO class_attendance
    (session_id, token, name, extra_student, present, recitation, pages_read, assignments_done, created_at)
VALUES
    (@miqdad_session_1, @student_1, 'Faiz Antaria',      0, 1, 5, 0, 0, NOW()),
    (@miqdad_session_1, @student_2, 'Hasan Bhojani',     0, 1, 4, 0, 0, NOW()),
    (@miqdad_session_1, @student_3, 'Imran Chariwala',   0, 1, 6, 0, 0, NOW()),
    (@miqdad_session_1, @student_4, 'Kausar Dungarpuri', 0, 1, 3, 0, 0, NOW()),
    (@miqdad_session_1, @student_5, 'Mehdi Esmailji',    0, 0, 0, 0, 0, NOW()),
    (@miqdad_session_2, @student_1, 'Faiz Antaria',      0, 1, 6, 0, 0, NOW()),
    (@miqdad_session_2, @student_2, 'Hasan Bhojani',     0, 1, 5, 0, 0, NOW()),
    (@miqdad_session_2, @student_3, 'Imran Chariwala',   0, 1, 7, 0, 0, NOW()),
    (@miqdad_session_2, @student_4, 'Kausar Dungarpuri', 0, 1, 4, 0, 0, NOW()),
    (@miqdad_session_2, @student_5, 'Mehdi Esmailji',    0, 1, 5, 0, 0, NOW()),
    (@miqdad_session_3, @student_1, 'Faiz Antaria',      0, 1, 4, 0, 0, NOW()),
    (@miqdad_session_3, @student_2, 'Hasan Bhojani',     0, 0, 0, 0, 0, NOW()),
    (@miqdad_session_3, @student_3, 'Imran Chariwala',   0, 1, 8, 0, 0, NOW()),
    (@miqdad_session_3, @student_4, 'Kausar Dungarpuri', 0, 1, 5, 0, 0, NOW()),
    (@miqdad_session_3, @student_5, 'Mehdi Esmailji',    0, 1, 6, 0, 0, NOW());

/* ------------------------------------------------------------------ *
 * 10. What was built.
 * ------------------------------------------------------------------ */

SELECT @reviewer_token AS reviewer_token, @reviewer_email AS reviewer_email,
       @class_id AS ammar_class_id, @miqdad_class_id AS miqdad_class_id,
       (SELECT COUNT(*) FROM users WHERE email LIKE @demo_email_like) AS demo_users,
       (SELECT COUNT(*) FROM class_students WHERE class_id = @class_id) AS enrolled,
       (SELECT COUNT(*) FROM class_sessions WHERE class_id = @class_id) AS sessions,
       (SELECT COUNT(*) FROM class_attendance a JOIN class_sessions s ON s.id = a.session_id
         WHERE s.class_id = @class_id) AS attendance_rows,
       (SELECT COUNT(*) FROM spot_quizzes WHERE class_id = @class_id) AS quizzes,
       (SELECT COUNT(*) FROM user_devices d JOIN users u ON u.token = d.token
         WHERE u.email LIKE @demo_email_like) AS device_tokens;
