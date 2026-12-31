import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/card_columns.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_empty_section.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/teams.dart';
import '../providers/teams_provider.dart';
import '../widgets/team_dialogs.dart';
import '../widgets/teams_widgets.dart';
import 'team_screen.dart';

/// HR's present teams (issue 200). The server decides which sides they are.
class TeamsScreen extends ConsumerStatefulWidget {
  const TeamsScreen({super.key});

  @override
  ConsumerState<TeamsScreen> createState() => _TeamsScreenState();
}

class _TeamsScreenState extends ConsumerState<TeamsScreen> {
  String _filter = '';

  /// True while a team is being created, so a second tap does nothing.
  bool _busy = false;

  Future<void> _create(TeamsList list) async {
    final asked = await showDialog<NewTeam>(
      context: context,
      builder: (context) => NewTeamDialog(list: list),
    );
    if (asked == null || !mounted) return;

    setState(() => _busy = true);
    final teams = ref.read(adminTeamsProvider.notifier);
    try {
      final team = await ref
          .read(teamsRepositoryProvider)
          .create(
            name: asked.name,
            gender: asked.gender,
            parentId: asked.parentId,
          );
      teams.put(team);
      if (mounted) {
        AppSnackBar.showSuccess(context, message: 'Created ${team.name}');
      }
    } catch (e) {
      if (mounted) {
        AppSnackBar.showError(context, message: userMessage(e));
        ref.invalidate(adminTeamsProvider);
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final teams = ref.watch(adminTeamsProvider);

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Teams')),
      body: ListView(
        padding: withTabBarInset(
          context,
          const EdgeInsets.all(AppTheme.screenPadding),
        ),
        children: teams.when(
          skipError: true,
          loading: () => const [TeamsLoading()],
          error: (e, _) => [
            AppErrorView(
              error: e,
              onRetry: () => ref.invalidate(adminTeamsProvider),
            ),
          ],
          data: _content,
        ),
      ),
    );
  }

  List<Widget> _content(TeamsList list) {
    final wanted = _filter.trim().toLowerCase();
    final shown = [
      for (final t in list.teams)
        if (t.name.toLowerCase().contains(wanted)) t,
    ];
    final bySide = list.genders.length > 1;
    return [
      TextField(
        key: const ValueKey('teams-filter'),
        decoration: const InputDecoration(
          labelText: 'Filter by name',
          prefixIcon: Icon(Icons.search),
        ),
        onChanged: (text) => setState(() => _filter = text),
      ),
      const SizedBox(height: AppTheme.spacingMD),
      Align(
        alignment: Alignment.centerLeft,
        child: FilledButton.icon(
          key: const ValueKey('new-team'),
          onPressed: _busy ? null : () => _create(list),
          icon: const Icon(Icons.add),
          label: const Text('New team'),
        ),
      ),
      const SizedBox(height: AppTheme.spacingMD),
      if (shown.isEmpty)
        AppEmptySection(
          icon: Icons.diversity_3_outlined,
          message: list.teams.isEmpty
              ? 'No teams yet.'
              : 'No team matches that name.',
        ),
      if (!bySide) CardColumns(children: [for (final t in shown) _card(t)]),
      if (bySide)
        for (final gender in list.genders)
          if (shown.any((t) => t.gender == gender)) ...[
            AppSectionHeader(title: sideLabel(gender)),
            const SizedBox(height: AppTheme.spacingSM),
            CardColumns(
              children: [
                for (final t in shown)
                  if (t.gender == gender) _card(t),
              ],
            ),
          ],
    ];
  }

  Widget _card(Team team) {
    final coordinators = [
      for (final m in team.members)
        if (m.position == TeamPosition.coordinator) m.name,
    ];
    final count = team.members.length;
    final parent = team.parent;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
      child: AppSurfaceCard(
        key: ValueKey('team-${team.id}'),
        onTap: () => Navigator.of(context).push(
          MaterialPageRoute<void>(builder: (_) => TeamScreen(teamId: team.id)),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(team.name, style: Theme.of(context).textTheme.titleMedium),
            if (parent != null) Text('Under ${parent.name}'),
            Text(
              coordinators.isEmpty
                  ? 'No coordinator'
                  : '${coordinators.length == 1 ? 'Coordinator' : 'Coordinators'}'
                        ': ${coordinators.join(', ')}',
            ),
            Text(count == 1 ? '1 member' : '$count members'),
          ],
        ),
      ),
    );
  }
}
