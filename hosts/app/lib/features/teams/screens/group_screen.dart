import 'package:flutter/foundation.dart';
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
import 'group_form_screen.dart';
import 'person_screen.dart';

/// One group: its teams, its people, and the changes HR may make.
class GroupScreen extends ConsumerStatefulWidget {
  const GroupScreen({super.key, required this.groupId});

  final int groupId;

  @override
  ConsumerState<GroupScreen> createState() => _GroupScreenState();
}

class _GroupScreenState extends ConsumerState<GroupScreen> with BusyWrites {
  Future<void> _send(
    Future<TeamGroup> Function(TeamsRepository) send,
    String done,
  ) => write(() async {
    final teams = ref.read(adminTeamsProvider.notifier);
    teams.putGroup(await send(ref.read(teamsRepositoryProvider)));
    if (mounted) AppSnackBar.showSuccess(context, message: done);
  });

  Future<void> _chooseLead(TeamGroup group) async {
    final person = await Navigator.of(context).push<Person>(
      MaterialPageRoute(
        builder: (_) => AddMemberScreen<Person>(
          title: 'Lead of ${group.name}',
          taken: {
            for (final p in group.people)
              if (p.lead) p.token,
          },
          takenText: 'Already the lead',
          choose: (context, person) async => person,
        ),
      ),
    );
    if (person == null || !mounted) return;
    await _send(
      (r) => r.updateGroup(group.id, {'lead_token': person.token}),
      '${person.name} leads ${group.name}',
    );
  }

  Future<void> _removeLead(TeamGroup group, GroupPerson lead) async {
    final yes = await confirmTeamChange(
      context,
      title: 'Remove the lead?',
      body: '${lead.name} no longer leads ${group.name}.',
      action: 'Remove lead',
    );
    if (!yes || !mounted) return;
    await _send(
      (r) => r.updateGroup(group.id, {'lead_token': null}),
      'Lead removed',
    );
  }

  Future<void> _rename(TeamGroup group) async {
    final name = await showDialog<String>(
      context: context,
      builder: (_) => RenameDialog(
        title: 'Rename group',
        label: 'Group name',
        name: group.name,
      ),
    );
    if (name == null || !mounted) return;
    await _send(
      (r) => r.updateGroup(group.id, {'name': name}),
      'Renamed to $name',
    );
  }

  Future<void> _chooseTeams(TeamsList list, TeamGroup group) async {
    final chosen = await Navigator.of(context).push<GroupForm>(
      MaterialPageRoute(
        builder: (_) => GroupFormScreen(list: list, group: group),
      ),
    );
    if (chosen == null || !mounted) return;
    final now = {for (final t in group.teams) t.id};
    if (setEquals(now, chosen.teamIds.toSet())) return;
    await _send(
      (r) => r.updateGroup(group.id, {'team_ids': chosen.teamIds}),
      'Teams changed',
    );
  }

  Future<void> _close(TeamGroup group) async {
    final yes = await confirmTeamChange(
      context,
      title: 'Close ${group.name}?',
      body:
          'The group is taken off the lists; its teams stay as they are. '
          'Its history is kept. It cannot be opened again.',
      action: 'Close group',
    );
    if (!yes || !mounted) return;
    await write(() async {
      final teams = ref.read(adminTeamsProvider.notifier);
      await ref.read(teamsRepositoryProvider).closeGroup(group.id);
      teams.dropGroup(group.id);
      if (!mounted) return;
      AppSnackBar.showSuccess(context, message: 'Closed ${group.name}');
      Navigator.of(context).pop();
    });
  }

  @override
  Widget build(BuildContext context) {
    final teams = ref.watch(adminTeamsProvider);
    final list = teams.value;
    final group = list?.findGroup(widget.groupId);

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: Text(group?.name ?? 'Group')),
      body: ContentWidthCap(
        child: ListView(
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          children: [
            if (list != null && group != null)
              ..._content(list, group)
            else if (teams.isLoading)
              const TeamsLoading()
            else if (teams.error case final error?)
              AppErrorView(
                error: error,
                onRetry: () => ref.invalidate(adminTeamsProvider),
              )
            else
              const Text('This group is no longer in the list.'),
          ],
        ),
      ),
    );
  }

  List<Widget> _content(TeamsList list, TeamGroup group) {
    final names = {for (final t in group.teams) t.id: t.name};
    final lead = group.people.where((p) => p.lead).firstOrNull;
    return [
      Text(sideLabel(group.gender)),
      RhythmLine(
        rhythm: group.rhythm,
        onChosen: busy
            ? null
            : (rhythm) => _send(
                (r) => r.updateGroup(group.id, {'rhythm': rhythm.wire}),
                'Saved',
              ),
      ),
      const SizedBox(height: AppTheme.spacingMD),
      Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          OutlinedButton(
            key: const ValueKey('choose-lead'),
            onPressed: busy ? null : () => _chooseLead(group),
            child: Text(lead == null ? 'Choose lead' : 'Change lead'),
          ),
          if (lead != null)
            OutlinedButton(
              key: const ValueKey('remove-lead'),
              onPressed: busy ? null : () => _removeLead(group, lead),
              child: const Text('Remove lead'),
            ),
          OutlinedButton(
            key: const ValueKey('choose-teams'),
            onPressed: busy ? null : () => _chooseTeams(list, group),
            child: const Text('Choose teams'),
          ),
          OutlinedButton(
            key: const ValueKey('rename-group'),
            onPressed: busy ? null : () => _rename(group),
            child: const Text('Rename'),
          ),
          OutlinedButton(
            key: const ValueKey('close-group'),
            onPressed: busy ? null : () => _close(group),
            child: const Text('Close group'),
          ),
        ],
      ),
      const SizedBox(height: AppTheme.spacingLG),
      const AppSectionHeader(title: 'Teams'),
      const SizedBox(height: AppTheme.spacingSM),
      if (group.teams.isEmpty) const Text('No teams in this group yet.'),
      for (final team in group.teams) Text(team.name),
      const SizedBox(height: AppTheme.spacingLG),
      const AppSectionHeader(title: 'People'),
      const SizedBox(height: AppTheme.spacingSM),
      if (group.people.isEmpty) const Text('No one is in this group yet.'),
      for (final person in group.people) _row(group, person, names),
    ];
  }

  Widget _row(TeamGroup group, GroupPerson person, Map<int, String> names) {
    final coordinates = [for (final id in person.coordinates) ?names[id]];
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTheme.spacingSM),
      child: AppSurfaceCard(
        padding: EdgeInsets.zero,
        child: ListTile(
          key: ValueKey('group-person-${person.token}'),
          title: Text(
            person.standsIn.isEmpty
                ? person.name
                : '${person.name}, for '
                      '${{for (final s in person.standsIn) s.coordinator}.join(', ')}',
          ),
          subtitle: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (person.lead)
                Text(
                  'Lead',
                  style: TextStyle(
                    color: Theme.of(context).colorScheme.primary,
                    fontWeight: FontWeight.bold,
                  ),
                ),
              Text('Member number ${person.token}'),
              if (coordinates.isNotEmpty)
                Text('Coordinator of ${coordinates.join(', ')}'),
            ],
          ),
          onTap: () => Navigator.of(context).push(
            MaterialPageRoute<void>(
              builder: (_) => PersonScreen(token: person.token),
            ),
          ),
        ),
      ),
    );
  }
}
