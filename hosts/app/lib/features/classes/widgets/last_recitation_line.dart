import 'package:flutter/material.dart';

import '../models/last_recitation.dart';

/// One line telling a teacher where the class's recitation stopped. Draws
/// nothing when there is none to show.
class LastRecitationLine extends StatelessWidget {
  final LastRecitation? recitation;

  const LastRecitationLine({super.key, required this.recitation});

  @override
  Widget build(BuildContext context) {
    final shown = recitation;
    if (shown == null) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: Row(
        children: [
          const Icon(Icons.auto_stories_rounded, size: 18),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              shown.text,
              key: const ValueKey('last-recitation'),
              style: Theme.of(context).textTheme.bodyMedium,
            ),
          ),
        ],
      ),
    );
  }
}
