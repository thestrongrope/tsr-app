/*
 * Two sent notifications for the Patrol journey persona_super_admin_notification_history_test.dart, each of a kind that once
 * stopped the send history from loading: one the system sent (created_by 0, so the API answers a null sender), and one whose
 * audience list holds a number and the character jsonb refuses (\u0000). Nobody has them in an inbox and nothing is queued.
 * Loaded by tools/patrol-lane.sh reset-personas into a Patrol lane's PostgreSQL; re-runnable: it replaces only what it owns.
 */
DELETE FROM notifications.notifications WHERE title IN ('Patrol system message', 'Patrol odd audience');

INSERT INTO notifications.notifications (title, body, target_audience_criteria, sent_at, created_by, device_count, success_count, failure_count) VALUES
  ('Patrol system message', 'Invented text sent by the system', '{"type":"MEMBERS"}', now() - interval '1 minute', 0, 2, 2, 0),
  ('Patrol odd audience', 'Invented text to one level', '{"type":"CLASS_LEVEL","value":[4,"\u0000"]}', now() - interval '2 minutes', 0, 1, 1, 0);
