import 'package:the_strong_rope/features/meetings/models/meeting.dart';
import 'package:the_strong_rope/features/meetings/repositories/meetings_repository.dart';

// Invented meetings, teams and members only.

Json meetingJson({
  int id = 1,
  String name = 'Alpha Desk',
  bool group = false,
  String startsAt = '2027-06-15T14:00:00Z',
  String date = '2027-06-15',
  String time = '19:30',
  String timezone = 'Asia/Kolkata',
  int length = 60,
  String status = 'planned',
  String? reason,
  bool repeats = false,
  bool invited = true,
  bool canChange = false,
  bool canCancel = false,
  bool canRecord = false,
  bool waiting = false,
  String? place = 'Room 2',
  String? link,
  String? agenda = 'The week ahead',
  String? minutes,
  List<Json> people = const [],
}) => {
  'id': id,
  'team': group ? null : {'id': 1, 'name': name},
  'group': group ? {'id': 21, 'name': name} : null,
  'starts_at': startsAt,
  'date': date,
  'time': time,
  'timezone': timezone,
  'length_minutes': length,
  'place': place,
  'link': link,
  'status': status,
  'cancel_reason': reason,
  'repeats': repeats,
  'invited': invited,
  'can_change': canChange,
  'can_cancel': canCancel,
  'can_record': canRecord,
  'waiting': waiting,
  'agenda': agenda,
  'led_by': null,
  'led_by_number': null,
  'repeat_until': null,
  'minutes': minutes,
  'people': people,
};

Json personJson(
  String name, {
  int? number,
  String invited = 'by_team',
  String? mark,
  bool represented = false,
  List<String> standsInFor = const [],
}) => {
  'number': number,
  'name': name,
  'invited': invited,
  'mark': mark,
  'stands_in_for': standsInFor,
  'represented': represented,
  'you': false,
};

/// Answers from memory and records what the screens sent.
class FakeMeetingsRepository implements MeetingsRepository {
  FakeMeetingsRepository([this.meetings = const []]);

  List<Json> meetings;
  final List<String> sent = [];
  final List<(DateTime, DateTime)> asked = [];
  Object? refusal;
  Object? listError;

  Future<void> _write(String call) async {
    sent.add(call);
    if (refusal case final error?) throw error;
  }

  Json _find(int id) => meetings.firstWhere((m) => m['id'] == id);

  @override
  Future<List<Json>> between(DateTime from, DateTime to) async {
    asked.add((from, to));
    if (listError case final error?) throw error;
    return meetings;
  }

  @override
  Future<Meeting> get(int id) async => Meeting.fromJson(_find(id));

  @override
  Future<Meeting> schedule(Map<String, Object?> meeting) async {
    await _write('schedule $meeting');
    return Meeting.fromJson(meetings.first);
  }

  @override
  Future<void> change(int id, Map<String, Object?> changes) =>
      _write('change $id $changes');

  @override
  Future<void> cancel(int id, String reason, String scope) =>
      _write('cancel $id "$reason" $scope');

  @override
  Future<void> record(
    int id,
    List<({int number, MeetingMark? mark})> marks,
    String minutes,
  ) => _write(
    'record $id ${[for (final m in marks) '${m.number}:${m.mark?.wire}'].join(',')} "$minutes"',
  );

  @override
  Future<String> lookUp(int id, int number) async {
    await _write('look up $id $number');
    return 'Demo Visitor';
  }

  @override
  Future<void> addPerson(int id, int number) => _write('add $id $number');

  @override
  Future<void> removePerson(int id, int number) => _write('remove $id $number');
}
