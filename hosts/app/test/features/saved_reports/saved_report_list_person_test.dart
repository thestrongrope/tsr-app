import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report_list.dart';
import 'package:the_strong_rope/features/saved_reports/providers/report_make_provider.dart';
import 'package:the_strong_rope/features/saved_reports/providers/saved_reports_provider.dart';
import 'package:the_strong_rope/features/saved_reports/repositories/saved_reports_repository.dart';

class _Auth extends StateNotifier<AuthState> implements AuthNotifier {
  _Auth() : super(_of(1));

  static AuthState _of(int id) => AuthState(
    status: AuthStatus.authenticated,
    user: User(
      id: id,
      token: 900000 + id,
      email: 'member$id@example.invalid',
      name: 'Member $id',
      roleId: 1,
    ),
  );

  void enter(int id) => state = _of(id);
  void leave() => state = const AuthState(status: AuthStatus.unauthenticated);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// Answers each request with a list of its own, or waits for [hold].
class _Reports implements SavedReportsRepository {
  int asked = 0;
  Completer<void>? hold;

  @override
  Future<List<SavedReportGroup>> list() async {
    final number = ++asked;
    await hold?.future;
    return SavedReportGroup.listFromJson({
      'groups': [
        {
          'title': 'List $number',
          'reports': [
            {
              'key': 'made-$number',
              'title': 'Report $number',
              'description': 'Made by you, only you see it',
              'layout': 'table',
            },
          ],
        },
      ],
    });
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  late _Auth auth;
  late _Reports reports;
  late ProviderContainer container;

  setUp(() {
    auth = _Auth();
    reports = _Reports();
    container = ProviderContainer(
      overrides: [
        authStateProvider.overrideWith((ref) => auth),
        savedReportsRepositoryProvider.overrideWithValue(reports),
      ],
    );
    addTearDown(container.dispose);
  });

  Future<String> title() async =>
      (await container.read(savedReportListProvider.future)).single.title;

  test('one person asks once', () async {
    expect(await title(), 'List 1');
    await container.pump();
    expect(await title(), 'List 1');
    expect(reports.asked, 1);
  });

  test(
    'the next person to sign in does not get the list of the last',
    () async {
      expect(await title(), 'List 1');
      await container.pump();
      auth.leave();
      auth.enter(2);
      expect(await title(), 'List 2');
    },
  );

  test('while the new list loads there is no data to show', () async {
    final sub = container.listen(savedReportListProvider, (_, _) {});
    addTearDown(sub.close);
    expect(await title(), 'List 1');
    reports.hold = Completer<void>();
    auth.enter(2);
    await container.pump();
    expect(container.read(savedReportListProvider).asData, isNull);
    reports.hold!.complete();
    expect(await title(), 'List 2');
  });
}
