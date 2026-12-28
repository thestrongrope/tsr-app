import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_empty_section.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/feedback_state.dart';
import '../models/my_feedback_item.dart';
import '../providers/my_feedback_provider.dart';

/// Everything the member has sent to the team, with what became of it (#459).
class MyFeedbackScreen extends ConsumerWidget {
  const MyFeedbackScreen({super.key});

  /// Send feedback opens over this screen, so the list is loaded again when the
  /// member comes back.
  Future<void> _sendFeedback(BuildContext context, WidgetRef ref) async {
    await context.push(AppRoutes.sendFeedback);
    if (context.mounted) ref.invalidate(myFeedbackProvider);
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final feedback = ref.watch(myFeedbackProvider);
    return Scaffold(
      appBar: AppBar(title: const Text('My feedback')),
      body: ReadingWidth(
        child: feedback.when(
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (error, _) => AppErrorView(
            error: error,
            onRetry: () => ref.invalidate(myFeedbackProvider),
          ),
          data: (list) => RefreshIndicator(
            onRefresh: () => ref.refresh(myFeedbackProvider.future),
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: withTabBarInset(
                context,
                const EdgeInsets.all(AppTheme.screenPadding),
              ),
              children: [
                if (list.items.isEmpty)
                  AppEmptySection(
                    icon: Icons.rate_review_outlined,
                    message: 'You have not sent any feedback yet.',
                    actionLabel: 'Send feedback',
                    onAction: () => _sendFeedback(context, ref),
                  ),
                for (final item in list.items) ...[
                  _MyFeedbackCard(key: ValueKey(item.id), item: item),
                  const SizedBox(height: AppTheme.spacingSM),
                ],
                if (list.hasMore) const _LoadMoreButton(),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _MyFeedbackCard extends StatelessWidget {
  const _MyFeedbackCard({super.key, required this.item});

  final MyFeedbackItem item;

  @override
  Widget build(BuildContext context) {
    final small = Theme.of(
      context,
    ).textTheme.bodySmall?.copyWith(color: AppTheme.mediumText);
    final sent = item.createdAt;
    return AppSurfaceCard(
      child: Padding(
        padding: const EdgeInsets.all(AppTheme.spacingMD),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: [
                Text(
                  sent == null ? '' : DateFormat.yMMMd().format(sent.toLocal()),
                  style: small,
                ),
                _StateLabel(state: item.state),
              ],
            ),
            const SizedBox(height: AppTheme.spacingSM),
            SelectableText(item.text),
            if (item.releasedVersion != null) ...[
              const SizedBox(height: AppTheme.spacingSM),
              Text('Released in version ${item.releasedVersion}', style: small),
            ],
            if (item.note != null) ...[
              const SizedBox(height: AppTheme.spacingSM),
              SelectableText('TSR: ${item.note}', style: small),
            ],
          ],
        ),
      ),
    );
  }
}

class _StateLabel extends StatelessWidget {
  const _StateLabel({required this.state});

  final FeedbackState state;

  @override
  Widget build(BuildContext context) {
    final icon = switch (state) {
      FeedbackState.received => Icons.inbox_outlined,
      FeedbackState.inProgress => Icons.autorenew,
      FeedbackState.closed => Icons.check_circle_outline,
    };
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        ExcludeSemantics(
          child: Icon(icon, size: 16, color: AppTheme.primaryGreen),
        ),
        const SizedBox(width: AppTheme.spacingXS),
        Text(
          state.label,
          style: Theme.of(context).textTheme.bodySmall?.copyWith(
            color: AppTheme.primaryGreen,
            fontWeight: FontWeight.w600,
          ),
        ),
      ],
    );
  }
}

class _LoadMoreButton extends ConsumerStatefulWidget {
  const _LoadMoreButton();

  @override
  ConsumerState<_LoadMoreButton> createState() => _LoadMoreButtonState();
}

class _LoadMoreButtonState extends ConsumerState<_LoadMoreButton> {
  bool _isLoading = false;

  Future<void> _load() async {
    setState(() => _isLoading = true);
    try {
      await ref.read(myFeedbackProvider.notifier).loadMore();
    } catch (_) {
      if (mounted) {
        AppSnackBar.showError(context, message: 'Could not load more feedback');
      }
    } finally {
      if (mounted) setState(() => _isLoading = false);
    }
  }

  @override
  Widget build(BuildContext context) => Center(
    child: _isLoading
        ? const CircularProgressIndicator()
        : OutlinedButton(onPressed: _load, child: const Text('Load more')),
  );
}
