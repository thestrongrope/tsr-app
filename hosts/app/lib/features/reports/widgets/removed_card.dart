import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../models/removed_registrations.dart';
import 'registrant_details.dart';

/// One person removed from a class: the class they left, and on request their
/// details and the classes they left before it.
class RemovedCard extends StatefulWidget {
  const RemovedCard({super.key, required this.person});

  final RemovedPerson person;

  @override
  State<RemovedCard> createState() => _RemovedCardState();
}

class _RemovedCardState extends State<RemovedCard> {
  bool _details = false;
  bool _earlier = false;

  List<Widget> _left(ClassLeft left) => [
    const SizedBox(height: 4),
    Text(left.heading),
    Text(left.dates),
    Text(left.timeInClass),
    Text(left.why),
  ];

  @override
  Widget build(BuildContext context) {
    final person = widget.person;
    final textTheme = Theme.of(context).textTheme;
    return Card(
      margin: const EdgeInsets.only(bottom: 8),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              person.details.name,
              style: textTheme.titleSmall?.copyWith(
                fontWeight: FontWeight.bold,
              ),
            ),
            if (person.details.place.isNotEmpty)
              Text(
                person.details.place,
                style: textTheme.bodySmall?.copyWith(
                  color: AppTheme.mediumText,
                ),
              ),
            ..._left(person.left),
            if (_details) RegistrantDetails(person.details),
            if (_earlier)
              for (final left in person.earlier) ..._left(left),
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              children: [
                TextButton(
                  onPressed: () => setState(() => _details = !_details),
                  child: Text(_details ? 'Hide details' : 'Details'),
                ),
                if (person.earlier.isNotEmpty)
                  TextButton(
                    onPressed: () => setState(() => _earlier = !_earlier),
                    child: Text('Earlier classes (${person.earlier.length})'),
                  ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
