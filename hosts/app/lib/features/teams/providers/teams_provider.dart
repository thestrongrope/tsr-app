import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../auth/providers/auth_provider.dart';
import '../../meetings/providers/meetings_provider.dart';
import '../models/teams.dart';
import '../repositories/teams_repository.dart';

final teamsRepositoryProvider = Provider<TeamsRepository>(
  (ref) => TeamsRepository(),
);

/// The teams and groups HR manages. A write puts its answer here; a team write
/// also asks again, because the groups' people follow the teams.
class AdminTeamsNotifier extends AsyncNotifier<TeamsList> {
  @override
  Future<TeamsList> build() => ref.read(teamsRepositoryProvider).list();

  void put(Team team) => _change((list) => list.put(team));

  void drop(int id) => _change((list) => list.without(id));

  void putGroup(TeamGroup group) => _change((list) => list.putGroup(group));

  void dropGroup(int id) => _change((list) => list.withoutGroup(id));

  void _change(TeamsList Function(TeamsList) change) {
    if (!ref.mounted) return;
    final list = state.value;
    if (list != null) state = AsyncData(change(list));
    // A rhythm, a name or a closing changes the report too.
    ref.invalidate(meetingReportProvider);
  }
}

final adminTeamsProvider =
    AsyncNotifierProvider.autoDispose<AdminTeamsNotifier, TeamsList>(
      AdminTeamsNotifier.new,
      retry: (retryCount, error) => null,
    );

final teamPersonProvider = FutureProvider.autoDispose.family<PersonRecord, int>(
  (ref, token) => ref.read(teamsRepositoryProvider).person(token),
  retry: (retryCount, error) => null,
);

/// The signed-in member's teams and groups; signed out or a guest has none and asks
/// nothing. Show it only from `when` or `asData`, never from `value`, which
/// can still hold the previous person's list.
final myTeamsProvider = FutureProvider.autoDispose<MyTeams>((ref) {
  final userId = ref.watch(
    currentUserProvider.select(
      (user) => user != null && user.token > 0 ? user.id : null,
    ),
  );
  if (userId == null) return Future.value(const MyTeams());
  return ref.watch(teamsRepositoryProvider).mine();
}, retry: (retryCount, error) => null);

/// Whether to link to "My teams": not while loading, and not when it failed
/// (an older server answers 404).
final hasMyTeamsProvider = Provider.autoDispose<bool>(
  (ref) => ref.watch(myTeamsProvider).asData?.value.isEmpty == false,
);
