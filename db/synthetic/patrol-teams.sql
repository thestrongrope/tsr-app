/*
 * Fixture for the Patrol journey of a member's own teams (issue 200, persona_member_my_teams_test.dart), loaded by tools/patrol-lane.sh for that journey only.
 * One invented gents team, added by the persona super admin: the persona member as its data administrator and the persona coordinator as its coordinator. Every other persona,
 * finance among them, is in no team. Synthetic only; re-runnable: it replaces only the team it owns.
 */
DELETE FROM access.team_changes WHERE team_id IN (SELECT id FROM access.teams WHERE name = 'Patrol Reading Desk');
DELETE FROM access.team_members WHERE team_id IN (SELECT id FROM access.teams WHERE name = 'Patrol Reading Desk');
DELETE FROM access.teams WHERE name = 'Patrol Reading Desk';

INSERT INTO access.teams (name, gender, created_by)
SELECT 'Patrol Reading Desk', 1, id FROM identity.users WHERE email = 'persona.superadmin@demo.invalid';

INSERT INTO access.team_members (team_id, token, position, added_by)
SELECT t.id, u.token, CASE u.email WHEN 'persona.coord@demo.invalid' THEN 'coordinator' ELSE 'data_administrator' END, t.created_by
FROM access.teams t, identity.users u
WHERE t.name = 'Patrol Reading Desk' AND u.email IN ('persona.member@demo.invalid', 'persona.coord@demo.invalid');
