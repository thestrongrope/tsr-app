import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_empty_section.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../models/quiz_stats.dart';
import '../providers/quiz_stats_provider.dart';

/// The members behind one city of the quiz statistics, or the winners when
/// [city] is `winners` (QSTATS-R5), a page at a time.
///
/// The cards carry the contact details the web page shows (email, mobile):
/// they are shown here and nowhere else, and never logged.
class QuizStatsMembersScreen extends ConsumerStatefulWidget {
  const QuizStatsMembersScreen({
    super.key,
    required this.city,
    this.onlyWinners = false,
    this.onlyStudents = false,
    this.showEpisode = true,
  });

  /// A city as the statistics list it, or `winners`.
  final String city;
  final bool onlyWinners;
  final bool onlyStudents;

  /// The web page shows the winners' Episode only when the quiz has more than
  /// one.
  final bool showEpisode;

  @override
  ConsumerState<QuizStatsMembersScreen> createState() =>
      _QuizStatsMembersScreenState();
}

class _QuizStatsMembersScreenState
    extends ConsumerState<QuizStatsMembersScreen> {
  static const double _loadMoreDistance = 300;

  final _scroll = ScrollController();

  List<QuizStatsMember> _members = const [];
  QuizStatsMembersPage? _last;
  Object? _error;
  bool _loading = true;
  bool _loadingMore = false;

  bool get _isWinners => widget.city == 'winners';

  @override
  void initState() {
    super.initState();
    _scroll.addListener(_maybeLoadMore);
    _reload();
  }

  @override
  void dispose() {
    _scroll.dispose();
    super.dispose();
  }

  Future<QuizStatsMembersPage> _fetch(int page) => ref
      .read(quizStatsRepositoryProvider)
      .members(
        city: widget.city,
        onlyWinners: widget.onlyWinners,
        onlyStudents: widget.onlyStudents,
        page: page,
      );

  Future<void> _reload() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final page = await _fetch(1);
      if (!mounted) return;
      setState(() {
        _members = page.items;
        _last = page;
        _loading = false;
      });
      _fillViewport();
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _error = e;
        _loading = false;
      });
    }
  }

  /// A page that does not fill the screen never scrolls, so ask for the next
  /// one once the list is on screen.
  void _fillViewport() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted && _scroll.hasClients) _maybeLoadMore();
    });
  }

  void _maybeLoadMore() {
    final last = _last;
    if (last == null || !last.hasNext || _loadingMore || _loading) return;
    if (_scroll.position.extentAfter > _loadMoreDistance) return;
    _loadMore(last);
  }

  Future<void> _loadMore(QuizStatsMembersPage last) async {
    setState(() => _loadingMore = true);
    try {
      final page = await _fetch(last.page + 1);
      if (!mounted) return;
      setState(() {
        _members = [..._members, ...page.items];
        _last = page;
      });
      _fillViewport();
    } catch (_) {
      if (mounted) {
        AppSnackBar.showError(context, message: 'Could not load more members');
      }
    } finally {
      if (mounted) setState(() => _loadingMore = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final total = _last?.total;
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: Text(
          _isWinners ? 'Winners' : widget.city,
          overflow: TextOverflow.ellipsis,
        ),
      ),
      body: Column(
        children: [
          if (total != null)
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 0),
              child: Align(
                alignment: Alignment.centerLeft,
                child: Text('$total members'),
              ),
            ),
          Expanded(child: _body()),
        ],
      ),
    );
  }

  Widget _body() {
    if (_loading) return const Center(child: CircularProgressIndicator());
    final error = _error;
    if (error != null) {
      return Center(
        child: Padding(
          padding: const EdgeInsets.all(AppTheme.spacingLG),
          child: AppSurfaceCard(
            child: AppErrorView(error: error, onRetry: _reload),
          ),
        ),
      );
    }
    return ListView(
      key: const Key('quiz-stats-members-list'),
      controller: _scroll,
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.all(AppTheme.spacingMD),
      children: [
        if (_members.isEmpty)
          const AppEmptySection(
            icon: Icons.people_outline,
            message: 'No members found.',
          ),
        for (final member in _members) ...[
          _MemberCard(member: member, showEpisode: widget.showEpisode),
          const SizedBox(height: AppTheme.spacingSM),
        ],
        if (_loadingMore) const Center(child: CircularProgressIndicator()),
      ],
    );
  }
}

class _MemberCard extends StatelessWidget {
  const _MemberCard({required this.member, required this.showEpisode});

  final QuizStatsMember member;
  final bool showEpisode;

  /// The non-empty parts joined, e.g. "English | Male | 26 to 40".
  String _join(List<String?> parts) =>
      parts.whereType<String>().where((p) => p.isNotEmpty).join(' | ');

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final prize = member.prize;
    final episode = member.episode;
    final win = prize == null
        ? null
        : _join([
            if (showEpisode && episode != null) 'Episode $episode',
            'Prize $prize',
          ]);
    final details = [
      member.email,
      member.mobile,
      _join([member.language, member.gender, member.ageRange]),
      _join([member.zip, member.city, member.country]),
      if (member.classCode != null) 'Class ${member.classCode}',
    ].whereType<String>().where((line) => line.isNotEmpty);

    return AppSurfaceCard(
      child: Padding(
        padding: const EdgeInsets.all(AppTheme.spacingMD),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (win != null) Text(win, style: theme.textTheme.labelLarge),
            Text(
              member.name ?? 'Unknown',
              style: theme.textTheme.titleSmall?.copyWith(
                fontWeight: FontWeight.w700,
              ),
            ),
            Text('Token: ${member.token}', style: theme.textTheme.bodySmall),
            for (final line in details)
              Text(line, style: theme.textTheme.bodySmall),
          ],
        ),
      ),
    );
  }
}
