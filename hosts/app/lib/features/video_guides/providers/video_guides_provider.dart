import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../auth/providers/auth_provider.dart';
import '../models/video_guide.dart';
import '../repositories/video_guides_repository.dart';

final videoGuidesRepositoryProvider = Provider<VideoGuidesRepository>(
  (ref) => VideoGuidesRepository(),
);

/// The signed-in member's guides; signed out or a guest has none and asks
/// nothing. Show it only from `when` or `asData`, never from `value`, which
/// can still hold the previous person's list.
final videoGuidesProvider = FutureProvider.autoDispose<List<VideoGuide>>((ref) {
  final userId = ref.watch(
    currentUserProvider.select(
      (user) => user != null && user.token > 0 ? user.id : null,
    ),
  );
  if (userId == null) return Future.value(const []);
  return ref.watch(videoGuidesRepositoryProvider).mine();
}, retry: (retryCount, error) => null);

/// Whether to link to the page: not while loading, and not when it failed.
final hasVideoGuidesProvider = Provider.autoDispose<bool>(
  (ref) => ref.watch(videoGuidesProvider).asData?.value.isNotEmpty ?? false,
);
