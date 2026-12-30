import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/utils/user_message.dart';
import '../models/competition.dart';
import '../providers/competition_provider.dart';
import '../widgets/quiz_picture_field.dart';

/// One theme: its name and rules text, saved with Save, and once saved its
/// banner and winners frame (each sent at once). Quizzes hold copies, so a
/// change or a removal here changes none of them.
class CompetitionThemeEditScreen extends ConsumerStatefulWidget {
  const CompetitionThemeEditScreen({super.key, this.theme});

  /// Null for a new one.
  final CompetitionTheme? theme;

  @override
  ConsumerState<CompetitionThemeEditScreen> createState() =>
      _CompetitionThemeEditScreenState();
}

class _CompetitionThemeEditScreenState
    extends ConsumerState<CompetitionThemeEditScreen> {
  late CompetitionTheme? _theme = widget.theme;
  late String? _banner = widget.theme?.bannerUrl;
  late String? _frame = widget.theme?.frameUrl;
  late final _name = TextEditingController(text: widget.theme?.name);
  late final _rules = TextEditingController(text: widget.theme?.rulesText);
  String? _message;
  bool _busy = false;

  @override
  void dispose() {
    _name.dispose();
    _rules.dispose();
    super.dispose();
  }

  /// Runs a save or a removal, and shows what it was refused with.
  Future<void> _run(Future<void> Function() change) async {
    setState(() {
      _busy = true;
      _message = null;
    });
    try {
      await change();
    } catch (e) {
      if (mounted) _message = userMessage(e);
    }
    if (mounted) setState(() => _busy = false);
  }

  Future<void> _save() => _run(() async {
    final repository = ref.read(competitionRepositoryProvider);
    final theme = _theme;
    final saved = theme == null
        ? await repository.createTheme(_name.text, _rules.text)
        : await repository.saveTheme(
            theme.id,
            version: theme.version,
            name: _name.text,
            rulesText: _rules.text,
          );
    if (!mounted) return;
    _theme = saved;
    _message = 'Saved.';
  });

  Future<void> _remove(int id) async {
    final sure = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Remove this theme?'),
        content: const Text(
          'Quizzes that already use this theme stay as they are.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            key: const Key('competition-confirm'),
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Remove'),
          ),
        ],
      ),
    );
    if (sure != true || !mounted) return;
    await _run(() async {
      await ref.read(competitionRepositoryProvider).removeTheme(id);
      if (mounted) Navigator.of(context).pop();
    });
  }

  Widget _picture(int id, QuizPictureSlot slot) {
    final repository = ref.read(competitionRepositoryProvider);
    return QuizPictureField(
      slot: slot,
      keyPrefix: 'theme-${slot.path}',
      address: slot == QuizPictureSlot.banner ? _banner : _frame,
      upload: (bytes) => repository.uploadThemePicture(id, slot.path, bytes),
      remove: () => repository.removeThemePicture(id, slot.path),
      onChanged: (address) => setState(
        () => slot == QuizPictureSlot.banner
            ? _banner = address
            : _frame = address,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final theme = _theme;
    return Scaffold(
      appBar: AppBar(title: Text(theme == null ? 'New theme' : 'Theme')),
      body: ReadingWidth(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              TextField(
                key: const Key('theme-name'),
                controller: _name,
                decoration: const InputDecoration(labelText: 'Name'),
              ),
              const SizedBox(height: 12),
              TextField(
                key: const Key('theme-rules'),
                controller: _rules,
                minLines: 3,
                maxLines: null,
                decoration: const InputDecoration(
                  labelText: 'Text added to the rules',
                ),
              ),
              const SizedBox(height: 12),
              if (_message case final message?)
                Padding(
                  key: const Key('theme-message'),
                  padding: const EdgeInsets.only(bottom: 8),
                  child: Text(message),
                ),
              FilledButton(
                key: const Key('theme-save'),
                onPressed: _busy ? null : _save,
                child: const Text('Save'),
              ),
              if (theme != null) ...[
                _picture(theme.id, QuizPictureSlot.banner),
                _picture(theme.id, QuizPictureSlot.frame),
                const SizedBox(height: 12),
                TextButton(
                  key: const Key('theme-remove'),
                  onPressed: _busy ? null : () => _remove(theme.id),
                  child: const Text('Remove theme'),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}
