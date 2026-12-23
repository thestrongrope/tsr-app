import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/services/form_draft_store.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/unfinished_draft_card.dart';
import '../models/models.dart';
import '../widgets/class_loading_skeleton.dart';
import '../widgets/conduction_detail_sheet.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../providers/providers.dart';
import '../services/conduction_queue_store.dart';
import '../../../core/widgets/tab_bar_inset.dart';

/// Screen showing paginated conduction records for a class.
///
/// Accessible to teachers and class admins. Shows a list of past sessions
/// with a FAB to add new conduction records.
class ConductionListScreen extends ConsumerWidget {
  final int classId;

  const ConductionListScreen({super.key, required this.classId});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final sessionsAsync = ref.watch(conductionSessionsProvider(classId));

    return Scaffold(
      appBar: AppBar(title: const Text('Class Conduction')),
      body: ContentWidthCap(
        child: Column(
          children: [
            _UnsentRecords(classId: classId),
            _UnfinishedRecords(
              classId: classId,
              access: draftAccessFor(
                loaded: sessionsAsync.hasValue,
                error: sessionsAsync.error,
              ),
            ),
            Expanded(
              child: sessionsAsync.when(
                data: (data) =>
                    _ConductionListBody(classId: classId, data: data),
                loading: () => const ClassLoadingSkeleton(),
                error: (error, _) => AppErrorView(
                  error: error,
                  onRetry: () =>
                      ref.invalidate(conductionSessionsProvider(classId)),
                ),
              ),
            ),
          ],
        ),
      ),
      floatingActionButton: TabBarFabLift(
        child: FloatingActionButton.extended(
          onPressed: () {
            context.push('/classes/$classId/conduction/add');
          },
          backgroundColor: AppTheme.primaryGreen,
          foregroundColor: Colors.white,
          icon: const Icon(Icons.add_rounded),
          label: const Text('Add Record'),
        ),
      ),
    );
  }
}

/// C-forms the teacher started and left (new or being edited), offered to
/// continue. Shown once the class's records have loaded, so a class the member
/// can no longer reach never offers one.
class _UnfinishedRecords extends StatelessWidget {
  const _UnfinishedRecords({required this.classId, required this.access});

  final int classId;
  final DraftAccess access;

  @override
  Widget build(BuildContext context) {
    final base = '/classes/$classId/conduction';
    return UnfinishedDraftCards(
      kind: FormDraftKind.cform,
      recordPrefix: 'class:$classId:',
      access: access,
      describe: (draft) => draft.recordId.endsWith(':new')
          ? 'Unfinished C-form'
          : 'Unfinished edit of a C-form',
      onContinue: (draft) {
        final sessionId = draft.recordId.split(':session:').last;
        context.push(
          draft.recordId.endsWith(':new')
              ? '$base/add'
              : '$base/$sessionId/edit',
        );
      },
    );
  }
}

/// Records saved on this device that the server has not accepted yet: waiting
/// to be sent, or refused with the reason and a way to retry or drop them.
class _UnsentRecords extends ConsumerWidget {
  const _UnsentRecords({required this.classId});

  final int classId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final unsent = ref
        .watch(conductionQueueProvider)
        .where((i) => i.classId == classId)
        .toList();
    if (unsent.isEmpty) return const SizedBox.shrink();

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 16, 16, 0),
      child: Column(
        children: [for (final item in unsent) _UnsentRecordCard(item: item)],
      ),
    );
  }
}

class _UnsentRecordCard extends ConsumerWidget {
  const _UnsentRecordCard({required this.item});

  final QueuedConduction item;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final queue = ref.read(conductionQueueProvider.notifier);
    final date = DateFormat(
      'EEE, d MMM y',
    ).format(DateTime.parse(item.conductedOn));
    final color = item.failed ? AppTheme.errorRed : AppTheme.warningOrange;

