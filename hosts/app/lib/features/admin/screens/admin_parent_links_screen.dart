import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_empty_section.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/parent_links.dart';
import '../models/student_transfers.dart' show transferGenderLabel;
import '../providers/parent_links_provider.dart';

/// Staff view of parent-child links (GRD-R20, GRD-R21), the mobile counterpart
/// of the web's Parent-Child Links page: a list a page at a time, narrowed by a
/// member's token, with Revoke on active links. The server decides who may see
/// and revoke what; a refusal shows as the usual error.
class AdminParentLinksScreen extends ConsumerStatefulWidget {
  const AdminParentLinksScreen({super.key});

  @override
  ConsumerState<AdminParentLinksScreen> createState() =>
      _AdminParentLinksScreenState();
}

class _AdminParentLinksScreenState
    extends ConsumerState<AdminParentLinksScreen> {
  static const double _loadMoreDistance = 300;

  final _tokenField = TextEditingController();
  final _scroll = ScrollController();

  List<ParentLink> _links = const [];
  ParentLinksPage? _last;
  int? _token;
  Object? _error;
  bool _loading = true;
  bool _loadingMore = false;

  @override
  void initState() {
    super.initState();
    _scroll.addListener(_maybeLoadMore);
    _reload();
  }

  @override
  void dispose() {
    _scroll.dispose();
    _tokenField.dispose();
    super.dispose();
  }

  /// Loads the first page again for the current filter.
  Future<void> _reload() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final page = await ref
          .read(parentLinksRepositoryProvider)
          .list(token: _token);
      if (!mounted) return;
      setState(() {
        _links = page.items;
        _last = page;
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _error = e;
        _loading = false;
      });
    }
  }

  void _maybeLoadMore() {
    final last = _last;
    if (last == null || !last.hasMore || _loadingMore || _loading) return;
    if (_scroll.position.extentAfter > _loadMoreDistance) return;
    _loadMore(last);
  }

  Future<void> _loadMore(ParentLinksPage last) async {
    setState(() => _loadingMore = true);
    try {
      final page = await ref
          .read(parentLinksRepositoryProvider)
          .list(token: _token, page: last.page + 1);
      if (!mounted) return;
      setState(() {
        _links = [..._links, ...page.items];
        _last = page;
      });
    } catch (_) {
      if (mounted) {
        AppSnackBar.showError(context, message: 'Could not load more links');
      }
    } finally {
      if (mounted) setState(() => _loadingMore = false);
    }
  }

  void _applyFilter() {
    _token = int.tryParse(_tokenField.text.trim());
    FocusScope.of(context).unfocus();
    _reload();
  }

  void _clearFilter() {
    _tokenField.clear();
    _token = null;
    FocusScope.of(context).unfocus();
    _reload();
  }

  Future<void> _revoke(ParentLink link) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Revoke parent link'),
        content: const Text(
          'Are you sure you want to revoke this parent link?',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Revoke'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    try {
      await ref.read(parentLinksRepositoryProvider).revoke(link.id);
    } catch (e) {
      if (mounted) AppSnackBar.showError(context, message: userMessage(e));
      return;
    }
    if (!mounted) return;
    AppSnackBar.showSuccess(context, message: 'Link successfully revoked.');
    await _reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Parent-Child Links')),
      body: Column(
        children: [
          _FilterBar(
            controller: _tokenField,
            filtered: _token != null,
            onFilter: _applyFilter,
            onClear: _clearFilter,
          ),
          Expanded(child: _body()),
        ],
      ),
    );
  }

  Widget _body() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    if (_error != null) {
      return Center(
        child: Padding(
          padding: const EdgeInsets.all(AppTheme.spacingLG),
          child: AppSurfaceCard(
            child: AppErrorView(error: _error!, onRetry: _reload),
          ),
        ),
      );
    }
    return RefreshIndicator(
      onRefresh: _reload,
      child: ListView(
        key: const Key('parent-links-list'),
        controller: _scroll,
        physics: const AlwaysScrollableScrollPhysics(),
        padding: withTabBarInset(
          context,
          const EdgeInsets.all(AppTheme.spacingMD),
        ),
        children: [
          if (_links.isEmpty)
            const AppEmptySection(
              icon: Icons.family_restroom_outlined,
              message: 'No parent links found.',
            ),
          for (final link in _links) ...[
            _LinkCard(link: link, onRevoke: () => _revoke(link)),
            const SizedBox(height: AppTheme.spacingSM),
          ],
          if (_loadingMore) const Center(child: CircularProgressIndicator()),
        ],
      ),
    );
  }
}

