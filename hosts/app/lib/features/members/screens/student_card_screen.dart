import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/network/api_client.dart';
import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_classes.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/api_datetime.dart';
import '../../classes/utils/birth_year.dart';
import '../../parent/providers/parent_provider.dart';
import '../../parent/widgets/add_parent_dialog.dart';
import '../models/entity_cards.dart';
import '../providers/members_provider.dart';

/// A student (#557): who they are and the classes they are in that you may see,
/// each opening that class. The server answers 404 for a person that does not
/// exist and for one the viewer may not see, and this says so without saying
/// which. No contact details (#316).
class StudentCardScreen extends ConsumerWidget {
  const StudentCardScreen({super.key, required this.token});

  final int token;

  /// The student's rows in [cls], by the source the server named, over the last
  /// 365 days: the matrix's own period, asked for on the performance report,
  /// whose 30 days can hold no session. Null when there is nothing to open.
  String? _rowsPath(StudentCardClass cls) => switch (cls.rows) {
    'own' => AppRoutes.studentRowsPath(
      AppRoutes.adminStudentMatrix,
      '$token',
      cls.id,
      {'students': 'own'},
    ),
    'report' => AppRoutes.studentRowsPath(
      AppRoutes.adminStudentPerformance,
      '$token',
      cls.id,
      {
        if (cls.gender != null) 'gender': '${cls.gender}',
        'from': isoDay(
          DateTime.now().toUtc().subtract(const Duration(days: 365)),
        ),
      },
    ),
    _ => null,
  };

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final card = ref.watch(studentCardProvider(token));
    final capabilities = ref.watch(capabilitiesProvider);
    final canAddParent = capabilities.canAddParents;
    final canAddParentByToken = capabilities.canAddParentByToken;

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: Text(card.value?.name ?? 'Student')),
      body: card.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (e, _) => _CardError(
          notFound: e is ApiException && e.statusCode == 404,
          onRetry: () => ref.invalidate(studentCardProvider(token)),
        ),
        data: (c) => ListView(
          padding: const EdgeInsets.all(16),
          children: [
            Text(c.name, style: Theme.of(context).textTheme.titleLarge),
            Text(
              c.gender == 1
                  ? 'Gents'
                  : c.gender == 2
                  ? 'Ladies'
                  : '',
            ),
            if (c.birthYearSent)
              Text(
                c.birthYear == null
                    ? 'Year of birth not recorded'
                    : bornText(c.birthYear!, latestBirthYear(DateTime.now())),
              ),
            if (canAddParent) ...[
              const SizedBox(height: 12),
              OutlinedButton.icon(
                key: const Key('add-parent-button'),
                icon: const Icon(Icons.person_add_outlined),
                label: const Text('Add parent'),
                onPressed: () async {
                  final added = await showDialog<bool>(
                    context: context,
                    builder: (_) => AddParentDialog(
                      childToken: token,
                      childName: c.name,
                      allowDirectTokenEntry: canAddParentByToken,
                    ),
                  );
                  if (added == true && context.mounted) {
                    ref.invalidate(childrenProvider);
                    ScaffoldMessenger.of(context).showSnackBar(
                      const SnackBar(
                        content: Text('Parent linked successfully'),
                      ),
                    );
                  }
                },
              ),
            ],
            const SizedBox(height: 16),
            Text('Classes', style: Theme.of(context).textTheme.titleMedium),
            for (final cls in c.classes)
              Card(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    ListTile(
                      title: Text(cls.code),
                      subtitle: Text(cls.level),
                      trailing: const Icon(Icons.chevron_right),
                      // The card is outside the tab shell and the class screen
                      // is inside it, so go rather than push; see isOutsideTabs.
                      onTap: () => context.go(
                        AppRoutes.classDashboardDetail.replaceFirst(
                          ':classId',
                          '${cls.id}',
                        ),
                      ),
                    ),
                    if (_rowsPath(cls) case final path?)
                      TextButton.icon(
                        icon: const Icon(Icons.fact_check_outlined),
                        label: const Text('Sessions and MCQs'),
                        onPressed: () => context.go(path),
                      ),
                  ],
                ),
              ),
          ],
        ),
      ),
    );
  }
}

/// The 404 and the failure, shared by both cards.
class _CardError extends StatelessWidget {
  const _CardError({required this.notFound, required this.onRetry});

  final bool notFound;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            notFound
                ? 'This person could not be found.'
                : 'The card could not be loaded.',
          ),
          if (!notFound) ...[
            const SizedBox(height: 12),
            ElevatedButton(onPressed: onRetry, child: const Text('Try again')),
          ],
        ],
      ),
    );
  }
}
