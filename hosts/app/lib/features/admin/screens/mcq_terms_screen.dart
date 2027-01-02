import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';
import '../widgets/mcq_term_dialog.dart';
import '../widgets/mcq_words.dart';

/// The agreed names of a language: the topics and subjects that translations
/// are given, and words for the people and apps that translate (648).
class McqTermsScreen extends ConsumerStatefulWidget {
  const McqTermsScreen({super.key});

  @override
  ConsumerState<McqTermsScreen> createState() => _McqTermsScreenState();
}

class _McqTermsScreenState extends ConsumerState<McqTermsScreen> {
  McqLanguage _language = McqLanguage.urdu;

  /// Changes [term], or adds one when there is none.
  Future<void> _edit([McqTerm? term]) async {
    final language = _language;
    final changed = await showDialog<McqTerm>(
      context: context,
      builder: (_) => McqTermDialog(term: term),
    );
    if (changed == null || !mounted) return;
    try {
      await ref
          .read(standardMcqsRepositoryProvider)
          .saveTerm(language, changed);
    } catch (e) {
      if (mounted) AppSnackBar.showError(context, message: userMessage(e));
      return;
    }
    if (!mounted) return;
    ref.invalidate(mcqTermsProvider(language));
    ref.invalidate(mcqPageProvider);
    AppSnackBar.showSuccess(context, message: 'Saved.');
  }

  Widget _row(McqTerm term) => ListTile(
    key: Key('mcq-term-${term.kind}-${term.english}'),
    onTap: () => _edit(term),
    title: Text(term.english),
    subtitle: McqWords(term.text),
    trailing: Text(McqTermDialog.kinds[term.kind] ?? term.kind),
  );

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Terms'),
      actions: [
        IconButton(
          key: const Key('mcq-term-add'),
          tooltip: 'Add a name',
          icon: const Icon(Icons.add),
          onPressed: _edit,
        ),
      ],
    ),
    body: Column(
      children: [
        Wrap(
          spacing: 8,
          children: [
            for (final language in McqLanguage.values.skip(1))
              ChoiceChip(
                key: Key('mcq-terms-${language.id}'),
                label: Text(language.label),
                selected: _language == language,
                onSelected: (_) => setState(() => _language = language),
              ),
          ],
        ),
        Expanded(
          child: ref
              .watch(mcqTermsProvider(_language))
              .when(
                loading: () => const Center(child: CircularProgressIndicator()),
                error: (e, _) => AppErrorView(
                  error: e,
                  onRetry: () => ref.invalidate(mcqTermsProvider(_language)),
                ),
                data: (terms) => ListView.builder(
                  padding: withTabBarInset(context, const EdgeInsets.all(16)),
                  itemCount: terms.length,
                  itemBuilder: (_, i) => _row(terms[i]),
                ),
              ),
        ),
      ],
    ),
  );
}
