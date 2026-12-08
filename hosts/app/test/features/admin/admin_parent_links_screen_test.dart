import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/admin/models/parent_links.dart';
import 'package:the_strong_rope/features/admin/providers/parent_links_provider.dart';
import 'package:the_strong_rope/features/admin/repositories/parent_links_repository.dart';
import 'package:the_strong_rope/features/admin/screens/admin_parent_links_screen.dart';

Map<String, dynamic> _link({
  required int id,
  String status = 'active',
  String? parentName = 'Fatima Khan',
  int? parentToken = 900011,
  String? childName = 'Yusuf Khan',
  int childGender = 1,
  String? relationship = 'mother',
  String? createdBy = 'Persona Super Admin',
  String? revokedAt,
  String? revokedBy,
}) => {
  'id': id,
  'parent_token': parentToken,
  'parent_name': parentName,
  'child_token': 900022,
  'child_name': childName,
  'child_gender': childGender,
  'relationship': relationship,
  'status': status,
  'source': 'token_entry',
  'created_at': '2026-11-01 10:00:00',
  'created_by_name': createdBy,
  'activated_at': '2026-11-01 10:00:00',
  'revoked_at': revokedAt,
  'revoked_by_name': revokedBy,
};

/// Records what the screen asked for and answers from the rows it was given.
class _FakeRepository implements ParentLinksRepository {
  _FakeRepository(this.rows);

  final List<Map<String, dynamic>> rows;
  final calls = <String>[];
  Object? failList;
  Object? failRevoke;

  @override
  Future<ParentLinksPage> list({int? token, int page = 1}) async {
    calls.add('list:${token ?? '-'}:$page');
    if (failList != null) throw failList!;
    const size = 2;
    final from = (page - 1) * size;
    final slice = rows.skip(from).take(size).toList();
    return ParentLinksPage.fromJson({
      'total': rows.length,
      'page': page,
      'pageSize': size,
      'items': slice,
    });
  }

  @override
  Future<void> revoke(int id) async {
    calls.add('revoke:$id');
    if (failRevoke != null) throw failRevoke!;
    final i = rows.indexWhere((r) => r['id'] == id);
    rows[i] = {
      ...rows[i],
      'status': 'revoked',
      'revoked_at': '2026-12-01 09:00:00',
    };
  }
}

Future<_FakeRepository> _open(
  WidgetTester tester,
  List<Map<String, dynamic>> rows, {
  void Function(_FakeRepository)? configure,
}) async {
  final repo = _FakeRepository(rows);
  configure?.call(repo);
  await tester.pumpWidget(
    ProviderScope(
      key: UniqueKey(),
      overrides: [parentLinksRepositoryProvider.overrideWithValue(repo)],
      child: const MaterialApp(home: AdminParentLinksScreen()),
    ),
  );
  await tester.pumpAndSettle();
  return repo;
}

void main() {
  testWidgets('lists the links with names, tokens, gender and status', (
    tester,
  ) async {
    await _open(tester, [_link(id: 7)]);

    expect(find.text('Parent-Child Links'), findsOneWidget);
    expect(find.text('Yusuf Khan'), findsOneWidget);
    expect(find.text('Fatima Khan'), findsOneWidget);
    expect(find.text('Token: 900022 | Gender: Gents'), findsOneWidget);
    expect(find.text('Token: 900011'), findsOneWidget);
    expect(find.text('Mother'), findsOneWidget);
    expect(find.text('active'), findsOneWidget);
    expect(find.text('By: Persona Super Admin'), findsOneWidget);
  });

  testWidgets('shows the words PHP shows for a name nobody holds', (
    tester,
  ) async {
    await _open(tester, [
      _link(
        id: 8,
        status: 'revoked',
        parentName: null,
        parentToken: null,
        childName: null,
        relationship: null,
        createdBy: null,
        revokedAt: '2026-12-01 09:00:00',
      ),
    ]);

    expect(find.text('Unknown'), findsOneWidget);
    expect(find.text('Pending'), findsOneWidget);
    expect(find.text('Token: None'), findsOneWidget);
    expect(find.text('By: System'), findsOneWidget);
    expect(find.text('By: User'), findsOneWidget);
  });

  testWidgets('says so when there are no links', (tester) async {
    await _open(tester, []);

    expect(find.text('No parent links found.'), findsOneWidget);
  });

  testWidgets('the filter sends the token and Clear removes it', (
    tester,
  ) async {
    final repo = await _open(tester, [_link(id: 1)]);

    await tester.enterText(find.byType(TextField), '900022');
    await tester.tap(find.text('Filter'));
    await tester.pumpAndSettle();

    expect(repo.calls.last, 'list:900022:1');

    await tester.tap(find.text('Clear'));
    await tester.pumpAndSettle();

    expect(repo.calls.last, 'list:-:1');
    expect(find.text('Clear'), findsNothing);
  });

  testWidgets('Revoke is offered on active links only', (tester) async {
    await _open(tester, [
      _link(id: 1),
      _link(id: 2, status: 'revoked', revokedAt: '2026-12-01 09:00:00'),
    ]);

    expect(find.text('Revoke'), findsOneWidget);
  });

  testWidgets('Revoke asks first, then calls DELETE and reloads', (
    tester,
  ) async {
    final repo = await _open(tester, [_link(id: 5)]);

    await tester.tap(find.text('Revoke'));
    await tester.pumpAndSettle();
    expect(
      find.text('Are you sure you want to revoke this parent link?'),
      findsOneWidget,
    );

    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();
    expect(repo.calls.where((c) => c.startsWith('revoke')), isEmpty);

    await tester.tap(find.text('Revoke'));
    await tester.pumpAndSettle();
    await tester.tap(
      find.descendant(
        of: find.byType(AlertDialog),
        matching: find.text('Revoke'),
      ),
    );
    await tester.pumpAndSettle();

    expect(
      repo.calls,
      containsAllInOrder(['list:-:1', 'revoke:5', 'list:-:1']),
    );
    expect(find.text('Link successfully revoked.'), findsOneWidget);
    expect(find.text('revoked'), findsOneWidget);
    expect(find.text('Revoke'), findsNothing);
  });

  testWidgets('a refused revoke shows the API detail', (tester) async {
    await _open(
      tester,
      [_link(id: 5)],
      configure: (r) =>
          r.failRevoke = const ApiException('Active link not found', 404),
    );

    await tester.tap(find.text('Revoke'));
    await tester.pumpAndSettle();
    await tester.tap(
      find.descendant(
        of: find.byType(AlertDialog),
        matching: find.text('Revoke'),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Active link not found'), findsOneWidget);
  });

  testWidgets('a 403 shows the refusal with Retry', (tester) async {
    await _open(
      tester,
      [],
      configure: (r) => r.failList = const ApiException(
        'You do not have permission to do that',
        403,
      ),
    );

    expect(find.text('You do not have permission to do that'), findsOneWidget);
    expect(find.text('Retry'), findsOneWidget);
    expect(find.text('No parent links found.'), findsNothing);
  });

  testWidgets('scrolling to the end loads the next page once', (tester) async {
    final rows = [for (var i = 1; i <= 5; i++) _link(id: i)];
    final repo = await _open(tester, rows);
    expect(repo.calls, ['list:-:1']);

    await tester.drag(
      find.byKey(const Key('parent-links-list')),
      const Offset(0, -2000),
    );
    await tester.pumpAndSettle();

    expect(repo.calls.where((c) => c == 'list:-:2'), hasLength(1));
  });
}
