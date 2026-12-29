import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../classes/models/syllabus_copies.dart';
import '../../classes/providers/syllabus_copies_provider.dart';
import '../../classes/widgets/copy_request_card.dart';

/// The syllabus hard copy requests of the classes the member handles (issue
/// 400), open first, each marked fulfilled or declined with an optional note.
/// The server decides which classes those are.
class SyllabusCopiesAdminScreen extends ConsumerStatefulWidget {
  const SyllabusCopiesAdminScreen({super.key});

  @override
  ConsumerState<SyllabusCopiesAdminScreen> createState() =>
      _SyllabusCopiesAdminScreenState();
}

class _SyllabusCopiesAdminScreenState
    extends ConsumerState<SyllabusCopiesAdminScreen> {
  String? _status;

  /// True while a request is being closed, so a second tap does nothing.
  bool _busy = false;

  Future<void> _close(CopyRequest request, String status) async {
    if (_busy) return;
    final note = await showDialog<String>(
      context: context,
      builder: (context) => _CloseDialog(request: request, status: status),
    );
    if (note == null || !mounted) return;

    setState(() => _busy = true);
    try {
      await ref
          .read(syllabusCopiesRepositoryProvider)
          .close(request.id, status, note);
      if (mounted) {
        AppSnackBar.showSuccess(
          context,
          message: '${copyRequestStatusLabel(status)}: ${request.subject}',
        );
      }
    } catch (e) {
      if (mounted) AppSnackBar.showError(context, message: userMessage(e));
    } finally {
      // Whatever happened, show the list as the server now has it.
      if (mounted) {
        ref.invalidate(copiesDeskProvider);
        setState(() => _busy = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final desk = ref.watch(copiesDeskProvider(_status));

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Syllabus hard copies')),
      body: ListView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        children: [
          Wrap(
            spacing: 8,
            children: [
              _filter('All', null),
              for (final s in copyRequestStatuses)
                _filter(copyRequestStatusLabel(s), s),
            ],
          ),
          const SizedBox(height: 12),
          ...desk.when(
            loading: () => const [
              Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: CircularProgressIndicator()),
              ),
            ],
            error: (e, _) => [
              AppErrorView(
                error: e,
                onRetry: () => ref.invalidate(copiesDeskProvider),
              ),
            ],
            data: _rows,
          ),
        ],
      ),
    );
  }

  Widget _filter(String label, String? status) => ChoiceChip(
    label: Text(label),
    selected: _status == status,
    onSelected: (_) => setState(() => _status = status),
  );

  List<Widget> _rows(CopiesDesk desk) => [
    if (desk.requests.isEmpty) const Text('No requests here.'),
    if (!desk.complete)
      const Padding(
        padding: EdgeInsets.only(bottom: 12),
        child: Text(
          'Only the first 1000 requests are shown. Choose a status to see fewer.',
        ),
      ),
    for (final r in desk.requests)
      CopyRequestCard(
        key: ValueKey('copy-request-${r.id}'),
        request: r,
        showClass: true,
        actions: [
          ElevatedButton(
            onPressed: _busy ? null : () => _close(r, 'fulfilled'),
            child: const Text('Fulfil'),
          ),
          OutlinedButton(
            onPressed: _busy ? null : () => _close(r, 'declined'),
            child: const Text('Decline'),
          ),
        ],
      ),
  ];
}

/// Confirms the outcome and takes the note the teacher will read. Pops the note
/// ("" for none), or null when the member goes back.
class _CloseDialog extends StatefulWidget {
  const _CloseDialog({required this.request, required this.status});

  final CopyRequest request;
  final String status;

  @override
  State<_CloseDialog> createState() => _CloseDialogState();
}

class _CloseDialogState extends State<_CloseDialog> {
  final _note = TextEditingController();

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final r = widget.request;
    final fulfil = widget.status == 'fulfilled';
    return AlertDialog(
      title: Text(fulfil ? 'Mark as fulfilled?' : 'Decline this request?'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('${r.classCode}: ${r.subject}, ${copiesLabel(r.copies)}'),
            TextField(
              key: const ValueKey('copies-closing-note'),
              controller: _note,
              maxLength: 500,
              minLines: 1,
              maxLines: 4,
              decoration: const InputDecoration(
                labelText: 'Note for the teacher (optional)',
              ),
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Back'),
        ),
        TextButton(
          onPressed: () => Navigator.pop(context, _note.text.trim()),
          child: Text(fulfil ? 'Mark fulfilled' : 'Decline request'),
        ),
      ],
    );
  }
}
