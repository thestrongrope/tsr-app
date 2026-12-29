// Syllabus hard copies (issue 400): `GET /classes/{id}/syllabus-copies` for the
// class's teacher and `GET /admin/syllabus-copies` for whoever handles them.
//
// Strict about the envelope, tolerant about the rows: a body that is not this
// answer throws, so the screen offers a retry.

/// The statuses a request can have, in the order the filter shows them.
const copyRequestStatuses = ['open', 'fulfilled', 'declined', 'cancelled'];

/// A status in words; the name as sent for one this app does not know.
String copyRequestStatusLabel(String status) => switch (status) {
  'open' => 'Open',
  'fulfilled' => 'Fulfilled',
  'declined' => 'Declined',
  'cancelled' => 'Cancelled',
  _ => status,
};

/// "1 copy", "14 copies".
String copiesLabel(int copies) => copies == 1 ? '1 copy' : '$copies copies';

String _text(Object? value) => value is String ? value : '';

int _int(Object? value) => (value as num?)?.toInt() ?? 0;

/// One subject of the class's syllabus that copies can be asked for.
class CopyItem {
  const CopyItem({required this.id, required this.subject});

  final int id;
  final String subject;
}

/// A teacher's request for printed copies of one subject's material.
class CopyRequest {
  const CopyRequest({
    required this.id,
    required this.classCode,
    required this.subject,
    required this.copies,
    required this.status,
    this.level = '',
    this.teacher = '',
    this.note = '',
    this.requestedBy = '',
    this.requestedAt = '',
    this.closedBy = '',
    this.closedAt = '',
    this.closingNote = '',
  });

  final int id;
  final String classCode;
  final String level;
  final String teacher;
  final String subject;
  final int copies;
  final String note;
  final String status;
  final String requestedBy;

  /// UTC, as the server sends it.
  final String requestedAt;
  final String closedBy;
  final String closedAt;
  final String closingNote;

  bool get isOpen => status == 'open';

  factory CopyRequest.fromJson(Map<String, dynamic> json) => CopyRequest(
    id: _int(json['id']),
    classCode: _text(json['classCode']),
    level: _text(json['level']),
    teacher: _text(json['teacher']),
    subject: _text(json['subject']),
    copies: _int(json['copies']),
    note: _text(json['note']),
    status: _text(json['status']),
    requestedBy: _text(json['requestedBy']),
    requestedAt: _text(json['requestedAt']),
    closedBy: _text(json['closedBy']),
    closedAt: _text(json['closedAt']),
    closingNote: _text(json['closingNote']),
  );

  static List<CopyRequest> _list(List<dynamic> rows) => [
    for (final r in rows)
      if (r is Map<String, dynamic>) CopyRequest.fromJson(r),
  ];
}

/// What the teacher's screen shows of one class.
class ClassCopies {
  const ClassCopies({
    required this.defaultCopies,
    required this.items,
    required this.requests,
  });

  /// One copy for each active student.
  final int defaultCopies;

  /// The active subjects of the class's level.
  final List<CopyItem> items;

  /// Newest first.
  final List<CopyRequest> requests;

  /// The subjects with no open request: the server refuses a second one.
  List<CopyItem> get available {
    final open = {
      for (final r in requests)
        if (r.isOpen) r.subject,
    };
    return [
      for (final i in items)
        if (!open.contains(i.subject)) i,
    ];
  }

  /// Throws [FormatException] when [body] is not this answer.
  factory ClassCopies.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> ||
        body['items'] is! List ||
        body['requests'] is! List) {
      throw const FormatException('syllabus copies: unexpected response');
    }
    return ClassCopies(
      defaultCopies: _int(body['defaultCopies']),
      items: [
        for (final i in body['items'] as List)
          if (i is Map<String, dynamic>)
            CopyItem(id: _int(i['id']), subject: _text(i['subject'])),
      ],
      requests: CopyRequest._list(body['requests'] as List),
    );
  }
}

/// The requests of the classes the member handles.
class CopiesDesk {
  const CopiesDesk({required this.requests, this.complete = true});

  /// Open first, then newest first.
  final List<CopyRequest> requests;

  /// False when there are more than the server sends at once.
  final bool complete;

  /// Throws [FormatException] when [body] is not this answer.
  factory CopiesDesk.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['requests'] is! List) {
      throw const FormatException('syllabus copies desk: unexpected response');
    }
    return CopiesDesk(
      requests: CopyRequest._list(body['requests'] as List),
      complete: body['complete'] != false,
    );
  }
}
