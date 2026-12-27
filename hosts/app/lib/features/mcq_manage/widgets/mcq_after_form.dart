import 'package:flutter/material.dart';

/// Offers to add a standard MCQ for the class whose form was just saved (513).
/// True when the teacher wants to choose one; skipping and closing are the same.
Future<bool> offerMcqAfterForm(BuildContext context) async =>
    await showModalBottomSheet<bool>(
      context: context,
      useRootNavigator: true,
      builder: (context) => const _McqAfterForm(),
    ) ??
    false;

class _McqAfterForm extends StatelessWidget {
  const _McqAfterForm();

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    return SafeArea(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text('Form saved', style: text.bodyMedium),
            const SizedBox(height: 4),
            Text('Add an MCQ for this class?', style: text.titleLarge),
            const SizedBox(height: 8),
            Text(
              'You can check it before you publish it.',
              style: text.bodyMedium,
            ),
            const SizedBox(height: 20),
            FilledButton(
              onPressed: () => Navigator.pop(context, true),
              child: const Text('Choose an MCQ'),
            ),
            const SizedBox(height: 8),
            TextButton(
              onPressed: () => Navigator.pop(context, false),
              child: const Text('Skip'),
            ),
          ],
        ),
      ),
    );
  }
}
