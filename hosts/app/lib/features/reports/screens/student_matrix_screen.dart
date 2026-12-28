import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/layout/table_scroll.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/student_matrix.dart';
import '../providers/reports_provider.dart';
import '../widgets/figure_link.dart';

const _periods = [3, 6, 12];

Color _bandColour(MatrixBand band) => switch (band) {
  MatrixBand.red => const Color(0xFFFFCDD2),
  MatrixBand.amber => const Color(0xFFFFE0B2),
  MatrixBand.green => const Color(0xFFC8E6C9),
};

/// The student matrix (#1194): every student of the Abuzar and Salman classes
/// the user may see, with attendance, MCQ and teaching figures over the last
/// 3, 6 or 12 months. The server decides which students those are. With [own],
/// "My students' progress": only the classes the member teaches.
class StudentMatrixScreen extends ConsumerStatefulWidget {
  const StudentMatrixScreen({super.key, this.own = false});

  factory StudentMatrixScreen.fromRoute(GoRouterState state) =>
      StudentMatrixScreen(own: state.uri.queryParameters['students'] == 'own');

  final bool own;

  @override
  ConsumerState<StudentMatrixScreen> createState() =>
      _StudentMatrixScreenState();
}

class _StudentMatrixScreenState extends ConsumerState<StudentMatrixScreen> {
  int _months = 12;
  MatrixSort _sort = MatrixSort.name;
  bool _sharing = false;

  StudentMatrixQuery get _query => (months: _months, own: widget.own);

