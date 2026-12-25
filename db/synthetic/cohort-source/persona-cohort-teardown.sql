/*
 * Remove everything persona-cohort.sql created, and nothing else.
 * Safe to run on a database that has no persona rows. Run it BEFORE
 * reviewer-demo-cohort.sql: that file deletes @demo.invalid users but not
 * AYP% classes or the coordinator's rule, so it would orphan them.
 *
 * Every delete is a JOIN or a LIKE on a marker (email, code, note, comments),
 * never a token list: token 0 is shared.
 */

/* Cap. The fixture is 7 users, 1 class, 1 rule. More than this matching means
   the markers are catching something else: stop. */
SELECT IF(
    (SELECT COUNT(*) FROM users WHERE email LIKE 'persona.%@demo.invalid') > 10
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-reg.%@demo.invalid') > 5
    OR (SELECT COUNT(*) FROM classes WHERE code LIKE 'AYP%') > 2
    OR (SELECT COUNT(*) FROM classes WHERE code LIKE 'AYX%') > 3
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-teach.%@demo.invalid') > 5
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-child.%@demo.invalid') > 3
    OR (SELECT COUNT(*) FROM users WHERE email LIKE 'persona-link.%@demo.invalid') > 3
    OR (SELECT COUNT(*) FROM users WHERE name = 'Persona Extra Student' AND email LIKE '%@thestrongrope.com') > 3
    OR (SELECT COUNT(*) FROM users WHERE name LIKE 'Persona Claim % Student' AND email LIKE '%@thestrongrope.com') > 3
    OR (SELECT COUNT(*) FROM class_access_rules WHERE note = 'persona fixture') > 2,
    (SELECT 'REFUSING - more rows match the persona fixture than it has' UNION ALL SELECT 'check before re-running'),
    'guard ok'
) AS guard;

