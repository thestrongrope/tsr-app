import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/width_class.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../reports/widgets/report_search.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';
import '../repositories/standard_mcqs_repository.dart';
import '../widgets/mcq_assign_dialog.dart';
import '../widgets/mcq_lesson_view.dart';
import '../widgets/mcq_words.dart';
import 'mcq_editor_screen.dart';
import 'mcq_paste_screen.dart';
import 'mcq_terms_screen.dart';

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

  McqFilter _filter = (
    level: null,
    topic: '',
    subject: '',
    search: '',
    language: null,
    state: '',
    assignee: null,
  );
  Timer? _typing;

  /// The lesson shown beside the list on a wide window.
  int? _open;

  /// True while lessons are being chosen to assign.
  bool _selecting = false;
  final Set<int> _picked = {};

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

  McqFilter _with({
    ({int? value})? level,
    String? topic,
    String? subject,
    String? search,
    ({McqLanguage? value})? language,
    String? state,
    ({int? value})? assignee,
  }) => (
    level: level == null ? _filter.level : level.value,
    topic: topic ?? _filter.topic,
    subject: subject ?? _filter.subject,
    search: search ?? _filter.search,
    language: language == null ? _filter.language : language.value,
    state: state ?? _filter.state,
    assignee: assignee == null ? _filter.assignee : assignee.value,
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
          _choice<int>('mcq-filter-level', 'Level', _filter.level, {
            for (final l in page?.levels ?? const []) l.id: l.name,
          }, (level) => setState(() => _filter = _with(level: (value: level)))),
          _choice<String>(
            'mcq-filter-topic',
            'Topic',
            _filter.topic.isEmpty ? null : _filter.topic,
            topics,
            (topic) => setState(
              () => _filter = _with(topic: topic ?? '', subject: ''),
            ),
          ),
          KeyedSubtree(
            key: ValueKey('subjects of ${_filter.topic}'),
            child: _choice<String>(
              'mcq-filter-subject',
              'Subject',
              _filter.subject.isEmpty ? null : _filter.subject,
              subjects,
              (subject) =>
                  setState(() => _filter = _with(subject: subject ?? '')),
            ),
          ),
          _reviewFilters(),
        ],
      ),
    );
  }

  static const _states = {
    'missing': 'Not written',
    'draft': 'Draft',
    'look_again': 'Needs another look',
    'in_use': 'In use',
  };

  Widget _reviewFilters() {
    final reviewers = ref.watch(mcqReviewersProvider).value ?? const [];
    return ExpansionTile(
      key: const Key('mcq-review-filters'),
      title: const Text('Review filters'),
      tilePadding: EdgeInsets.zero,
      childrenPadding: const EdgeInsets.only(top: 8),
      shape: const Border(),
      children: [
        Column(
          spacing: 8,
          children: [
            _choice<McqLanguage>(
              'mcq-filter-language',
              'Translation',
              _filter.language,
              {
                for (final language in McqLanguage.values.skip(1))
                  language: language.label,
              },
              (language) =>
                  setState(() => _filter = _with(language: (value: language))),
            ),
            _choice<String>(
              'mcq-filter-state',
              'State of that translation',
              _filter.state.isEmpty ? null : _filter.state,
              _states,
              (state) => setState(() => _filter = _with(state: state ?? '')),
            ),
            _choice<int>(
              'mcq-filter-reviewer',
              'Reviewer',
              _filter.assignee,
              {for (final person in reviewers) person.token: person.name},
              (token) =>
                  setState(() => _filter = _with(assignee: (value: token))),
            ),
          ],
        ),
      ],
    );
  }

  void _toggle(int id) => setState(
    () => _picked.contains(id) ? _picked.remove(id) : _picked.add(id),
  );

  Future<void> _assign() async {
    final choice = await showDialog<({McqLanguage language, int? token})>(
      context: context,
      builder: (_) => const McqAssignDialog(),
    );
    if (choice == null || !mounted) return;
    final int changed;
    try {
      changed = await ref
          .read(standardMcqsRepositoryProvider)
          .assign(choice.language, _picked.toList()..sort(), choice.token);
    } catch (e) {
      if (mounted) AppSnackBar.showError(context, message: userMessage(e));
      return;
    }
    if (!mounted) return;
    AppSnackBar.showSuccess(context, message: '$changed changed.');
    setState(() {
      _selecting = false;
      _picked.clear();
    });
    ref.invalidate(mcqPageProvider);
  }

  String _languageLine(McqItem item, McqLanguage language) => [
    '${language.label}: ${mcqStateLabel(item.states[language])}',
    if (item.byAi.contains(language)) 'drafted by AI',
    if (item.assignees[language] case final person?) 'with ${person.name}',
  ].join(', ');

  Widget _row(McqItem item, McqPage page, bool wide) {
    final levels = [
      for (final level in page.levels)
        if (item.levels.contains(level.id)) level.name,
    ].join(', ');
    return Card(
      child: ListTile(
        key: Key('mcq-set-${item.id}'),
        selected: _selecting ? _picked.contains(item.id) : _open == item.id,
        onTap: () => _selecting ? _toggle(item.id) : _openLesson(item, wide),
        leading: !_selecting
            ? null
            : Icon(
                _picked.contains(item.id)
                    ? Icons.check_box
                    : Icons.check_box_outline_blank,
              ),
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
                  Text(_languageLine(item, language)),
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
            key: const Key('mcq-terms'),
            tooltip: 'Terms',
            icon: const Icon(Icons.translate),
            onPressed: () => _push(const McqTermsScreen()),
          ),
          IconButton(
            key: const Key('mcq-select'),
            tooltip: _selecting ? 'Stop choosing' : 'Choose to assign',
            icon: Icon(_selecting ? Icons.close : Icons.checklist),
            onPressed: () => setState(() {
              _selecting = !_selecting;
              _picked.clear();
            }),
          ),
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
      bottomNavigationBar: _picked.isEmpty
          ? null
          : SafeArea(
              child: Padding(
                padding: withTabBarInset(context, const EdgeInsets.all(8)),
                child: FilledButton(
                  key: const Key('mcq-assign'),
                  onPressed: _assign,
                  child: Text('Assign ${_picked.length}'),
                ),
              ),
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
