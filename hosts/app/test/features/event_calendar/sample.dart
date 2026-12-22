import 'dart:convert';
import 'dart:io';

import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';

/// The API's answer, from the sample both test suites read (the published file
/// has an extra `version` the API does not send).
Map<String, Object?> sampleAnswer() {
  final file = File('../../domains/content/spec/calendar.sample.json');
  final json = jsonDecode(file.readAsStringSync()) as Map<String, dynamic>;
  return {'calendars': json['calendars'], 'events': json['events']};
}

EventCalendar sampleCalendar() => EventCalendar.fromAnswer(
  sampleAnswer(),
  fetchedAt: DateTime.utc(2027),
  classes: const [],
);
