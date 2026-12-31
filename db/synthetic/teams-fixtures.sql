/*
 * The fixtures of domains/access/spec/tests/teams.hurl (teams, issue 200), for the new API's synthetic database only (PHP has no such routes). Loaded by
 * tools/contract-grants.sh test before every run; resets every row it owns. Synthetic only: tokens 932001 to 932005 (emails gr.<token>@example.invalid).
 *
 * 932001 super admin (role 1)  932002 holds teams:manage:gents  932003 holds teams:manage:ladies  932004 and 932005 plain members, the subjects
 */
INSERT INTO identity.users (token, email)
SELECT t, 'gr.' || t || '@example.invalid' FROM generate_series(932001, 932005) t
WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.token = t);

INSERT INTO membership.member_profiles (user_id, name, gender)
SELECT u.id, 'Hurl Team Person ' || u.token, '1' FROM identity.users u WHERE u.token BETWEEN 932001 AND 932005
ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, gender = excluded.gender;

-- The groups and teams of an earlier run: whatever a fixture operator created.
DELETE FROM access.team_group_changes WHERE group_id IN (SELECT id FROM access.team_groups WHERE created_by IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005));
DELETE FROM access.team_group_teams WHERE group_id IN (SELECT id FROM access.team_groups WHERE created_by IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005));
DELETE FROM access.team_groups WHERE created_by IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005);
DELETE FROM access.team_stand_ins WHERE team_id IN (SELECT id FROM access.teams WHERE created_by IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005));
DELETE FROM access.team_changes WHERE team_id IN (SELECT id FROM access.teams WHERE created_by IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005));
DELETE FROM access.team_members WHERE team_id IN (SELECT id FROM access.teams WHERE created_by IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005));
DELETE FROM access.teams WHERE created_by IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005);

DELETE FROM access.user_permissions WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005);
INSERT INTO access.user_permissions (user_id, permission, reason)
SELECT u.id, CASE u.token WHEN 932002 THEN 'teams:manage:gents' ELSE 'teams:manage:ladies' END, 'Teams fixture' FROM identity.users u WHERE u.token IN (932002, 932003);
DELETE FROM access.user_roles WHERE user_id IN (SELECT id FROM identity.users WHERE token BETWEEN 932001 AND 932005);
INSERT INTO access.user_roles (user_id, roleid) SELECT u.id, 1 FROM identity.users u WHERE u.token = 932001;
