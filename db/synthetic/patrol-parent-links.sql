/*
 * The parent links tsr-account's persona fixture does not have, for the Patrol journey persona_super_admin_parent_links_test.dart:
 * two links of the invented child "Persona Ladies Teacher" (gents; a persona that signs in to nothing), so filtering the staff list
 * by that child's token shows exactly these two next to nothing else:
 *   959101  active   father   parent Persona Finance       the one the journey revokes
 *   959102  revoked  mother   parent Persona Coordinator   revoked by Persona Super Admin
 * Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL, after the persona load. Invented members only,
 * found by their @demo.invalid email; re-runnable: it replaces only its own two rows.
 */
DELETE FROM membership.user_guardians WHERE id IN (959101, 959102);
INSERT INTO membership.user_guardians
  (id, parent_token, child_token, relationship, status, source, created_by, created_at, activated_at, revoked_by, revoked_at)
SELECT v.id,
       (SELECT token FROM identity.users WHERE email = v.parent_email),
       (SELECT token FROM identity.users WHERE email = 'persona.ladiesteacher@demo.invalid'),
       v.relationship, v.status, 'token_entry',
       (SELECT id FROM identity.users WHERE email = 'persona.superadmin@demo.invalid'),
       now() - interval '3 days', now() - interval '3 days',
       CASE v.status WHEN 'revoked' THEN (SELECT id FROM identity.users WHERE email = 'persona.superadmin@demo.invalid') END,
       CASE v.status WHEN 'revoked' THEN now() - interval '1 day' END
FROM (VALUES
  (959101, 'persona.finance@demo.invalid', 'father', 'active'),
  (959102, 'persona.coord@demo.invalid', 'mother', 'revoked')
) AS v (id, parent_email, relationship, status);
