import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/layout/section_columns.dart';
import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_home.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/widgets.dart';
import '../../../core/providers/permissions_provider.dart';
import '../../../core/router/route_config.dart';
import '../../auth/models/auth_state.dart';
import '../../auth/providers/auth_provider.dart';
import '../../classes/providers/classes_provider.dart';
import '../../event_calendar/event_calendar_provider.dart';
import '../../grand_quiz/providers/grand_quiz_provider.dart';
import '../../grand_quiz/widgets/grand_quiz_banner.dart';
import '../providers/pending_forms_provider.dart';
import '../../video_guides/providers/video_guides_provider.dart';
import '../../notifications/providers/user_notifications_provider.dart';
import 'widgets/home_header.dart';
import 'widgets/home_banner.dart';
import 'widgets/jump_back_in_card.dart';
import 'widgets/store_links_card.dart';
import 'widgets/latest_videos.dart';
import 'widgets/latest_articles.dart';
import 'widgets/my_classes_widget.dart';
import '../../admin/providers/standard_mcqs_provider.dart';
import 'widgets/pending_forms_reminder.dart';
import 'widgets/teaching_shortcuts.dart';
import 'widgets/this_week_card.dart';
import 'widgets/today_card.dart';
import '../../../core/widgets/tab_bar_inset.dart';

class HomeScreen extends ConsumerStatefulWidget {
  const HomeScreen({super.key});

  @override
  ConsumerState<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends ConsumerState<HomeScreen> with RefreshableMixin {
  @override
  void initState() {
    super.initState();
    // Load classes for every registered member: a teacher or manager has
    // classes without being enrolled, and a member with none sees how to join.
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (_hasRegisteredMember()) {
        ref.read(classesProvider.notifier).loadClasses();
      }
      // Load grand/mega quiz info
      ref.read(grandQuizProvider.notifier).loadQuizInfo();
      // Load notifications to display unread indicator on notification icon
      if (_isSignedIn()) {
        ref
            .read(userNotificationsProvider.notifier)
            .fetchNotifications(refresh: true);
      }
    });
  }

  // The server answers about notifications only for someone signed in.
  bool _isSignedIn() => ref.read(currentUserProvider) != null;

  // A guest or unfinished sign-up has token 0 and no classes to ask for.
  bool _hasRegisteredMember() {
    final user = ref.read(currentUserProvider);
    return user != null && user.token > 0;
  }

  @override
  Future<void> onRefresh() async {
    try {
      debugPrint('🔄 Pull-to-refresh triggered on Home Screen');

      if (!mounted) return;

      final loadsClasses = _hasRegisteredMember();

      // Refresh data
      final refreshTasks = [
        ref.read(authStateProvider.notifier).refreshUser(),
        if (_isSignedIn())
          ref
              .read(userNotificationsProvider.notifier)
              .fetchNotifications(refresh: true),
      ];

      // Refresh grand/mega quiz info
      refreshTasks.add(ref.read(grandQuizProvider.notifier).refresh());

      // Only registered members have classes and a calendar
      if (loadsClasses) {
        refreshTasks.add(ref.read(classesProvider.notifier).refresh());
        // A failure keeps the saved copy and throws nothing.
        refreshTasks.add(ref.read(eventCalendarProvider.notifier).refresh());
      }

      await Future.wait(refreshTasks);

      // The reminder asks again; a failure of it shows nothing (HOME-R10).
      ref.invalidate(pendingFormsProvider);
      ref.invalidate(myMcqReviewsProvider);
      ref.invalidate(videoGuidesProvider);

      if (!mounted) return;

      await ref.read(permissionsProvider.notifier).silentRefresh();

      if (!mounted) return;
      if (ref.read(permissionsProvider).error != null) {
        showRefreshError('Could not check what you can access. Try again.');
        return;
      }
      showRefreshSuccess('Home data refreshed');
    } catch (e) {
      debugPrint('🔴 Home screen refresh failed: ');
      if (mounted) {
        showRefreshError('Failed to refresh home data');
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final currentUser = ref.watch(currentUserProvider);
    final isSignedIn =
        ref.watch(authStateProvider).status == AuthStatus.authenticated;
    // The user can arrive after this screen opens; load the list then.
    ref.listen(currentUserProvider, (_, _) {
      final state = ref.read(classesProvider);
      if (_hasRegisteredMember() && state.classes == null && !state.isLoading) {
        ref.read(classesProvider.notifier).loadClasses();
      }
    });
    final classesLoading = ref.watch(
      classesProvider.select((s) => s.isLoading),
    );
    final showMyClasses =
        _hasRegisteredMember() &&
        ref
            .watch(capabilitiesProvider)
            .showMyClasses(classesLoading: classesLoading);
    final shouldShowQuizBanner = ref.watch(shouldShowQuizBannerProvider);

    return Container(
      decoration: const BoxDecoration(gradient: AppTheme.subtleGreenGradient),
      child: Column(
        children: [
          // Fixed Header
          HomeHeader(currentUser: currentUser),
          const PermissionsStaleNotice(),
          // Scrollable Content
          Expanded(
            child: RefreshableContent(
              onRefresh: onRefresh,
              child: CustomScrollView(
                physics: const AlwaysScrollableScrollPhysics(),
                slivers: [
                  SliverToBoxAdapter(
                    // Columns on a wide window (LAYOUT-R5); the phone-width
                    // column anywhere else.
                    child: ContentWidthCap(
                      fillWideLayout: true,
                      child: SectionColumns(
                        groups: [
                          [
                            if (!isSignedIn) ...[
                              const SizedBox(height: 12),
                              const SignInInvite(
                                message:
                                    'Sign in to see your classes and notifications.',
                              ),
                            ],
                            const SizedBox(height: 12),
                            const HomeBanner(),
                            const StoreLinksCard(),
                            if (shouldShowQuizBanner) ...[
                              const SizedBox(height: 12),
                              const GrandQuizBanner(),
                            ],
                            const ThisWeekCard(),
                            if (_hasRegisteredMember())
                              const TodayCard(key: ValueKey('home_calendar')),
                            if (showMyClasses)
                              const _HomeLink(
                                icon: Icons.event_note,
                                title: 'My class alerts',
                                path: AppRoutes.myClassAlerts,
                              ),
                            if (ref.watch(hasVideoGuidesProvider))
                              const _HomeLink(
                                icon: Icons.play_circle_outline_rounded,
                                title: 'Video guides',
                                path: AppRoutes.videoGuides,
                              ),
                            const JumpBackInCard(),
                            const TeachingShortcuts(),
                            const SizedBox(height: 24),
                            const PendingFormsReminder(),
                            if (showMyClasses) ...[
                              const MyClassesWidget(),
                              const SizedBox(height: 24),
                            ],
                          ],
                          const [LatestArticles(), SizedBox(height: 24)],
                          [
                            const LatestVideos(),
                            SizedBox(height: withTabBarInset(context).bottom),
                          ],
                        ],
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// One row on Home that opens a screen.
class _HomeLink extends StatelessWidget {
  const _HomeLink({
    required this.icon,
    required this.title,
    required this.path,
  });

  final IconData icon;
  final String title;
  final String path;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(
      left: AppTheme.screenPadding,
      right: AppTheme.screenPadding,
      top: AppTheme.spacingMD,
    ),
    // The card is the Material the ListTile paints on.
    child: AppSurfaceCard(
      padding: EdgeInsets.zero,
      child: ListTile(
        leading: Icon(icon),
        title: Text(title),
        onTap: () => context.push(path),
      ),
    ),
  );
}