  /// Shares the report for the months on screen; the server builds the file
  /// from the same figures, and a failure sends nothing.
  Future<void> _share(ReportFormat format) async {
    setState(() => _sharing = true);
    try {
      await ref.read(shareStudentMatrixProvider)(_query, format);
    } catch (_) {
      if (mounted) {
        AppSnackBar.showError(
          context,
          message: 'The file could not be prepared. Please try again.',
        );
      }
    } finally {
      if (mounted) setState(() => _sharing = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final report = ref.watch(studentMatrixProvider(_query));

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: Text(widget.own ? "My students' progress" : 'Student matrix'),
        actions: [
          if (report.asData != null)
            PopupMenuButton<ReportFormat>(
              tooltip: 'Share',
              icon: const Icon(Icons.ios_share),
              enabled: !_sharing,
              onSelected: _share,
              itemBuilder: (_) => const [
                PopupMenuItem(
                  value: ReportFormat.xlsx,
                  child: Text('Share as Excel'),
                ),
                PopupMenuItem(
                  value: ReportFormat.pdf,
                  child: Text('Share as PDF'),
                ),
              ],
            ),
        ],
      ),
      body: ListView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        children: [
          SegmentedButton<int>(
            segments: [
              for (final m in _periods)
                ButtonSegment(value: m, label: Text('$m months')),
            ],
            selected: {_months},
            onSelectionChanged: (choice) =>
                setState(() => _months = choice.first),
          ),
          const SizedBox(height: 12),
          DropdownButtonFormField<MatrixSort>(
            initialValue: _sort,
            decoration: const InputDecoration(labelText: 'Sort by'),
            items: [
              for (final s in MatrixSort.values)
                DropdownMenuItem(value: s, child: Text(s.label)),
            ],
            onChanged: (value) {
              if (value != null) setState(() => _sort = value);
            },
          ),
          const SizedBox(height: 12),
          ...report.when(
            loading: () => [
              const Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: CircularProgressIndicator()),
              ),
            ],
            error: (_, _) => [
              const Text('The report could not be loaded.'),
              const SizedBox(height: 12),
              Align(
                alignment: Alignment.centerLeft,
                child: ElevatedButton(
                  onPressed: () =>
                      ref.invalidate(studentMatrixProvider(_query)),
                  child: const Text('Try again'),
                ),
              ),
            ],
            data: _body,
          ),
        ],
      ),
    );
  }

  List<Widget> _body(StudentMatrix data) {
    return [
      Text('${data.from} to ${data.to}'),
      const SizedBox(height: 8),
      const _Legend(),
      const SizedBox(height: 12),
      if (data.rows.isEmpty)
        const Text('There are no classes to show.')
      else
        TableScroll(
          child: DataTable(
            columns: const [
              DataColumn(label: Text('Token')),
              DataColumn(label: Text('Name')),
              DataColumn(label: Text('Level')),
              DataColumn(label: Text('Class')),
              DataColumn(label: Text('Teacher')),
              DataColumn(label: Text('Attendance')),
              DataColumn(label: Text('MCQs attempted')),
              DataColumn(label: Text('MCQ score')),
              DataColumn(label: Text('Teaches')),
              DataColumn(label: Text('Conduction')),
            ],
            rows: [
              for (final r in sortMatrixRows(data.rows, _sort))
                DataRow(
                  cells: [
                    DataCell(Text(r.token)),
                    DataCell(
                      FigureLink(
                        r.name,
                        onTap: _opens(data, r, 'sessions', hasRows: true),
                        minHeight: 40,
                      ),
                    ),
                    DataCell(Text(r.level)),
                    DataCell(Text(r.className)),
                    DataCell(Text(r.teacher)),
                    _percentCell(
                      r.attendance,
                      onTap: _opens(
                        data,
                        r,
                        'present',
                        hasRows: (r.attendance ?? 0) > 0,
                      ),
                    ),
                    _percentCell(
                      r.mcqAttempted,
                      onTap: _opens(
                        data,
                        r,
                        'answered',
                        hasRows: (r.mcqAttempted ?? 0) > 0,
                      ),
                    ),
                    // A score of 0 still has its MCQs behind it.
                    _percentCell(
                      r.mcqScore,
                      onTap: _opens(
                        data,
                        r,
                        'mcqs',
                        hasRows: r.mcqScore != null,
                      ),
                    ),
                    DataCell(Text(r.teaches ?? '')),
                    _percentCell(
                      r.conduction,
                      onTap: _opens(
                        data,
                        r,
                        'held',
                        hasRows: (r.conduction ?? 0) > 0 && r.conductionOpens,
                      ),
                    ),
                  ],
                ),
            ],
          ),
        ),
    ];
  }

  /// Opens the student's rows with [show] chosen, over the report's own days;
  /// null, so the figure is plain, when it counts no rows or the server named
  /// no class.
  VoidCallback? _opens(
    StudentMatrix data,
    StudentMatrixRow row,
    String show, {
    required bool hasRows,
  }) {
    final classId = row.classId;
    if (classId == null || !hasRows) return null;
    return () => context.push(
      AppRoutes.studentRowsPath(
        AppRoutes.adminStudentMatrix,
        row.token,
        classId,
        {
          if (widget.own) 'students': 'own',
          'from': data.from,
          'to': data.to,
          'show': show,
        },
      ),
    );
  }

  /// A blank cell for a figure that is null: it has no colour either.
  DataCell _percentCell(int? value, {required VoidCallback? onTap}) {
    final band = matrixBand(value);
    return DataCell(
      Container(
        color: band == null ? null : _bandColour(band),
        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
        child: FigureLink(
          value == null ? '' : '$value%',
          onTap: onTap,
          // The row is 48 high, less the padding around the figure.
          minHeight: 40,
        ),
      ),
    );
  }
}

class _Legend extends StatelessWidget {
  const _Legend();

  @override
  Widget build(BuildContext context) {
    Widget item(MatrixBand band, String label) => Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Container(width: 16, height: 16, color: _bandColour(band)),
        const SizedBox(width: 4),
        Text(label),
      ],
    );

    return Wrap(
      spacing: 16,
      runSpacing: 4,
      children: [
        item(MatrixBand.red, 'Below 50%'),
        item(MatrixBand.amber, '50% to 79%'),
        item(MatrixBand.green, '80% and above'),
      ],
    );
  }
}
