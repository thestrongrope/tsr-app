/*
 * A quiz that can be drawn and has nothing drawn, for the Patrol journey persona_super_admin_quiz_winners_test.dart.
 * It adds what patrol-quiz-stats.sql leaves out: an invented Mega quiz settings document (a synthetic stack has no settings sheet; no sheet ids,
 * so nothing can be published and no Google call is made; the shape is the one db/tests/TestSheetsQuizTests.cs MegaSettings uses)
 * and quiz day 1, so the daily draw is open: episode 1 has the three participants patrol-quiz-stats.sql seeds, episode 2 none.
 * The quiz stands between its two episodes for persona_super_admin_quiz_banner_test.dart, in UAT mode: only a quiz admin sees its banner on Home.
 * It deletes the documents a draw writes (winners, winners_replaced), because they survive a reset and a second run must start undrawn.
 * A draw also rewrites timestamps, which patrol-quiz-stats.sql replaces on every reset.
 * Loaded by tools/patrol-lane.sh reset-personas after patrol-quiz-stats.sql (it overrides quiz_day). Re-runnable. Invented data only.
 * Own file, not part of the stats file: it belongs to one journey and changes quiz_day.
 */
INSERT INTO assessment.quiz_state (name, document)
VALUES
  ('quiz_day', '1'::jsonb),
  ('settings', '{"mode":"UAT","link_template":"https://forms.invalid/{QUIZ_ID}?t={TOKEN}","total_quizzes":"2","quiz_type":"MEGA","daily_winner_counts":"2,1","winner_labels":"First,Second","min_score_percent":"50","mega_winner_minimum_count":"1","quiz_title":"Synthetic Mega Quiz","quiz_series":"S1","color_heading":"#ae3242","color_sub_heading":"#510d25","color_heading_text":"#ffffff","color_odd":"#f6e9eb","color_even":"#ffffff","color_background":"#ffffff","color_text":"#222222"}'::jsonb || jsonb_build_object(
    'quiz_registration', to_char(now() at time zone 'Asia/Kolkata' - interval '3 days', 'YYYY-MM-DD HH24:MI:SS'),
    'quiz_stop', to_char(now() at time zone 'Asia/Kolkata' + interval '3 days', 'YYYY-MM-DD HH24:MI:SS'),
    'episodes', jsonb_build_object(
      '1', jsonb_build_object('form_id', 'SYNTHETIC1',
        'start', to_char(now() at time zone 'Asia/Kolkata' - interval '2 days', 'YYYY-MM-DD HH24:MI:SS'),
        'stop', to_char(now() at time zone 'Asia/Kolkata' - interval '1 day', 'YYYY-MM-DD HH24:MI:SS')),
      '2', jsonb_build_object('form_id', 'SYNTHETIC2',
        'start', to_char(now() at time zone 'Asia/Kolkata' + interval '1 day', 'YYYY-MM-DD HH24:MI:SS'),
        'stop', to_char(now() at time zone 'Asia/Kolkata' + interval '2 days', 'YYYY-MM-DD HH24:MI:SS')))))
ON CONFLICT (name) DO UPDATE SET document = excluded.document, updated_at = now();

DELETE FROM assessment.quiz_state WHERE name IN ('winners', 'winners_replaced');

-- Quizzes of our own (#199) also survive a reset; a journey finds its quiz by title, so each starts with none. Their episodes and questions go too.
DELETE FROM assessment.competitions;
