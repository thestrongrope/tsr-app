import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_empty_section.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/teams.dart';
import '../providers/teams_provider.dart';
import '../widgets/teams_widgets.dart';

/// The signed-in member's teams: their position and the other members.
class MyTeamsScreen extends ConsumerWidget {
  const MyTeamsScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final teams = ref.watch(myTeamsProvider);
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('My teams')),
      body: ContentWidthCap(
        child: ListView(
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          children: teams.when(
            loading: () => const [TeamsLoading()],
            error: (e, _) => [
              AppErrorView(
                error: e,
                onRetry: () => ref.invalidate(myTeamsProvider),
              ),
            ],
            data: (mine) => [
              if (mine.isEmpty)
                const AppEmptySection(
                  icon: Icons.diversity_3_outlined,
                  message: 'You are not in a team.',
                ),
              for (final team in mine) _MyTeamCard(team: team),
            ],
          ),
        ),
      ),
    );
  }
}

class _MyTeamCard extends StatelessWidget {
  const _MyTeamCard({required this.team});

  final MyTeam team;

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
      child: SizedBox(
        width: double.infinity,
        child: AppSurfaceCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(team.name, style: text.titleMedium),
              Text(
                '${sideLabel(team.gender)} · You are: ${team.position.label}',
              ),
              const Divider(),
              if (team.others.isEmpty)
                const Text('No one else is in this team yet.'),
              for (final other in team.others)
                Padding(
                  padding: const EdgeInsets.only(top: AppTheme.spacingSM),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(other.name, style: text.bodyLarge),
                      Text(other.position.label, style: text.bodySmall),
                    ],
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}
