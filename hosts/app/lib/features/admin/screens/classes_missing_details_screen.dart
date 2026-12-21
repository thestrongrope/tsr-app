import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/missing_details.dart';
import '../providers/missing_details_provider.dart';

/// The active classes that lack a start date, language or city (issue 389), each
/// with what it lacks. A row opens the class's manage screen, where the details
/// are edited.
class ClassesMissingDetailsScreen extends ConsumerWidget {
  const ClassesMissingDetailsScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(missingDetailsProvider);

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Classes with missing details')),
      body: ListView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        children: data.when(
          loading: () => const [
            Padding(
              padding: EdgeInsets.all(24),
              child: Center(child: CircularProgressIndicator()),
            ),
          ],
          error: (_, _) => [
            const Text('The classes could not be loaded.'),
            const SizedBox(height: 12),
            Align(
              alignment: Alignment.centerLeft,
              child: ElevatedButton(
                onPressed: () => ref.invalidate(missingDetailsProvider),
                child: const Text('Try again'),
              ),
            ),
          ],
          data: (classes) => _rows(context, classes),
        ),
      ),
    );
  }

  List<Widget> _rows(BuildContext context, List<MissingDetailsClass> classes) {
    if (classes.isEmpty) {
      return const [Text('Every class has its start date, language and city.')];
    }
    final muted = Theme.of(
      context,
    ).textTheme.bodySmall?.copyWith(color: AppTheme.mediumText);

    return [
      Text('${classes.length} with a missing detail'),
      const SizedBox(height: 8),
      for (final c in classes)
        Card(
          key: ValueKey('missing-details-class-${c.id}'),
          margin: const EdgeInsets.only(bottom: 8),
          child: InkWell(
            onTap: () => context.push('/classes/${c.id}/manage'),
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    '${c.code} · ${c.name}',
                    style: Theme.of(context).textTheme.titleSmall?.copyWith(
                      fontWeight: FontWeight.bold,
                    ),
                  ),
                  if (c.summary.isNotEmpty) Text(c.summary, style: muted),
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 8,
                    runSpacing: 4,
                    children: [
                      for (final m in c.missing)
                        Chip(
                          label: Text(
                            'No ${missingDetailLabel(m).toLowerCase()}',
                          ),
                          visualDensity: VisualDensity.compact,
                        ),
                    ],
                  ),
                ],
              ),
            ),
          ),
        ),
    ];
  }
}
