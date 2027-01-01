import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/widgets.dart';
import '../models/connected_change.dart';
import '../providers/connected_apps_provider.dart';

final _when = DateFormat('d MMM y, HH:mm');

/// Changes made by AI apps (535): when, who, which app and what, newest first.
/// Super admins only; the server refuses the others.
class ConnectedChangesScreen extends ConsumerWidget {
  const ConnectedChangesScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) => Scaffold(
    backgroundColor: AppTheme.backgroundLight,
    appBar: AppBar(title: const Text('Changes made by AI apps')),
    body: ContentWidthCap(
      child: ref
          .watch(connectedChangesProvider)
          .when(
            loading: () => const Center(child: CircularProgressIndicator()),
            error: (error, _) => AppErrorView(
              error: error,
              onRetry: () => ref.invalidate(connectedChangesProvider),
            ),
            data: (list) => RefreshIndicator(
              onRefresh: () => ref.refresh(connectedChangesProvider.future),
              child: ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.all(AppTheme.screenPadding),
                children: [
                  if (list.changes.isEmpty)
                    const Text('No changes have been made by an AI app yet.'),
                  for (final change in list.changes)
                    _Change(key: ValueKey(change.id), change: change),
                  if (list.hasMore) const _LoadMoreButton(),
                ],
              ),
            ),
          ),
    ),
  );
}

class _Change extends StatelessWidget {
  const _Change({super.key, required this.change});

  final ConnectedChange change;

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
      child: AppSurfaceCard(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              _when.format(change.madeAt.toLocal()),
              style: text.bodySmall?.copyWith(color: AppTheme.mediumText),
            ),
            Text('${change.by} with ${change.app}', style: text.titleMedium),
            const SizedBox(height: AppTheme.spacingSM),
            for (final line in change.lines) SelectableText(line),
          ],
        ),
      ),
    );
  }
}

class _LoadMoreButton extends ConsumerStatefulWidget {
  const _LoadMoreButton();

  @override
  ConsumerState<_LoadMoreButton> createState() => _LoadMoreButtonState();
}

class _LoadMoreButtonState extends ConsumerState<_LoadMoreButton> {
  bool _loading = false;

  Future<void> _load() async {
    setState(() => _loading = true);
    try {
      await ref.read(connectedChangesProvider.notifier).loadMore();
    } catch (_) {
      if (mounted) {
        AppSnackBar.showError(context, message: 'Could not load more changes');
      }
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) => Center(
    child: _loading
        ? const CircularProgressIndicator()
        : OutlinedButton(onPressed: _load, child: const Text('Load more')),
  );
}
