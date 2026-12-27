import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/network/api_client.dart';
import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_classes.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../reports/widgets/report_search.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/class_manage.dart';
import '../providers/class_manage_provider.dart';
import '../utils/student_copy_text.dart';
import '../widgets/class_loading_skeleton.dart';
import '../widgets/manage_common.dart';
import '../widgets/manage_details_tab.dart';
import '../widgets/manage_schedule_tab.dart';
import '../widgets/manage_students_tab.dart';

/// Manage a class (#402): the mobile counterpart of the web's edit-class page,
/// with the same three tabs. Details and Schedule are saved together; student
/// actions save as they are made.
class ClassManageScreen extends ConsumerWidget {
  final int classId;

  /// The tab to open on: 0 Details, 1 Schedule, 2 Students.
  final int initialTab;

  /// The Schedule tab, opened by the dashboard's schedule card.
  static const scheduleTab = 1;

  /// The Students tab, opened by the dashboard's Class Students tile.
  static const studentsTab = 2;

  const ClassManageScreen({
    super.key,
    required this.classId,
    this.initialTab = 0,
  });

  String _sentence(String text) => text.endsWith('.') ? text : '$text.';

  Future<void> _save(BuildContext context, WidgetRef ref) async {
    try {
      await ref.read(classManageProvider(classId).notifier).save();
      if (context.mounted) {
        AppSnackBar.showSuccess(context, message: 'Class saved');
      }
    } catch (e) {
      // The draft stays as the teacher left it, so they can fix and save again.
      if (context.mounted) {
        AppSnackBar.showError(
          context,
          message:
              'Not saved. ${_sentence(manageErrorText(e))} Your changes are kept.',
        );
      }
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final state = ref.watch(classManageProvider(classId));
    final payload = state.payload;

    return PopScope(
      canPop: !state.isDirty,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        final leave = await showDialog<bool>(
          context: context,
          builder: (context) => AlertDialog(
            title: const Text('Discard changes?'),
            content: const Text('You have unsaved changes to this class.'),
            actions: [
              TextButton(
                onPressed: () => Navigator.of(context).pop(false),
                child: const Text('Keep editing'),
              ),
              TextButton(
                onPressed: () => Navigator.of(context).pop(true),
                child: const Text('Discard'),
              ),
            ],
          ),
        );
        if (leave == true && context.mounted) Navigator.of(context).pop();
      },
      child: DefaultTabController(
        length: 3,
        initialIndex: initialTab,
        child: Scaffold(
          appBar: AppBar(
            title: Text(
              payload == null ? 'Manage class' : payload.classInfo.code,
            ),
            bottom: const TabBar(
              tabs: [
                Tab(text: 'Details'),
                Tab(text: 'Schedule'),
                Tab(text: 'Students'),
              ],
            ),
          ),
          body: _body(context, ref, state),
          bottomNavigationBar: state.isDirty
              ? SafeArea(
                  child: Padding(
                    padding: const EdgeInsets.all(AppTheme.spacingMD),
                    child: FilledButton(
                      onPressed: state.isSaving
                          ? null
                          : () => _save(context, ref),
                      child: state.isSaving
                          ? const SizedBox(
                              height: 20,
                              width: 20,
                              child: CircularProgressIndicator(strokeWidth: 2),
                            )
                          : const Text('Save changes'),
                    ),
                  ),
                )
              : null,
        ),
      ),
    );
  }

  Widget _body(BuildContext context, WidgetRef ref, ClassManageState state) {
    if (state.payload == null) {
      if (state.isLoading) return const ClassLoadingSkeleton();
      // The provider keeps the sentence it already worded; wrapping it lets
      // the shared error view show it unchanged.
      return AppErrorView(
        error: ApiException(state.error ?? 'Could not load this class.', 400),
        onRetry: ref.read(classManageProvider(classId).notifier).load,
      );
    }
    return TabBarView(
      children: [
        ManageDetailsTab(classId: classId),
        ManageScheduleTab(classId: classId),
        ManageStudentsTab(classId: classId),
      ],
    );
  }
}

/// A teacher's roster (class-students:read): who is in the class. Names only;
/// contact details are for those who may edit the class. Where the server says
/// so (`canChangeStudents`: a teacher of an open level, or a coordinator), each
/// row can remove its student and the bar offers adding one by token number
/// (a teacher has no member search); the server decides again on every call.
class ClassRosterScreen extends ConsumerStatefulWidget {
  final int classId;

  const ClassRosterScreen({super.key, required this.classId});

  @override
  ConsumerState<ClassRosterScreen> createState() => _ClassRosterScreenState();
}

class _ClassRosterScreenState extends ConsumerState<ClassRosterScreen> {
  String _query = '';

  int get classId => widget.classId;

