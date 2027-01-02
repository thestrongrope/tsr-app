import 'dart:async';

import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/connected_apps/models/connected_app.dart';
import 'package:the_strong_rope/features/connected_apps/models/connected_change.dart';
import 'package:the_strong_rope/features/connected_apps/repositories/connected_apps_repository.dart';

/// Invented members: nobody here is real.
User member(int id) => User(
  id: id,
  token: 900000 + id,
  email: 'member$id@example.invalid',
  name: 'Member $id',
  roleId: 1,
  gender: 1,
  ageRange: 2,
  mobile: '123',
  country: 'India',
  state: 'MH',
  city: 'Mumbai',
  language: 1,
  zip: '400001',
);

class FakeAuth extends StateNotifier<AuthState> implements AuthNotifier {
  FakeAuth([AuthState? start]) : super(start ?? signedIn(1));

  static AuthState signedIn(int id) =>
      AuthState(status: AuthStatus.authenticated, user: member(id));

  int signOuts = 0;

  void enter(int id) => state = signedIn(id);

  @override
  Future<void> signOut() async {
    signOuts++;
    state = const AuthState(status: AuthStatus.unauthenticated);
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

ConnectedApp app(int id, String name, {String? person, DateTime? lastUsed}) =>
    ConnectedApp(
      id: id,
      app: name,
      connectedAt: DateTime.utc(2026, 12, 28, 12),
      lastUsedAt: lastUsed,
      person: person,
    );

class FakeRepository implements ConnectedAppsRepository {
  final posted = <String>[];
  final asked = <String>[];

  /// Thrown by the next read, or by the next post.
  Object? readError;
  Object? postError;

  /// A post waits for this.
  Completer<void>? hold;

  String redirect = 'https://claude.ai/callback?code=abc';
  bool canConnect = true;
  List<ConnectedApp> apps = [];
  List<ConnectedApp> everyones = [];

  /// Whether the Allow page is told that the app may also make changes.
  bool offersChanges = false;

  /// Whether the Allow page is told that the app may be let read feedback.
  bool offersFeedback = false;

  /// Whether the Allow page is told that the app may be let draft MCQ texts.
  bool offersMcqs = false;

  /// Whether the server says this person may open reports.
  bool mayOpenReports = true;

  /// The pages of the list of changes, the first first.
  List<List<ConnectedChange>> changePages = [[]];

  @override
  Future<ConnectRequest> requestingApp(String id) async {
    asked.add('request $id');
    if (readError != null) throw readError!;
    return (
      app: 'Claude Code',
      changes: offersChanges,
      feedback: offersFeedback,
      mcqs: offersMcqs,
      reports: mayOpenReports,
    );
  }

  Future<String> _post(String what) async {
    posted.add(what);
    await hold?.future;
    if (postError != null) throw postError!;
    return redirect;
  }

  @override
  Future<String> allow(
    String id, {
    bool changes = false,
    bool feedback = false,
    bool mcqs = false,
  }) {
    final consents = [
      if (changes) 'changes',
      if (feedback) 'feedback',
      if (mcqs) 'mcqs',
    ];
    return _post(
      consents.isEmpty
          ? 'allow $id'
          : 'allow $id with ${consents.join(' and ')}',
    );
  }

  @override
  Future<String> refuse(String id) => _post('refuse $id');

  @override
  Future<ConnectedApps> mine() async {
    asked.add('mine');
    if (readError != null) throw readError!;
    return ConnectedApps(
      canConnect: canConnect,
      address: 'https://api.example.invalid/mcp',
      apps: List.of(apps),
    );
  }

  @override
  Future<List<ConnectedApp>> everyone() async {
    asked.add('everyone');
    return List.of(everyones);
  }

  @override
  Future<ConnectedChangesPage> changes({int page = 1}) async {
    asked.add('changes $page');
    if (readError != null) throw readError!;
    return ConnectedChangesPage(
      changes: changePages[page - 1],
      page: page,
      pages: changePages.length,
    );
  }

  @override
  Future<void> disconnect(int id) async {
    await _post('disconnect $id');
    apps.removeWhere((a) => a.id == id);
  }

  @override
  Future<void> disconnectAny(int id) async {
    await _post('disconnect-any $id');
    everyones.removeWhere((a) => a.id == id);
  }
}
