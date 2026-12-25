import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/my_feedback_item.dart';
import 'feedback_queue_provider.dart';

/// The signed-in member's own feedback (#459), a page at a time.
///
/// No automatic retry: Riverpod's own would show a spinner for some 40 seconds
/// before the error and its Retry button.
final myFeedbackProvider =
    AsyncNotifierProvider.autoDispose<MyFeedbackNotifier, MyFeedbackList>(
      MyFeedbackNotifier.new,
      retry: (_, _) => null,
    );

class MyFeedbackNotifier extends AsyncNotifier<MyFeedbackList> {
  @override
  Future<MyFeedbackList> build() {
    // A message that waited on the phone has been sent meanwhile.
    ref.listen(feedbackQueueProvider, (was, now) {
      if (now.length < (was?.length ?? 0)) ref.invalidateSelf();
    });
    return ref.watch(feedbackRepositoryProvider).fetchMine();
  }

  /// Appends the next page. A message sent meanwhile shifts the pages, so an
  /// item already shown is kept once. A failure throws and changes nothing.
  Future<void> loadMore() async {
    final shown = state.asData?.value;
    if (shown == null || !shown.hasMore) return;

    final next = await ref
        .read(feedbackRepositoryProvider)
        .fetchMine(page: shown.page + 1);
    // The list was loaded again meanwhile: this page belongs to the old one.
    if (!ref.mounted || !identical(state.asData?.value, shown)) return;

    final known = {for (final item in shown.items) item.id};
    state = AsyncData(
      MyFeedbackList(
        items: [
          ...shown.items,
          ...next.items.where((item) => !known.contains(item.id)),
        ],
        total: next.total,
        page: next.page,
        pageSize: next.pageSize,
      ),
    );
  }
}
