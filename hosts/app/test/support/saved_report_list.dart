import 'package:the_strong_rope/features/saved_reports/models/saved_report_list.dart';

/// The list as the server sends it today, with [more] after its last report.
Map<String, dynamic> savedReportListBody({
  List<Map<String, dynamic>> more = const [],
}) => {
  'groups': [
    {
      'title': 'Weekly check (new)',
      'reports': [
        _entry('forms-not-filled', 'Forms not filled'),
        _entry('forms-late', 'Forms filled late'),
        _entry('classes-not-held', 'Classes not held'),
        _entry('subjects-not-taught', 'Subjects not taught'),
        _entry('low-attendance', 'Low attendance'),
        _entry('pending-work', 'Pending work (new)'),
      ],
    },
    {
      'title': 'Class reports (new)',
      'reports': [_entry('mcq-adherence', 'MCQ Adherence (new)'), ...more],
    },
  ],
};

Map<String, dynamic> _entry(String key, String title) => {
  'key': key,
  'title': title,
  'description': 'Line of $key',
  'layout': 'table',
};

List<SavedReportGroup> savedReportList({
  List<Map<String, dynamic>> more = const [],
}) => SavedReportGroup.listFromJson(savedReportListBody(more: more));
