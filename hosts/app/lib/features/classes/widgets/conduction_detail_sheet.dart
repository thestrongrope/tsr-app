import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/models.dart';
import '../providers/providers.dart';

/// Which students of a session the sheet lists.
enum AttendanceFilter { all, present, absent }

/// Opens the details of [session] with its students, starting on
/// [initialFilter]. [editClosed] says so on the sheet, for a teacher who could
/// have edited the record earlier.
Future<void> showConductionDetailSheet(
  BuildContext context, {
  required int classId,
  required ConductionSession session,
  AttendanceFilter initialFilter = AttendanceFilter.all,
  bool editClosed = false,
}) => _showSheet(
  context,
  _ConductionDetailSheet(
    classId: classId,
    session: session,
    initialFilter: initialFilter,
    editClosed: editClosed,
  ),
);

/// The same sheet for a caller that holds only the session's id: the session is
/// loaded first. It only shows the session, with no way to edit it.
Future<void> showConductionSessionSheet(
  BuildContext context, {
  required int classId,
  required int sessionId,
  AttendanceFilter initialFilter = AttendanceFilter.all,
}) => _showSheet(
  context,
  _LoadedDetailSheet(
    classId: classId,
    sessionId: sessionId,
    initialFilter: initialFilter,
  ),
);

Future<void> _showSheet(BuildContext context, Widget sheet) =>
    showModalBottomSheet(
      context: context,
      useRootNavigator: true,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (_) => sheet,
    );

class _LoadedDetailSheet extends ConsumerWidget {
  const _LoadedDetailSheet({
    required this.classId,
    required this.sessionId,
    required this.initialFilter,
  });

  final int classId;
  final int sessionId;
  final AttendanceFilter initialFilter;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final provider = conductionSessionProvider((
      classId: classId,
      sessionId: sessionId,
    ));
    final loaded = ref.watch(provider);
    final session = loaded.asData?.value.session;
    if (session != null) {
      return _ConductionDetailSheet(
        classId: classId,
        session: session.copyWith(editable: false),
        initialFilter: initialFilter,
      );
    }

    return Material(
      color: AppTheme.cardBackground,
      borderRadius: const BorderRadius.vertical(top: Radius.circular(24)),
      child: Padding(
        padding: withTabBarInset(context, const EdgeInsets.all(24)),
        child: loaded.isLoading
            ? const Center(heightFactor: 1, child: CircularProgressIndicator())
            : Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  const Text('The session could not be loaded.'),
                  const SizedBox(height: 12),
                  ElevatedButton(
                    onPressed: () => ref.invalidate(provider),
                    child: const Text('Try again'),
                  ),
                ],
              ),
      ),
    );
  }
}

/// Detailed bottom sheet showing session breakdown and student attendance + Quran recitation.
class _ConductionDetailSheet extends ConsumerStatefulWidget {
  final int classId;
  final ConductionSession session;
  final AttendanceFilter initialFilter;
  final bool editClosed;

  const _ConductionDetailSheet({
    required this.classId,
    required this.session,
    required this.initialFilter,
    this.editClosed = false,
  });

  @override
  ConsumerState<_ConductionDetailSheet> createState() =>
      _ConductionDetailSheetState();
}

