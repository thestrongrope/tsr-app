import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';
import '../widgets/mcq_lesson_view.dart';
import '../widgets/mcq_words.dart';

/// A reviewer's MCQs to check (648): the translations assigned to them that
/// want them, each opened under its English text.
class McqReviewsScreen extends ConsumerWidget {
  const McqReviewsScreen({super.key});

  Future<void> _open(
    BuildContext context,
    WidgetRef ref,
    McqReviewItem item,
  ) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => Scaffold(
          appBar: AppBar(title: Text(item.code)),
          body: McqLessonView(id: item.setId, only: item.language),
        ),
      ),
    );
    if (context.mounted) ref.invalidate(myMcqReviewsProvider);
  }

  Widget _row(BuildContext context, WidgetRef ref, McqReviewItem item) {
    final state = item.state == 'missing' ? null : item.state;
    return Card(
      child: ListTile(
        key: Key('mcq-review-${item.setId}-${item.language.id}'),
        onTap: () => _open(context, ref, item),
        title: McqWords('${item.code} · ${item.name}'),
        subtitle: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            McqWords('${item.subject} · ${item.lesson}'),
            Text('${item.language.label}: ${mcqStateLabel(state)}'),
          ],
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) => Scaffold(
    appBar: AppBar(title: const Text('MCQs to check')),
    body: ref
        .watch(myMcqReviewsProvider)
        .when(
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (e, _) => AppErrorView(
            error: e,
            onRetry: () => ref.invalidate(myMcqReviewsProvider),
          ),
          data: (reviews) => reviews.items.isEmpty
              ? const Center(child: Text('No MCQ is waiting for you.'))
              : ListView.builder(
                  padding: withTabBarInset(context, const EdgeInsets.all(16)),
                  itemCount: reviews.items.length,
                  itemBuilder: (_, i) => _row(context, ref, reviews.items[i]),
                ),
        ),
  );
}
