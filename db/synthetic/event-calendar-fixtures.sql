/*
 * The event calendar fixture: the one accepted list GET /calendar answers on a test stack, where no import runs (domains/content/spec/tests/calendar.hurl).
 * Loaded by tools/contract-edge.sh before every run of the new API; replaces the row. Invented events only.
 */
INSERT INTO content.event_calendar (id, document, accepted_at, last_failure_at, last_failure_cause)
VALUES (1, '{
  "monthStarts": [{"year": 1448, "month": 11, "startsOn": "2027-04-08"}, {"year": 1448, "month": 12, "startsOn": "2027-05-08"}],
  "events": [
    {"id": "example-occasion-a", "title": "Example occasion A", "kind": "occasion", "date": "2027-04-20", "hijri": {"year": 1448, "month": 11, "day": 13},
     "sources": [{"name": "Example calendar one", "dates": ["2027-04-20"]}, {"name": "Example calendar two", "dates": ["2027-04-21"]}]},
    {"id": "example-quiz-a", "title": "Example quiz A", "kind": "quiz", "date": "2027-04-20", "hijri": {"year": 1448, "month": 11, "day": 13}, "sources": []}
  ]
}'::jsonb, now(), NULL, NULL)
ON CONFLICT (id) DO UPDATE SET document = excluded.document, accepted_at = excluded.accepted_at, last_failure_at = NULL, last_failure_cause = NULL;
