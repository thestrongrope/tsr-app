import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/network/api_client.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../feedback/providers/feedback_queue_provider.dart' show newClientId;
import '../models/feedback_member.dart';
import '../providers/feedback_provider.dart';
import '../repositories/feedback_repository.dart';

/// Records a request a member made on WhatsApp as that member's feedback
/// (#460). The server sends them a message that quotes it.
class RecordRequestScreen extends ConsumerStatefulWidget {
  const RecordRequestScreen({super.key});

  @override
  ConsumerState<RecordRequestScreen> createState() =>
      _RecordRequestScreenState();
}

class _RecordRequestScreenState extends ConsumerState<RecordRequestScreen> {
  final _search = TextEditingController();
  final _text = TextEditingController();

  // Kept across a failed attempt, so a retry cannot record it twice.
  String _clientId = newClientId();

  /// What the last search found; null before the first one.
  List<FeedbackMember>? _found;
  FeedbackMember? _member;
  bool _operational = false;
  bool _searching = false;
  bool _saving = false;
  String? _searchError;
  String? _saveError;

  @override
  void dispose() {
    _search.dispose();
    _text.dispose();
    super.dispose();
  }

  // Code points, as the server counts them.
  int get _length => _text.text.trim().runes.length;

  bool get _tooLong => _length > FeedbackRepository.maxRequestLength;

  bool get _ready => _member != null && _length > 0 && !_tooLong && !_saving;

  Future<void> _find() async {
    final term = _search.text.trim();
    if (term.isEmpty || _searching) return;
    // The server searches no single letter; "not found" would be wrong.
    final tooShort = term.length < 2 && int.tryParse(term) == null;
    setState(() {
      _found = null;
      _searching = !tooShort;
      _searchError = tooShort
          ? 'Type at least two letters of the name, or the whole number.'
          : null;
    });
    if (tooShort) return;
    try {
      final found = await ref
          .read(feedbackRepositoryProvider)
          .searchMembers(term);
      if (mounted) setState(() => _found = found);
    } catch (e) {
      if (mounted) {
        setState(() => _searchError = userMessage(e));
      }
    } finally {
      if (mounted) setState(() => _searching = false);
    }
  }

  Future<void> _record() async {
    setState(() {
      _saving = true;
      _saveError = null;
    });
    try {
      await ref
          .read(feedbackRepositoryProvider)
          .record(
            clientId: _clientId,
            memberToken: _member!.token,
            text: _text.text.trim(),
            operational: _operational,
          );
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _saving = false;
        _saveError = userMessage(e);
        // This id is taken, or was refused for good: the next press is a new
        // recording.
        if (e is ApiException && e.statusCode == 409) {
          _clientId = newClientId();
        }
      });
      return;
    }
    if (!mounted) return;
    ref.invalidate(feedbackNotifierProvider);
    AppSnackBar.showSuccess(
      context,
      message: 'Recorded. The member has been told.',
    );
    // go, not pop: the address may have been opened with no list below it.
    context.go(AppRoutes.adminFeedback);
  }

  @override
  Widget build(BuildContext context) {
    return PopScope(
      canPop: !_saving,
      child: Scaffold(
        appBar: AppBar(title: const Text('Record a request')),
        body: ReadingWidth(
          child: ListView(
            padding: withTabBarInset(
              context,
              const EdgeInsets.all(AppTheme.screenPadding),
            ),
            children: [
              if (_member == null) ..._memberSearch() else _chosenMember(),
              const SizedBox(height: AppTheme.spacingLG),
              ListenableBuilder(
                listenable: _text,
                builder: (context, _) => Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: _request(context),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  List<Widget> _memberSearch() => [
    TextField(
      key: const Key('memberSearch'),
      controller: _search,
      textInputAction: TextInputAction.search,
      onSubmitted: (_) => _find(),
      decoration: InputDecoration(
        labelText: 'Find a member',
        hintText: 'Name or member number',
        border: const OutlineInputBorder(),
        suffixIcon: IconButton(
          icon: const Icon(Icons.search),
          tooltip: 'Search',
          onPressed: _searching ? null : _find,
        ),
      ),
    ),
    if (_searching) const LinearProgressIndicator(),
    if (_searchError != null) _ErrorText(_searchError!),
    if (_found?.isEmpty ?? false)
      const Padding(
        padding: EdgeInsets.only(top: AppTheme.spacingSM),
        child: Text('No member with an account was found.'),
      ),
    for (final member in _found ?? const <FeedbackMember>[])
      ListTile(
        contentPadding: EdgeInsets.zero,
        title: Text(member.displayName),
        onTap: () => setState(() => _member = member),
      ),
    if ((_found?.length ?? 0) >= FeedbackRepository.maxMembers)
      const Text(
        'Only the first ${FeedbackRepository.maxMembers} are shown. '
        'Type more of the name, or the whole number.',
      ),
  ];

  Widget _chosenMember() => ListTile(
    contentPadding: EdgeInsets.zero,
    leading: const Icon(Icons.person_outline),
    title: Text(_member!.displayName),
    trailing: TextButton(
      onPressed: _saving ? null : () => setState(() => _member = null),
      child: const Text('Change'),
    ),
  );

  List<Widget> _request(BuildContext context) => [
    TextField(
      key: const Key('requestText'),
      controller: _text,
      enabled: !_saving,
      minLines: 4,
      maxLines: 8,
      textCapitalization: TextCapitalization.sentences,
      decoration: InputDecoration(
        labelText: 'What they asked for',
        alignLabelWithHint: true,
        border: const OutlineInputBorder(),
        counterText: '$_length/${FeedbackRepository.maxRequestLength}',
        errorText: _tooLong ? 'The text is too long' : null,
      ),
    ),
    SwitchListTile(
      contentPadding: EdgeInsets.zero,
      title: const Text('Operational'),
      subtitle: const Text(
        'Something a person does, such as closing a class or giving access',
      ),
      value: _operational,
      onChanged: _saving
          ? null
          : (value) => setState(() => _operational = value),
    ),
    const SizedBox(height: AppTheme.spacingSM),
    const Text(
      'They will get a message that quotes this text. '
      'It cannot be changed afterwards.',
    ),
    if (_saveError != null) _ErrorText(_saveError!),
    const SizedBox(height: AppTheme.spacingMD),
    FilledButton(
      key: const Key('recordButton'),
      onPressed: _ready ? _record : null,
      child: Text(
        _member == null ? 'Record' : 'Record for ${_member!.displayName}',
        textAlign: TextAlign.center,
      ),
    ),
  ];
}

class _ErrorText extends StatelessWidget {
  const _ErrorText(this.message);

  final String message;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(top: AppTheme.spacingSM),
    child: Text(
      message,
      style: TextStyle(color: Theme.of(context).colorScheme.error),
    ),
  );
}
