/*
 * Persona fixture: one invented user per access level, so the Patrol persona
 * journeys can prove what each level sees on a device.
 *
 * Run by tools/patrol-lane.sh AFTER persona-cohort-teardown.sql and
 * reviewer-demo-cohort.sql. The script prepends one line per persona,
 *     SET @uid_member := '<firebase uid>';
 * so no uid or password lives in this file.
 *
 * Every row is identified by a marker, never by a token list:
 *   users    email LIKE 'persona.%@demo.invalid'
 *   classes  code LIKE 'AYP%'   (AYD% belongs to the reviewer cohort)
 *   rules    note = 'persona fixture'
 *   access   comments = 'persona fixture'
 * The users are invented: addresses use .invalid and mobiles the UK Ofcom
 * drama range, as in reviewer-demo-cohort.sql.
 *
 * Tokens come from above the current maximum. Never 0 (a shared guest
 * sentinel) and never 990000000+ (reserved by tests/e2e/fixtures.php).
 */

/* 1. Guards. An unexpected count runs the two-row subquery, which is a runtime
   error and stops the mariadb client before anything is written. */
SELECT IF(
    (SELECT COUNT(*) FROM users WHERE email LIKE 'persona.%@demo.invalid') > 0
    OR (SELECT COUNT(*) FROM classes WHERE code LIKE 'AYP%') > 0
    OR (SELECT COUNT(*) FROM class_access_rules WHERE note = 'persona fixture') > 0
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-reg.%@demo.invalid') > 0
    OR (SELECT COUNT(*) FROM classes WHERE code LIKE 'AYX%') > 0
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-teach.%@demo.invalid') > 0
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-child.%@demo.invalid') > 0
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-link.%@demo.invalid') > 0
    OR (SELECT COUNT(*) FROM users WHERE name = 'Persona Extra Student' AND email LIKE '%@thestrongrope.com') > 0
    OR (SELECT COUNT(*) FROM users WHERE name LIKE 'Persona Claim % Student' AND email LIKE '%@thestrongrope.com') > 0
    OR (SELECT COUNT(*) FROM users WHERE email LIKE '%@e2e.invalid') > 0
    OR (SELECT COUNT(*) FROM classes WHERE code = 'AYD1') <> 1
    OR (SELECT MAX(token) FROM users) >= 990000000
    OR @uid_member IS NULL OR @uid_member = ''
    OR @uid_coord IS NULL OR @uid_coord = ''
    OR @uid_gentsadmin IS NULL OR @uid_gentsadmin = ''
    OR @uid_ladiesadmin IS NULL OR @uid_ladiesadmin = ''
    OR @uid_superadmin IS NULL OR @uid_superadmin = ''
    OR @uid_finance IS NULL OR @uid_finance = '',
    (SELECT 'REFUSING - persona fixture preconditions not met' UNION ALL SELECT 'check before re-running'),
    'guard ok'
) AS guard;

/* 2. Tokens. */
SET @base := (SELECT MAX(token) FROM users);
SET @t_member      := @base + 1;
SET @t_coord       := @base + 2;
SET @t_gentsadmin  := @base + 3;
SET @t_ladiesadmin := @base + 4;
SET @t_superadmin  := @base + 5;
SET @t_finance     := @base + 6;
SET @t_lteach      := @base + 7;
SET @t_rgplace     := @base + 8;
SET @t_rgreject    := @base + 9;
SET @t_rlplace     := @base + 10;
SET @t_tgents      := @base + 11;
SET @t_tladies     := @base + 12;
SET @t_child       := @base + 13;
SET @t_rgremoved   := @base + 18;
SET @t_rlremoved   := @base + 19;

/* 3. People. roleid: 0 member, 1 super admin, 3 gents admin, 4 ladies admin,
   5 class admin (coordinator), 7 finance. Full profile columns, or the app
   routes to Complete Your Profile. The ladies-class teacher never logs in. */
INSERT INTO users
    (token, email, name, roleid, provider, firebase_uid, mobile, gender, age_range,
     country, state, city, zip, timezone, language, sendupdates, unsubscribe, createdon)
