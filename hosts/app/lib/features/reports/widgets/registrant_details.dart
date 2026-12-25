import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../models/unplaced_registrations.dart';

/// The details panel of a person's card: the rows of the web's panel, in its
/// order, leaving out what they did not say.
class RegistrantDetails extends StatelessWidget {
  const RegistrantDetails(this.registrant, {super.key});

  final Registrant registrant;

  List<(String, String)> _rows() {
    final r = registrant;
    final age = r.ageIn(DateTime.now());
    final interests = r.interestList.join(', ');
    return [
      ('Token', r.token == 0 ? '' : '${r.token}'),
      ('For class', r.requestedClass),
      ('Email', r.email),
      ('Mobile', r.mobile),
      ('Residence', r.residenceLocation),
      ('Location', r.preferredLocation),
      ('Work', r.workLocation),
      ('Birth year / age', r.birthYear == null ? '' : '${r.birthYear} / $age'),
      ('Level', r.classLevel),
      ('Class', r.classNumber),
      ('Profession', r.profession),
      (
        'Islamic study',
        r.islamicStudyYears.isEmpty ? '' : '${r.islamicStudyYears} yrs',
      ),
      ('Interests', interests),
      ('City', r.city),
      ('Country', r.country),
      ('Pincode', r.zip),
    ].where((row) => row.$2.isNotEmpty).toList();
  }

  @override
  Widget build(BuildContext context) {
    final muted = Theme.of(
      context,
    ).textTheme.bodySmall?.copyWith(color: AppTheme.mediumText);
    return Padding(
      padding: const EdgeInsets.only(top: 8),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          for (final (label, value) in _rows())
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 2),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  SizedBox(width: 120, child: Text(label, style: muted)),
                  Expanded(child: SelectableText(value)),
                ],
              ),
            ),
        ],
      ),
    );
  }
}
