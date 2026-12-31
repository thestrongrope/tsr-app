import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/api_datetime.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/teams.dart';
import '../providers/teams_provider.dart';
import '../widgets/person_facts.dart';
import '../widgets/teams_widgets.dart';

/// A person's teams, present and past, on the sides HR reaches.
class PersonScreen extends ConsumerWidget {
  const PersonScreen({super.key, required this.token});

  final int token;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final record = ref.watch(teamPersonProvider(token));
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Person')),
      body: ContentWidthCap(
        child: ListView(
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          children: record.when(
            loading: () => const [TeamsLoading()],
            error: (e, _) => [
              AppErrorView(
                error: e,
                onRetry: () => ref.invalidate(teamPersonProvider(token)),
              ),
            ],
            data: _content,
          ),
        ),
      ),
    );
  }

  List<Widget> _content(PersonRecord record) => [
    PersonFacts(person: record.person),
    const SizedBox(height: AppTheme.spacingLG),
    ..._section('Teams now', 'In no team now.', [
      for (final m in record.history)
        if (m.endedAt == null) m,
    ]),
    const SizedBox(height: AppTheme.spacingMD),
    ..._section('Past teams', 'No past teams.', [
      for (final m in record.history)
        if (m.endedAt != null) m,
    ]),
  ];

  List<Widget> _section(String title, String empty, List<Membership> entries) =>
      [
        AppSectionHeader(title: title),
        const SizedBox(height: AppTheme.spacingSM),
        if (entries.isEmpty) Text(empty),
        for (final entry in entries) _MembershipCard(entry: entry),
      ];
}

class _MembershipCard extends StatelessWidget {
  const _MembershipCard({required this.entry});

  final Membership entry;

  static String _day(String value) {
    final date = parseApiLocalDateTime(value);
    return date == null ? value : DateFormat('d MMM y').format(date);
  }

  @override
  Widget build(BuildContext context) {
    final ended = entry.endedAt;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTheme.spacingSM),
      child: SizedBox(
        width: double.infinity,
        child: AppSurfaceCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                entry.teamName,
                style: Theme.of(context).textTheme.titleMedium,
              ),
              Text('${sideLabel(entry.gender)} · ${entry.position.label}'),
              Text(
                ended == null
                    ? 'Since ${_day(entry.addedAt)}'
                    : '${_day(entry.addedAt)} to ${_day(ended)}',
              ),
              if (entry.teamClosed) const Text('Team closed'),
            ],
          ),
        ),
      ),
    );
  }
}
