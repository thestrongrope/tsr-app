import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// The platform files that claim the TSR hosts for join and MCQ links
/// (#795, #859). Nothing else on those hosts may open in the app.
void main() {
  const hosts = [
    'account.thestrongrope.com',
    'thestrongrope.com',
    'www.thestrongrope.com',
    'app.thestrongrope.com',
  ];

  // Articles live on the website hosts only (#1121); parent invites on the
  // account host only (#1122), and guide links too (#1138).
  const hostPrefixes = {
    'account.thestrongrope.com': [
      '/join/',
      '/mcq/',
      '/link/',
      '/claim/',
      '/guide.php',
    ],
    'thestrongrope.com': ['/join/', '/mcq/', '/articles/'],
    'www.thestrongrope.com': ['/join/', '/mcq/', '/articles/'],
    // The web app's host: every link the app or the API hands out to share.
    'app.thestrongrope.com': [
      '/join/',
      '/mcq/',
      '/link/',
      '/claim/',
      '/guide.php',
    ],
  };

  // The weekly teacher reminder links to exactly /classes on the website
  // hosts; android:path is an exact match, so /classes-x does not open the app.
  const exactPaths = {
    'account.thestrongrope.com': <String>[],
    'thestrongrope.com': ['/classes'],
    'www.thestrongrope.com': ['/classes'],
    'app.thestrongrope.com': <String>[],
  };

  test('Android verifies each host for its own paths only', () {
    final manifest = File(
      'android/app/src/main/AndroidManifest.xml',
    ).readAsStringSync();
    final filters = RegExp(
      r'<intent-filter android:autoVerify="true">(.*?)</intent-filter>',
      dotAll: true,
    ).allMatches(manifest).map((m) => m.group(1)!).toList();

    expect(filters, hasLength(hosts.length));
    for (final host in hosts) {
      final filter = filters.singleWhere(
        (f) => f.contains('android:host="$host"'),
      );
      expect(filter, contains('android:scheme="https"'));
      expect(filter, contains('android.intent.category.BROWSABLE'));
      final prefixes = hostPrefixes[host]!;
      for (final prefix in prefixes) {
        expect(filter, contains('android:pathPrefix="$prefix"'));
      }
      expect(
        RegExp('pathPrefix').allMatches(filter),
        hasLength(prefixes.length),
      );
      final paths = exactPaths[host]!;
      for (final path in paths) {
        expect(filter, contains('android:path="$path"'));
      }
      expect(
        RegExp(r'android:path=').allMatches(filter),
        hasLength(paths.length),
      );
    }
    expect(manifest, contains('android:scheme="thestrongrope"'));
  });

  test('both iOS entitlement files list the hosts and keep the old ones', () {
    for (final name in ['Runner', 'Release']) {
      final plist = File('ios/Runner/$name.entitlements').readAsStringSync();
      for (final host in hosts) {
        expect(
          plist,
          contains('<string>applinks:$host</string>'),
          reason: name,
        );
      }
      expect(plist, contains('applinks:the-strong-rope.firebaseapp.com'));
      expect(plist, contains('applinks:the-strong-rope.page.link'));
    }
  });

  // The website hosts' file is served by this repo's site. The account host's
  // file (invite and guide links) is served by the PHP app in tsr-account and
  // is checked there.
  test('the website file claims join, MCQ, article and Classes links', () {
    final aasa = File(
      '../site/wwwroot/.well-known/apple-app-site-association',
    ).readAsStringSync();
    final components =
        (jsonDecode(aasa)['applinks']['details'][0]['components']
            as List<dynamic>);
    expect(components, [
      {'/': '/join/*'},
      {'/': '/mcq/*'},
      {'/': '/articles/*'},
      {'/': '/classes'},
    ]);
    expect(aasa, contains('6GBKBN5BK5.com.thestrongrope'));
  });

  // The web app's host serves its own files (hosts/app/well-known, copied into
  // the web image), and its server sends a browser on to the page after the #.
  test('the web app host claims join and MCQ links and serves both files', () {
    final aasa = File(
      'well-known/apple-app-site-association',
    ).readAsStringSync();
    final components =
        (jsonDecode(aasa)['applinks']['details'][0]['components']
            as List<dynamic>);
    expect(components, [
      {'/': '/join/*'},
      {'/': '/mcq/*'},
      {'/': '/link/*'},
      {'/': '/claim/*'},
      {
        '/': '/guide.php',
        '?': {'guide': '?*'},
      },
    ]);
    expect(aasa, contains('6GBKBN5BK5.com.thestrongrope'));
    expect(
      File('well-known/assetlinks.json').readAsStringSync(),
      File('../site/wwwroot/.well-known/assetlinks.json').readAsStringSync(),
    );

    final dockerfile = File('Dockerfile').readAsStringSync();
    expect(
      dockerfile,
      contains('COPY hosts/app/well-known /usr/share/nginx/html/.well-known'),
    );
    final server = File('nginx.conf').readAsStringSync();
    expect(server, contains(r'return 302 /#/join/$code$is_args$args;'));
    expect(server, contains(r'return 302 /#/mcq/$code$is_args$args;'));
    expect(server, contains(r'return 302 /#/link/$code$is_args$args;'));
    expect(server, contains(r'return 302 /#/claim/$code$is_args$args;'));
    expect(server, contains(r'return 302 /#/guide.php$is_args$args;'));
    expect(
      server,
      contains('location = /.well-known/apple-app-site-association'),
    );
  });

  // Decision 7 of the cut-over: the account host is pointed at the web app's
  // server, which sends every link already shared on that host to the web
  // app's own host. The phone apps keep opening those links themselves, so the
  // host still serves its two app-link files (no forward: a phone's link check
  // follows none).
  test('the account host forwards its shared links to the web app', () {
    final server = File('nginx.conf').readAsStringSync();
    final account = server.substring(
      server.indexOf('server_name account.thestrongrope.com;'),
    );
    for (final kind in ['join', 'mcq', 'link', 'claim']) {
      expect(
        account,
        contains(
          'return 302 https://app.thestrongrope.com/#/$kind/'
          r'$code$is_args$args;',
        ),
      );
    }
    expect(
      account,
      contains(
        r'return 302 https://app.thestrongrope.com/#/guide.php$is_args$args;',
      ),
    );
    // The older link forms go to their page, any other address to the first
    // page (each one is asked for in hosts/app/selftest.sh).
    expect(
      account,
      contains(r'return 302 https://app.thestrongrope.com/$old_link;'),
    );
    expect(account, contains('root /usr/share/nginx/account;'));

    final aasa = File(
      'well-known-account/apple-app-site-association',
    ).readAsStringSync();
    expect(jsonDecode(aasa)['applinks']['details'][0]['components'], [
      {'/': '/join/*'},
      {'/': '/mcq/*'},
      {'/': '/link/*'},
      {'/': '/claim/*'},
      {
        '/': '/guide.php',
        '?': {'guide': '?*'},
      },
    ]);
    expect(
      File('well-known-account/assetlinks.json').readAsStringSync(),
      File('well-known/assetlinks.json').readAsStringSync(),
    );
    expect(
      File('Dockerfile').readAsStringSync(),
      contains(
        'COPY hosts/app/well-known-account '
        '/usr/share/nginx/account/.well-known',
      ),
    );
  });

  test('the website sends a join or quiz link on to the web app', () {
    final site = File('../site/nginx.conf').readAsStringSync();
    expect(
      site,
      contains(r'return 307 https://app.thestrongrope.com/join/$code'),
    );
    expect(
      site,
      contains(r'return 307 https://app.thestrongrope.com/mcq/$code'),
    );
    expect(site, isNot(contains('account.thestrongrope.com')));
  });
}
