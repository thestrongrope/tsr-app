import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../classes/providers/class_scheduled_notifications_provider.dart';
import '../../event_calendar/event_calendar_provider.dart';
import '../../teams/widgets/busy_writes.dart';
import '../models/meeting.dart';
import '../providers/meetings_provider.dart';
import '../widgets/meeting_dialogs.dart';
import 'meeting_screen.dart';

const _repeats = [
  (null, 'Does not repeat'),
  ('weekly', 'Every week'),
  ('fortnightly', 'Every two weeks'),
  ('monthly', 'Every month'),
];

/// Schedules a meeting of a team or a group, or, with [meeting], changes one.
class MeetingFormScreen extends ConsumerStatefulWidget {
  const MeetingFormScreen({
    super.key,
    this.teamId,
    this.groupId,
    required this.name,
  }) : meeting = null;

  MeetingFormScreen.change({super.key, required Meeting this.meeting})
    : teamId = null,
      groupId = null,
      name = meeting.name;

  final int? teamId;
  final int? groupId;
  final String name;
  final Meeting? meeting;

  @override
  ConsumerState<MeetingFormScreen> createState() => _MeetingFormScreenState();
}

class _MeetingFormScreenState extends ConsumerState<MeetingFormScreen>
    with BusyWrites<MeetingFormScreen> {
  late final Meeting? _old = widget.meeting;
  late final DateTime _today = ref.read(eventCalendarClockProvider)();

  /// A change is made on the wall clock of the meeting's own zone.
  late DateTime _date = _old == null
      ? DateTime(_today.year, _today.month, _today.day)
      : DateTime.parse(_old.date);
  late TimeOfDay _time = _old == null
      ? const TimeOfDay(hour: 19, minute: 0)
      : TimeOfDay.fromDateTime(DateTime.parse('${_old.date} ${_old.time}'));
  late final _length = TextEditingController(
    text: '${_old?.lengthMinutes ?? 60}',
  );
  late final _place = TextEditingController(text: _old?.place);
  late final _link = TextEditingController(text: _old?.link);
  late final _agenda = TextEditingController(text: _old?.agenda);
  late int? _leader = _old?.ledByNumber;
  String? _every;
  DateTime? _until;

  /// The form keeps what was typed: nothing is read again.
  @override
  void onRefused() {}

  @override
  void dispose() {
    for (final field in [_length, _place, _link, _agenda]) {
      field.dispose();
    }
    super.dispose();
  }

  String get _dateValue => DateFormat('yyyy-MM-dd').format(_date);

  String get _timeValue =>
      '${'${_time.hour}'.padLeft(2, '0')}:'
      '${'${_time.minute}'.padLeft(2, '0')}';

  DateTime get _repeatEnd =>
      _until ?? DateTime(_date.year, _date.month + 3, _date.day);

  Future<DateTime?> _pickDate(DateTime initial) {
    final last = _today.add(const Duration(days: 365));
    return showDatePicker(
      context: context,
      initialDate: initial.isAfter(last) ? last : initial,
      firstDate: DateTime(2000),
      lastDate: last,
    );
  }

  Future<void> _save() async {
    final length = int.tryParse(_length.text.trim());
    if (length == null) {
      AppSnackBar.showError(context, message: 'Enter the length in minutes.');
      return;
    }
    final old = _old;
    if (old == null) return _schedule(length);
    return _change(old, length);
  }

  Future<void> _schedule(int length) => write(() async {
    final zone = await ref.read(deviceTimezoneProvider.future);
    final meeting = await ref.read(meetingsRepositoryProvider).schedule({
      'team_id': ?widget.teamId,
      'group_id': ?widget.groupId,
      'date': _dateValue,
      'time': _timeValue,
      'timezone': zone,
      'length_minutes': length,
      'place': _place.text.trim(),
      'link': _link.text.trim(),
      'agenda': _agenda.text.trim(),
      if (_every case final every?)
        'repeat': {
          'every': every,
          'until': DateFormat('yyyy-MM-dd').format(_repeatEnd),
        },
    });
    if (!mounted) return;
    meetingsChanged(ref);
    await Navigator.of(context).pushReplacement(
      MaterialPageRoute<void>(builder: (_) => MeetingScreen(id: meeting.id)),
    );
  });

  /// Only what differs: with "this and all after it" an unsent time stays each
  /// date's own.
  Map<String, Object?> _changes(Meeting old, int length) => {
    if (_dateValue != old.date) 'date': _dateValue,
    if (_timeValue != old.time) 'time': _timeValue,
    if (length != old.lengthMinutes) 'length_minutes': length,
    if (_place.text.trim() != (old.place ?? '')) 'place': _place.text.trim(),
    if (_link.text.trim() != (old.link ?? '')) 'link': _link.text.trim(),
    if (_agenda.text.trim() != (old.agenda ?? ''))
      'agenda': _agenda.text.trim(),
    if (_leader != old.ledByNumber) 'led_by_number': _leader,
  };

  Future<void> _change(Meeting old, int length) async {
    final changes = _changes(old, length);
    if (changes.isEmpty) {
      await Navigator.of(context).maybePop();
      return;
    }
    final scope = old.repeats ? await chooseScope(context) : 'one';
    if (scope == null || !mounted) return;
    await write(() async {
      await ref.read(meetingsRepositoryProvider).change(old.id, {
        ...changes,
        'scope': scope,
      });
      if (!mounted) return;
      meetingsChanged(ref, old.id);
      AppSnackBar.showSuccess(context, message: 'Meeting changed');
      await Navigator.of(context).maybePop();
    });
  }

  @override
  Widget build(BuildContext context) {
    final old = _old;
    final zone = old == null
        ? ref.watch(deviceTimezoneProvider)
        : AsyncData(old.timezone);
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: Text(old == null ? 'New meeting' : 'Change meeting'),
      ),
      body: ContentWidthCap(
        child: SingleChildScrollView(
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(widget.name, style: Theme.of(context).textTheme.titleLarge),
              ..._when(),
              ...zone.when(
                loading: () => const [],
                error: (e, _) => [
                  AppErrorView(
                    error: e,
                    compact: true,
                    onRetry: () => ref.invalidate(deviceTimezoneProvider),
                  ),
                ],
                data: (name) => [Text('Time zone: $name')],
              ),
              ..._fields(),
              if (old == null) ..._repeat() else ..._leaderChoice(old),
              const SizedBox(height: AppTheme.spacingMD),
              FilledButton(
                key: const ValueKey('form-save'),
                onPressed: busy || !zone.hasValue ? null : _save,
                child: Text(old == null ? 'Schedule' : 'Save'),
              ),
            ],
          ),
        ),
      ),
    );
  }

  List<Widget> _when() => [
    const SizedBox(height: AppTheme.spacingSM),
    Wrap(
      spacing: AppTheme.spacingSM,
      runSpacing: AppTheme.spacingSM,
      children: [
        OutlinedButton.icon(
          key: const ValueKey('form-date'),
          icon: const Icon(Icons.event),
          label: Text('Date: ${DateFormat('EEE d MMM y').format(_date)}'),
          onPressed: () async {
            final chosen = await _pickDate(_date);
            if (chosen != null && mounted) setState(() => _date = chosen);
          },
        ),
        OutlinedButton.icon(
          key: const ValueKey('form-time'),
          icon: const Icon(Icons.schedule),
          label: Text('Time: ${_time.format(context)}'),
          onPressed: () async {
            final chosen = await showTimePicker(
              context: context,
              initialTime: _time,
            );
            if (chosen != null && mounted) setState(() => _time = chosen);
          },
        ),
      ],
    ),
  ];

  List<Widget> _fields() => [
    for (final (key, controller, label, max, type) in [
      ('form-length', _length, 'Length in minutes', 3, TextInputType.number),
      ('form-place', _place, 'Place', 200, TextInputType.text),
      ('form-link', _link, 'Link', 500, TextInputType.url),
      ('form-agenda', _agenda, 'Agenda', 4000, TextInputType.multiline),
    ])
      Padding(
        padding: const EdgeInsets.only(top: AppTheme.spacingMD),
        child: TextField(
          key: ValueKey(key),
          controller: controller,
          maxLength: max,
          keyboardType: type,
          maxLines: type == TextInputType.multiline ? null : 1,
          decoration: InputDecoration(labelText: label, counterText: ''),
        ),
      ),
  ];

  List<Widget> _repeat() => [
    const SizedBox(height: AppTheme.spacingMD),
    DropdownButtonFormField<String?>(
      key: const ValueKey('form-repeat'),
      initialValue: _every,
      isExpanded: true,
      itemHeight: null,
      decoration: const InputDecoration(labelText: 'Repeat'),
      items: [
        for (final (value, label) in _repeats)
          DropdownMenuItem(value: value, child: Text(label)),
      ],
      onChanged: (value) => setState(() => _every = value),
    ),
    if (_every != null)
      Padding(
        padding: const EdgeInsets.only(top: AppTheme.spacingSM),
        child: OutlinedButton.icon(
          key: const ValueKey('form-until'),
          icon: const Icon(Icons.event_repeat),
          label: Text('Until: ${DateFormat('d MMM y').format(_repeatEnd)}'),
          onPressed: () async {
            final chosen = await _pickDate(_repeatEnd);
            if (chosen != null && mounted) setState(() => _until = chosen);
          },
        ),
      ),
  ];

  /// From the people of this meeting: a number is needed for it.
  List<Widget> _leaderChoice(Meeting old) => [
    const SizedBox(height: AppTheme.spacingMD),
    DropdownButtonFormField<int?>(
      key: const ValueKey('form-leader'),
      initialValue: _leader,
      isExpanded: true,
      itemHeight: null,
      decoration: const InputDecoration(labelText: 'Who leads'),
      items: [
        const DropdownMenuItem(value: null, child: Text('Nobody')),
        // Who leads can have left the list since; the field must hold them.
        if (old.ledByNumber case final number?
            when !old.people.any((p) => p.number == number))
          DropdownMenuItem(value: number, child: Text(old.ledBy ?? '')),
        for (final person in old.people)
          if (person.number case final number?)
            DropdownMenuItem(value: number, child: Text(person.name)),
      ],
      onChanged: (value) => setState(() => _leader = value),
    ),
  ];
}
