import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../teams/widgets/busy_writes.dart';
import '../models/meeting.dart';
import '../providers/meetings_provider.dart';
import '../widgets/meeting_dialogs.dart';
import '../widgets/meeting_tile.dart';

const _maxMinutes = 20000;

/// Who came and what was agreed; the same page corrects a held meeting. What
/// was typed stays here until saving succeeds.
class RecordScreen extends ConsumerStatefulWidget {
  const RecordScreen({super.key, required this.meeting});

  final Meeting meeting;

  @override
  ConsumerState<RecordScreen> createState() => _RecordScreenState();
}

class _RecordScreenState extends ConsumerState<RecordScreen>
    with BusyWrites<RecordScreen> {
  late final _minutes = TextEditingController(text: widget.meeting.minutes);

  /// Everybody invited, by member number; only those who may record get it.
  late final _invited = [
    for (final p in widget.meeting.people)
      if (p.number case final number? when !p.uninvited)
        (number: number, name: p.name),
  ];
  late final _uninvited = [
    for (final p in widget.meeting.people)
      if (p.number case final number? when p.uninvited)
        (number: number, name: p.name),
  ];
  late final Map<int, MeetingMark?> _marks = {
    for (final p in widget.meeting.people) ?p.number: p.mark,
  };

  /// The page keeps what was typed: nothing is read again.
  @override
  void onRefused() {}

  @override
  void dispose() {
    _minutes.dispose();
    super.dispose();
  }

  Future<void> _add() async {
    final person = await addByNumber(context, widget.meeting.id);
    if (person == null || !mounted) return;
    if (_marks.containsKey(person.number)) {
      AppSnackBar.showError(
        context,
        message: '${person.name} is already on the list.',
      );
      return;
    }
    setState(() {
      _uninvited.add(person);
      _marks[person.number] = MeetingMark.present;
    });
  }

  Future<void> _save() => write(() async {
    await ref.read(meetingsRepositoryProvider).record(widget.meeting.id, [
      for (final p in [..._invited, ..._uninvited])
        (number: p.number, mark: _marks[p.number]),
    ], _minutes.text.trim());
    if (!mounted) return;
    meetingsChanged(ref, widget.meeting.id);
    AppSnackBar.showSuccess(context, message: 'Meeting recorded');
    await Navigator.of(context).maybePop();
  });

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Record meeting')),
      body: ContentWidthCap(
        child: SingleChildScrollView(
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(widget.meeting.name, style: textTheme.titleLarge),
              Text(meetingWhen(widget.meeting)),
              const AppSectionHeader(title: 'Who came'),
              for (final person in _invited) _marking(person),
              for (final person in _uninvited) _cameUninvited(person),
              OutlinedButton.icon(
                key: const ValueKey('record-add'),
                onPressed: busy ? null : _add,
                icon: const Icon(Icons.person_add_alt),
                label: const Text('Add someone who came'),
              ),
              const SizedBox(height: AppTheme.spacingMD),
              TextField(
                key: const ValueKey('record-minutes'),
                controller: _minutes,
                minLines: 4,
                maxLines: null,
                maxLength: _maxMinutes,
                textCapitalization: TextCapitalization.sentences,
                decoration: const InputDecoration(
                  labelText: 'Minutes',
                  alignLabelWithHint: true,
                ),
              ),
              FilledButton(
                key: const ValueKey('record-save'),
                onPressed: busy ? null : _save,
                child: const Text('Save'),
              ),
            ],
          ),
        ),
      ),
    );
  }

  /// One tap marks; a tap on the chosen mark takes it away.
  Widget _marking(({int number, String name}) person) => Padding(
    padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
    child: Semantics(
      container: true,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(person.name, style: Theme.of(context).textTheme.bodyLarge),
          Wrap(
            spacing: AppTheme.spacingSM,
            runSpacing: AppTheme.spacingSM,
            children: [
              for (final mark in MeetingMark.values)
                ChoiceChip(
                  key: ValueKey('mark-${person.number}-${mark.wire}'),
                  label: Text(mark.label),
                  tooltip: '${person.name}: ${mark.label}',
                  selected: _marks[person.number] == mark,
                  onSelected: (on) =>
                      setState(() => _marks[person.number] = on ? mark : null),
                ),
            ],
          ),
        ],
      ),
    ),
  );

  Widget _cameUninvited(({int number, String name}) person) => ListTile(
    contentPadding: EdgeInsets.zero,
    title: Text(person.name),
    subtitle: const Text('Came uninvited, present'),
    trailing: IconButton(
      key: ValueKey('remove-${person.number}'),
      tooltip: 'Leave out ${person.name}',
      icon: const Icon(Icons.close),
      onPressed: () => setState(() {
        _uninvited.remove(person);
        _marks.remove(person.number);
      }),
    ),
  );
}