/* Calendar fixtures are optional until the expand migrations are deployed. */
SET @calendar_table := (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'class_scheduled_notification_runs');
SET @stmt := IF(@calendar_table = 1, 'DELETE r FROM class_scheduled_notification_runs r JOIN class_scheduled_notifications n ON n.id = r.scheduled_id JOIN users u ON u.id = n.created_by_user_id WHERE u.email LIKE ''persona.%@demo.invalid''', 'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;
SET @calendar_table := (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'class_scheduled_notifications');
SET @stmt := IF(@calendar_table = 1, 'DELETE n FROM class_scheduled_notifications n JOIN users u ON u.id = n.created_by_user_id WHERE u.email LIKE ''persona.%@demo.invalid''', 'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;
SET @calendar_table := (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'class_scheduled_events');
SET @stmt := IF(@calendar_table = 1, 'DELETE e FROM class_scheduled_events e JOIN users u ON u.id = e.created_by_user_id WHERE u.email LIKE ''persona.%@demo.invalid''', 'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;
SET @calendar_table := (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'member_event_settings');
SET @stmt := IF(@calendar_table = 1, 'DELETE e FROM member_event_settings e JOIN users u ON u.id = e.user_id WHERE u.email LIKE ''persona.%@demo.invalid''', 'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;

DELETE k FROM class_access_rule_conditions k
  JOIN class_access_rules r ON r.id = k.rule_id AND r.note = 'persona fixture';
DELETE FROM class_access_rules WHERE note = 'persona fixture';

/* class_access is a view after the cutover, and DELETE on a view errors. */
SET @is_base := (SELECT COUNT(*) FROM information_schema.tables
                  WHERE table_schema = DATABASE() AND table_name = 'class_access' AND table_type = 'BASE TABLE');
SET @stmt := IF(@is_base = 1,
    'DELETE FROM class_access WHERE comments = ''persona fixture''',
    'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;

DELETE cs FROM class_students cs JOIN classes c ON c.id = cs.class_id AND c.code LIKE 'AYP%';
DELETE cs FROM class_students cs JOIN users u ON u.token = cs.token_no AND u.email LIKE 'persona.%@demo.invalid' WHERE u.token > 0;
DELETE sch FROM class_schedules sch JOIN classes c ON c.id = sch.class_id AND c.code LIKE 'AYP%';
/* The disposable class and everything deactivating it wrote (#618). */
DELETE cs FROM class_students cs JOIN classes c ON c.id = cs.class_id AND c.code LIKE 'AYX%';
DELETE sch FROM class_schedules sch JOIN classes c ON c.id = sch.class_id AND c.code LIKE 'AYX%';
DELETE a FROM class_audit_log a JOIN classes c ON c.id = a.class_id AND c.code LIKE 'AYX%';
DELETE d FROM user_devices d JOIN users u ON u.token = d.token AND u.email LIKE 'persona.%@demo.invalid' WHERE u.token > 0;
DELETE cr FROM class_registrations cr JOIN users u ON u.token = cr.token AND u.email LIKE 'persona.%@demo.invalid' WHERE u.token > 0;
/* The registrants (#614), and any placement a journey made of them. */
DELETE cs FROM class_students cs JOIN users u ON u.token = cs.token_no AND u.email LIKE 'persona-reg.%@demo.invalid' WHERE u.token > 0;
DELETE cr FROM class_registrations cr JOIN users u ON u.token = cr.token AND u.email LIKE 'persona-reg.%@demo.invalid' WHERE u.token > 0;
DELETE FROM users WHERE email LIKE 'persona-reg.%@demo.invalid';
/* The teachers with a training record (#622), and what a journey wrote to it. */
DELETE t FROM teachers t JOIN users u ON u.token = t.token AND u.email LIKE 'persona-teach.%@demo.invalid' WHERE u.token > 0;
DELETE h FROM teachers_history h JOIN users u ON u.token = h.token AND u.email LIKE 'persona-teach.%@demo.invalid' WHERE u.token > 0;
DELETE cs FROM class_students cs JOIN users u ON u.token = cs.token_no AND u.email LIKE 'persona-teach.%@demo.invalid' WHERE u.token > 0;
DELETE FROM users WHERE email LIKE 'persona-teach.%@demo.invalid';

/* The quiz admin grant (#673); a foreign key to users, so before the users. */
DELETE p FROM user_permissions p JOIN users u ON u.id = p.user_id AND u.email LIKE 'persona.%@demo.invalid';

/* The member past-notification rows (#899); user_notifications cascades. */
DELETE n FROM notifications n JOIN users u ON u.token = n.created_by AND u.email LIKE 'persona.%@demo.invalid' WHERE u.token > 0;

/* Rules a journey gave a persona through the app (#1034). The note marker only
   covers the fixture's own rule, and the next seed reuses the tokens, so a rule
   left behind would become a stranger's. Conditions first (foreign key). */
DELETE k FROM class_access_rule_conditions k
  JOIN class_access_rules r ON r.id = k.rule_id
  JOIN users u ON u.token = r.token AND u.email LIKE 'persona.%@demo.invalid' WHERE u.token > 0;
DELETE r FROM class_access_rules r
  JOIN users u ON u.token = r.token AND u.email LIKE 'persona.%@demo.invalid' WHERE u.token > 0;

/* The invented child and every parent invite or link for them (#1122), including
   one a journey accepted. */
DELETE g FROM user_guardians g
  JOIN users u ON u.token = g.child_token AND u.email LIKE 'persona-child.%@demo.invalid' WHERE u.token > 0;
DELETE FROM users WHERE email LIKE 'persona-child.%@demo.invalid';

/* The link journey (#1135): the invented extra student (still there if the
   journey stopped before linking), the member, and the alias and audit rows a
   link wrote. token_aliases is optional until its migration is deployed. */
SET @alias_table := (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'token_aliases');
SET @stmt := IF(@alias_table = 1, 'DELETE a FROM token_aliases a JOIN users u ON u.token = a.member_token AND u.email LIKE ''persona-link.%@demo.invalid'' WHERE u.token > 0', 'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;
DELETE cs FROM class_students cs JOIN users u ON u.token = cs.token_no AND u.email LIKE 'persona-link.%@demo.invalid' WHERE u.token > 0;
DELETE cr FROM class_registrations cr JOIN users u ON u.token = cr.token AND u.email LIKE 'persona-link.%@demo.invalid' WHERE u.token > 0;
DELETE cs FROM class_students cs JOIN users u ON u.token = cs.token_no AND u.name = 'Persona Extra Student' AND u.email LIKE '%@thestrongrope.com' WHERE u.token > 0;
DELETE cr FROM class_registrations cr JOIN users u ON u.token = cr.token AND u.name = 'Persona Extra Student' AND u.email LIKE '%@thestrongrope.com' WHERE u.token > 0;
DELETE FROM users WHERE name = 'Persona Extra Student' AND email LIKE '%@thestrongrope.com';
DELETE FROM users WHERE email LIKE 'persona-link.%@demo.invalid';

/* The claim journeys (#1136): the invented extra students (still there if the
   journey stopped before accepting), every claim made by a persona (the
   coordinator's) or seeded with a fixed code (which outlive an extra
   student the accept removed), the aliases and the AYD2 membership an accept gave
   the persona member. The claims and alias tables are optional until their
   migrations are deployed. */
SET @claims_table := (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'student_claims');
SET @stmt := IF(@claims_table = 1, 'DELETE c FROM student_claims c JOIN users u ON u.id = c.created_by AND u.email LIKE ''persona.%@demo.invalid'' WHERE u.id > 0', 'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;
SET @stmt := IF(@claims_table = 1, 'DELETE FROM student_claims WHERE code IN (''44f10c2a4e18c70edbf9afcb15c6aa46'', ''45f082a5dbe21dbff871d754606110f4'')', 'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;
SET @stmt := IF(@alias_table = 1, 'DELETE a FROM token_aliases a JOIN users u ON u.token = a.member_token AND u.email LIKE ''persona.%@demo.invalid'' WHERE u.token > 0', 'DO 0');
PREPARE s FROM @stmt;
EXECUTE s;
DEALLOCATE PREPARE s;
/* The audit rows a persona's link wrote (#1135, #1136), one per class the extra
   student was in. Matched by the persona as the one who performed it and the
   student_linked change: no real person is a persona user. Before the users go. */
DELETE a FROM class_audit_log a
  JOIN users u ON u.token = a.performed_by AND u.email LIKE 'persona.%@demo.invalid'
 WHERE u.token > 0 AND a.details LIKE '%"change":"student_linked"%';
DELETE cs FROM class_students cs
  JOIN users u ON u.token = cs.token_no AND u.email LIKE 'persona.%@demo.invalid'
  JOIN classes c ON c.id = cs.class_id AND c.code = 'AYD2' WHERE u.token > 0;
DELETE cs FROM class_students cs JOIN users u ON u.token = cs.token_no AND u.name LIKE 'Persona Claim % Student' AND u.email LIKE '%@thestrongrope.com' WHERE u.token > 0;
DELETE cr FROM class_registrations cr JOIN users u ON u.token = cr.token AND u.name LIKE 'Persona Claim % Student' AND u.email LIKE '%@thestrongrope.com' WHERE u.token > 0;
DELETE FROM users WHERE name LIKE 'Persona Claim % Student' AND email LIKE '%@thestrongrope.com';

DELETE FROM classes WHERE code LIKE 'AYX%';
DELETE FROM classes WHERE code LIKE 'AYP%';
DELETE FROM users WHERE email LIKE 'persona.%@demo.invalid';

SELECT COUNT(*) AS persona_grants_left FROM user_permissions p JOIN users u ON u.id = p.user_id WHERE u.email LIKE 'persona.%@demo.invalid';
SELECT COUNT(*) AS persona_users_left FROM users WHERE email LIKE 'persona.%@demo.invalid';
SELECT COUNT(*) AS persona_classes_left FROM classes WHERE code LIKE 'AYP%' OR code LIKE 'AYX%';
SELECT COUNT(*) AS persona_teachers_left FROM users WHERE email LIKE 'persona-teach.%@demo.invalid';
SELECT COUNT(*) AS persona_registrants_left FROM users WHERE email LIKE 'persona-reg.%@demo.invalid';
SELECT COUNT(*) AS persona_notices_left FROM notifications WHERE title LIKE 'Demo notice: %';
SELECT COUNT(*) AS persona_children_left FROM users WHERE email LIKE 'persona-child.%@demo.invalid';
SELECT COUNT(*) AS persona_link_left FROM users WHERE email LIKE 'persona-link.%@demo.invalid' OR (name = 'Persona Extra Student' AND email LIKE '%@thestrongrope.com');
SELECT COUNT(*) AS persona_claim_left FROM users WHERE name LIKE 'Persona Claim % Student' AND email LIKE '%@thestrongrope.com';
