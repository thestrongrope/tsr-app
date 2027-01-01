import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/teams.dart';
import '../providers/teams_provider.dart';
import '../repositories/teams_repository.dart';
import '../widgets/busy_writes.dart';
import '../widgets/team_dialogs.dart';
import '../widgets/teams_widgets.dart';
import 'add_member_screen.dart';
import 'person_screen.dart';

typedef _Chosen = ({int token, String name, TeamPosition position});

/// One team: its members by position, its groups, and the changes HR may make.
class TeamScreen extends ConsumerStatefulWidget {
  const TeamScreen({super.key, required this.teamId});

  final int teamId;

  @override
  ConsumerState<TeamScreen> createState() => _TeamScreenState();
}

class _TeamScreenState extends ConsumerState<TeamScreen> with BusyWrites {
  /// Sends a change and shows the team as the server answers it. The groups'
  /// people follow the teams, so the list is then asked for again.
  Future<void> _write(
    Future<Team> Function(TeamsRepository) send,
    String done,
  ) => write(() async {
    final teams = ref.read(adminTeamsProvider.notifier);
    teams.put(await send(ref.read(teamsRepositoryProvider)));
    if (!mounted) return;
    ref.invalidate(adminTeamsProvider);
    AppSnackBar.showSuccess(context, message: done);
  });

  Future<void> _add(Team team) async {
    final chosen = await Navigator.of(context).push<_Chosen>(
      MaterialPageRoute(
        builder: (_) => AddMemberScreen<_Chosen>(
          title: 'Add to ${team.name}',
          taken: {for (final m in team.members) m.token},
          takenText: 'Already in this team',
          choose: (context, person) async {
            final position = await choosePosition(
              context,
              title: 'Add ${person.name} as',
            );
            return position == null
                ? null
                : (token: person.token, name: person.name, position: position);
          },
        ),
      ),
    );
    if (chosen == null || !mounted) return;
    await _write(
      (r) => r.addMember(team.id, chosen.token, chosen.position),
      'Added ${chosen.name}',
    );
  }

  Future<void> _changePosition(Team team, TeamMember member) async {
    final position = await choosePosition(
      context,
      title: 'Position of ${member.name}',
      current: member.position,
    );
    if (position == null || position == member.position || !mounted) return;
    await _write(
      (r) => r.setPosition(team.id, member.token, position),
      '${member.name}: ${position.label}',
    );
  }

  Future<void> _remove(Team team, TeamMember member) async {
    final yes = await confirmTeamChange(
      context,
      title: 'Remove ${member.name}?',
      body:
          'Their membership of ${team.name} ends now. Who removed them and '
          'when is kept.',
      action: 'Remove',
    );
    if (!yes || !mounted) return;
    await _write(
      (r) => r.removeMember(team.id, member.token),
      'Removed ${member.name}',
    );
  }

  Future<void> _chooseStandIn(Team team, TeamMember coordinator) async {
    final chosen = await chooseStandIn(context, [
      for (final m in team.members)
        if (m.position != TeamPosition.coordinator) (m, m.name),
    ]);
    if (chosen == null || !mounted) return;
    await _write(
      (r) => r.setStandIn(team.id, coordinator.token, chosen.token),
      '${chosen.name} stands in for ${coordinator.name}',
    );
  }

  Future<void> _removeStandIn(Team team, TeamMember coordinator) async {
    final yes = await confirmTeamChange(
      context,
      title: 'Remove the stand-in?',
      body:
          '${coordinator.standIn?.name} no longer stands in for '
          '${coordinator.name}.',
      action: 'Remove stand-in',
    );
    if (!yes || !mounted) return;
    await _write(
      (r) => r.removeStandIn(team.id, coordinator.token),
      'Stand-in removed',
    );
  }

  Future<void> _rename(Team team) async {
    final name = await showDialog<String>(
      context: context,
      builder: (_) => RenameDialog(name: team.name),
    );
    if (name == null || !mounted) return;
    await _write((r) => r.update(team.id, {'name': name}), 'Renamed to $name');
  }

  Future<void> _changeSide(Team team) async {
    final other = team.gender == 1 ? 2 : 1;
    final side = sideLabel(other);
    final yes = await confirmTeamChange(
      context,
      title: 'Move ${team.name} to $side?',
      body: 'It becomes a ${side.toLowerCase()} team.',
      action: 'Move to $side',
    );
    if (!yes || !mounted) return;
    await _write((r) => r.update(team.id, {'gender': other}), 'Side changed');
  }

