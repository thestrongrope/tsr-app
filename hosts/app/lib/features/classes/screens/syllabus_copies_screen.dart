import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/syllabus_copies.dart';
import '../providers/syllabus_copies_provider.dart';
import '../widgets/copy_request_card.dart';

/// Syllabus hard copies of one class (issue 400): its teacher asks for printed
/// copies of a subject's material and sees what became of each request.
class SyllabusCopiesScreen extends ConsumerStatefulWidget {
  const SyllabusCopiesScreen({super.key, required this.classId});

  final int classId;

  @override
  ConsumerState<SyllabusCopiesScreen> createState() =>
      _SyllabusCopiesScreenState();
}

class _SyllabusCopiesScreenState extends ConsumerState<SyllabusCopiesScreen> {
  /// True while a request is sent, so a second tap is not a second request.
  bool _busy = false;

  /// Runs [action], shows how it ended and reads the class again. Answers
  /// whether it worked.
  Future<bool> _act(Future<void> Function() action, String done) async {
    if (_busy) return false;
    setState(() => _busy = true);
    var worked = false;
    try {
      await action();
      worked = true;
      if (mounted) AppSnackBar.showSuccess(context, message: done);
    } catch (e) {
      if (mounted) AppSnackBar.showError(context, message: userMessage(e));
    } finally {
      if (mounted) {
        ref.invalidate(classCopiesProvider(widget.classId));
        setState(() => _busy = false);
      }
    }
    return worked;
  }

  Future<bool> _request(CopyItem item, int copies, String note) => _act(
    () => ref
        .read(syllabusCopiesRepositoryProvider)
        .request(widget.classId, itemId: item.id, copies: copies, note: note),
    'Your request was sent.',
  );

  Future<void> _cancel(CopyRequest request) async {
    final sure = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Cancel this request?'),
        content: Text('${request.subject}, ${copiesLabel(request.copies)}'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Keep it'),
          ),
          TextButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Cancel request'),
          ),
        ],
      ),
    );
    if (sure != true || !mounted) return;
    await _act(
      () => ref
          .read(syllabusCopiesRepositoryProvider)
          .cancel(widget.classId, request.id),
      'The request was cancelled.',
    );
  }

  @override
  Widget build(BuildContext context) {
    final data = ref.watch(classCopiesProvider(widget.classId));

    return Scaffold(
      appBar: AppBar(title: const Text('Syllabus hard copies')),
      body: ReadingWidth(
        child: data.when(
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (e, _) => AppErrorView(
            error: e,
            onRetry: () => ref.invalidate(classCopiesProvider(widget.classId)),
          ),
          data: _body,
        ),
      ),
    );
  }

  Widget _body(ClassCopies copies) => ListView(
    padding: withTabBarInset(context, const EdgeInsets.all(16)),
    children: [
      if (copies.items.isEmpty)
        const Text('There is no syllabus material to request for this class.')
      else if (copies.available.isEmpty)
        const Text('Every subject already has an open request.')
      else
        _RequestForm(copies: copies, busy: _busy, onSend: _request),
      const SizedBox(height: 24),
      Text('Requests', style: Theme.of(context).textTheme.titleMedium),
      const SizedBox(height: 8),
      if (copies.requests.isEmpty) const Text('No requests yet.'),
      for (final r in copies.requests)
        CopyRequestCard(
          key: ValueKey('copy-request-${r.id}'),
          request: r,
          actions: [
            OutlinedButton(
              onPressed: _busy ? null : () => _cancel(r),
              child: const Text('Cancel request'),
            ),
          ],
        ),
    ],
  );
}

/// Which subject, how many copies and an optional note.
class _RequestForm extends StatefulWidget {
  const _RequestForm({
    required this.copies,
    required this.busy,
    required this.onSend,
  });

  final ClassCopies copies;
  final bool busy;

  /// Answers whether the request was sent, so the form knows when to clear.
  final Future<bool> Function(CopyItem item, int copies, String note) onSend;

  @override
  State<_RequestForm> createState() => _RequestFormState();
}

class _RequestFormState extends State<_RequestForm> {
  static const _maxCopies = 500;

  final _form = GlobalKey<FormState>();
  late final _copies = TextEditingController(
    text: '${widget.copies.defaultCopies}',
  );
  final _note = TextEditingController();
  int? _itemId;

  @override
  void dispose() {
    _copies.dispose();
    _note.dispose();
    super.dispose();
  }

  /// The chosen subject, or null once it has an open request.
  CopyItem? get _item =>
      widget.copies.available.where((i) => i.id == _itemId).firstOrNull;

  Future<void> _send() async {
    if (!(_form.currentState?.validate() ?? false)) return;
    final sent = await widget.onSend(
      _item!,
      int.parse(_copies.text),
      _note.text.trim(),
    );
    if (!sent || !mounted) return;
    setState(() => _itemId = null);
    _copies.text = '${widget.copies.defaultCopies}';
    _note.clear();
  }

  @override
  Widget build(BuildContext context) => Form(
    key: _form,
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        DropdownButtonFormField<int>(
          // A new key when the choice is cleared: the field keeps its own state.
          key: ValueKey('copies-subject-${_item?.id}'),
          initialValue: _item?.id,
          isExpanded: true,
          decoration: const InputDecoration(labelText: 'Subject'),
          items: [
            for (final i in widget.copies.available)
              DropdownMenuItem(value: i.id, child: Text(i.subject)),
          ],
          onChanged: (id) => setState(() => _itemId = id),
          validator: (id) => id == null ? 'Choose a subject' : null,
        ),
        const SizedBox(height: 12),
        TextFormField(
          key: const ValueKey('copies-number'),
          controller: _copies,
          keyboardType: TextInputType.number,
          inputFormatters: [FilteringTextInputFormatter.digitsOnly],
          decoration: const InputDecoration(labelText: 'Number of copies'),
          validator: (text) {
            final number = int.tryParse(text ?? '');
            return number == null || number < 1 || number > _maxCopies
                ? 'Enter a number from 1 to $_maxCopies'
                : null;
          },
        ),
        const SizedBox(height: 12),
        TextFormField(
          key: const ValueKey('copies-note'),
          controller: _note,
          maxLength: 500,
          minLines: 1,
          maxLines: 4,
          decoration: const InputDecoration(
            labelText: 'Delivery note (optional)',
          ),
        ),
        const SizedBox(height: 8),
        ElevatedButton(
          onPressed: widget.busy ? null : _send,
          child: const Text('Request copies'),
        ),
      ],
    ),
  );
}
