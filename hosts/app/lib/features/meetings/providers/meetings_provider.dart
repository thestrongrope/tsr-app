import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_client.dart';
import '../../event_calendar/event_calendar_provider.dart';
import '../../home/providers/recent_actions_provider.dart';
import '../models/meeting.dart';
import '../models/meeting_report.dart';
import '../repositories/meetings_repository.dart';

final meetingsRepositoryProvider = Provider<MeetingsRepository>(
  (ref) => MeetingsRepository(),
);

final meetingProvider = FutureProvider.autoDispose.family<Meeting, int>(
  (ref, id) => ref.watch(meetingsRepositoryProvider).get(id),
  retry: (retryCount, error) => null,
);

final meetingReportProvider = FutureProvider.autoDispose<MeetingReport>(
  (ref) => ref.watch(meetingsRepositoryProvider).report(),
  retry: (retryCount, error) => null,
);

final meetingReportOfProvider = FutureProvider.autoDispose
    .family<ReportDetail, ({ReportKind kind, int id})>(
      (ref, of) =>
          ref.watch(meetingsRepositoryProvider).reportOf(of.kind, of.id),
      retry: (retryCount, error) => null,
    );

/// The meetings of the UTC days [from] to [to]; none for a guest, or from a
/// server that has no meetings yet.
Future<List<MeetingSummary>> _between(
  Ref ref,
  DateTime from,
  DateTime to,
) async {
  if (ref.watch(recentActionsMemberProvider) == null) return const [];
  try {
    final found = await ref.watch(meetingsRepositoryProvider).between(from, to);
    return [for (final json in found) MeetingSummary.fromJson(json)];
  } on ApiException catch (e) {
    if (e.statusCode == 404) return const [];
    rethrow;
  }
}

/// What "My teams" shows: what waits to be recorded from the last two months,
/// and what is coming.
final myMeetingsProvider = FutureProvider.autoDispose<List<MeetingSummary>>((
  ref,
) {
  final now = ref.watch(eventCalendarClockProvider)().toUtc();
  return _between(
    ref,
    now.subtract(const Duration(days: 60)),
    now.add(const Duration(days: 39)),
  );
}, retry: (retryCount, error) => null);

/// The caller's meetings around [month], for a month the saved calendar does
/// not cover: its grid also shows a few days of the months either side.
final monthMeetingsProvider = FutureProvider.autoDispose
    .family<List<MeetingSummary>, DateTime>((ref, month) async {
      final found = await _between(
        ref,
        DateTime.utc(month.year, month.month, -7),
        DateTime.utc(month.year, month.month + 1, 8),
      );
      return [
        for (final meeting in found)
          if (meeting.invited) meeting,
      ];
    }, retry: (retryCount, error) => null);

/// After a write: everything that shows meetings asks again.
void meetingsChanged(WidgetRef ref, [int? id]) {
  if (id != null) ref.invalidate(meetingProvider(id));
  ref.invalidate(myMeetingsProvider);
  ref.invalidate(monthMeetingsProvider);
  ref.invalidate(meetingReportProvider);
  ref.invalidate(meetingReportOfProvider);
  if (ref.exists(eventCalendarProvider)) {
    unawaited(ref.read(eventCalendarProvider.notifier).refresh());
  }
}