VALUES
    (@t_member,      'persona.member@demo.invalid',        'Persona Member',        0, 'firebase', @uid_member,      '447700900201', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_coord,       'persona.coord@demo.invalid',   'Persona Coordinator',   5, 'firebase', @uid_coord,       '447700900202', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_gentsadmin,  'persona.gentsadmin@demo.invalid',    'Persona Gents Admin',   3, 'firebase', @uid_gentsadmin,  '447700900203', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_ladiesadmin, 'persona.ladiesadmin@demo.invalid',   'Persona Ladies Admin',  4, 'firebase', @uid_ladiesadmin, '447700900204', 2, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_superadmin,  'persona.superadmin@demo.invalid',    'Persona Super Admin',   1, 'firebase', @uid_superadmin,  '447700900205', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_finance,     'persona.finance@demo.invalid',       'Persona Finance',       7, 'firebase', @uid_finance,     '447700900206', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_lteach,      'persona.ladiesteacher@demo.invalid', 'Persona Ladies Teacher', 0, 'firebase', NULL,            '447700900207', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW());

/* 3a. The super admin persona runs the quiz (#673). The super admin role does not
   hold quiz:admin:all (it is granted to people one by one), so the journey needs
   this grant, and only this one: not quiz:reset:all, so delete-all stays hidden.
   Removed by the teardown with the user it belongs to (user_permissions has a
   foreign key to users). */
INSERT INTO user_permissions (user_id, permission, granted_by)
SELECT u.id, 'quiz:admin:all', u.id FROM users u
 WHERE u.email = 'persona.superadmin@demo.invalid';

/* 3b. Registrants waiting to be placed (#614): two gents and one ladies, so the
   registrations journeys have someone invented to place and reject and never
   touch a real registrant. Marked 'persona-reg.%@demo.invalid' (the dash keeps
   them out of the 'persona.%' count above). No firebase uid: they never sign in.
   Pending, no class, so they are on the waiting list. */
INSERT INTO users
    (token, email, name, roleid, provider, firebase_uid, mobile, gender, age_range,
     country, state, city, zip, timezone, language, sendupdates, unsubscribe, createdon)
VALUES
    (@t_rgplace,  'persona-reg.gentsplace@demo.invalid',  'Persona Reg Gents Place',  0, 'firebase', NULL, '447700900208', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_rgreject, 'persona-reg.gentsreject@demo.invalid', 'Persona Reg Gents Reject', 0, 'firebase', NULL, '447700900209', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_rlplace,  'persona-reg.ladiesplace@demo.invalid', 'Persona Reg Ladies Place', 0, 'firebase', NULL, '447700900210', 2, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW());

INSERT INTO class_registrations (token, status, created_at)
VALUES
    (@t_rgplace,  'Pending', NOW()),
    (@t_rgreject, 'Pending', NOW()),
    (@t_rlplace,  'Pending', NOW());

/* 4. Classes. The member is enrolled in the reviewer cohort's AYD1. AYP1 is a
   ladies class taught by the (gents) ladiesteacher; gents may teach ladies. */
SET @ayd1 := (SELECT id FROM classes WHERE code = 'AYD1');

INSERT INTO class_students (class_id, token_no, joined_on, status, created_at)
VALUES (@ayd1, @t_member, DATE_SUB(CURDATE(), INTERVAL 9 WEEK), 'A', NOW());

INSERT INTO classes
    (code, name, class_level_id, language_id, gender, teacher, format,
     location, city, country, started_on, status, created_at, created_by)
VALUES
    ('AYP1', 'AMMAR LADIES DEMO', 4, 1, 2, @t_lteach, 'Online',
     'Demo Centre', 'Pune', 'India', DATE_SUB(CURDATE(), INTERVAL 4 WEEK), 'A', NOW(), @t_lteach);

/* 4b. A disposable gents class for the deactivated-classes journey (#618), which
   retires it. In Mumbai, not Pune, so the coordinator's rule below does not reach
   it. The invented ladies-teacher user is both its teacher and its one student,
   so the confirmation has a student to remove and no persona's class list changes. */
INSERT INTO classes
    (code, name, class_level_id, language_id, gender, teacher, format,
     location, city, country, started_on, status, created_at, created_by)
VALUES
    ('AYX1', 'AMMAR GENTS DISPOSABLE', 4, 1, 1, @t_lteach, 'Online',
     'Demo Centre', 'Mumbai', 'India', DATE_SUB(CURDATE(), INTERVAL 4 WEEK), 'A', NOW(), @t_lteach);
SET @ayx1 := (SELECT id FROM classes WHERE code = 'AYX1');
INSERT INTO class_students (class_id, token_no, joined_on, status, created_at)
VALUES (@ayx1, @t_lteach, DATE_SUB(CURDATE(), INTERVAL 2 WEEK), 'A', NOW());

