import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition.dart';
import '../providers/competition_provider.dart';
import 'competition_theme_edit_screen.dart';

/// The quiz themes, by name: a new one, and each one to change or remove.
class CompetitionThemesScreen extends ConsumerStatefulWidget {
  const CompetitionThemesScreen({super.key});

  @override
  ConsumerState<CompetitionThemesScreen> createState() =>
      _CompetitionThemesScreenState();
}

class _CompetitionThemesScreenState
    extends ConsumerState<CompetitionThemesScreen> {
  List<CompetitionTheme>? _themes;
  Object? _loadError;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _loadError = null);
    try {
      final themes = await ref.read(competitionRepositoryProvider).themes();
      if (mounted) setState(() => _themes = themes);
    } catch (e) {
      if (mounted) setState(() => _loadError = e);
    }
  }

  Future<void> _open(CompetitionTheme? theme) async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => CompetitionThemeEditScreen(theme: theme),
      ),
    );
    if (mounted) await _load();
  }

  Widget _list(List<CompetitionTheme> themes) => ListView(
    padding: const EdgeInsets.all(16),
    children: [
      Align(
        alignment: Alignment.centerLeft,
        child: OutlinedButton.icon(
          key: const Key('theme-new'),
          icon: const Icon(Icons.add),
          label: const Text('New theme'),
          onPressed: () => _open(null),
        ),
      ),
      for (final theme in themes)
        ListTile(
          key: Key('theme-${theme.id}'),
          contentPadding: EdgeInsets.zero,
          title: Text(theme.name),
          onTap: () => _open(theme),
        ),
    ],
  );

  @override
  Widget build(BuildContext context) {
    final themes = _themes;
    final Widget body;
    if (_loadError case final error?) {
      body = AppErrorView(error: error, onRetry: _load);
    } else if (themes == null) {
      body = const Center(child: CircularProgressIndicator());
    } else {
      body = _list(themes);
    }
    return Scaffold(
      appBar: AppBar(title: const Text('Themes')),
      body: ReadingWidth(child: body),
    );
  }
}
