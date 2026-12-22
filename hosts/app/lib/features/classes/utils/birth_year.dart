/// The year of birth of an extra student (#410): the text shown beside their
/// contact line and the rule of the edit form's field. The server checks the
/// same rule again.
const _earliestYear = 1900;

/// In UTC, as the server counts the current year.
int latestBirthYear(DateTime now) => now.toUtc().year;

String bornText(int birthYear, int currentYear) =>
    'Born $birthYear (about ${currentYear - birthYear})';

/// Why [text] cannot be saved, or null when it is empty or a year in range.
String? birthYearError(String text, int currentYear) {
  if (text.isEmpty) return null;
  final year = RegExp(r'^\d{4}$').hasMatch(text) ? int.parse(text) : null;
  if (year != null && year >= _earliestYear && year <= currentYear) return null;
  return 'Enter a year from $_earliestYear to $currentYear';
}