class _ConductionDetailSheetState
    extends ConsumerState<_ConductionDetailSheet> {
  late AttendanceFilter _filter = widget.initialFilter;
  String _search = '';
  bool _showAttendance = true;

  @override
  Widget build(BuildContext context) {
    final session = widget.session;
    final dateFormatted = DateFormat(
      'EEEE, MMMM d, yyyy',
    ).format(session.conductedOn);

    return DraggableScrollableSheet(
      initialChildSize: 0.7,
      maxChildSize: 0.95,
      minChildSize: 0.45,
      builder: (context, scrollController) => Container(
        decoration: BoxDecoration(
          color: AppTheme.cardBackground,
          borderRadius: const BorderRadius.vertical(top: Radius.circular(24)),
        ),
        child: ListView(
          controller: scrollController,
          padding: withTabBarInset(
            context,
            const EdgeInsets.fromLTRB(20, 12, 20, 32),
          ),
          children: [
            // Drag handle
            Center(
              child: Container(
                width: 40,
                height: 4,
                margin: const EdgeInsets.only(bottom: 16),
                decoration: BoxDecoration(
                  color: Colors.grey.shade300,
                  borderRadius: BorderRadius.circular(2),
                ),
              ),
            ),

            // Header Title row
            Row(
              children: [
                Container(
                  padding: const EdgeInsets.all(10),
                  decoration: BoxDecoration(
                    color: session.conducted
                        ? AppTheme.successGreen.withValues(alpha: 0.1)
                        : AppTheme.warningOrange.withValues(alpha: 0.1),
                    borderRadius: BorderRadius.circular(AppTheme.radiusMD),
                  ),
                  child: Icon(
                    session.conducted
                        ? Icons.check_circle_rounded
                        : Icons.cancel_rounded,
                    color: session.conducted
                        ? AppTheme.successGreen
                        : AppTheme.warningOrange,
                    size: 24,
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        session.conducted
                            ? 'Class Conducted'
                            : 'Class Not Conducted',
                        style: Theme.of(context).textTheme.titleLarge?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        dateFormatted,
                        style: Theme.of(context).textTheme.bodyMedium?.copyWith(
                          color: AppTheme.mediumText,
                        ),
                      ),
                    ],
                  ),
                ),
                if (session.editable)
                  FilledButton.tonalIcon(
                    onPressed: () {
                      Navigator.pop(context);
                      context.push(
                        '/classes/${widget.classId}/conduction/${session.id}/edit',
                      );
                    },
                    icon: const Icon(Icons.edit_rounded, size: 16),
                    label: const Text('Edit'),
                    style: FilledButton.styleFrom(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 12,
                        vertical: 8,
                      ),
                    ),
                  ),
              ],
            ),

            const Divider(height: 28),

            if (widget.editClosed) ...[
              const Text('This record can no longer be edited.'),
              const SizedBox(height: 16),
            ],

            if (session.conducted) ...[
              // Summary cards: Duration, Attendance, Quran
              Row(
                children: [
                  Expanded(
                    child: _DetailTile(
                      icon: Icons.timer_outlined,
                      label: 'Duration',
                      value: session.durationFormatted,
                    ),
                  ),
                  if (session.attendance != null)
                    Expanded(
                      child: _DetailTile(
                        icon: Icons.people_outline_rounded,
                        label: 'Attendance',
                        value: '${session.attendance} students',
                      ),
                    ),
                  if (session.sessionKindLabel != null)
                    Expanded(
                      child: _DetailTile(
                        icon: Icons.place_outlined,
                        label: 'Session type',
                        value: session.sessionKindLabel!,
                      ),
                    ),
                ],
              ),
              const SizedBox(height: 12),

              // Quran recitation section of the class
              if (session.quranRecitationSurah != null) ...[
                _DetailTile(
                  icon: Icons.auto_stories_rounded,
                  label: 'Quran Class Lesson',
                  value: session.quranRecitationVerse != null
                      ? 'Surah #${session.quranRecitationSurah}, Ayah ${session.quranRecitationVerse}'
                      : 'Surah #${session.quranRecitationSurah}',
                ),
                const SizedBox(height: 12),
              ],

              // Subjects covered
              if (session.subjectTopics.isNotEmpty) ...[
                Text(
                  'Subjects Covered',
                  style: Theme.of(context).textTheme.titleSmall?.copyWith(
                    fontWeight: FontWeight.w600,
                    color: AppTheme.darkText,
                  ),
                ),
                const SizedBox(height: 8),
                Column(
                  children: session.subjectTopics.map((topic) {
                    return Container(
                      width: double.infinity,
                      margin: const EdgeInsets.only(bottom: 8),
                      padding: const EdgeInsets.symmetric(
                        horizontal: 12,
                        vertical: 8,
                      ),
                      decoration: BoxDecoration(
                        color: AppTheme.lightGreen,
                        borderRadius: BorderRadius.circular(AppTheme.radiusMD),
                        border: Border.all(
                          color: AppTheme.primaryGreen.withValues(alpha: 0.15),
                        ),
                      ),
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Container(
                            padding: const EdgeInsets.symmetric(
                              horizontal: 8,
                              vertical: 3,
                            ),
                            decoration: BoxDecoration(
                              color: AppTheme.primaryGreen,
                              borderRadius: BorderRadius.circular(
                                AppTheme.radiusSM,
                              ),
                            ),
                            child: Text(
                              topic.label,
                              style: const TextStyle(
                                color: Colors.white,
                                fontWeight: FontWeight.bold,
                                fontSize: 11,
                              ),
                            ),
                          ),
                          const SizedBox(width: 10),
                          Expanded(
                            child: Padding(
                              padding: const EdgeInsets.only(top: 2),
                              child: Text(
                                topic.topic != null && topic.topic!.isNotEmpty
                                    ? topic.topic!
                                    : 'Topic covered',
                                style: TextStyle(
                                  color: AppTheme.darkText,
                                  fontWeight: FontWeight.w500,
                                  fontSize: 13,
                                ),
                              ),
                            ),
                          ),
                        ],
                      ),
                    );
                  }).toList(),
                ),
                const SizedBox(height: 16),
              ],

              // Student Attendance & Quran Recitation Section
              _buildAttendanceSection(context),
            ] else ...[
              // Non-conduction reason
              if (session.nonConductionReason != null &&
                  session.nonConductionReason!.isNotEmpty) ...[
                Text(
                  'Reason for Cancellation / Non-conduction',
                  style: Theme.of(context).textTheme.titleSmall?.copyWith(
                    fontWeight: FontWeight.w600,
                    color: AppTheme.darkText,
                  ),
                ),
                const SizedBox(height: 8),
                Container(
                  padding: const EdgeInsets.all(16),
                  decoration: BoxDecoration(
                    color: AppTheme.warningOrange.withValues(alpha: 0.08),
                    borderRadius: BorderRadius.circular(AppTheme.radiusMD),
                    border: Border.all(
                      color: AppTheme.warningOrange.withValues(alpha: 0.25),
                    ),
                  ),
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Icon(
                        Icons.info_outline_rounded,
                        size: 20,
                        color: AppTheme.warningOrange,
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: Text(
                          session.nonConductionReason!,
                          style: Theme.of(context).textTheme.bodyMedium
                              ?.copyWith(color: AppTheme.darkText),
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ],
          ],
        ),
      ),
    );
  }

  Widget _buildAttendanceSection(BuildContext context) {
    final sessionDataAsync = ref.watch(
      conductionSessionProvider((
        classId: widget.classId,
        sessionId: widget.session.id,
      )),
    );

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        // Section Header with toggle
        InkWell(
          onTap: () => setState(() => _showAttendance = !_showAttendance),
          borderRadius: BorderRadius.circular(AppTheme.radiusMD),
          child: Padding(
            padding: const EdgeInsets.symmetric(vertical: 6),
            child: Row(
              children: [
                Icon(
                  Icons.menu_book_rounded,
                  size: 20,
                  color: AppTheme.primaryGreen,
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    'Student Attendance & Recitation',
                    style: Theme.of(context).textTheme.titleMedium?.copyWith(
                      fontWeight: FontWeight.bold,
                      color: AppTheme.darkText,
                    ),
                  ),
                ),
                Icon(
                  _showAttendance
                      ? Icons.keyboard_arrow_up_rounded
                      : Icons.keyboard_arrow_down_rounded,
                  color: AppTheme.mediumText,
                ),
              ],
            ),
          ),
        ),
        const SizedBox(height: 10),

        if (_showAttendance)
          sessionDataAsync.when(
            data: (editData) {
              final attendance = editData.attendance;
              if (attendance.isEmpty) {
                return Container(
                  padding: const EdgeInsets.all(16),
                  decoration: BoxDecoration(
                    color: Colors.grey.shade50,
                    borderRadius: BorderRadius.circular(AppTheme.radiusMD),
                  ),
                  child: Center(
                    child: Text(
                      'No individual student attendance records found',
                      style: Theme.of(context).textTheme.bodySmall?.copyWith(
                        color: AppTheme.mediumText,
                      ),
                    ),
                  ),
                );
              }

              final presentCount = attendance.where((s) => s.present).length;
              final absentCount = attendance.length - presentCount;

              // Filter list
              var filtered = attendance.where((s) {
                if (_filter == AttendanceFilter.present) return s.present;
                if (_filter == AttendanceFilter.absent) return !s.present;
                return true;
              }).toList();

              if (_search.isNotEmpty) {
                filtered = filtered
                    .where(
                      (s) =>
                          s.name.toLowerCase().contains(_search.toLowerCase()),
                    )
                    .toList();
              }

              return Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  // Filter Chips & Search
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      _FilterChip(
                        label: 'All (${attendance.length})',
                        selected: _filter == AttendanceFilter.all,
                        onTap: () =>
                            setState(() => _filter = AttendanceFilter.all),
                      ),
                      _FilterChip(
                        label: 'Present ($presentCount)',
                        selected: _filter == AttendanceFilter.present,
                        color: AppTheme.successGreen,
                        onTap: () =>
                            setState(() => _filter = AttendanceFilter.present),
                      ),
                      _FilterChip(
                        label: 'Absent ($absentCount)',
                        selected: _filter == AttendanceFilter.absent,
                        color: AppTheme.errorRed,
                        onTap: () =>
                            setState(() => _filter = AttendanceFilter.absent),
                      ),
                    ],
                  ),
                  const SizedBox(height: 10),

                  // Search input
                  TextField(
                    onChanged: (v) => setState(() => _search = v),
                    decoration: InputDecoration(
                      hintText: 'Search student name...',
                      prefixIcon: const Icon(Icons.search_rounded, size: 18),
                      filled: true,
                      fillColor: Colors.grey.shade50,
                      contentPadding: const EdgeInsets.symmetric(
                        horizontal: 12,
                        vertical: 8,
                      ),
                      border: OutlineInputBorder(
                        borderRadius: BorderRadius.circular(AppTheme.radiusMD),
                        borderSide: BorderSide(color: Colors.grey.shade200),
                      ),
                      enabledBorder: OutlineInputBorder(
                        borderRadius: BorderRadius.circular(AppTheme.radiusMD),
                        borderSide: BorderSide(color: Colors.grey.shade200),
                      ),
                    ),
                  ),
                  const SizedBox(height: 12),

                  // Student list
                  if (filtered.isEmpty)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 16),
                      child: Center(
                        child: Text(
                          'No students match the filter',
                          style: Theme.of(context).textTheme.bodySmall
                              ?.copyWith(color: AppTheme.mediumText),
                        ),
                      ),
                    )
                  else
                    ListView.separated(
                      shrinkWrap: true,
                      physics: const NeverScrollableScrollPhysics(),
                      itemCount: filtered.length,
                      separatorBuilder: (context, index) =>
                          const SizedBox(height: 8),
                      itemBuilder: (context, index) {
                        final student = filtered[index];
                        return _StudentAttendanceCard(student: student);
                      },
                    ),
                ],
              );
            },
            loading: () => const Padding(
              padding: EdgeInsets.symmetric(vertical: 24),
              child: Center(child: CircularProgressIndicator()),
            ),
            error: (err, _) => Container(
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: AppTheme.errorRed.withValues(alpha: 0.05),
                borderRadius: BorderRadius.circular(AppTheme.radiusMD),
              ),
              child: Text(
                'Could not load student attendance: ${userMessage(err)}',
                style: TextStyle(color: AppTheme.errorRed, fontSize: 12),
              ),
            ),
          ),
      ],
    );
  }
}

