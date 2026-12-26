import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report.dart';
import 'package:the_strong_rope/features/saved_reports/providers/saved_reports_provider.dart';
import 'package:the_strong_rope/features/saved_reports/screens/saved_report_screen.dart';

import '../reports/card_columns_expect.dart';

const _text = 'Salaamun Alaikum\n\nClass Number: SM2\nAttendance 33%';
const _number = '+919000000000';

class _FixedPermissions extends PermissionsNotifier {
  _FixedPermissions() {
    state = PermissionsState(
      payload: PermissionsPayload(
        version: 4,
        permissions: const ['reports:read:all'],
        scopes: const PermissionScopes(gender: 1),
        issuedAt: '',
      ),
    );
  }
}

SavedReport _report(SavedRowMessage? message, String finding) => SavedReport(
  title: 'Room use',
  scopeNote: 'Covers only your rooms.',
  filters: const SavedFilters(
    gender: 2,
    genderChoices: [2],
    level: null,
    levelChoices: [],
    search: null,
    period: SavedPeriod(from: '2026-12-01', to: '2026-12-10', canChange: true),
  ),
  columns: const [
    SavedColumn(
      key: 'code',
      label: 'Class',
      kind: SavedColumnKind.text,
      rule: null,
      opens: false,
    ),
    SavedColumn(
      key: 'finding',
      label: 'Finding',
      kind: SavedColumnKind.text,
      rule: null,
      opens: false,
    ),
  ],
  rows: [
    SavedRow(id: 7, cells: ['SM2', finding], message: message),
  ],
);

/// What the screen asked of the server and of the device.
class _Fake {
  final List<SavedMessageRequest> asked = [];
  final List<Uri> launched = [];
  int loads = 0;

  /// Thrown by the preview, or by the opening.
  Object? previewError;
  Object? openError;

  /// Holds the opening back until it is completed.
  Completer<void>? hold;

  bool launches = true;
  bool launchThrows = false;

  Future<SavedMessage> send(SavedMessageRequest request) async {
    asked.add(request);
    if (!request.open) {
      if (previewError != null) throw previewError!;
      return const SavedMessage(text: _text);
    }
    await hold?.future;
    if (openError != null) throw openError!;
    // A different text: the one shown is the one to send.
    return const SavedMessage(text: 'Changed since.', number: _number);
  }

  Future<bool> launch(Uri uri) async {
    launched.add(uri);
    if (launchThrows) throw Exception('cannot open $uri');
    return launches;
  }
}

Future<void> _pump(
  WidgetTester tester,
  _Fake fake, {
  SavedRowMessage? message = const SavedRowMessage(canOpen: true),
  bool wide = false,
  bool browser = false,
  String finding = 'Low',
}) async {
  if (wide) {
    useDesktopWindow(tester);
  } else {
    tester.view.physicalSize = const Size(360, 800);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
  }
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(wide),
        permissionsProvider.overrideWith((ref) => _FixedPermissions()),
        savedReportProvider.overrideWith((ref, query) {
          fake.loads++;
          return _report(message, finding);
        }),
        sendSavedMessageProvider.overrideWithValue(fake.send),
        thisWeekLaunchProvider.overrideWithValue(fake.launch),
        savedMessageInBrowserProvider.overrideWithValue(browser),
      ],
      child: MaterialApp(home: SavedReportScreen(reportKey: 'rooms')),
    ),
  );
  await tester.pumpAndSettle();
}

Finder get _messageButton => find.widgetWithText(OutlinedButton, 'Message');
Finder get _openButton => find.widgetWithText(FilledButton, 'Open WhatsApp');
Finder get _linkButton => find.widgetWithText(FilledButton, 'Open the chat');

