import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/teams.dart';
import '../providers/teams_provider.dart';
import '../repositories/teams_repository.dart';
import '../widgets/team_dialogs.dart';
import '../widgets/teams_widgets.dart';
import 'add_member_screen.dart';
import 'person_screen.dart';

/// One team: its members by position, and the changes HR may make.
class TeamScreen extends ConsumerStatefulWidget {
  const TeamScreen({super.key, required this.teamId});

  final int teamId;

  @override
  ConsumerState<TeamScreen> createState() => _TeamScreenState();
}

class _TeamScreenState extends ConsumerState<TeamScreen> {
  /// True while a change is being sent: every button waits for its answer.
  bool _busy = false;

  /// Sends a change and shows the team as the server answers it, or the
  /// server's reason for refusing.
  Future<void> _write(
    Future<Team> Function(TeamsRepository) send,
    String done,
  ) async {
    await _run(() async {
      final teams = ref.read(adminTeamsProvider.notifier);
      teams.put(await send(ref.read(teamsRepositoryProvider)));
      if (mounted) AppSnackBar.showSuccess(context, message: done);
    });
  }

  Future<void> _run(Future<void> Function() change) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      await change();
    } catch (e) {
      if (mounted) {
        AppSnackBar.showError(context, message: userMessage(e));
        // Someone else may have changed it: show it as the server has it now.
        ref.invalidate(adminTeamsProvider);
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _add(Team team) async {
    final chosen = await Navigator.of(context).push<ChosenMember>(
      MaterialPageRoute(builder: (_) => AddMemberScreen(team: team)),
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

  Future<void> _rename(Team team) async {
    final name = await showDialog<String>(
      context: context,
      builder: (_) => RenameTeamDialog(name: team.name),
    );
    if (name == null || !mounted) return;
    await _write((r) => r.update(team.id, {'name': name}), 'Renamed to $name');
  }

  Future<void> _changeParent(TeamsList list, Team team) async {
    // 0 stands for no parent; null is "gone back".
    final chosen = await showDialog<int>(
      context: context,
      builder: (context) => SimpleDialog(
        title: const Text('Parent team'),
        children: [
          for (final (id, name) in [
            (0, 'No parent team'),
            for (final t in list.parentsFor(team)) (t.id, t.name),
          ])
            SimpleDialogOption(
              padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 14),
              onPressed: () => Navigator.pop(context, id),
              child: Text(name),
            ),
        ],
      ),
    );
    if (chosen == null || chosen == (team.parent?.id ?? 0) || !mounted) return;
    await _write(
      (r) => r.update(team.id, {'parent_id': chosen == 0 ? null : chosen}),
      'Parent team changed',
    );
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
          'This ends every membership and takes the team off the lists. '
          'Its history is kept. It cannot be opened again.',
      action: 'Close team',
    );
    if (!yes || !mounted) return;
    await _run(() async {
      final teams = ref.read(adminTeamsProvider.notifier);
      await ref.read(teamsRepositoryProvider).close(team.id);
      teams.drop(team.id);
      if (!mounted) return;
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
    final parent = team.parent;
    final bothSides = list.genders.length > 1;
    return [
      Text(
        '${sideLabel(team.gender)} · '
        '${parent == null ? 'No parent team' : 'Under ${parent.name}'}',
      ),
      const SizedBox(height: AppTheme.spacingMD),
      Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          FilledButton.icon(
            key: const ValueKey('add-member'),
            onPressed: _busy ? null : () => _add(team),
            icon: const Icon(Icons.person_add_alt_1_outlined),
            label: const Text('Add a person'),
          ),
          OutlinedButton(
            key: const ValueKey('rename-team'),
            onPressed: _busy ? null : () => _rename(team),
            child: const Text('Rename'),
          ),
          OutlinedButton(
            key: const ValueKey('change-parent'),
            onPressed: _busy ? null : () => _changeParent(list, team),
            child: const Text('Change parent'),
          ),
          if (bothSides && !team.hasHadMembers)
            OutlinedButton(
              key: const ValueKey('change-side'),
              onPressed: _busy ? null : () => _changeSide(team),
              child: const Text('Change side'),
            ),
          OutlinedButton(
            key: const ValueKey('close-team'),
            onPressed: _busy ? null : () => _close(team),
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
        subtitle: Text('Member number ${member.token}'),
        onTap: () => Navigator.of(context).push(
          MaterialPageRoute<void>(
            builder: (_) => PersonScreen(token: member.token),
          ),
        ),
        trailing: PopupMenuButton<Future<void> Function(Team, TeamMember)>(
          key: ValueKey('member-menu-${member.token}'),
          enabled: !_busy,
          tooltip: 'Change or remove',
          onSelected: (act) => act(team, member),
          itemBuilder: (context) => [
            PopupMenuItem(
              value: _changePosition,
              child: const Text('Change position'),
            ),
            PopupMenuItem(value: _remove, child: const Text('Remove')),
          ],
        ),
      ),
    ),
  );
}
