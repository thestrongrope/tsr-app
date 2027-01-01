/*
 * Fixture for the Patrol journeys of a member's own teams, groups and meetings (issue 200, persona_member_my_teams_test.dart, persona_coordinator_meetings_test.dart and
 * persona_super_admin_meetings_report_test.dart), loaded by tools/patrol-lane.sh for those journeys only.
 * Two invented gents teams and one group of them, made by the persona super admin. Reading Desk: the persona coordinator as its coordinator, the persona member as its data
 * administrator and the invented "Persona Link Member" as a member (the coordinator chooses a stand-in of these two). Writing Desk: the persona gents admin as its
 * coordinator and the persona member as a member who stands in for them, so sees the group. The group Patrol Circle is led by the persona coordinator. Finance is in no team.
 * Synthetic only (tokens 900000 and up); re-runnable: it replaces only the rows of the teams and group it owns.
 */
CREATE TEMPORARY TABLE patrol_meetings AS SELECT id FROM access.meetings
WHERE team_id IN (SELECT id FROM access.teams WHERE name IN ('Patrol Reading Desk', 'Patrol Writing Desk'))
   OR group_id IN (SELECT id FROM access.team_groups WHERE name = 'Patrol Circle');
DELETE FROM access.meeting_changes WHERE meeting_id IN (SELECT id FROM patrol_meetings);
DELETE FROM access.meeting_people WHERE meeting_id IN (SELECT id FROM patrol_meetings);
DELETE FROM access.meetings WHERE id IN (SELECT id FROM patrol_meetings);
DROP TABLE patrol_meetings;
DELETE FROM access.team_group_changes WHERE group_id IN (SELECT id FROM access.team_groups WHERE name = 'Patrol Circle');
DELETE FROM access.team_group_teams WHERE group_id IN (SELECT id FROM access.team_groups WHERE name = 'Patrol Circle');
DELETE FROM access.team_groups WHERE name = 'Patrol Circle';
DELETE FROM access.team_stand_ins WHERE team_id IN (SELECT id FROM access.teams WHERE name IN ('Patrol Reading Desk', 'Patrol Writing Desk'));
DELETE FROM access.team_changes WHERE team_id IN (SELECT id FROM access.teams WHERE name IN ('Patrol Reading Desk', 'Patrol Writing Desk'));
DELETE FROM access.team_members WHERE team_id IN (SELECT id FROM access.teams WHERE name IN ('Patrol Reading Desk', 'Patrol Writing Desk'));
DELETE FROM access.teams WHERE name IN ('Patrol Reading Desk', 'Patrol Writing Desk');

INSERT INTO access.teams (name, gender, created_by)
SELECT n.name, 1, u.id FROM identity.users u, (VALUES ('Patrol Reading Desk'), ('Patrol Writing Desk')) AS n(name)
WHERE u.email = 'persona.superadmin@demo.invalid';

INSERT INTO access.team_members (team_id, token, position, added_by)
SELECT t.id, u.token, m.position, t.created_by
FROM (VALUES
    ('Patrol Reading Desk', 'persona.coord@demo.invalid', 'coordinator'),
    ('Patrol Reading Desk', 'persona.member@demo.invalid', 'data_administrator'),
    ('Patrol Reading Desk', 'persona-link.member@demo.invalid', 'member'),
    ('Patrol Writing Desk', 'persona.gentsadmin@demo.invalid', 'coordinator'),
    ('Patrol Writing Desk', 'persona.member@demo.invalid', 'member')
) AS m(team, email, position)
JOIN access.teams t ON t.name = m.team
JOIN identity.users u ON u.email = m.email;

INSERT INTO access.team_groups (name, gender, created_by, lead_token)
SELECT 'Patrol Circle', 1, a.id, c.token FROM identity.users a, identity.users c
WHERE a.email = 'persona.superadmin@demo.invalid' AND c.email = 'persona.coord@demo.invalid';

INSERT INTO access.team_group_teams (group_id, team_id, added_by)
SELECT g.id, t.id, g.created_by FROM access.team_groups g, access.teams t
WHERE g.name = 'Patrol Circle' AND t.name IN ('Patrol Reading Desk', 'Patrol Writing Desk');

INSERT INTO access.team_stand_ins (team_id, coordinator_token, token, added_by)
SELECT t.id, c.token, m.token, t.created_by FROM access.teams t, identity.users c, identity.users m
WHERE t.name = 'Patrol Writing Desk' AND c.email = 'persona.gentsadmin@demo.invalid' AND m.email = 'persona.member@demo.invalid';

-- A meeting of Writing Desk held 30 days ago: once HR sets it weekly, the report shows it overdue.
INSERT INTO access.meetings (team_id, starts_at, timezone, length_minutes, status, created_by, recorded_by, recorded_at)
SELECT t.id, now() - interval '30 days', 'Asia/Kolkata', 60, 'held', t.created_by, t.created_by, now() - interval '30 days'
FROM access.teams t WHERE t.name = 'Patrol Writing Desk';

INSERT INTO access.meeting_people (meeting_id, token, invited, mark, stands_in_for)
SELECT m.id, u.token, 'uninvited', 'present', array[]::int[] FROM access.meetings m, access.teams t, identity.users u
WHERE t.id = m.team_id AND t.name = 'Patrol Writing Desk' AND u.email = 'persona.coord@demo.invalid';