/* 4b2. Two people removed from a class (issue 391), one gents and one ladies, so the
   "Removed from a class" journey has someone invented to find. A closed gents
   class of their own (in Mumbai, out of the coordinator's rule), so no journey's
   roster changes. No registration form, so they stay off the waiting list the
   other registrations journeys use. */
INSERT INTO users
    (token, email, name, roleid, provider, firebase_uid, mobile, gender, age_range,
     country, state, city, zip, timezone, language, sendupdates, unsubscribe, createdon)
VALUES
    (@t_rgremoved, 'persona-reg.gentsremoved@demo.invalid',  'Persona Reg Gents Removed',  0, 'firebase', NULL, '447700900231', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_rlremoved, 'persona-reg.ladiesremoved@demo.invalid', 'Persona Reg Ladies Removed', 0, 'firebase', NULL, '447700900232', 2, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW());

INSERT INTO classes
    (code, name, class_level_id, language_id, gender, teacher, format,
     location, city, country, started_on, status, created_at, created_by)
VALUES
    ('AYP8', 'AMMAR GENTS CLOSED', 4, 1, 1, @t_lteach, 'Online',
     'Demo Centre', 'Mumbai', 'India', DATE_SUB(CURDATE(), INTERVAL 20 WEEK), 'I', NOW(), @t_lteach);
SET @ayp8 := (SELECT id FROM classes WHERE code = 'AYP8');
INSERT INTO class_students (class_id, token_no, joined_on, status, created_at, removed_at, removed_reason)
VALUES (@ayp8, @t_rgremoved, DATE_SUB(CURDATE(), INTERVAL 10 WEEK), 'I', NOW(), DATE_SUB(NOW(), INTERVAL 1 WEEK), 'Class deactivated: persona fixture'),
       (@ayp8, @t_rlremoved, DATE_SUB(CURDATE(), INTERVAL 10 WEEK), 'I', NOW(), DATE_SUB(NOW(), INTERVAL 1 WEEK), 'Class deactivated: persona fixture');

/* 4c. Teachers with a training record (#622): one gents and one ladies, invented
   and marked 'persona-teach.%@demo.invalid', so the teachers journeys have someone
   to edit and never touch a real teacher. The list shows a teacher only while they
   are also enrolled as a student in an active class, so the gents one is in a second
   disposable class AYX2 (Mumbai, out of the coordinator's rule) and the ladies one in
   AYP1. Trained for Salman only, with one history entry. They never sign in. */
INSERT INTO users
    (token, email, name, roleid, provider, firebase_uid, mobile, gender, age_range,
     country, state, city, zip, timezone, language, sendupdates, unsubscribe, createdon)
VALUES
    (@t_tgents,  'persona-teach.gents@demo.invalid',  'Persona Teach Gents',  0, 'firebase', NULL, '447700900211', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_tladies, 'persona-teach.ladies@demo.invalid', 'Persona Teach Ladies', 0, 'firebase', NULL, '447700900212', 2, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW());

INSERT INTO classes
    (code, name, class_level_id, language_id, gender, teacher, format,
     location, city, country, started_on, status, created_at, created_by)
VALUES
    ('AYX2', 'AMMAR GENTS DISPOSABLE TEACHERS', 4, 1, 1, @t_lteach, 'Online',
     'Demo Centre', 'Mumbai', 'India', DATE_SUB(CURDATE(), INTERVAL 4 WEEK), 'A', NOW(), @t_lteach);
SET @ayx2 := (SELECT id FROM classes WHERE code = 'AYX2');
SET @ayp1 := (SELECT id FROM classes WHERE code = 'AYP1');
INSERT INTO class_students (class_id, token_no, joined_on, status, created_at)
VALUES (@ayx2, @t_tgents,  DATE_SUB(CURDATE(), INTERVAL 2 WEEK), 'A', NOW()),
       (@ayp1, @t_tladies, DATE_SUB(CURDATE(), INTERVAL 2 WEEK), 'A', NOW());

INSERT INTO teachers
    (token, salman, abuzar, miqdad, ammar, bilal, comments, status, created_by)
VALUES
    (@t_tgents,  1, 0, 0, 0, 0, 'ADD: persona fixture', 'A', @t_superadmin),
    (@t_tladies, 1, 0, 0, 0, 0, 'ADD: persona fixture', 'A', @t_superadmin);
