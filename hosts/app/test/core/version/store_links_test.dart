import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/version/store_links.dart';

void main() {
  test('reads both stores in order', () {
    final links = storeLinksFromJson({
      'android': {'storeUrl': 'https://a.example.invalid/x'},
      'ios': {'storeUrl': 'https://i.example.invalid/y'},
    });

    expect(links.map((l) => l.label), ['Google Play', 'App Store']);
    expect(links.map((l) => l.url.toString()), [
      'https://a.example.invalid/x',
      'https://i.example.invalid/y',
    ]);
  });

  test('skips a missing, non-text or non-https address', () {
    final links = storeLinksFromJson({
      'android': {'storeUrl': 7},
      'ios': {'storeUrl': 'http://i.example.invalid/y'},
    });

    expect(links, isEmpty);
  });

  test('a body that is not a map gives no links', () {
    expect(storeLinksFromJson(null), isEmpty);
    expect(storeLinksFromJson('x'), isEmpty);
  });
}
