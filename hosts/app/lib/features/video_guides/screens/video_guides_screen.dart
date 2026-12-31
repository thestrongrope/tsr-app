import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../../core/widgets/widgets.dart';
import '../models/video_guide.dart';
import '../providers/video_guides_provider.dart';

/// The how-to videos meant for the signed-in member (#612).
class VideoGuidesScreen extends ConsumerStatefulWidget {
  const VideoGuidesScreen({super.key, this.launch = _openInBrowser});

  /// Opens a video outside the app; false when it could not be opened.
  final Future<bool> Function(Uri) launch;

  static Future<bool> _openInBrowser(Uri uri) async {
    try {
      return await launchUrl(uri, mode: LaunchMode.externalApplication);
    } on PlatformException catch (e) {
      debugPrint('Video not opened: $e');
      return false;
    }
  }

  @override
  ConsumerState<VideoGuidesScreen> createState() => _VideoGuidesScreenState();
}

class _VideoGuidesScreenState extends ConsumerState<VideoGuidesScreen> {
  @override
  void initState() {
    super.initState();
    // Ask again on each visit, so a lost role takes effect. A list this page is
    // the first to watch is fetched anyway, and a provider others watch cannot
    // be invalidated while the tree is building.
    if (!ref.exists(videoGuidesProvider)) return;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) ref.invalidate(videoGuidesProvider);
    });
  }

  /// The page shows a failure itself, from the provider.
  Future<void> _refresh() async {
    await AsyncValue.guard(() => ref.refresh(videoGuidesProvider.future));
  }

  Future<void> _open(VideoGuide guide) async {
    final messenger = ScaffoldMessenger.of(context);
    if (!await widget.launch(Uri.parse(guide.url))) {
      messenger.showSnackBar(
        const SnackBar(content: Text("Couldn't open the video.")),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final guides = ref.watch(videoGuidesProvider);

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Video guides')),
      body: RefreshIndicator(
        onRefresh: _refresh,
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          children: guides.when(
            loading: () => const [Center(child: CircularProgressIndicator())],
            error: (error, _) => [
              AppErrorView(
                error: error,
                retryLabel: 'Try again',
                onRetry: () => ref.invalidate(videoGuidesProvider),
              ),
            ],
            data: (list) => [
              if (list.isEmpty)
                const Text('There are no video guides for you.'),
              for (final guide in list)
                Padding(
                  padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
                  child: AppSurfaceCard(
                    padding: EdgeInsets.zero,
                    onTap: () => _open(guide),
                    child: ListTile(
                      leading: const Icon(
                        Icons.play_circle_outline_rounded,
                        color: AppTheme.primaryGreen,
                      ),
                      title: Text(guide.title),
                      subtitle: Text(guide.description),
                    ),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}
