// Quiz times are typed and shown in India time, whatever the device's zone.

import 'package:intl/intl.dart';

import '../../../core/utils/api_datetime.dart';

const Duration _offset = Duration(hours: 5, minutes: 30);
final DateFormat _format = DateFormat('yyyy-MM-dd HH:mm');

/// A server time as "yyyy-MM-dd HH:mm" in India time; empty when there is none.
String indiaText(String? iso) {
  final time = parseApiDateTime(iso);
  return time == null ? '' : _format.format(time.add(_offset));
}

/// What was typed as the server takes it, or null for an empty field.
/// Throws [FormatException] for anything that is not a real date and time.
String? indiaIso(String text) {
  final typed = text.trim();
  if (typed.isEmpty) return null;
  final time = _format.parseStrict(typed, true);
  return '${DateFormat("yyyy-MM-dd'T'HH:mm:ss").format(time)}+05:30';
}
