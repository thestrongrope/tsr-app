import 'package:flutter/material.dart';

import '../models/teams.dart';

/// The facts that tell two accounts of one person apart.
class PersonFacts extends StatelessWidget {
  const PersonFacts({super.key, required this.person});

  final Person person;

  @override
  Widget build(BuildContext context) {
    final city = person.city;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(person.name, style: Theme.of(context).textTheme.titleMedium),
        Text('Member number ${person.token}'),
        if (city != null && city.isNotEmpty) Text(city),
        if (person.attends.isNotEmpty)
          Text('Attends: ${person.attends.join(', ')}'),
        if (person.teaches.isNotEmpty)
          Text('Teaches: ${person.teaches.join(', ')}'),
      ],
    );
  }
}
