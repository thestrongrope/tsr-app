/*
 * The fixtures of domains/access/spec/tests/admin-meetings-report.hurl (the report of overdue meetings, issue 200), for the new API's synthetic database only (PHP has no such routes). Loaded by
 * tools/contract-grants.sh test before every run; resets every row it owns. Synthetic only: tokens 932021 to 932024 (emails gr.<token>@example.invalid).
 *
 * 932021 super admin (role 1), in no team  932022 coordinator  932023 plain member  932024 lead of the group, in no team
 */
INSERT INTO identity.users (token, email)
SELECT t, 'gr.' || t || '@example.invalid' FROM generate_series(932021, 932024) t
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = t);

INSERT INTO membership.member_profiles (user_id, name, gender)
SELECT u.id, 'Hurl Report Person ' || u.token, '1' FROM identity.users u WHERE u.token BETWEEN 932021 AND 932024
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender;

-- The teams, groups and meetings of an earlier run: whatever the fixture operator created.
CREATE TEMPORARY TABLE old_teams AS
SELECT id FROM access.teams WHERE created_by IN (SELECT id FROM identity.users WHERE token = 932021);
CREATE TEMPORARY TABLE old_groups AS
SELECT id FROM access.team_groups WHERE created_by IN (SELECT id FROM identity.users WHERE token = 932021);
CREATE TEMPORARY TABLE old_meetings AS
SELECT id FROM access.meetings WHERE team_id IN (SELECT id FROM old_teams) OR group_id IN (SELECT id FROM old_groups);
DELETE FROM access.meeting_changes WHERE meeting_id IN (SELECT id FROM old_meetings);
DELETE FROM access.meeting_people WHERE meeting_id IN (SELECT id FROM old_meetings);
DELETE FROM access.meetings WHERE id IN (SELECT id FROM old_meetings);
DELETE FROM access.team_group_changes WHERE group_id IN (SELECT id FROM old_groups);
DELETE FROM access.team_group_teams WHERE group_id IN (SELECT id FROM old_groups);
DELETE FROM access.team_groups WHERE id IN (SELECT id FROM old_groups);
DELETE FROM access.team_stand_ins WHERE team_id IN (SELECT id FROM old_teams);
DELETE FROM access.team_changes WHERE team_id IN (SELECT id FROM old_teams);
DELETE FROM access.team_members WHERE team_id IN (SELECT id FROM old_teams);
DELETE FROM access.teams WHERE id IN (SELECT id FROM old_teams);
DROP TABLE old_meetings;
DROP TABLE old_groups;
DROP TABLE old_teams;

DELETE FROM access.user_roles WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 932021 AND 932024);
INSERT INTO access.user_roles (user_id, roleid) SELECT u.id, 1 FROM identity.users u WHERE u.token = 932021;
