import '../../../core/utils/api_datetime.dart';

/// One change an AI app made for a person (535).
class ConnectedChange {
  const ConnectedChange({
    required this.id,
    required this.by,
    required this.app,
    required this.madeAt,
    required this.lines,
  });

  factory ConnectedChange.fromJson(Object? json) {
    if (json case {
      'id': final int id,
      'by': final String by,
      'app': final String app,
      'madeAt': final String madeAt,
      'lines': final List<dynamic> lines,
    }) {
      final made = parseApiDateTime(madeAt);
      if (made == null) {
        throw const FormatException('connected change: unreadable date');
      }
      return ConnectedChange(
        id: id,
        by: by,
        app: app,
        madeAt: made,
        lines: [for (final line in lines) line as String],
      );
    }
    throw const FormatException('connected change: missing fields');
  }

  final int id;
  final String by;
  final String app;
  final DateTime madeAt;

  /// What changed, in the server's words.
  final List<String> lines;
}

/// A page of the changes made, newest first.
class ConnectedChangesPage {
  const ConnectedChangesPage({
    required this.changes,
    required this.page,
    required this.pages,
  });

  factory ConnectedChangesPage.fromJson(Object? json) {
    if (json case {
      'changes': final List<dynamic> changes,
      'page': final int page,
      'pages': final int pages,
    }) {
      return ConnectedChangesPage(
        changes: [
          for (final change in changes) ConnectedChange.fromJson(change),
        ],
        page: page,
        pages: pages,
      );
    }
    throw const FormatException('connected changes: missing fields');
  }

  final List<ConnectedChange> changes;
  final int page;
  final int pages;

  bool get hasMore => page < pages;
}