    return Card(
      margin: const EdgeInsets.only(bottom: 8),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Icon(
                  item.failed ? Icons.error_outline : Icons.schedule_send,
                  color: color,
                  size: 20,
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    item.failed ? '$date: not sent' : '$date: waiting to send',
                    style: const TextStyle(fontWeight: FontWeight.w600),
                  ),
                ),
              ],
            ),
            if (item.failed) ...[
              const SizedBox(height: 4),
              Text(item.error!, style: TextStyle(color: color)),
            ],
            Align(
              alignment: Alignment.centerRight,
              child: Wrap(
                children: [
                  if (item.failed)
                    TextButton(
                      onPressed: () => queue.retry(item.key),
                      child: const Text('Try again'),
                    ),
                  TextButton(
                    onPressed: () => queue.discard(item.key),
                    child: const Text('Discard'),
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

class _ConductionListBody extends StatelessWidget {
  final int classId;
  final ConductionListResponse data;

  const _ConductionListBody({required this.classId, required this.data});

  @override
  Widget build(BuildContext context) {
    return RefreshIndicator(
      onRefresh: () async {
        // Trigger a refresh by invalidating the provider
        // This is handled by the parent Consumer
      },
      child: SingleChildScrollView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            // Class info header
            if (data.classInfo != null) _buildClassHeader(context),
            const SizedBox(height: 20),

            // Summary row
            _buildSummaryRow(context),
            const SizedBox(height: 20),

            // Sessions list
            if (data.sessions.isEmpty)
              _buildEmptyState(context)
            else
              ...data.sessions.map(
                (session) =>
                    _ConductionSessionCard(session: session, classId: classId),
              ),

            // Bottom spacing for FAB
            const SizedBox(height: 80),
          ],
        ),
      ),
    );
  }

  Widget _buildClassHeader(BuildContext context) {
    final classInfo = data.classInfo!;
    return Container(
      padding: const EdgeInsets.all(18),
      decoration: BoxDecoration(
        gradient: LinearGradient(
          colors: [AppTheme.primaryGreen, AppTheme.secondaryGreen],
          begin: Alignment.topLeft,
          end: Alignment.bottomRight,
        ),
        borderRadius: BorderRadius.circular(AppTheme.radius2XL),
        boxShadow: [
          BoxShadow(
            color: AppTheme.primaryGreen.withValues(alpha: 0.3),
            blurRadius: 16,
            offset: const Offset(0, 6),
          ),
        ],
      ),
      child: Row(
        children: [
          Container(
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              color: Colors.white.withValues(alpha: 0.2),
              borderRadius: BorderRadius.circular(AppTheme.radiusLG),
            ),
            child: const Icon(
              Icons.school_rounded,
              color: Colors.white,
              size: 30,
            ),
          ),
          const SizedBox(width: 16),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  classInfo.code,
                  style: TextStyle(
                    color: Colors.white.withValues(alpha: 0.8),
                    fontWeight: FontWeight.w600,
                    fontSize: 13,
                    letterSpacing: 0.5,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  classInfo.levelName ?? 'Level ${classInfo.level}',
                  style: const TextStyle(
                    color: Colors.white,
                    fontWeight: FontWeight.bold,
                    fontSize: 18,
                  ),
                ),
                if (classInfo.teacherName != null) ...[
                  const SizedBox(height: 6),
                  Row(
                    children: [
                      Icon(
                        Icons.person_outline_rounded,
                        color: Colors.white.withValues(alpha: 0.8),
                        size: 15,
                      ),
                      const SizedBox(width: 4),
                      Expanded(
                        child: Text(
                          classInfo.teacherName!,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(
                            color: Colors.white.withValues(alpha: 0.8),
                            fontSize: 13,
                          ),
                        ),
                      ),
                    ],
                  ),
                ],
              ],
            ),
          ),
          Column(
            children: [
              Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: 12,
                  vertical: 6,
                ),
                decoration: BoxDecoration(
                  color: Colors.white.withValues(alpha: 0.2),
                  borderRadius: BorderRadius.circular(20),
                ),
                child: Text(
                  '${classInfo.totalStudents}',
                  style: const TextStyle(
                    color: Colors.white,
                    fontWeight: FontWeight.bold,
                    fontSize: 16,
                  ),
                ),
              ),
              const SizedBox(height: 4),
              Text(
                'Students',
                style: TextStyle(
                  color: Colors.white.withValues(alpha: 0.7),
                  fontSize: 11,
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }

  Widget _buildSummaryRow(BuildContext context) {
    final conducted = data.sessions.where((s) => s.conducted).length;
    final notConducted = data.sessions.where((s) => !s.conducted).length;

    return Row(
      children: [
        Expanded(
          child: _SummaryChip(
            label: 'Total',
            value: '${data.totalRecords}',
            icon: Icons.list_alt_rounded,
            color: AppTheme.primaryGreen,
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: _SummaryChip(
            label: 'Conducted',
            value: '$conducted',
            icon: Icons.check_circle_rounded,
            color: AppTheme.successGreen,
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: _SummaryChip(
            label: 'Missed',
            value: '$notConducted',
            icon: Icons.cancel_rounded,
            color: AppTheme.warningOrange,
          ),
        ),
      ],
    );
  }

  Widget _buildEmptyState(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 48),
        child: Column(
          children: [
            Container(
              padding: const EdgeInsets.all(20),
              decoration: BoxDecoration(
                color: AppTheme.lightGreen,
                shape: BoxShape.circle,
              ),
              child: Icon(
                Icons.event_note_rounded,
                size: 48,
                color: AppTheme.primaryGreen.withValues(alpha: 0.5),
              ),
            ),
            const SizedBox(height: 16),
            Text(
              'No conduction records yet',
              style: Theme.of(context).textTheme.titleLarge,
            ),
            const SizedBox(height: 8),
            Text(
              'Tap the button below to add your first record',
              style: Theme.of(context).textTheme.bodyMedium,
              textAlign: TextAlign.center,
            ),
          ],
        ),
      ),
    );
  }
}

/// A single conduction session card in the list.
class _ConductionSessionCard extends StatelessWidget {
  final ConductionSession session;
  final int classId;

  const _ConductionSessionCard({required this.session, required this.classId});

  @override
  Widget build(BuildContext context) {
    final dateFormatted = DateFormat(
      'EEE, MMM d, yyyy',
    ).format(session.conductedOn);

    return Container(
      margin: const EdgeInsets.only(bottom: 12),
      decoration: BoxDecoration(
        color: AppTheme.cardBackground,
        borderRadius: BorderRadius.circular(AppTheme.radiusLG),
        border: Border.all(
          color: session.conducted
              ? AppTheme.successGreen.withValues(alpha: 0.15)
              : AppTheme.warningOrange.withValues(alpha: 0.15),
        ),
        boxShadow: [
          BoxShadow(
            color: Colors.black.withValues(alpha: 0.03),
            blurRadius: 8,
            offset: const Offset(0, 2),
          ),
        ],
      ),
      child: Material(
        color: Colors.transparent,
        child: InkWell(
          borderRadius: BorderRadius.circular(AppTheme.radiusLG),
          onTap: () {
            if (session.editable) {
              context.push('/classes/$classId/conduction/${session.id}/edit');
            } else {
              showConductionDetailSheet(
                context,
                classId: classId,
                session: session,
              );
            }
          },
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                // Top row: date + status
                Row(
                  children: [
                    // Date
                    Expanded(
                      child: Row(
                        children: [
                          Container(
                            padding: const EdgeInsets.all(8),
                            decoration: BoxDecoration(
                              color: session.conducted
                                  ? AppTheme.successGreen.withValues(alpha: 0.1)
                                  : AppTheme.warningOrange.withValues(
                                      alpha: 0.1,
                                    ),
                              borderRadius: BorderRadius.circular(
                                AppTheme.radiusSM,
                              ),
                            ),
                            child: Icon(
                              Icons.calendar_today_rounded,
                              size: 16,
                              color: session.conducted
                                  ? AppTheme.successGreen
                                  : AppTheme.warningOrange,
                            ),
                          ),
                          const SizedBox(width: 10),
                          Expanded(
                            child: Text(
                              dateFormatted,
                              style: Theme.of(context).textTheme.titleMedium
                                  ?.copyWith(
                                    fontWeight: FontWeight.w600,
                                    color: AppTheme.darkText,
                                  ),
                            ),
                          ),
                        ],
                      ),
                    ),

                    // Status chip
                    Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 10,
                        vertical: 5,
                      ),
                      decoration: BoxDecoration(
                        color: session.conducted
                            ? AppTheme.successGreen.withValues(alpha: 0.1)
                            : AppTheme.warningOrange.withValues(alpha: 0.1),
                        borderRadius: BorderRadius.circular(20),
                      ),
                      child: Text(
                        session.conducted ? 'Conducted' : 'Not Conducted',
                        style: TextStyle(
                          color: session.conducted
                              ? AppTheme.successGreen
                              : AppTheme.warningOrange,
                          fontWeight: FontWeight.w600,
                          fontSize: 12,
                        ),
                      ),
                    ),
                  ],
                ),

                if (session.conducted) ...[
                  const Divider(height: 24),

                  // Details row
                  Row(
                    children: [
                      // Duration
                      _DetailItem(
                        icon: Icons.timer_outlined,
                        label: session.durationFormatted,
                      ),
                      const SizedBox(width: 16),

                      // Attendance
                      if (session.attendance != null)
                        _DetailItem(
                          icon: Icons.people_outline_rounded,
                          label: '${session.attendance} present',
                        ),

                      // In person or online
                      if (session.sessionKindLabel != null) ...[
                        const SizedBox(width: 16),
                        _DetailItem(
                          key: const ValueKey('session-kind-label'),
                          icon: Icons.place_outlined,
                          label: session.sessionKindLabel!,
                        ),
                      ],
                    ],
                  ),

                  // Subjects covered
                  if (session.subjectTopics.isNotEmpty) ...[
                    const SizedBox(height: 12),
                    Wrap(
                      spacing: 6,
                      runSpacing: 6,
                      children: session.subjectTopics.map((topic) {
                        return Container(
                          constraints: BoxConstraints(
                            maxWidth: MediaQuery.of(context).size.width - 80,
                          ),
                          padding: const EdgeInsets.symmetric(
                            horizontal: 10,
                            vertical: 5,
                          ),
                          decoration: BoxDecoration(
                            color: AppTheme.lightGreen,
                            borderRadius: BorderRadius.circular(20),
                          ),
                          child: Text(
                            topic.topic != null && topic.topic!.isNotEmpty
                                ? '${topic.label}: ${topic.topic}'
                                : topic.label,
                            style: TextStyle(
                              color: AppTheme.primaryGreen,
                              fontWeight: FontWeight.w500,
                              fontSize: 12,
                            ),
                            maxLines: 2,
                            overflow: TextOverflow.ellipsis,
                          ),
                        );
                      }).toList(),
                    ),
                  ],
                ] else if (session.nonConductionReason != null &&
                    session.nonConductionReason!.isNotEmpty) ...[
                  const SizedBox(height: 10),
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Icon(
                        Icons.info_outline_rounded,
                        size: 16,
                        color: AppTheme.warningOrange,
                      ),
                      const SizedBox(width: 6),
                      Expanded(
                        child: Text(
                          session.nonConductionReason!,
                          style: Theme.of(context).textTheme.bodySmall
                              ?.copyWith(
                                color: AppTheme.mediumText,
                                fontStyle: FontStyle.italic,
                              ),
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                    ],
                  ),
                ],

                // Tap indicator
                const SizedBox(height: 10),
                Row(
                  mainAxisAlignment: MainAxisAlignment.end,
                  children: [
                    Icon(
                      session.editable
                          ? Icons.edit_rounded
                          : Icons.visibility_rounded,
                      size: 14,
                      color: session.editable
                          ? AppTheme.primaryGreen.withValues(alpha: 0.6)
                          : AppTheme.mediumText.withValues(alpha: 0.5),
                    ),
                    const SizedBox(width: 4),
                    Text(
                      session.editable ? 'Tap to edit' : 'Tap for details',
                      style: TextStyle(
                        color: session.editable
                            ? AppTheme.primaryGreen.withValues(alpha: 0.6)
                            : AppTheme.mediumText.withValues(alpha: 0.5),
                        fontSize: 12,
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _DetailItem extends StatelessWidget {
  final IconData icon;
  final String label;

  const _DetailItem({super.key, required this.icon, required this.label});

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icon, size: 16, color: AppTheme.mediumText),
        const SizedBox(width: 4),
        Text(
          label,
          style: Theme.of(context).textTheme.bodySmall?.copyWith(
            color: AppTheme.mediumText,
            fontWeight: FontWeight.w500,
          ),
        ),
      ],
    );
  }
}

class _SummaryChip extends StatelessWidget {
  final String label;
  final String value;
  final IconData icon;
  final Color color;

  const _SummaryChip({
    required this.label,
    required this.value,
    required this.icon,
    required this.color,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(vertical: 14, horizontal: 12),
      decoration: BoxDecoration(
        color: AppTheme.cardBackground,
        borderRadius: BorderRadius.circular(AppTheme.radiusMD),
        boxShadow: [
          BoxShadow(
            color: Colors.black.withValues(alpha: 0.04),
            blurRadius: 6,
            offset: const Offset(0, 2),
          ),
        ],
      ),
      child: Column(
        children: [
          Icon(icon, color: color, size: 22),
          const SizedBox(height: 6),
          Text(
            value,
            style: Theme.of(context).textTheme.headlineSmall?.copyWith(
              fontWeight: FontWeight.bold,
              color: color,
            ),
          ),
          const SizedBox(height: 2),
          Text(
            label,
            style: Theme.of(
              context,
            ).textTheme.labelSmall?.copyWith(color: AppTheme.mediumText),
          ),
        ],
      ),
    );
  }
}