/// Filter chip for attendance filtering.
class _FilterChip extends StatelessWidget {
  final String label;
  final bool selected;
  final Color? color;
  final VoidCallback onTap;

  const _FilterChip({
    required this.label,
    required this.selected,
    this.color,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final activeColor = color ?? AppTheme.primaryGreen;
    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(20),
      child: AnimatedContainer(
        duration: const Duration(milliseconds: 150),
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
        decoration: BoxDecoration(
          color: selected
              ? activeColor.withValues(alpha: 0.12)
              : Colors.grey.shade100,
          borderRadius: BorderRadius.circular(20),
          border: Border.all(
            color: selected ? activeColor : Colors.grey.shade300,
            width: selected ? 1.5 : 1,
          ),
        ),
        child: Text(
          label,
          style: TextStyle(
            color: selected ? activeColor : AppTheme.mediumText,
            fontSize: 12,
            fontWeight: selected ? FontWeight.bold : FontWeight.w500,
          ),
        ),
      ),
    );
  }
}

/// Card showing individual student attendance and Quran para recitation.
class _StudentAttendanceCard extends StatelessWidget {
  final ConductionStudent student;

  const _StudentAttendanceCard({required this.student});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
      decoration: BoxDecoration(
        color: student.present ? Colors.white : Colors.grey.shade50,
        borderRadius: BorderRadius.circular(AppTheme.radiusMD),
        border: Border.all(
          color: student.present
              ? AppTheme.primaryGreen.withValues(alpha: 0.15)
              : Colors.grey.shade200,
        ),
      ),
      child: Row(
        children: [
          // Avatar circle
          CircleAvatar(
            radius: 16,
            backgroundColor: student.present
                ? AppTheme.successGreen.withValues(alpha: 0.15)
                : Colors.grey.shade200,
            child: Icon(
              student.present
                  ? Icons.person_rounded
                  : Icons.person_off_outlined,
              size: 18,
              color: student.present
                  ? AppTheme.successGreen
                  : Colors.grey.shade500,
            ),
          ),
          const SizedBox(width: 12),

          // Student Name + Extra badge
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Flexible(
                      child: Text(
                        student.name,
                        style: TextStyle(
                          fontWeight: FontWeight.w600,
                          fontSize: 14,
                          color: student.present
                              ? AppTheme.darkText
                              : AppTheme.mediumText,
                        ),
                        overflow: TextOverflow.ellipsis,
                      ),
                    ),
                    if (student.extra) ...[
                      const SizedBox(width: 6),
                      Container(
                        padding: const EdgeInsets.symmetric(
                          horizontal: 6,
                          vertical: 2,
                        ),
                        decoration: BoxDecoration(
                          color: const Color(0xFFEDE7F6),
                          borderRadius: BorderRadius.circular(4),
                        ),
                        child: const Text(
                          'Extra',
                          style: TextStyle(
                            fontSize: 10,
                            color: Color(0xFF673AB7),
                            fontWeight: FontWeight.w600,
                          ),
                        ),
                      ),
                    ],
                  ],
                ),
                const SizedBox(height: 2),
                Text(
                  student.present ? 'Present' : 'Absent',
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w500,
                    color: student.present
                        ? AppTheme.successGreen
                        : AppTheme.errorRed,
                  ),
                ),
              ],
            ),
          ),

          // Quran Recitation Badge
          if (student.present)
            // Capped, with a wrapping label, so large text does not overflow.
            Container(
              constraints: BoxConstraints(
                maxWidth: MediaQuery.sizeOf(context).width * 0.4,
              ),
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
              decoration: BoxDecoration(
                color: student.recitation > 0
                    ? const Color(0xFFFFF8E1)
                    : Colors.grey.shade100,
                borderRadius: BorderRadius.circular(AppTheme.radiusSM),
                border: Border.all(
                  color: student.recitation > 0
                      ? const Color(0xFFFFB300)
                      : Colors.grey.shade300,
                ),
              ),
              child: Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Icon(
                    Icons.auto_stories_rounded,
                    size: 14,
                    color: student.recitation > 0
                        ? const Color(0xFFE65100)
                        : Colors.grey.shade500,
                  ),
                  const SizedBox(width: 4),
                  Flexible(
                    child: Text(
                      student.recitation > 0
                          ? 'Para ${student.recitation}'
                          : 'No Recitation',
                      style: TextStyle(
                        fontSize: 11,
                        fontWeight: FontWeight.w600,
                        color: student.recitation > 0
                            ? const Color(0xFFE65100)
                            : Colors.grey.shade600,
                      ),
                    ),
                  ),
                ],
              ),
            )
          else
            const Text('—', style: TextStyle(color: Colors.grey, fontSize: 14)),
        ],
      ),
    );
  }
}

/// Tile for detail bottom sheet.
class _DetailTile extends StatelessWidget {
  final IconData icon;
  final String label;
  final String value;

  const _DetailTile({
    required this.icon,
    required this.label,
    required this.value,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(12),
      margin: const EdgeInsets.only(right: 8),
      decoration: BoxDecoration(
        color: AppTheme.lightGreen,
        borderRadius: BorderRadius.circular(AppTheme.radiusMD),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(icon, size: 16, color: AppTheme.primaryGreen),
              const SizedBox(width: 6),
              Flexible(
                child: Text(
                  label,
                  style: Theme.of(
                    context,
                  ).textTheme.labelSmall?.copyWith(color: AppTheme.mediumText),
                ),
              ),
            ],
          ),
          const SizedBox(height: 4),
          Text(
            value,
            style: Theme.of(context).textTheme.titleSmall?.copyWith(
              fontWeight: FontWeight.w600,
              color: AppTheme.darkText,
            ),
          ),
        ],
      ),
    );
  }
}
