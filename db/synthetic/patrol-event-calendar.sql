/*
 * The event calendar of the Patrol journey persona_member_event_calendar_test.dart (issue 407): the one accepted list GET /calendar answers on a lane,
 * where no import runs. Invented calendar and occasion names only. Every date is counted from the first day of the month of the run, so the current
 * month always has the occasion of celebration (15th in the first calendar, 16th in the second), a TSR quiz (20th) and Hijri dates, and a shift never leaves the month.
 * An occasion of mourning falls on the day of the run and the days either side, since the database and the phone may not agree on today; its Hijri month
 * is not the shifted one.
 * The first printed calendar is followed by default, the second is not. The member's class times come from AYD1's weekly time in the demo cohort.
 * Loaded by tools/patrol-lane.sh reset-personas; re-runnable: it replaces the row.
 */
WITH m AS (SELECT date_trunc('month', current_date)::date AS first)
INSERT INTO content.event_calendar (id, document, accepted_at, last_failure_at, last_failure_cause)
SELECT 1, jsonb_build_object(
  'calendars', jsonb_build_array(
    jsonb_build_object('id', 'tsr', 'name', 'TSR', 'kind', 'tsr', 'followedByDefault', true, 'monthStarts', jsonb_build_array()),
    jsonb_build_object('id', 'patrol-harbour', 'name', 'Harbour Almanac', 'kind', 'printed', 'followedByDefault', true, 'monthStarts', jsonb_build_array(
      jsonb_build_object('year', 1448, 'month', 6, 'startsOn', first - 25),
      jsonb_build_object('year', 1448, 'month', 7, 'startsOn', first + 5),
      jsonb_build_object('year', 1448, 'month', 8, 'startsOn', first + 35))),
    jsonb_build_object('id', 'patrol-meadow', 'name', 'Meadow Almanac', 'kind', 'printed', 'followedByDefault', false, 'monthStarts', jsonb_build_array(
      jsonb_build_object('year', 1448, 'month', 6, 'startsOn', first - 24),
      jsonb_build_object('year', 1448, 'month', 7, 'startsOn', first + 6),
      jsonb_build_object('year', 1448, 'month', 8, 'startsOn', first + 36)))),
  'events', jsonb_build_array(
    jsonb_build_object('id', 'patrol-lantern-night', 'title', 'Lantern Night', 'kind', 'occasion', 'mark', 'celebration',
      'hijri', jsonb_build_object('year', 1448, 'month', 7, 'day', 10),
      'dates', jsonb_build_array(
        jsonb_build_object('calendar', 'patrol-harbour', 'date', first + 14),
        jsonb_build_object('calendar', 'patrol-meadow', 'date', first + 15))),
    jsonb_build_object('id', 'patrol-remembrance', 'title', 'Harbour Remembrance', 'kind', 'occasion', 'mark', 'mourning',
      'hijri', jsonb_build_object('year', 1448, 'month', 8, 'day', 1),
      'dates', jsonb_build_array(
        jsonb_build_object('calendar', 'patrol-harbour', 'date', current_date - 1),
        jsonb_build_object('calendar', 'patrol-harbour', 'date', current_date),
        jsonb_build_object('calendar', 'patrol-harbour', 'date', current_date + 1))),
    jsonb_build_object('id', 'patrol-harbour-quiz', 'title', 'Harbour Quiz', 'kind', 'quiz', 'hijri', NULL,
      'dates', jsonb_build_array(jsonb_build_object('calendar', 'tsr', 'date', first + 19))))
), now(), NULL, NULL
FROM m
ON CONFLICT (id) DO UPDATE SET document = excluded.document, accepted_at = excluded.accepted_at, last_failure_at = NULL, last_failure_cause = NULL;
