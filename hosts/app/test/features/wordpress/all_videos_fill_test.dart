import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/theme/app_theme.dart';
import 'package:the_strong_rope/features/wordpress/models/tsr_article.dart';
import 'package:the_strong_rope/features/wordpress/providers/tsr_providers.dart';
import 'package:the_strong_rope/features/wordpress/screens/all_videos_screen.dart';
import 'package:the_strong_rope/features/wordpress/services/content_cache_service.dart';
import 'package:the_strong_rope/features/wordpress/services/tsr_web_service.dart';

/// Serves 30 videos in pages; the page at [failAt] fails while [failing].
class _PagedWeb extends TsrWebService {
  _PagedWeb({this.failAt});

  final int? failAt;
  bool failing = true;
  final offsets = <int>[];

  @override
  Future<TsrYouTubeResponse> getYouTubeVideos({
    int limit = 10,
    int offset = 0,
  }) async {
    offsets.add(offset);
    if (failing && offset == failAt) throw Exception('offline');
    return TsrYouTubeResponse(
      videos: [
        for (var i = offset; i < 30 && i < offset + limit; i++) _video(i),
      ],
    );
  }
}

TsrYouTubeVideo _video(int i) => TsrYouTubeVideo(
  id: '$i',
  videoId: 'video$i',
  title: 'Video $i',
  youtubeLink: 'https://www.youtube.com/watch?v=video$i',
);

/// Reads the real box but writes nothing, so a load does not wait on file I/O.
class _ReadOnlyCache extends ContentCacheService {
  @override
  Future<void> cacheAllVideos(List<TsrYouTubeVideo> videos) async {}
}

void main() {
  late Directory dir;

  setUp(() async {
    dir = await Directory.systemTemp.createTemp('videos_fill');
    Hive.init(dir.path);
    await Hive.openBox(AppConstants.cacheBoxKey);
  });

  tearDown(() async {
    await Hive.close();
    await dir.delete(recursive: true);
  });

  /// A window so tall that the first page of 20 does not fill it. Bounded
  /// pumps: a stalled list keeps its spinner, so it never settles.
  Future<void> open(WidgetTester tester, _PagedWeb web) async {
    tester.view.physicalSize = const Size(1920, 2400);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          tsrWebServiceProvider.overrideWithValue(web),
          contentCacheServiceProvider.overrideWithValue(_ReadOnlyCache()),
        ],
        child: MaterialApp(
          theme: AppTheme.lightTheme,
          home: const AllVideosScreen(),
        ),
      ),
    );
    await _pumps(tester);
  }

  testWidgets('a first page that does not fill the window loads the next', (
    tester,
  ) async {
    final web = _PagedWeb();
    await open(tester, web);

    expect(web.offsets, [0, 20]);
    expect(find.text('Video 29'), findsOneWidget);
    expect(find.byType(CircularProgressIndicator), findsNothing);
  });

  testWidgets('a failed next page is asked once, and Retry loads it', (
    tester,
  ) async {
    final web = _PagedWeb(failAt: 20);
    await open(tester, web);

    expect(web.offsets, [0, 20], reason: 'no loop after the failure');
    expect(find.text('Retry'), findsOneWidget);
    expect(find.byType(CircularProgressIndicator), findsNothing);

    web.failing = false;
    await tester.tap(find.text('Retry'));
    await _pumps(tester);

    expect(web.offsets, [0, 20, 0, 20]);
    expect(find.text('Video 29'), findsOneWidget);
    expect(find.text('Retry'), findsNothing);
  });
}

Future<void> _pumps(WidgetTester tester) async {
  for (var i = 0; i < 10; i++) {
    await tester.pump(const Duration(milliseconds: 100));
  }
}