INSERT INTO teachers_history
    (token, salman, abuzar, miqdad, ammar, bilal, comments, status, created_by)
VALUES
    (@t_tgents,  1, 0, 0, 0, 0, 'ADD: persona fixture', 'A', @t_superadmin),
    (@t_tladies, 1, 0, 0, 0, 0, 'ADD: persona fixture', 'A', @t_superadmin);

/* 5. The coordinator manages one class, through a rule (the model that
   survives the class_access cutover): gents classes in Pune at level 4. */
INSERT INTO class_access_rules (token, gender, note) VALUES (@t_coord, 1, 'persona fixture');
SET @rule_id := LAST_INSERT_ID();
INSERT INTO class_access_rule_conditions (rule_id, field, negate, value, level_id) VALUES
    (@rule_id, 'city',  0, 'Pune', NULL),
    (@rule_id, 'level', 0, NULL,   4);

/* Until the cutover class_access is a base table the app reads, so the same
   grant is written there. After it, class_access is a view and this is a no-op. */
SET @is_base := (SELECT COUNT(*) FROM information_schema.tables
                  WHERE table_schema = DATABASE() AND table_name = 'class_access' AND table_type = 'BASE TABLE');
SET @stmt := IF(@is_base = 1,
    'INSERT INTO class_access (class_id, token, access_type, comments) VALUES (@ayd1, @t_coord, ''admin'', ''persona fixture'')',
    'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;

/* 6. Post-condition: the coordinator must reach AYD classes only, from the
   table/view the app reads and from the rule itself. A real class matching the
   rule (a DB refresh can bring one) aborts here. */
SET @rule_view := (SELECT COUNT(*) FROM information_schema.tables
                    WHERE table_schema = DATABASE() AND table_name = 'class_access_from_rules');
SET @stmt := IF(@rule_view = 1,
    'SELECT COUNT(*) INTO @stray_rule FROM class_access_from_rules a JOIN classes c ON c.id = a.class_id WHERE a.token = @t_coord AND c.code NOT LIKE ''AYD%''',
    'SET @stray_rule := 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;

SELECT IF(
    (SELECT COUNT(*) FROM class_access a JOIN classes c ON c.id = a.class_id
      WHERE a.token = @t_coord AND a.removed_at IS NULL AND c.code NOT LIKE 'AYD%') > 0
    OR @stray_rule > 0
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona.%@demo.invalid') <> 7
    OR (SELECT COUNT(*) FROM user_permissions p JOIN users u ON u.id = p.user_id
         WHERE u.email LIKE 'persona.%@demo.invalid') <> 1
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-reg.%@demo.invalid') <> 5
    OR (SELECT COUNT(*) FROM classes WHERE code LIKE 'AYX%') <> 2
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-teach.%@demo.invalid') <> 2
    OR (SELECT COUNT(*) FROM teachers t JOIN users u ON u.token = t.token
         WHERE u.email LIKE 'persona-teach.%@demo.invalid') <> 2,
    (SELECT 'REFUSING - persona fixture post-condition failed, run the teardown' UNION ALL SELECT 'check before re-running'),
    'post-condition ok'
) AS post_guard;

SELECT COUNT(*) AS persona_users FROM users WHERE email LIKE 'persona.%@demo.invalid';

/* 7. Past notifications for the member (#899): one per outcome of tapping a
   notification in the history list. Marked by the member as sender, so the
   teardown removes them with a JOIN to the persona users; user_notifications
   rows go with them (ON DELETE CASCADE).
   The class and quiz links point at AYD1 and its first demo quiz, which the
   member attends; the denied one at AYP1, a ladies class the member is not in;
   the gone one at an id no class has. */
SET @ayp1 := (SELECT id FROM classes WHERE code = 'AYP1');
SET @quiz_demo := (SELECT MIN(id) FROM spot_quizzes WHERE class_id = @ayd1 AND published_at IS NOT NULL);

INSERT INTO notifications (title, body, target_audience_criteria, sent_at, created_by, action_link)
VALUES
    ('Demo notice: class link', 'Fixture text for the class link notice.', '{}', DATE_SUB(NOW(), INTERVAL 1 HOUR), @t_member, CONCAT('/classes/', @ayd1, '/dashboard')),
    ('Demo notice: quiz link', 'Fixture text for the quiz link notice.', '{}', DATE_SUB(NOW(), INTERVAL 2 HOUR), @t_member, CONCAT('/quizzes/', @quiz_demo)),
    ('Demo notice: gone link', 'Fixture text for the gone link notice.', '{}', DATE_SUB(NOW(), INTERVAL 3 HOUR), @t_member, '/classes/999999999/dashboard'),
    ('Demo notice: denied link', 'Fixture text for the denied link notice.', '{}', DATE_SUB(NOW(), INTERVAL 4 HOUR), @t_member, CONCAT('/classes/', @ayp1, '/dashboard')),
    ('Demo notice: no link', 'Fixture text for the notice with no link.', '{}', DATE_SUB(NOW(), INTERVAL 5 HOUR), @t_member, NULL);

INSERT INTO user_notifications (notification_id, user_token, is_read, created_at)
SELECT notification_id, @t_member, 0, NOW()
  FROM notifications
 WHERE created_by = @t_member AND title LIKE 'Demo notice: %';

SELECT COUNT(*) AS persona_member_notices
  FROM user_notifications un JOIN notifications n ON n.notification_id = un.notification_id
 WHERE un.user_token = @t_member AND n.created_by = @t_member;

/* 8. Parent invites (#1122): an invented child with two invites an admin made
   for them, one open and one already past its expiry, so the parent-invite
   journey can accept one and be refused the other. The rows have the shape
   GuardiansModel::insertInvite writes (status 'invited', source 'link', a code,
   an expiry, the creating admin), with fixed codes so the journey knows them.
   Marked 'persona-child.%@demo.invalid' (the dash keeps them out of the
   'persona.%' count); the teardown removes the invites with the child. No
   firebase uid: the child never signs in. */
INSERT INTO users
    (token, email, name, first_name, roleid, provider, firebase_uid, mobile, gender, age_range,
     country, state, city, zip, timezone, language, sendupdates, unsubscribe, createdon)
VALUES
    (@t_child, 'persona-child.one@demo.invalid', 'Patrolchild Persona', 'Patrolchild', 0, 'firebase', NULL, '447700900213', 1, '2',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW());

SET @creator_id := (SELECT id FROM users WHERE email = 'persona.superadmin@demo.invalid');

INSERT INTO user_guardians
    (child_token, status, source, code, expires_at, created_by, created_at)
VALUES
    (@t_child, 'invited', 'link', 'patrol-open-invite',    DATE_ADD(NOW(), INTERVAL 7 DAY), @creator_id, NOW()),
    (@t_child, 'invited', 'link', 'patrol-expired-invite', DATE_SUB(NOW(), INTERVAL 1 DAY), @creator_id, DATE_SUB(NOW(), INTERVAL 8 DAY));

SELECT IF(
    (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-child.%@demo.invalid') <> 1
    OR (SELECT COUNT(*) FROM user_guardians g JOIN users u ON u.token = g.child_token
         WHERE u.email LIKE 'persona-child.%@demo.invalid') <> 2,
    (SELECT 'REFUSING - persona invite fixture post-condition failed, run the teardown' UNION ALL SELECT 'check before re-running'),
    'invite post-condition ok'
) AS invite_guard;

/* 9. Link an extra student (#1135): an invented extra student in AYD1 and an
   invented member to link them to. The extra student has the shape
   createClassStudent writes (token-number email, no firebase uid, never signed
   in, an Accepted registration and a class_students row). The member has a real
   email and a firebase uid, is gents and is in no class, so the link has no
   conflict. The extra student is marked by name plus the token-number email, the
   member by 'persona-link.%@demo.invalid'. */
SET @t_extra       := @base + 14;
SET @t_linkmember  := @base + 15;

INSERT INTO users
    (token, email, name, roleid, provider, firebase_uid, mobile, gender, age_range,
     country, state, city, zip, timezone, language, sendupdates, unsubscribe, createdon)
VALUES
    (@t_extra, CONCAT(@t_extra, '@thestrongrope.com'), 'Persona Extra Student', 0, 'firebase', NULL, '', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_linkmember, 'persona-link.member@demo.invalid', 'Persona Link Member', 0, 'firebase', 'persona-link-member-uid', '447700900214', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW());

INSERT INTO class_registrations (token, status, created_at)
VALUES (@t_extra, 'Accepted', NOW());
INSERT INTO class_students (class_id, token_no, joined_on, status, created_at)
VALUES (@ayd1, @t_extra, DATE_SUB(CURDATE(), INTERVAL 2 WEEK), 'A', NOW());

SELECT IF(
    (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-link.%@demo.invalid') <> 1
    OR (SELECT COUNT(*) FROM users WHERE name = 'Persona Extra Student' AND email LIKE '%@thestrongrope.com') <> 1,
    (SELECT 'REFUSING - persona link fixture post-condition failed, run the teardown' UNION ALL SELECT 'check before re-running'),
    'link post-condition ok'
) AS link_guard;

/* 10. Claim link (#1136): two invented extra students, same shape as section 9,
   marked by name plus the token-number email.
   'Persona Claim Share Student' is in AYD1: the coordinator shares a claim link for
   them. The migration 2026_11_28 gives the coordinator role students:link:assigned;
   the same grant is also made here as a user grant (added after the section 6
   post-condition, which counts the grants it knew about), so the journey works on a
   database where that migration is not yet applied.
   'Persona Claim Accept Student' is in AYD2, where the persona member is not, so
   accepting has no conflict. Two claims for them, made by the super admin with fixed
   codes the member journey knows (32 hex, the only shape the API accepts: the md5 of
   'patrol-open-claim' and 'patrol-expired-claim'): one open, one already past its expiry. The claims
   table is optional until its migration is deployed, like token_aliases in the
   teardown. */
SET @t_claimshare  := @base + 16;
SET @t_claimaccept := @base + 17;
SET @ayd2 := (SELECT id FROM classes WHERE code = 'AYD2');

INSERT INTO users
    (token, email, name, roleid, provider, firebase_uid, mobile, gender, age_range,
     country, state, city, zip, timezone, language, sendupdates, unsubscribe, createdon)
VALUES
    (@t_claimshare, CONCAT(@t_claimshare, '@thestrongrope.com'), 'Persona Claim Share Student', 0, 'firebase', NULL, '', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW()),
    (@t_claimaccept, CONCAT(@t_claimaccept, '@thestrongrope.com'), 'Persona Claim Accept Student', 0, 'firebase', NULL, '', 1, '3',
     'India', 'Maharashtra', 'Pune', '411001', 'Asia/Kolkata', 1, 'N', 'Y', NOW());

INSERT INTO class_registrations (token, status, created_at)
VALUES (@t_claimshare, 'Accepted', NOW()), (@t_claimaccept, 'Accepted', NOW());
INSERT INTO class_students (class_id, token_no, joined_on, status, created_at)
VALUES (@ayd1, @t_claimshare, DATE_SUB(CURDATE(), INTERVAL 2 WEEK), 'A', NOW()),
       (@ayd2, @t_claimaccept, DATE_SUB(CURDATE(), INTERVAL 2 WEEK), 'A', NOW());

INSERT INTO user_permissions (user_id, permission, granted_by)
SELECT u.id, 'students:link:assigned', u.id FROM users u
 WHERE u.email = 'persona.coord@demo.invalid';

SET @claims_table := (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'student_claims');
SET @stmt := IF(@claims_table = 1,
    'INSERT INTO student_claims (code, extra_token, created_by, status, expires_at, created_at) VALUES (''44f10c2a4e18c70edbf9afcb15c6aa46'', @t_claimaccept, @creator_id, ''valid'', DATE_ADD(NOW(), INTERVAL 7 DAY), NOW()), (''45f082a5dbe21dbff871d754606110f4'', @t_claimaccept, @creator_id, ''valid'', DATE_SUB(NOW(), INTERVAL 1 DAY), DATE_SUB(NOW(), INTERVAL 8 DAY))',
    'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;

SELECT IF(
    (SELECT COUNT(*) FROM users WHERE name LIKE 'Persona Claim % Student' AND email LIKE '%@thestrongrope.com') <> 2
    OR (SELECT COUNT(*) FROM user_permissions p JOIN users u ON u.id = p.user_id
         WHERE u.email = 'persona.coord@demo.invalid' AND p.permission = 'students:link:assigned') <> 1
    OR (@claims_table = 1 AND (SELECT COUNT(*) FROM student_claims WHERE code IN ('44f10c2a4e18c70edbf9afcb15c6aa46', '45f082a5dbe21dbff871d754606110f4')) <> 2),
    (SELECT 'REFUSING - persona claim fixture post-condition failed, run the teardown' UNION ALL SELECT 'check before re-running'),
    'claim post-condition ok'
) AS claim_guard;
