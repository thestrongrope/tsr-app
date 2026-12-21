/*
 * The fixtures of domains/classes/spec/tests/classes-missing-details-new-api.hurl (GET /admin/classes/missing-details, issue 389), for the new API's synthetic database only (PHP has no route). Loaded by
 * tools/classes-contract.sh before every run; resets every row it owns. Synthetic only: classes 9851 to 9856, taught by the classes fixtures' gents teacher NULL, created by 900315.
 *   9851 no start date   9852 no language   9853 no city   9854 a city of spaces   9855 all three missing, ladies   9856 every detail present (not listed)
 */
DELETE FROM classes.classes WHERE id BETWEEN 9851 AND 9859;

INSERT INTO classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, country, location, status, created_by) VALUES
  (9851, 'MD-G-851', 9, 'mdlnk9851', 'Md No Start', 3, NULL, NULL, 1, 'Offline', 'Mdville', 'India', 'Md Hall', 'A', 900315),
  (9852, 'MD-G-852', NULL, 'mdlnk9852', 'Md No Language', 3, DATE '2025-01-06', NULL, 1, 'Offline', 'Mdville', 'India', 'Md Hall', 'A', 900315),
  (9853, 'MD-G-853', 9, 'mdlnk9853', 'Md No City', 3, DATE '2025-01-06', NULL, 1, 'Offline', NULL, 'India', 'Md Hall', 'A', 900315),
  (9854, 'MD-G-854', 9, 'mdlnk9854', 'Md Blank City', 3, DATE '2025-01-06', NULL, 1, 'Offline', '   ', 'India', 'Md Hall', 'A', 900315),
  (9855, 'MD-L-855', NULL, 'mdlnk9855', 'Md All Three', 3, NULL, NULL, 2, 'Offline', NULL, 'India', 'Md Hall', 'A', 900315),
  (9856, 'MD-G-856', 9, 'mdlnk9856', 'Md Complete', 3, DATE '2025-01-06', NULL, 1, 'Offline', 'Mdville', 'India', 'Md Hall', 'A', 900315);
