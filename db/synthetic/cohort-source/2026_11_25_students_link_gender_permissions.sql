/*
 * Reason: Gender admins and class coordinators link an extra student to a member of their own gender
 *
 * EXPAND ONLY. Adds the catalog permissions students:link:gender and students:link:assigned
 * and grants them to no role. No code reads them until the release carrying 1197 is live:
 * today's code treats students:link at any scope as permission to link across genders, so
 * a grant before that release would open a cross-gender link. The role grants are a second
 * migration, opened only after that release is live on production.
 * Each row is added only when it is missing, so a second run changes nothing.
 *
 * VERIFY. Must return two rows:
 *   SELECT name FROM permissions WHERE name IN ('students:link:gender', 'students:link:assigned')
 *
 * TO UNDO. Roll forward only.
 */

INSERT INTO `permissions` (`name`, `description`)
SELECT 'students:link:gender', 'Link an extra student to a member of own gender, moving their class records'
WHERE NOT EXISTS (SELECT 1 FROM `permissions` WHERE `name` = 'students:link:gender');

INSERT INTO `permissions` (`name`, `description`)
SELECT 'students:link:assigned', 'Link an extra student to a member of the gender of the assigned classes, moving their class records'
WHERE NOT EXISTS (SELECT 1 FROM `permissions` WHERE `name` = 'students:link:assigned');
