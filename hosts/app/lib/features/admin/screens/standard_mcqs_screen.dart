import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/width_class.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../reports/widgets/report_search.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';
import '../repositories/standard_mcqs_repository.dart';
import '../widgets/mcq_lesson_view.dart';
import '../widgets/mcq_words.dart';
import 'mcq_editor_screen.dart';
import 'mcq_paste_screen.dart';

/// The Standard MCQs page (issue 648): the lessons with the state of each
/// language, and the chosen one beside the list on a wide window, on a page of
/// its own on a narrow one.
class StandardMcqsScreen extends ConsumerStatefulWidget {
  const StandardMcqsScreen({super.key});

  @override
  ConsumerState<StandardMcqsScreen> createState() => _StandardMcqsScreenState();
}

class _StandardMcqsScreenState extends ConsumerState<StandardMcqsScreen> {
  /// How long typing rests before the server is asked.
  static const _searchDelay = Duration(milliseconds: 400);

  McqFilter _filter = (level: null, topic: '', subject: '', search: '');
  Timer? _typing;

  /// The lesson shown beside the list on a wide window.
  int? _open;

  /// The last answer, so the filters keep their choices while the next loads.
  McqPage? _last;

  @override
  void dispose() {
    _typing?.cancel();
    super.dispose();
  }

  void _search(String text) {
    _typing?.cancel();
    _typing = Timer(_searchDelay, () {
      setState(() => _filter = _with(search: text.trim()));
    });
  }

  McqFilter _with({String? search}) => (
    level: _filter.level,
    topic: _filter.topic,
    subject: _filter.subject,
    search: search ?? _filter.search,
  );

  void _openLesson(McqItem item, bool wide) {
    if (wide) {
      setState(() => _open = item.id);
      return;
    }
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => Scaffold(
          appBar: AppBar(title: Text(item.code)),
          body: McqLessonView(id: item.id),
        ),
      ),
    );
  }

  Future<void> _push(Widget screen) async {
    await Navigator.of(
      context,
    ).push<bool>(MaterialPageRoute(builder: (_) => screen));
    if (mounted) ref.invalidate(mcqPageProvider);
  }

  Widget _choice<T>(
    String key,
    String label,
    T? value,
    Map<T, String> choices,
    ValueChanged<T?> onChanged,
  ) => DropdownButtonFormField<T?>(
    key: Key(key),
    initialValue: value,
    isExpanded: true,
    decoration: InputDecoration(labelText: label, isDense: true),
    items: [
      DropdownMenuItem<T?>(value: null, child: const Text('All')),
      for (final entry in choices.entries)
        DropdownMenuItem<T?>(value: entry.key, child: Text(entry.value)),
    ],
    onChanged: onChanged,
  );

  Widget _filters(McqPage? page) {
    final books = page?.books ?? const <McqBook>[];
    final topics = {for (final b in books) b.topic: b.topic};
    final subjects = {
      for (final b in books)
        if (_filter.topic.isEmpty || b.topic == _filter.topic)
          b.subject: b.subject,
    }..remove('');
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
      child: Column(
        spacing: 8,
        children: [
          ReportSearchField(
            key: const Key('mcq-search'),
            hint: 'Search by code, name or words',
            onChanged: _search,
          ),
          _choice<int>(
            'mcq-filter-level',
            'Level',
            _filter.level,
            {for (final l in page?.levels ?? const []) l.id: l.name},
            (level) => setState(
              () => _filter = (
                level: level,
                topic: _filter.topic,
                subject: _filter.subject,
                search: _filter.search,
              ),
            ),
          ),
          _choice<String>(
            'mcq-filter-topic',
            'Topic',
            _filter.topic.isEmpty ? null : _filter.topic,
            topics,
            (topic) => setState(
              () => _filter = (
                level: _filter.level,
                topic: topic ?? '',
                subject: '',
                search: _filter.search,
              ),
            ),
          ),
          KeyedSubtree(
            key: ValueKey('subjects of ${_filter.topic}'),
            child: _choice<String>(
              'mcq-filter-subject',
              'Subject',
              _filter.subject.isEmpty ? null : _filter.subject,
              subjects,
              (subject) => setState(
                () => _filter = (
                  level: _filter.level,
                  topic: _filter.topic,
                  subject: subject ?? '',
                  search: _filter.search,
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }

  Widget _row(McqItem item, McqPage page, bool wide) {
    final levels = [
      for (final level in page.levels)
        if (item.levels.contains(level.id)) level.name,
    ].join(', ');
    return Card(
      child: ListTile(
        key: Key('mcq-set-${item.id}'),
        selected: wide && _open == item.id,
        onTap: () => _openLesson(item, wide),
        title: McqWords('${item.code} · ${item.name}'),
        subtitle: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            McqWords('${item.subject} · ${item.lesson}'),
            Text('$levels · ${item.questionCount} questions'),
            Wrap(
              spacing: 12,
              children: [
                for (final language in McqLanguage.values)
                  Text(
                    '${language.label}: '
                    '${mcqStateLabel(item.states[language])}',
                  ),
              ],
            ),
          ],
        ),
      ),
    );
  }

  Widget _list(AsyncValue<McqPage> page, bool wide) => Column(
    children: [
      _filters(page.value ?? _last),
      Expanded(
        child: page.when(
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (e, _) => AppErrorView(
            error: e,
            onRetry: () => ref.invalidate(mcqPageProvider),
          ),
          data: (data) => data.sets.isEmpty
              ? const Center(child: Text('No lesson matches.'))
              : ListView.builder(
                  padding: withTabBarInset(context, const EdgeInsets.all(16)),
                  itemCount: data.sets.length,
                  itemBuilder: (_, i) => _row(data.sets[i], data, wide),
                ),
        ),
      ),
    ],
  );

  @override
  Widget build(BuildContext context) {
    final wide = isWideLayout(context, ref);
    final page = ref.watch(mcqPageProvider(_filter));
    _last = page.value ?? _last;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Standard MCQs'),
        actions: [
          IconButton(
            key: const Key('mcq-paste'),
            tooltip: 'Paste rows',
            icon: const Icon(Icons.content_paste),
            onPressed: () => _push(const McqPasteScreen()),
          ),
          IconButton(
            key: const Key('mcq-new'),
            tooltip: 'New lesson',
            icon: const Icon(Icons.add),
            onPressed: () =>
                _push(const McqEditorScreen(language: McqLanguage.english)),
          ),
        ],
      ),
      body: !wide
          ? _list(page, wide)
          : Row(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                SizedBox(width: 340, child: _list(page, wide)),
                const VerticalDivider(width: 1),
                Expanded(
                  child: _open == null
                      ? const Center(child: Text('Choose a lesson.'))
                      : McqLessonView(key: ValueKey(_open), id: _open!),
                ),
              ],
            ),
    );
  }
}
