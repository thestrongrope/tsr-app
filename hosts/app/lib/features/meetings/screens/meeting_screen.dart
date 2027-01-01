import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../event_calendar/calendar_view_data.dart';
import '../../teams/widgets/busy_writes.dart';
import '../../teams/widgets/teams_widgets.dart';
import '../models/meeting.dart';
import '../providers/meetings_provider.dart';
import '../widgets/meeting_dialogs.dart';
import '../widgets/meeting_tile.dart';
import 'meeting_form_screen.dart';
import 'record_screen.dart';

/// One meeting: when, where, what and who. A button shows only where the
/// server's answer allows its action.
class MeetingScreen extends ConsumerStatefulWidget {
  const MeetingScreen({super.key, required this.id});

  final int id;

  @override
  ConsumerState<MeetingScreen> createState() => _MeetingScreenState();
}

class _MeetingScreenState extends ConsumerState<MeetingScreen>
    with BusyWrites<MeetingScreen> {
  @override
  void onRefused() => ref.invalidate(meetingProvider(widget.id));

  Future<void> _send(Future<void> Function() change, String done) =>
      write(() async {
        await change();
        if (!mounted) return;
        meetingsChanged(ref, widget.id);
        AppSnackBar.showSuccess(context, message: done);
      });

  Future<void> _cancel(Meeting meeting) async {
    final reason = await showDialog<String>(
      context: context,
      builder: (_) => const CancelReasonDialog(),
    );
    if (reason == null || !mounted) return;
    final scope = meeting.repeats ? await chooseScope(context) : 'one';
    if (scope == null || !mounted) return;
    await _send(
      () =>
          ref.read(meetingsRepositoryProvider).cancel(widget.id, reason, scope),
      'Meeting cancelled',
    );
  }

  Future<void> _add() async {
    final person = await addByNumber(context, widget.id);
    if (person == null || !mounted) return;
    await _send(
      () => ref
          .read(meetingsRepositoryProvider)
          .addPerson(widget.id, person.number),
      '${person.name} added',
    );
  }

  Future<void> _takeOff(MeetingPerson person, int number) async {
    final yes = await confirmTeamChange(
      context,
      title: 'Take off ${person.name}?',
      body: '${person.name} is no longer invited to this meeting.',
      action: 'Take off',
    );
    if (!yes || !mounted) return;
    await _send(
      () =>
          ref.read(meetingsRepositoryProvider).removePerson(widget.id, number),
      '${person.name} taken off',
    );
  }

  void _open(Widget screen) => Navigator.of(
    context,
  ).push(MaterialPageRoute<void>(builder: (_) => screen));

  Future<void> _openLink(String link) async {
    final uri = Uri.tryParse(link);
    var opened = false;
    if (uri != null && (uri.isScheme('https') || uri.isScheme('http'))) {
      try {
        opened = await launchUrl(uri, mode: LaunchMode.externalApplication);
      } catch (e) {
        debugPrint('🟡 Failed to open a meeting link: $e');
      }
    }
    if (!opened && mounted) {
      AppSnackBar.showError(context, message: 'The link could not be opened.');
    }
  }

  @override
  Widget build(BuildContext context) {
    final meeting = ref.watch(meetingProvider(widget.id));
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Meeting')),
      body: ContentWidthCap(
        child: meeting.when(
          skipError: true,
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (error, _) => AppErrorView(
            error: error,
            onRetry: () => ref.invalidate(meetingProvider(widget.id)),
          ),
          data: (meeting) => ListView(
            padding: withTabBarInset(
              context,
              const EdgeInsets.all(AppTheme.screenPadding),
            ),
            children: [
              ..._facts(meeting),
              _actions(meeting),
              ..._people(meeting),
              ..._minutes(meeting),
            ],
          ),
        ),
      ),
    );
  }

  List<Widget> _facts(Meeting meeting) {
    final textTheme = Theme.of(context).textTheme;
    final look = meetingLookOf(meeting);
    return [
      Text(meeting.name, style: titleStyle(look, textTheme.headlineSmall)),
      Row(
        children: [
          Icon(look.icon, color: look.color),
          const SizedBox(width: AppTheme.spacingSM),
          Expanded(child: Text(look.label)),
        ],
      ),
      const SizedBox(height: AppTheme.spacingSM),
      Text(meetingWhen(meeting), style: textTheme.titleMedium),
      Text('${meeting.lengthMinutes} minutes'),
      if (meeting.cancelReason case final reason?) Text('Cancelled: $reason'),
      if (meeting.waiting) const Text('Waiting to be recorded'),
      if (meeting.place case final place?) Text(place),
      if (meeting.link case final link?)
        Align(
          alignment: AlignmentDirectional.centerStart,
          child: TextButton.icon(
            onPressed: () => _openLink(link),
            icon: const Icon(Icons.open_in_new),
            label: Text(link),
          ),
        ),
      if (meeting.ledBy case final leader?) Text('Led by $leader'),
      if (meeting.agenda case final agenda?) ...[
        const AppSectionHeader(title: 'Agenda'),
        Text(agenda),
      ],
      const SizedBox(height: AppTheme.spacingMD),
    ];
  }

  Widget _actions(Meeting meeting) => Wrap(
    spacing: AppTheme.spacingSM,
    runSpacing: AppTheme.spacingSM,
    children: [
      if (meeting.canRecord)
        FilledButton(
          key: const ValueKey('meeting-record'),
          onPressed: busy ? null : () => _open(RecordScreen(meeting: meeting)),
          child: Text(meeting.held ? 'Correct the record' : 'Record'),
        ),
      if (meeting.canChange)
        OutlinedButton(
          key: const ValueKey('meeting-change'),
          onPressed: busy
              ? null
              : () => _open(MeetingFormScreen.change(meeting: meeting)),
          child: const Text('Change'),
        ),
      if (meeting.canCancel)
        OutlinedButton(
          key: const ValueKey('meeting-cancel'),
          onPressed: busy ? null : () => _cancel(meeting),
          child: const Text('Cancel the meeting'),
        ),
    ],
  );

  List<Widget> _people(Meeting meeting) => [
    const AppSectionHeader(title: 'People'),
    if (meeting.people.isEmpty) const Text('Nobody is invited.'),
    for (final person in meeting.people)
      ListTile(
        contentPadding: EdgeInsets.zero,
        title: Text(person.you ? '${person.name} (you)' : person.name),
        subtitle: _about(meeting, person),
        trailing: switch (person.number) {
          final number? when meeting.canChange => IconButton(
            key: ValueKey('remove-$number'),
            tooltip: 'Take off ${person.name}',
            icon: const Icon(Icons.person_remove_outlined),
            onPressed: busy ? null : () => _takeOff(person, number),
          ),
          _ => null,
        },
      ),
    if (meeting.canChange)
      Align(
        alignment: AlignmentDirectional.centerStart,
        child: OutlinedButton.icon(
          key: const ValueKey('meeting-add'),
          onPressed: busy ? null : _add,
          icon: const Icon(Icons.person_add_alt),
          label: const Text('Add a person'),
        ),
      ),
  ];

  /// A person's mark once held, and how they came to be on the list.
  Widget? _about(Meeting meeting, MeetingPerson person) {
    final lines = [
      if (meeting.held)
        person.represented
            ? 'Represented by a stand-in'
            : person.mark?.label ?? 'Not marked',
      if (person.standsInFor.isNotEmpty)
        'Stands in for ${person.standsInFor.join(', ')}',
      if (person.uninvited) 'Came uninvited',
      if (person.invited == 'by_hand') 'Added',
    ];
    if (lines.isEmpty) return null;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [for (final line in lines) Text(line)],
    );
  }

  List<Widget> _minutes(Meeting meeting) => [
    if (meeting.held) ...[
      const AppSectionHeader(title: 'Minutes'),
      Text(meeting.minutes ?? 'No minutes'),
    ],
  ];
}