Future<void> _press(WidgetTester tester, Finder finder) async {
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

void _expectNoNumber() =>
    expect(find.textContaining('9000000000'), findsNothing);

void main() {
  for (final wide in [false, true]) {
    final size = wide ? 'wide' : 'narrow';

    testWidgets('TC-REP-R26-01 the text is shown and nothing opens until it is '
        'confirmed ($size)', (tester) async {
      final fake = _Fake();
      await _pump(tester, fake, wide: wide);
      expect(find.byTooltip('Message the teacher of SM2'), findsOneWidget);

      await _press(tester, _messageButton);

      expect(find.text('Message the teacher'), findsOneWidget);
      expect(find.text(_text), findsOneWidget);
      expect(fake.asked, [
        (
          reportKey: 'rooms',
          id: 7,
          gender: 2,
          from: '2026-12-01',
          to: '2026-12-10',
          open: false,
        ),
      ]);
      expect(fake.launched, isEmpty);

      await _press(tester, find.text('Cancel'));
      expect(find.byType(AlertDialog), findsNothing);
      expect(fake.asked, hasLength(1));
      expect(fake.launched, isEmpty);
    });

    testWidgets('TC-REP-R27-01 two taps send one request and one launch, with '
        'the text shown ($size)', (tester) async {
      final fake = _Fake();
      await _pump(tester, fake, wide: wide);
      await _press(tester, _messageButton);

      // No pump between: the button is not yet drawn as disabled.
      await tester.tap(_openButton);
      await tester.tap(_openButton);
      await tester.pumpAndSettle();

      expect(fake.asked.where((r) => r.open), hasLength(1));
      expect(fake.launched.single.host, 'wa.me');
      expect(fake.launched.single.path, '/919000000000');
      expect(fake.launched.single.queryParameters['text'], _text);
      expect(find.byType(AlertDialog), findsNothing);
      expect(fake.loads, 2, reason: 'the report is read again');
      _expectNoNumber();
      expect(tester.takeException(), isNull);
    });
  }

  testWidgets('TC-REP-R27-01 while the request runs the dialog cannot be left '
      'and the button is off', (tester) async {
    final fake = _Fake()..hold = Completer<void>();
    await _pump(tester, fake);
    await _press(tester, _messageButton);

    await tester.tap(_openButton);
    await tester.pump();
    expect(tester.widget<FilledButton>(_openButton).onPressed, isNull);
    await tester.tap(find.text('Cancel'), warnIfMissed: false);
    await tester.binding.handlePopRoute();
    await tester.tapAt(const Offset(5, 5));
    await tester.pump(const Duration(seconds: 1));
    expect(find.byType(AlertDialog), findsOneWidget);

    fake.hold!.complete();
    await tester.pumpAndSettle();
    expect(fake.launched, hasLength(1));
  });

  for (final (name, browser, launches, throws) in [
    ('a browser, which does not say when it blocks', true, true, false),
    ('a launch that reports failure', false, false, false),
    ('a launch that throws', false, true, true),
  ]) {
    testWidgets('a blocked window: $name leaves a direct link', (tester) async {
      final fake = _Fake()
        ..launches = launches
        ..launchThrows = throws;
      await _pump(tester, fake, browser: browser);
      await _press(tester, _messageButton);

      await _press(tester, _openButton);

      expect(find.byType(AlertDialog), findsOneWidget);
      expect(find.text('If WhatsApp did not open, use this link.'), findsOne);
      expect(_openButton, findsNothing);
      _expectNoNumber();

      await _press(tester, _linkButton);

      expect(fake.launched, hasLength(2));
      expect(fake.launched.last, fake.launched.first);
      expect(fake.asked.where((r) => r.open), hasLength(1));
      expect(tester.takeException(), isNull);

      await _press(tester, find.text('Close'));
      expect(find.byType(AlertDialog), findsNothing);
    });
  }

  for (final (status, words) in [
    (403, 'This teacher\'s number is not available to you'),
    (404, 'Class not found'),
    (409, 'This message can no longer be opened.'),
    (
      429,
      'You have opened 60 messages in the last hour. Please try again later.',
    ),
    (500, 'The server\'s own words.'),
  ]) {
    testWidgets('a $status on opening shows the server\'s words', (
      tester,
    ) async {
      final fake = _Fake()..openError = ApiException(words, status);
      await _pump(tester, fake);
      await _press(tester, _messageButton);

      await _press(tester, _openButton);

      expect(find.text(words), findsOneWidget);
      expect(find.byType(AlertDialog), findsOneWidget);
      expect(fake.launched, isEmpty);
    });

    testWidgets('a $status on the text shows the server\'s words and offers no '
        'opening', (tester) async {
      final fake = _Fake()..previewError = ApiException(words, status);
      await _pump(tester, fake);

      await _press(tester, _messageButton);

      expect(find.text(words), findsOneWidget);
      expect(_openButton, findsNothing);
      expect(fake.launched, isEmpty);
    });
  }

  for (final (name, error) in <(String, Object)>[
    ('a 500 without words', const ApiException('', 500)),
    ('an unexpected error', StateError('boom')),
  ]) {
    testWidgets('$name on opening says so and can be left', (tester) async {
      final fake = _Fake()..openError = error;
      await _pump(tester, fake);
      await _press(tester, _messageButton);

      await _press(tester, _openButton);

      expect(find.text('The message could not be opened.'), findsOneWidget);
      await _press(tester, find.text('Cancel'));
      expect(find.byType(AlertDialog), findsNothing);
    });

    testWidgets('$name on the text says so', (tester) async {
      await _pump(tester, _Fake()..previewError = error);

      await _press(tester, _messageButton);

      expect(find.text('The message could not be loaded.'), findsOneWidget);
    });
  }

  testWidgets('in a wide table the button and the opening are on one line', (
    tester,
  ) async {
    await _pump(
      tester,
      _Fake(),
      wide: true,
      finding: 'Arabic: not taught for 2 weeks; ' * 6,
      message: const SavedRowMessage(
        canOpen: true,
        openedBy: 'Coordinator',
        openedAt: '2026-12-20T10:00:00Z',
      ),
    );

    expect(
      tester.getCenter(find.text('Opened by Coordinator on 20 Dec 2026')).dy,
      moreOrLessEquals(tester.getCenter(_messageButton).dy, epsilon: 1),
    );
  });

  testWidgets('an unreadable answer says so without showing it', (
    tester,
  ) async {
    final fake = _Fake()..openError = const FormatException(_number);
    await _pump(tester, fake);
    await _press(tester, _messageButton);

    await _press(tester, _openButton);

    expect(find.text('The message could not be opened.'), findsOneWidget);
    _expectNoNumber();
  });

  testWidgets('TC-REP-R30-01 an opening by someone without a name says when', (
    tester,
  ) async {
    await _pump(
      tester,
      _Fake(),
      message: const SavedRowMessage(
        canOpen: false,
        openedAt: '2026-12-20T10:00:00Z',
      ),
    );

    expect(find.text('Opened on 20 Dec 2026'), findsOneWidget);
  });

  for (final wide in [false, true]) {
    final size = wide ? 'wide' : 'narrow';

    testWidgets('TC-REP-R28-01 no button where the number may not be seen '
        '($size)', (tester) async {
      await _pump(
        tester,
        _Fake(),
        message: const SavedRowMessage(canOpen: false),
        wide: wide,
      );

      expect(_messageButton, findsNothing);
      if (wide) {
        final table = tester.widget<DataTable>(find.byType(DataTable));
        expect(table.columns, hasLength(2));
      }
    });

    testWidgets('an answer without the message field has no button ($size)', (
      tester,
    ) async {
      await _pump(tester, _Fake(), message: null, wide: wide);

      expect(_messageButton, findsNothing);
      expect(find.textContaining('Opened by'), findsNothing);
      if (wide) {
        final table = tester.widget<DataTable>(find.byType(DataTable));
        expect(table.columns, hasLength(2));
      }
    });

    testWidgets('TC-REP-R30-01 the row says who opened it and when, never that '
        'it was sent ($size)', (tester) async {
      for (final canOpen in [true, false]) {
        await _pump(
          tester,
          _Fake(),
          message: SavedRowMessage(
            canOpen: canOpen,
            openedBy: 'Coordinator',
            openedAt: '2026-12-20T10:00:00Z',
          ),
          wide: wide,
        );

        expect(
          find.text('Opened by Coordinator on 20 Dec 2026'),
          findsOneWidget,
        );
        expect(_messageButton, canOpen ? findsOneWidget : findsNothing);
        expect(
          find.textContaining(RegExp('sent', caseSensitive: false)),
          findsNothing,
        );
        expect(tester.takeException(), isNull);
        await tester.pumpWidget(const SizedBox());
      }
    });
  }
}
