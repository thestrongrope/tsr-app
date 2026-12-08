/*
 * Deletes the members a migration of extra students created in an earlier run (see classes-extra-migrate-fixtures.sql). Loaded by tools/classes-contract.sh BEFORE the other classes fixtures: a member made by the
 * migration has the email <token>@thestrongrope.com, a token of 900000 or above, and an enrolment in a class 9831 to 9839.
 */
CREATE TEMP TABLE em_created AS
SELECT u.id AS user_id, u.token
FROM identity.users u
WHERE u.token >= 900000 AND u.email = u.token || '@thestrongrope.com'
  AND u.token IN (SELECT token_no FROM classes.class_students WHERE class_id BETWEEN 9831 AND 9839);
DELETE FROM classes.class_attendance WHERE token IN (SELECT token FROM em_created);
DELETE FROM membership.member_profiles WHERE user_id IN (SELECT user_id FROM em_created);
DELETE FROM membership.class_registrations WHERE token IN (SELECT token FROM em_created);
DELETE FROM classes.class_students WHERE token_no IN (SELECT token FROM em_created);
DELETE FROM identity.users WHERE id IN (SELECT user_id FROM em_created);
DROP TABLE em_created;