class _FilterBar extends StatelessWidget {
  const _FilterBar({
    required this.controller,
    required this.filtered,
    required this.onFilter,
    required this.onClear,
  });

  final TextEditingController controller;
  final bool filtered;
  final VoidCallback onFilter;
  final VoidCallback onClear;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
      child: Row(
        children: [
          Expanded(
            child: TextField(
              controller: controller,
              keyboardType: TextInputType.number,
              textInputAction: TextInputAction.search,
              decoration: const InputDecoration(
                labelText: 'Filter by token',
                hintText: 'Member token',
                isDense: true,
                border: OutlineInputBorder(),
              ),
              onSubmitted: (_) => onFilter(),
            ),
          ),
          const SizedBox(width: AppTheme.spacingSM),
          FilledButton(onPressed: onFilter, child: const Text('Filter')),
          if (filtered)
            TextButton(onPressed: onClear, child: const Text('Clear')),
        ],
      ),
    );
  }
}

class _LinkCard extends StatelessWidget {
  const _LinkCard({required this.link, required this.onRevoke});

  final ParentLink link;
  final VoidCallback onRevoke;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final gender = transferGenderLabel(link.childGender);
    final childLine =
        'Token: ${link.childToken}${gender.isEmpty ? '' : ' | Gender: $gender'}';
    final relationship = link.relationship;

    return AppSurfaceCard(
      child: Padding(
        padding: const EdgeInsets.all(AppTheme.spacingMD),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Text('#${link.id}', style: theme.textTheme.labelLarge),
                const Spacer(),
                _StatusBadge(status: link.status),
              ],
            ),
            const SizedBox(height: AppTheme.spacingSM),
            _Person(
              role: 'Child',
              name: link.childName ?? 'Unknown',
              detail: childLine,
            ),
            const SizedBox(height: AppTheme.spacingSM),
            _Person(
              role: 'Parent',
              name: link.parentName ?? 'Pending',
              detail: 'Token: ${link.parentToken ?? 'None'}',
            ),
            const SizedBox(height: AppTheme.spacingSM),
            Text(
              relationship == null
                  ? '—'
                  : relationship[0].toUpperCase() + relationship.substring(1),
              style: theme.textTheme.bodyMedium,
            ),
            Text('Source: ${link.source}', style: theme.textTheme.bodySmall),
            const SizedBox(height: AppTheme.spacingSM),
            Text('Created ${link.createdAt}', style: theme.textTheme.bodySmall),
            Text(
              'By: ${link.createdByName ?? 'System'}',
              style: theme.textTheme.bodySmall,
            ),
            if (link.revokedAt != null) ...[
              Text(
                'Revoked ${link.revokedAt}',
                style: theme.textTheme.bodySmall,
              ),
              Text(
                'By: ${link.revokedByName ?? 'User'}',
                style: theme.textTheme.bodySmall,
              ),
            ],
            if (link.isActive)
              Align(
                alignment: Alignment.centerRight,
                child: OutlinedButton(
                  onPressed: onRevoke,
                  style: OutlinedButton.styleFrom(
                    foregroundColor: AppTheme.errorRed,
                  ),
                  child: const Text('Revoke'),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class _Person extends StatelessWidget {
  const _Person({required this.role, required this.name, required this.detail});

  final String role;
  final String name;
  final String detail;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(role, style: theme.textTheme.labelSmall),
        Text(
          name,
          style: theme.textTheme.titleSmall?.copyWith(
            fontWeight: FontWeight.w700,
          ),
        ),
        Text(detail, style: theme.textTheme.bodySmall),
      ],
    );
  }
}

class _StatusBadge extends StatelessWidget {
  const _StatusBadge({required this.status});

  final String status;

  @override
  Widget build(BuildContext context) {
    final color = switch (status) {
      'active' => AppTheme.successGreen,
      'revoked' => AppTheme.errorRed,
      'invited' => AppTheme.warningOrange,
      _ => AppTheme.mediumText,
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.15),
        borderRadius: BorderRadius.circular(12),
      ),
      child: Text(
        status,
        style: TextStyle(color: color, fontWeight: FontWeight.w700),
      ),
    );
  }
}