  Future<void> _close(Team team) async {
    final yes = await confirmTeamChange(
      context,
      title: 'Close ${team.name}?',
      body:
          'This ends every membership and takes the team off the lists and '
          'out of its groups. Its history is kept. It cannot be opened again.',
      action: 'Close team',
    );
    if (!yes || !mounted) return;
    await write(() async {
      final teams = ref.read(adminTeamsProvider.notifier);
      await ref.read(teamsRepositoryProvider).close(team.id);
      teams.drop(team.id);
      if (!mounted) return;
      ref.invalidate(adminTeamsProvider);
      AppSnackBar.showSuccess(context, message: 'Closed ${team.name}');
      Navigator.of(context).pop();
    });
  }

  @override
  Widget build(BuildContext context) {
    final teams = ref.watch(adminTeamsProvider);
    final list = teams.value;
    final team = list?.find(widget.teamId);

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: Text(team?.name ?? 'Team')),
      body: ContentWidthCap(
        child: ListView(
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          children: [
            if (list != null && team != null)
              ..._content(list, team)
            else if (teams.isLoading)
              const TeamsLoading()
            else if (teams.error case final error?)
              AppErrorView(
                error: error,
                onRetry: () => ref.invalidate(adminTeamsProvider),
              )
            else
              const Text('This team is no longer in the list.'),
          ],
        ),
      ),
    );
  }

  List<Widget> _content(TeamsList list, Team team) {
    final bothSides = list.genders.length > 1;
    return [
      Text(sideLabel(team.gender)),
      RhythmLine(
        rhythm: team.rhythm,
        onChosen: busy
            ? null
            : (rhythm) => _write(
                (r) => r.update(team.id, {'rhythm': rhythm.wire}),
                'Saved',
              ),
      ),
      const SizedBox(height: AppTheme.spacingMD),
      Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          FilledButton.icon(
            key: const ValueKey('add-member'),
            onPressed: busy ? null : () => _add(team),
            icon: const Icon(Icons.person_add_alt_1_outlined),
            label: const Text('Add a person'),
          ),
          OutlinedButton(
            key: const ValueKey('rename-team'),
            onPressed: busy ? null : () => _rename(team),
            child: const Text('Rename'),
          ),
          if (bothSides && !team.hasHadMembers)
            OutlinedButton(
              key: const ValueKey('change-side'),
              onPressed: busy ? null : () => _changeSide(team),
              child: const Text('Change side'),
            ),
          OutlinedButton(
            key: const ValueKey('close-team'),
            onPressed: busy ? null : () => _close(team),
            child: const Text('Close team'),
          ),
        ],
      ),
      if (bothSides && team.hasHadMembers)
        const Padding(
          padding: EdgeInsets.only(top: AppTheme.spacingSM),
          child: Text('The side cannot change once the team has had members.'),
        ),
      const SizedBox(height: AppTheme.spacingLG),
      if (list.groups.any((g) => g.holds(team.id))) ...[
        const AppSectionHeader(title: 'In groups'),
        const SizedBox(height: AppTheme.spacingSM),
        for (final group in list.groups)
          if (group.holds(team.id)) Text(group.name),
        const SizedBox(height: AppTheme.spacingLG),
      ],
      if (team.members.isEmpty) const Text('No one is in this team yet.'),
      for (final position in TeamPosition.values)
        if (team.members.any((m) => m.position == position)) ...[
          AppSectionHeader(title: position.plural),
          const SizedBox(height: AppTheme.spacingSM),
          for (final member in team.members)
            if (member.position == position) _row(team, member),
        ],
    ];
  }

  Widget _row(Team team, TeamMember member) => Padding(
    padding: const EdgeInsets.only(bottom: AppTheme.spacingSM),
    child: AppSurfaceCard(
      padding: EdgeInsets.zero,
      child: ListTile(
        key: ValueKey('member-${member.token}'),
        title: Text(member.name),
        subtitle: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Member number ${member.token}'),
            if (member.standIn case final standIn?)
              Text('Stand-in: ${standIn.name}'),
          ],
        ),
        onTap: () => Navigator.of(context).push(
          MaterialPageRoute<void>(
            builder: (_) => PersonScreen(token: member.token),
          ),
        ),
        trailing: PopupMenuButton<Future<void> Function(Team, TeamMember)>(
          key: ValueKey('member-menu-${member.token}'),
          enabled: !busy,
          tooltip: 'Actions',
          onSelected: (act) => act(team, member),
          itemBuilder: (context) => [
            PopupMenuItem(
              value: _changePosition,
              child: const Text('Change position'),
            ),
            if (member.position == TeamPosition.coordinator)
              PopupMenuItem(
                value: _chooseStandIn,
                child: Text(
                  member.standIn == null
                      ? 'Choose stand-in'
                      : 'Change stand-in',
                ),
              ),
            if (member.standIn != null)
              PopupMenuItem(
                value: _removeStandIn,
                child: const Text('Remove stand-in'),
              ),
            PopupMenuItem(value: _remove, child: const Text('Remove')),
          ],
        ),
      ),
    ),
  );
}
