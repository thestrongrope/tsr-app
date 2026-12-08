import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/admin/models/parent_links.dart';

void main() {
  test('a page parses its items and knows whether more follow', () {
    final page = ParentLinksPage.fromJson({
      'total': 3,
      'page': 1,
      'pageSize': 2,
      'items': [
        {
          'id': 1,
          'parent_token': null,
          'parent_name': null,
          'child_token': 5,
          'child_name': 'A',
          'child_gender': 2,
          'relationship': null,
          'status': 'invited',
          'source': 'link',
          'created_at': '2026-11-01 10:00:00',
          'created_by_name': null,
          'activated_at': null,
          'revoked_at': null,
          'revoked_by_name': null,
        },
      ],
    });

    expect(page.items.single.parentToken, isNull);
    expect(page.items.single.childGender, 2);
    expect(page.hasMore, isTrue);
  });

  test('a malformed answer is refused, not shown as empty', () {
    expect(() => ParentLinksPage.fromJson({'total': 1}), throwsFormatException);
  });
}