  Future<void> _remove(
    BuildContext context,
    WidgetRef ref,
    ManagedStudent student,
  ) async {
    final reason = await showDialog<String>(
      context: context,
      builder: (_) => ManageReasonDialog(
        title: 'Remove ${student.name}?',
        confirm: 'Remove',
        hint: 'Reason (required)',
      ),
    );
    if (reason == null) return;
    try {
      await ref
          .read(classManageRepositoryProvider)
          .removeStudent(classId, student.token, reason);
      ref.invalidate(classRosterProvider(classId));
      if (context.mounted) {
        showManageMessage(context, '${student.name} removed');
      }
    } catch (e) {
      if (context.mounted) showManageError(context, e);
    }
  }

  Future<void> _add(BuildContext context, WidgetRef ref) async {
    final token = await showDialog<int>(
      context: context,
      builder: (_) => const _AddByTokenDialog(),
    );
    if (token == null) return;
    try {
      await ref.read(classManageRepositoryProvider).addStudent(classId, token);
      ref.invalidate(classRosterProvider(classId));
      if (context.mounted) showManageMessage(context, 'Token $token added');
    } catch (e) {
      if (context.mounted) showManageError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final roster = ref.watch(classRosterProvider(classId));
    final canChange = roster.value?.canChangeStudents ?? false;
    final canOpenCard = ref
        .watch(capabilitiesProvider)
        .canOpenStudentCard(classId);
    return Scaffold(
      appBar: AppBar(
        title: const Text('Class students'),
        actions: [
          if (roster.value?.students.isNotEmpty ?? false)
            IconButton(
              key: const Key('copy-all-students'),
              tooltip: 'Copy all students',
              icon: const Icon(Icons.copy_all_outlined),
              onPressed: () => copyStudents(
                context,
                roster.value!.students,
                withContacts: false,
              ),
            ),
          if (canChange)
            IconButton(
              key: const Key('add-student'),
              tooltip: 'Add a student',
              icon: const Icon(Icons.person_add_alt_1_outlined),
              onPressed: () => _add(context, ref),
            ),
        ],
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
            child: ReportSearchField(
              hint: 'Search name or token',
              onChanged: (value) => setState(() => _query = value),
            ),
          ),
          Expanded(
            child: roster.when(
              loading: () => const ClassLoadingSkeleton(),
              error: (e, _) => AppErrorView(
                error: e,
                onRetry: () => ref.invalidate(classRosterProvider(classId)),
              ),
              data: (data) => _list(context, data, canOpenCard),
            ),
          ),
        ],
      ),
    );
  }

  Widget _list(BuildContext context, TeacherRoster roster, bool canOpenCard) {
    if (roster.students.isEmpty) {
      return const Center(child: Text('No students in this class.'));
    }
    final students = [
      for (final s in roster.students)
        if (matchesSearch(_query, [s.name, '${s.token}'])) s,
    ];
    if (students.isEmpty) {
      return const Center(child: Text('No student matches your search.'));
    }
    return ListView.separated(
      itemCount: students.length,
      separatorBuilder: (_, _) => const Divider(height: 1),
      itemBuilder: (context, i) => ListTile(
        leading: students[i].mcqAdmin
            ? Icon(Icons.verified_user, color: AppTheme.primaryGreen)
            : const Icon(Icons.person_outline),
        title: Text(students[i].name),
        subtitle: Text('Token ${students[i].token}'),
        onTap: canOpenCard
            ? () => context.push(AppRoutes.studentCardPath(students[i].token))
            : null,
        trailing: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            IconButton(
              key: Key('copy-student-${students[i].token}'),
              tooltip: 'Copy ${students[i].name}',
              icon: const Icon(Icons.copy_rounded),
              onPressed: () =>
                  copyStudents(context, [students[i]], withContacts: false),
            ),
            if (roster.canChangeStudents)
              IconButton(
                key: Key('remove-student-${students[i].token}'),
                tooltip: 'Remove ${students[i].name}',
                icon: const Icon(Icons.person_remove_outlined),
                onPressed: () => _remove(context, ref, students[i]),
              ),
          ],
        ),
      ),
    );
  }
}

/// Asks for a member's token number (a whole number above 0) and pops it; null when cancelled.
class _AddByTokenDialog extends StatefulWidget {
  const _AddByTokenDialog();

  @override
  State<_AddByTokenDialog> createState() => _AddByTokenDialogState();
}

class _AddByTokenDialogState extends State<_AddByTokenDialog> {
  final _token = TextEditingController();

  @override
  void dispose() {
    _token.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final parsed = int.tryParse(_token.text.trim());
    final token = parsed != null && parsed > 0 ? parsed : null;
    return AlertDialog(
      title: const Text('Add a student'),
      content: TextField(
        controller: _token,
        autofocus: true,
        keyboardType: TextInputType.number,
        inputFormatters: [FilteringTextInputFormatter.digitsOnly],
        maxLength: 9,
        decoration: const InputDecoration(labelText: 'Token number'),
        onChanged: (_) => setState(() {}),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        FilledButton(
          onPressed: token == null
              ? null
              : () => Navigator.of(context).pop(token),
          child: const Text('Add'),
        ),
      ],
    );
  }
}
