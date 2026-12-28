import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../providers/saved_reports_provider.dart';
import '../widgets/saved_failure.dart';
import '../widgets/saved_table.dart';

/// What the address asks for; null when it does not say enough.
SavedRowsQuery? savedRowsQueryOf(GoRouterState state) {
  final key = state.pathParameters['key'];
  final id = int.tryParse(state.pathParameters['id'] ?? '');
  final figure = state.uri.queryParameters['figure'];
  final gender = int.tryParse(state.uri.queryParameters['gender'] ?? '');
  final asked = state.uri.queryParameters;
  if (key == null || id == null || figure == null || gender == null) {
    return null;
  }
  return (
    reportKey: key,
    id: id,
    figure: figure,
    gender: gender,
    level: asked['level'],
    search: asked['search'],
    country: asked['country'],
    city: asked['city'],
    from: asked['from'],
    to: asked['to'],
  );
}

/// The rows behind one figure of a saved report.
class SavedReportRowsScreen extends ConsumerWidget {
  const SavedReportRowsScreen({super.key, required this.query});

  final SavedRowsQuery query;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final rows = ref.watch(savedReportRowsProvider(query));

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: Text(rows.asData?.value.title ?? 'Report')),
      body: SingleChildScrollView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        child: rows.when(
          loading: () => const Padding(
            padding: EdgeInsets.all(24),
            child: Center(child: CircularProgressIndicator()),
          ),
          error: (error, _) => SavedFailure(
            error: error,
            fallback: 'The rows could not be loaded.',
            onRetry: () => ref.invalidate(savedReportRowsProvider(query)),
          ),
          data: (data) => Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(data.figure, style: Theme.of(context).textTheme.titleMedium),
              const SizedBox(height: 12),
              if (data.rows.isEmpty)
                const Text('There is nothing to show.')
              else
                SavedTable(columns: data.columns, rows: data.rows),
            ],
          ),
        ),
      ),
    );
  }
}
