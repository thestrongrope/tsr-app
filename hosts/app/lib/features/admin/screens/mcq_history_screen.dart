import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart' show DateFormat;

import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';
import '../widgets/mcq_words.dart';

/// Who saved and approved one language of a lesson, when, and the text before.
class McqHistoryScreen extends ConsumerStatefulWidget {
  const McqHistoryScreen({
    super.key,
    required this.setId,
    required this.language,
  });

  final int setId;
  final McqLanguage language;

  @override
  ConsumerState<McqHistoryScreen> createState() => _McqHistoryScreenState();
}

class _McqHistoryScreenState extends ConsumerState<McqHistoryScreen> {
  late Future<List<McqHistoryEntry>> _history = _load();

  Future<List<McqHistoryEntry>> _load() => ref
      .read(standardMcqsRepositoryProvider)
      .history(widget.setId, widget.language);

  static String _what(String action) => switch (action) {
    'approved' => 'Put in use',
    'saved' => 'Saved',
    'withdrawn' => 'Taken out of use',
    'renamed' => 'Name changed under Terms',
    _ => 'Level ${action.replaceFirst('level:', '')} added',
  };

  static String _title(McqHistoryEntry entry) {
    const drafted = 'drafted:';
    if (entry.action.startsWith(drafted)) {
      final app = entry.action.substring(drafted.length);
      return 'Drafted by AI ($app) for ${entry.by}';
    }
    return '${_what(entry.action)} by ${entry.by}';
  }

  Widget _entry(McqHistoryEntry entry) {
    final level = entry.action.startsWith('level:');
    final when = DateFormat('d MMM y, HH:mm').format(entry.at.toLocal());
    final before = entry.before;
    return Card(
      child: ExpansionTile(
        title: Text(_title(entry)),
        subtitle: Text(before == null && !level ? '$when · first text' : when),
        childrenPadding: const EdgeInsets.all(12),
        children: [
          if (before != null) ...[
            for (final heading in [
              before.topic,
              before.subject,
              before.lesson,
              before.name,
            ])
              McqWords(heading),
            for (final (index, question) in before.questions.indexed)
              McqQuestionCard(number: index + 1, question: question),
          ],
        ],
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text('History, ${widget.language.label}')),
    body: FutureBuilder(
      future: _history,
      builder: (context, snapshot) {
        if (snapshot.error case final error?) {
          return AppErrorView(
            error: error,
            onRetry: () => setState(() => _history = _load()),
          );
        }
        final entries = snapshot.data;
        if (entries == null) {
          return const Center(child: CircularProgressIndicator());
        }
        if (entries.isEmpty) {
          return const Center(
            child: Text('No one has changed it since it was moved in.'),
          );
        }
        return ListView.builder(
          padding: withTabBarInset(context, const EdgeInsets.all(16)),
          itemCount: entries.length,
          itemBuilder: (_, i) => _entry(entries[i]),
        );
      },
    ),
  );
}
