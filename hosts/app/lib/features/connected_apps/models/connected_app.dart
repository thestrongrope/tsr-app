import '../../../core/utils/api_datetime.dart';

/// What the Allow page is told: the name of the app that asks, whether it may
/// also make changes, whether it may be let read and answer feedback or save
/// draft translations of MCQs, and whether the person may open reports.
typedef ConnectRequest = ({
  String app,
  bool changes,
  bool feedback,
  bool mcqs,
  bool reports,
});

/// One AI app a person has connected (535).
class ConnectedApp {
  const ConnectedApp({
    required this.id,
    required this.app,
    required this.connectedAt,
    this.lastUsedAt,
    this.person,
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
}

/// A person's own connections, and the address an AI app is given.
class ConnectedApps {
  const ConnectedApps({
    required this.canConnect,
    required this.address,
    required this.apps,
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
      );
    }
    throw const FormatException('connected apps: missing fields');
  }

  final bool canConnect;
  final String address;
  final List<ConnectedApp> apps;
}
