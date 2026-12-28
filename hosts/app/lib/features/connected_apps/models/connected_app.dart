import '../../../core/utils/api_datetime.dart';

/// A yes or no that an older server leaves out, which means no.
bool _flag(Object? json, String name) =>
    switch (json is Map ? json[name] : null) {
      null => false,
      final bool value => value,
      _ => throw FormatException('connected apps: unreadable $name'),
    };

/// One AI app a person has connected (535).
class ConnectedApp {
  const ConnectedApp({
    required this.id,
    required this.app,
    required this.connectedAt,
    this.lastUsedAt,
    this.person,
    this.studentsAllowed = false,
  });

  factory ConnectedApp.fromJson(Object? json) {
    if (json case {
      'id': final int id,
      'app': final String app,
      'connectedAt': final String connectedAt,
    }) {
      final lastUsed = json['lastUsedAt'];
      final connected = parseApiDateTime(connectedAt);
      if (connected == null) {
        throw const FormatException('connected app: unreadable date');
      }
      return ConnectedApp(
        id: id,
        app: app,
        connectedAt: connected,
        lastUsedAt: lastUsed is String ? parseApiDateTime(lastUsed) : null,
        person: json['person'] as String?,
        studentsAllowed: _flag(json, 'studentsAllowed'),
      );
    }
    throw const FormatException('connected app: missing fields');
  }

  static List<ConnectedApp> listFromJson(Object? json) {
    if (json case {'apps': final List<dynamic> apps}) {
      return [for (final app in apps) ConnectedApp.fromJson(app)];
    }
    throw const FormatException('connected apps: no list');
  }

  final int id;
  final String app;
  final DateTime connectedAt;
  final DateTime? lastUsedAt;

  /// Whose it is; only in the super admin's list.
  final String? person;

  /// Whether this connection may ask about student attendance (REP-R118).
  final bool studentsAllowed;
}

/// A person's own connections, and the address an AI app is given.
class ConnectedApps {
  const ConnectedApps({
    required this.canConnect,
    required this.address,
    required this.apps,
    this.students = false,
  });

  factory ConnectedApps.fromJson(Object? json) {
    if (json case {
      'canConnect': final bool canConnect,
      'address': final String address,
    }) {
      return ConnectedApps(
        canConnect: canConnect,
        address: address,
        apps: ConnectedApp.listFromJson(json),
        students: _flag(json, 'students'),
      );
    }
    throw const FormatException('connected apps: missing fields');
  }

  final bool canConnect;
  final String address;
  final List<ConnectedApp> apps;

  /// Whether this person may allow an app to ask about student attendance.
  final bool students;
}
