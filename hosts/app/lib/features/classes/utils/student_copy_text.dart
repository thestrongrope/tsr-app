import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../models/class_manage.dart';
import '../widgets/manage_common.dart';

/// One student as a line of tab-separated columns: name, token, mobile,
/// email (the last two only when [withContacts]). A missing field in the middle is an empty column, so a paste into a
/// spreadsheet stays aligned; empty columns at the end are dropped.
String studentCopyLine(ManagedStudent s, {bool withContacts = true}) {
  final fields = [
    s.name,
    '${s.token}',
    if (withContacts) ...[s.mobile ?? '', s.email ?? ''],
  ];
  while (fields.last.isEmpty) {
    fields.removeLast();
  }
  return fields.join('\t');
}

/// Every student on its own line, in the order given.
String studentsCopyText(
  List<ManagedStudent> students, {
  bool withContacts = true,
}) => students
    .map((s) => studentCopyLine(s, withContacts: withContacts))
    .join('\n');

/// Puts [students] on the clipboard and says how many were copied. Pass
/// `withContacts: false` on a screen that does not show mobile and email.
Future<void> copyStudents(
  BuildContext context,
  List<ManagedStudent> students, {
  bool withContacts = true,
}) async {
  await Clipboard.setData(
    ClipboardData(text: studentsCopyText(students, withContacts: withContacts)),
  );
  if (!context.mounted) return;
  final n = students.length;
  showManageMessage(
    context,
    n == 1 ? 'Copied 1 student' : 'Copied $n students',
  );
}
