import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/api_datetime.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../models/quiz_stats.dart';
import '../providers/quiz_stats_provider.dart';
import 'quiz_stats_members_screen.dart';

/// The quiz competition's statistics (QSTATS-R1 to R4), the mobile counterpart
/// of the web's quiz stats page: when the figures are from, the totals and a
/// row per city with a column per episode, narrowed to winners and to enrolled
/// students. Tapping a city (or Winners) opens the members behind it.
///
/// The server decides who may look; a refusal shows as the usual error.
class QuizStatsScreen extends ConsumerStatefulWidget {
  const QuizStatsScreen({super.key});

  @override
  ConsumerState<QuizStatsScreen> createState() => _QuizStatsScreenState();
}

class _QuizStatsScreenState extends ConsumerState<QuizStatsScreen> {
  /// The city rows the API answers by default; the page pads the rank to the
  /// width of this number.
  static const int _defaultMaxCities = 30;

  QuizStats? _stats;
  Object? _error;
  bool _loading = true;
  bool _onlyWinners = false;
  bool _onlyStudents = false;

  @override
  void initState() {
    super.initState();
    _reload();
  }

  Future<void> _reload() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final stats = await ref
          .read(quizStatsRepositoryProvider)
          .stats(onlyWinners: _onlyWinners, onlyStudents: _onlyStudents);
      if (!mounted) return;
      setState(() {
        _stats = stats;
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

  void _toggleWinners(bool value) {
    _onlyWinners = value;
    _reload();
  }

  void _toggleStudents(bool value) {
    _onlyStudents = value;
    _reload();
  }

  void _openMembers(String city) {
    final stats = _stats;
    if (stats == null) return;
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => QuizStatsMembersScreen(
          city: city,
          onlyWinners: _onlyWinners,
          onlyStudents: _onlyStudents,
          showEpisode: stats.showEpisodes,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Quiz stats')),
      body: Column(
        children: [
          _Filters(
            onlyWinners: _onlyWinners,
            onlyStudents: _onlyStudents,
            onWinners: _toggleWinners,
            onStudents: _toggleStudents,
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
    final stats = _stats!;
    final asOf = stats.statsAsOf;
    return RefreshIndicator(
      onRefresh: _reload,
      child: ListView(
        key: const Key('quiz-stats-list'),
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppTheme.spacingMD),
        children: [
          Text(
            asOf == null
                ? 'Not downloaded yet.'
                : 'Stats as of ${formatApiLocalDateTime(asOf)}',
            style: Theme.of(context).textTheme.bodyMedium,
          ),
          const SizedBox(height: AppTheme.spacingSM),
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: _table(stats),
          ),
        ],
      ),
    );
  }

  /// PHP's table: Participants, Total (valid members), Winners, then a row per
  /// city. The episode columns appear from the second episode on.
  Widget _table(QuizStats stats) {
    final episodes = stats.showEpisodes ? stats.episodes : const <int>[];
    List<DataCell> counts(int total, Map<int, int> byEpisode) => [
      DataCell(Text('$total')),
      for (final e in episodes) DataCell(Text('${byEpisode[e] ?? 0}')),
    ];
    final width = '$_defaultMaxCities'.length;

    return DataTable(
      columnSpacing: 16,
      columns: [
        const DataColumn(label: Text('City')),
        const DataColumn(label: Text('Total'), numeric: true),
        for (final e in episodes)
          DataColumn(label: Text('Ep $e'), numeric: true),
      ],
      rows: [
        DataRow(
          cells: [
            const DataCell(Text('Participants')),
            ...counts(stats.participants.total, stats.participants.byEpisode),
          ],
        ),
        DataRow(
          cells: [
            const DataCell(Text('Total')),
            ...counts(stats.valid.total, stats.valid.byEpisode),
          ],
        ),
        DataRow(
          cells: [
            DataCell(
              const Text('Winners'),
              onTap: () => _openMembers('winners'),
            ),
            ...counts(stats.winners.total, stats.winners.byEpisode),
          ],
        ),
        for (final city in stats.cities)
          DataRow(
            cells: [
              DataCell(
                Text('${'${city.rank}'.padLeft(width, '0')}. ${city.city}'),
                // An unreadable city has no name to ask the server for.
                onTap: city.city.isEmpty ? null : () => _openMembers(city.city),
              ),
              ...counts(city.total, city.byEpisode),
            ],
          ),
      ],
    );
  }
}

class _Filters extends StatelessWidget {
  const _Filters({
    required this.onlyWinners,
    required this.onlyStudents,
    required this.onWinners,
    required this.onStudents,
  });

  final bool onlyWinners;
  final bool onlyStudents;
  final ValueChanged<bool> onWinners;
  final ValueChanged<bool> onStudents;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
      child: Wrap(
        spacing: AppTheme.spacingSM,
        children: [
          FilterChip(
            label: const Text('Only winners'),
            selected: onlyWinners,
            onSelected: onWinners,
          ),
          FilterChip(
            label: const Text('Only students'),
            selected: onlyStudents,
            onSelected: onStudents,
          ),
        ],
      ),
    );
  }
}
