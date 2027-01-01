import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/card_columns.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_empty_section.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../meetings/widgets/report_tab.dart';
import '../models/teams.dart';
import '../providers/teams_provider.dart';
import '../widgets/busy_writes.dart';
import '../widgets/team_dialogs.dart';
import '../widgets/teams_widgets.dart';
import 'group_form_screen.dart';
import 'group_screen.dart';
import 'team_screen.dart';

/// HR's present teams and groups (issue 200). The server decides which sides they are.
class TeamsScreen extends ConsumerStatefulWidget {
  const TeamsScreen({super.key});

  @override
  ConsumerState<TeamsScreen> createState() => _TeamsScreenState();
}

class _TeamsScreenState extends ConsumerState<TeamsScreen> with BusyWrites {
  String _filter = '';

  Future<void> _newTeam(TeamsList list) async {
    final asked = await showDialog<NewTeam>(
      context: context,
      builder: (context) => NewTeamDialog(list: list),
    );
    if (asked == null || !mounted) return;
    await write(() async {
      final teams = ref.read(adminTeamsProvider.notifier);
      final team = await ref
          .read(teamsRepositoryProvider)
          .create(name: asked.name, gender: asked.gender);
      teams.put(team);
      if (mounted) {
        AppSnackBar.showSuccess(context, message: 'Created ${team.name}');
      }
    });
  }

  Future<void> _newGroup(TeamsList list) async {
    final asked = await Navigator.of(context).push<GroupForm>(
      MaterialPageRoute(builder: (_) => GroupFormScreen(list: list)),
    );
    if (asked == null || !mounted) return;
    await write(() async {
      final teams = ref.read(adminTeamsProvider.notifier);
      final group = await ref
          .read(teamsRepositoryProvider)
          .createGroup(
            name: asked.name,
            gender: asked.gender,
            teamIds: asked.teamIds,
          );
      teams.putGroup(group);
      if (mounted) {
        AppSnackBar.showSuccess(context, message: 'Created ${group.name}');
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    final teams = ref.watch(adminTeamsProvider);

    return DefaultTabController(
      length: 3,
      child: Scaffold(
        backgroundColor: AppTheme.backgroundLight,
        appBar: AppBar(
          title: const Text('Teams'),
          bottom: const TabBar(
            tabs: [
              Tab(text: 'Teams'),
              Tab(text: 'Groups'),
              Tab(text: 'Meetings'),
            ],
          ),
        ),
        body: TabBarView(
          children: [
            _tab(teams, _teamsTab),
            _tab(teams, _groupsTab),
            const ReportTab(),
          ],
        ),
      ),
    );
  }

  Widget _tab(
    AsyncValue<TeamsList> teams,
    List<Widget> Function(TeamsList) content,
  ) => ListView(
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
      data: content,
    ),
  );

  List<Widget> _teamsTab(TeamsList list) {
    final wanted = _filter.trim().toLowerCase();
    final shown = [
      for (final t in list.teams)
        if (t.name.toLowerCase().contains(wanted)) t,
    ];
    return [
      TextFormField(
        key: const ValueKey('teams-filter'),
        initialValue: _filter,
        decoration: const InputDecoration(
          labelText: 'Filter by name',
          prefixIcon: Icon(Icons.search),
        ),
        onChanged: (text) => setState(() => _filter = text),
      ),
      const SizedBox(height: AppTheme.spacingMD),
      _newButton('new-team', 'New team', () => _newTeam(list)),
      if (shown.isEmpty)
        AppEmptySection(
          icon: Icons.diversity_3_outlined,
          message: list.teams.isEmpty
              ? 'No teams yet.'
              : 'No team matches that name.',
        ),
      ..._bySide(list, shown, (t) => t.gender, _card),
    ];
  }

  List<Widget> _groupsTab(TeamsList list) => [
    _newButton('new-group', 'New group', () => _newGroup(list)),
    if (list.groups.isEmpty)
      const AppEmptySection(
        icon: Icons.workspaces_outlined,
        message: 'No groups yet.',
      ),
    ..._bySide(list, list.groups, (g) => g.gender, _groupCard),
  ];

  Widget _newButton(String key, String label, VoidCallback onPressed) =>
      Padding(
        padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
        child: Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(
            key: ValueKey(key),
            onPressed: busy ? null : onPressed,
            icon: const Icon(Icons.add),
            label: Text(label),
          ),
        ),
      );

  /// Cards under "Gents" and "Ladies" when the caller reaches both.
  List<Widget> _bySide<E>(
    TeamsList list,
    List<E> items,
    int Function(E) gender,
    Widget Function(E) card,
  ) {
    if (list.genders.length < 2) {
      return [
        CardColumns(children: [for (final item in items) card(item)]),
      ];
    }
    return [
      for (final side in list.genders)
        if (items.any((item) => gender(item) == side)) ...[
          AppSectionHeader(title: sideLabel(side)),
          const SizedBox(height: AppTheme.spacingSM),
          CardColumns(
            children: [
              for (final item in items)
                if (gender(item) == side) card(item),
            ],
          ),
        ],
    ];
  }

  Widget _groupCard(TeamGroup group) => Padding(
    padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
    child: AppSurfaceCard(
      key: ValueKey('group-${group.id}'),
      onTap: () => Navigator.of(context).push(
        MaterialPageRoute<void>(builder: (_) => GroupScreen(groupId: group.id)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          CardName(group.name),
          Text(
            group.teams.isEmpty
                ? 'No teams'
                : group.teams.map((t) => t.name).join(', '),
          ),
          Text(
            group.people.length == 1
                ? '1 person'
                : '${group.people.length} people',
          ),
        ],
      ),
    ),
  );

  Widget _card(Team team) {
    final coordinators = [
      for (final m in team.members)
        if (m.position == TeamPosition.coordinator) m.name,
    ];
    final count = team.members.length;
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
            CardName(team.name),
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
