import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_empty_section.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../meetings/models/meeting_report.dart';
import '../../meetings/providers/meetings_provider.dart';
import '../../meetings/screens/attendance_screen.dart';
import '../../meetings/widgets/team_meetings.dart';
import '../models/teams.dart';
import '../providers/teams_provider.dart';
import '../repositories/teams_repository.dart';
import '../widgets/teams_widgets.dart';

/// The signed-in member's teams (their position and the other members), then
/// their groups (the teams and the people).
class MyTeamsScreen extends ConsumerStatefulWidget {
  const MyTeamsScreen({super.key});

  @override
  ConsumerState<MyTeamsScreen> createState() => _MyTeamsScreenState();
}

class _MyTeamsScreenState extends ConsumerState<MyTeamsScreen> {
  /// True while a stand-in is being sent: the buttons wait for its answer.
  bool _busy = false;

  /// Sends a change and asks for the teams again before the buttons return,
  /// refused or not: the server's copy is the one to show.
  Future<void> _write(
    Future<void> Function(TeamsRepository) send,
    String done,
  ) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      await send(ref.read(teamsRepositoryProvider));
      if (mounted) AppSnackBar.showSuccess(context, message: done);
    } catch (e) {
      if (mounted) AppSnackBar.showError(context, message: userMessage(e));
    }
    if (!mounted) return;
    try {
      ref.invalidate(myTeamsProvider);
      await ref.read(myTeamsProvider.future);
    } catch (_) {
      // The screen shows why the teams could not be read.
    }
    if (mounted) setState(() => _busy = false);
  }

  Future<void> _choose(MyTeam team) async {
    final chosen = await chooseStandIn(context, [
      for (final o in team.others)
        if (o.position != TeamPosition.coordinator)
          if (o.memberId case final id?) ((id: id, name: o.name), o.name),
    ]);
    if (chosen == null || !mounted) return;
    await _write(
      (r) => r.chooseMyStandIn(team.id, chosen.id),
      '${chosen.name} is your stand-in',
    );
  }

  Future<void> _remove(MyTeam team) async {
    final yes = await confirmTeamChange(
      context,
      title: 'Remove your stand-in?',
      body: '${team.myStandIn} no longer stands in for you in ${team.name}.',
      action: 'Remove stand-in',
    );
    if (!yes || !mounted) return;
    await _write((r) => r.removeMyStandIn(team.id), 'Stand-in removed');
  }

  @override
  Widget build(BuildContext context) {
    final teams = ref.watch(myTeamsProvider);
    final meetings = ref.watch(myMeetingsProvider);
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
            skipError: true,
            loading: () => const [TeamsLoading()],
            error: (e, _) => [
              AppErrorView(
                error: e,
                onRetry: () => ref.invalidate(myTeamsProvider),
              ),
            ],
            data: (mine) => [
              if (meetings.hasError)
                AppErrorView(
                  error: meetings.error!,
                  compact: true,
                  onRetry: () => ref.invalidate(myMeetingsProvider),
                ),
              if (mine.isEmpty)
                const AppEmptySection(
                  icon: Icons.diversity_3_outlined,
                  message: 'You are not in a team or group.',
                ),
              for (final team in mine.teams)
                _MyTeamCard(
                  team: team,
                  onChoose: _busy ? null : () => _choose(team),
                  onRemove: _busy ? null : () => _remove(team),
                ),
              if (mine.groups.isNotEmpty) ...[
                const AppSectionHeader(title: 'Groups'),
                const SizedBox(height: AppTheme.spacingSM),
                for (final group in mine.groups) _MyGroupCard(group: group),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _MyTeamCard extends StatelessWidget {
  const _MyTeamCard({
    required this.team,
    required this.onChoose,
    required this.onRemove,
  });

  final MyTeam team;
  final VoidCallback? onChoose;
  final VoidCallback? onRemove;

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
              CardName(team.name),
              Text(
                '${sideLabel(team.gender)} · You are: ${team.position.label}',
              ),
              for (final coordinator in team.youStandInFor)
                Text('You stand in for $coordinator'),
              if (team.position == TeamPosition.coordinator) ...[
                const SizedBox(height: AppTheme.spacingSM),
                Text(
                  team.myStandIn == null
                      ? 'No stand-in'
                      : 'Your stand-in: ${team.myStandIn}',
                ),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    OutlinedButton(
                      key: ValueKey('choose-stand-in-${team.id}'),
                      onPressed: onChoose,
                      child: Text(
                        team.myStandIn == null
                            ? 'Choose stand-in'
                            : 'Change stand-in',
                      ),
                    ),
                    if (team.myStandIn != null)
                      OutlinedButton(
                        key: ValueKey('remove-stand-in-${team.id}'),
                        onPressed: onRemove,
                        child: const Text('Remove stand-in'),
                      ),
                  ],
                ),
              ],
              if (team.position == TeamPosition.coordinator)
                _AttendanceButton(
                  kind: ReportKind.team,
                  id: team.id,
                  name: team.name,
                ),
              TeamMeetings(
                teamId: team.id,
                name: team.name,
                canSchedule: team.canSchedule,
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

class _MyGroupCard extends StatelessWidget {
  const _MyGroupCard({required this.group});

  final MyGroup group;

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
              CardName(group.name),
              Text(sideLabel(group.gender)),
              if (group.youLead) const Text('You lead this group'),
              if (group.teams.isNotEmpty)
                Text('Teams: ${group.teams.join(', ')}'),
              if (group.youLead)
                _AttendanceButton(
                  kind: ReportKind.group,
                  id: group.id,
                  name: group.name,
                ),
              TeamMeetings(
                groupId: group.id,
                name: group.name,
                canSchedule: group.canSchedule,
              ),
              const Divider(),
              if (group.others.isEmpty)
                const Text('No one else is in this group yet.'),
              for (final (:name, :lead, :standsInFor) in group.others)
                Padding(
                  padding: const EdgeInsets.only(top: AppTheme.spacingSM),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        standsInFor.isEmpty
                            ? name
                            : '$name, for ${standsInFor.join(', ')}',
                        style: text.bodyLarge,
                      ),
                      if (lead) Text('Lead', style: text.bodySmall),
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

/// Who came, for the team's coordinator or the group's lead.
class _AttendanceButton extends StatelessWidget {
  const _AttendanceButton({
    required this.kind,
    required this.id,
    required this.name,
  });

  final ReportKind kind;
  final int id;
  final String name;

  @override
  Widget build(BuildContext context) => TextButton.icon(
    key: ValueKey('attendance-${kind.name}-$id'),
    onPressed: () => Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => AttendanceScreen(kind: kind, id: id, name: name),
      ),
    ),
    icon: const Icon(Icons.how_to_reg_outlined),
    label: const Text('Attendance'),
  );
}
