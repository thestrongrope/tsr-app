import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/widgets/app_error_view.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';

/// Which translation of the chosen lessons goes to which reviewer. Answers the
/// language and the reviewer's token, no token to take the assignment away.
class McqAssignDialog extends ConsumerStatefulWidget {
  const McqAssignDialog({super.key});

  @override
  ConsumerState<McqAssignDialog> createState() => _McqAssignDialogState();
}

class _McqAssignDialogState extends ConsumerState<McqAssignDialog> {
  /// The dropdown's value for "Nobody"; no member has this token.
  static const _nobody = 0;

  McqLanguage? _language;
  int? _reviewer;

  Widget _choices(List<McqPerson> reviewers) => Column(
    mainAxisSize: MainAxisSize.min,
    spacing: 8,
    children: [
      DropdownButtonFormField<McqLanguage>(
        key: const Key('mcq-assign-language'),
        decoration: const InputDecoration(labelText: 'Translation'),
        items: [
          for (final language in McqLanguage.values.skip(1))
            DropdownMenuItem(value: language, child: Text(language.label)),
        ],
        onChanged: (language) => setState(() => _language = language),
      ),
      DropdownButtonFormField<int>(
        key: const Key('mcq-assign-reviewer'),
        isExpanded: true,
        decoration: const InputDecoration(labelText: 'Reviewer'),
        items: [
          for (final person in reviewers)
            DropdownMenuItem(value: person.token, child: Text(person.name)),
          const DropdownMenuItem(
            value: _nobody,
            child: Text('Nobody (take it away)'),
          ),
        ],
        onChanged: (token) => setState(() => _reviewer = token),
      ),
    ],
  );

  @override
  Widget build(BuildContext context) {
    final language = _language;
    final reviewer = _reviewer;
    return AlertDialog(
      title: const Text('Assign'),
      content: SizedBox(
        width: 360,
        child: ref
            .watch(mcqReviewersProvider)
            .when(
              loading: () => const LinearProgressIndicator(),
              error: (e, _) => AppErrorView(
                error: e,
                onRetry: () => ref.invalidate(mcqReviewersProvider),
              ),
              data: _choices,
            ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('mcq-assign-confirm'),
          onPressed: language == null || reviewer == null
              ? null
              : () => Navigator.pop(context, (
                  language: language,
                  token: reviewer == _nobody ? null : reviewer,
                )),
          child: const Text('Assign'),
        ),
      ],
    );
  }
}
