/*
 * The event calendar fixture: the one accepted list GET /calendar answers on a test stack, where no import runs (domains/content/spec/tests/calendar.hurl).
 * Loaded by tools/contract-edge.sh before every run of the new API; replaces the row. Invented events only.
 */
INSERT INTO content.event_calendar (id, document, accepted_at, last_failure_at, last_failure_cause)
VALUES (1, '{
  "calendars": [
    {"id": "tsr", "name": "TSR", "kind": "tsr", "followedByDefault": true, "monthStarts": []},
    {"id": "example-one", "name": "Example calendar one", "kind": "printed", "followedByDefault": true,
     "monthStarts": [{"year": 1448, "month": 11, "startsOn": "2027-04-08"}, {"year": 1448, "month": 12, "startsOn": "2027-05-08"}]},
    {"id": "example-two", "name": "Example calendar two", "kind": "printed", "followedByDefault": false, "monthStarts": []}
  ],
  "events": [
    {"id": "example-occasion-a", "title": "Example occasion A", "kind": "occasion", "mark": "celebration", "hijri": {"year": 1448, "month": 11, "day": 13},
     "dates": [{"calendar": "example-one", "date": "2027-04-20"}, {"calendar": "example-two", "date": "2027-04-21"}]},
    {"id": "example-quiz-a", "title": "Example quiz A", "kind": "quiz", "hijri": null, "dates": [{"calendar": "tsr", "date": "2027-04-20"}]}
  ]
}'::jsonb, now(), NULL, NULL)
ON CONFLICT (id) DO UPDATE SET document = excluded.document, accepted_at = excluded.accepted_at, last_failure_at = NULL, last_failure_cause = NULL;
