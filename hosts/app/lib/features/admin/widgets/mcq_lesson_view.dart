import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/width_class.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';
import '../screens/mcq_editor_screen.dart';
import '../screens/mcq_history_screen.dart';
import 'mcq_words.dart';

/// One lesson in its languages: side by side on a wide window, else one at a
/// time under the English.
class McqLessonView extends ConsumerStatefulWidget {
  const McqLessonView({super.key, required this.id});

  final int id;

  @override
  ConsumerState<McqLessonView> createState() => _McqLessonViewState();
}

class _McqLessonViewState extends ConsumerState<McqLessonView> {
  /// The language under the English on a narrow window.
  McqLanguage _second = McqLanguage.urdu;

  /// True while a text is being put in use, so a second tap is not a second.
  bool _approving = false;

  void _reload() {
    ref.invalidate(mcqSetProvider(widget.id));
    ref.invalidate(mcqPageProvider);
  }

  Future<void> _approve(McqText text) async {
    setState(() => _approving = true);
    try {
      await ref
          .read(standardMcqsRepositoryProvider)
          .approve(widget.id, text.language, text.version);
      if (!mounted) return;
      AppSnackBar.showSuccess(
        context,
        message: '${text.language.label} is now in use.',
      );
    } catch (e) {
      if (mounted) AppSnackBar.showError(context, message: userMessage(e));
    } finally {
      if (mounted) setState(() => _approving = false);
    }
    if (mounted) _reload();
  }

  Future<void> _edit(McqSet set, McqLanguage language) async {
    final saved = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => McqEditorScreen(
          setId: set.id,
          language: language,
          text: set.textOf(language),
          english: language == McqLanguage.english
              ? null
              : set.textOf(McqLanguage.english),
        ),
      ),
    );
    if (saved == true && mounted) _reload();
  }

  Widget _header(McqSet set, McqLanguage language) {
    final theme = Theme.of(context);
    final text = set.textOf(language);
    final headings = text == null
        ? const <String>[]
        : [text.topic, text.subject, text.lesson, text.name];
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          '${language.label} · ${mcqStateLabel(text?.state)}',
          style: theme.textTheme.titleMedium,
        ),
        for (final heading in headings)
          if (heading.isNotEmpty) McqWords(heading),
        Wrap(
          spacing: 4,
          children: [
            TextButton(
              key: Key('mcq-edit-${language.id}'),
              onPressed: () => _edit(set, language),
              child: Text(text == null ? 'Write' : 'Edit'),
            ),
            if (text != null && text.state != 'in_use')
              FilledButton(
                key: Key('mcq-approve-${language.id}'),
                onPressed: _approving ? null : () => _approve(text),
                child: const Text('Put in use'),
              ),
            if (text != null)
              TextButton(
                key: Key('mcq-history-${language.id}'),
                onPressed: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) =>
                        McqHistoryScreen(setId: set.id, language: language),
                  ),
                ),
                child: const Text('History'),
              ),
          ],
        ),
      ],
    );
  }

  static int _questionCount(McqSet set) => set.texts.fold(
    0,
    (most, t) => t.questions.length > most ? t.questions.length : most,
  );

  Widget _cell(
    McqSet set,
    McqLanguage language,
    int index, {
    bool named = false,
  }) {
    final questions = set.textOf(language)?.questions ?? const [];
    if (index >= questions.length) return const SizedBox.shrink();
    return McqQuestionCard(
      number: index + 1,
      question: questions[index],
      language: named ? language : null,
    );
  }

  Widget _columns(List<Widget> cells) => Row(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [for (final cell in cells) Expanded(child: cell)],
  );

  Widget _wide(McqSet set) => ListView.builder(
    padding: withTabBarInset(context, const EdgeInsets.all(16)),
    itemCount: _questionCount(set) + 1,
    itemBuilder: (_, i) => _columns([
      for (final language in McqLanguage.values)
        i == 0 ? _header(set, language) : _cell(set, language, i - 1),
    ]),
  );

  Widget _narrow(McqSet set) => ListView.builder(
    padding: withTabBarInset(context, const EdgeInsets.all(16)),
    itemCount: _questionCount(set) + 1,
    itemBuilder: (_, i) => i == 0
        ? Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              _header(set, McqLanguage.english),
              const Divider(),
              Wrap(
                spacing: 8,
                children: [
                  for (final language in McqLanguage.values.skip(1))
                    ChoiceChip(
                      key: Key('mcq-language-${language.id}'),
                      label: Text(language.label),
                      selected: _second == language,
                      onSelected: (_) => setState(() => _second = language),
                    ),
                ],
              ),
              _header(set, _second),
            ],
          )
        : Column(
            children: [
              _cell(set, McqLanguage.english, i - 1),
              _cell(set, _second, i - 1, named: true),
            ],
          ),
  );

  @override
  Widget build(BuildContext context) {
    final wide = isWideLayout(context, ref);
    return ref
        .watch(mcqSetProvider(widget.id))
        .when(
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (e, _) => AppErrorView(error: e, onRetry: _reload),
          data: (set) => wide ? _wide(set) : _narrow(set),
        );
  }
}
