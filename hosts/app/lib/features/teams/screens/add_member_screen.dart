import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/teams.dart';
import '../providers/teams_provider.dart';
import '../widgets/person_facts.dart';
import '../widgets/teams_widgets.dart';

/// Who to add, and as what.
typedef ChosenMember = ({int token, String name, TeamPosition position});

const _debounce = Duration(milliseconds: 350);

/// Search for a member by name or member number. Pops what [choose] makes of
/// the person tapped (nothing when it answers null); the caller's screen sends
/// it.
class AddMemberScreen<R> extends ConsumerStatefulWidget {
  const AddMemberScreen({
    super.key,
    required this.title,
    required this.taken,
    required this.takenText,
    required this.choose,
  });

  final String title;

  /// Members who cannot be chosen, marked with [takenText].
  final Set<int> taken;
  final String takenText;
  final Future<R?> Function(BuildContext, Person) choose;

  @override
  ConsumerState<AddMemberScreen<R>> createState() => _AddMemberScreenState<R>();
}

class _AddMemberScreenState<R> extends ConsumerState<AddMemberScreen<R>> {
  Timer? _timer;

  /// Counts searches, so that a late answer to an older one is dropped.
  int _asked = 0;
  String _query = '';
  bool _searching = false;
  List<Person>? _people;
  Object? _error;

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  void _onChanged(String text) {
    _timer?.cancel();
    _timer = Timer(_debounce, () => _search(text.trim()));
  }

  Future<void> _search(String query) async {
    final asked = ++_asked;
    _query = query;
    final wanted = query.length >= 2;
    setState(() {
      _searching = wanted;
      _error = null;
      if (!wanted) _people = null;
    });
    if (!wanted) return;
    try {
      final found = await ref.read(teamsRepositoryProvider).search(query);
      if (!mounted || asked != _asked) return;
      setState(() {
        _people = found;
        _searching = false;
      });
    } catch (e) {
      if (!mounted || asked != _asked) return;
      setState(() {
        _people = null;
        _error = e;
        _searching = false;
      });
    }
  }

  Future<void> _choose(Person person) async {
    final chosen = await widget.choose(context, person);
    if (chosen == null || !mounted) return;
    Navigator.of(context).pop<R>(chosen);
  }

  @override
  Widget build(BuildContext context) {
    final people = _people;
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: Text(widget.title)),
      body: ContentWidthCap(
        child: ListView(
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          children: [
            TextField(
              key: const ValueKey('person-search'),
              autofocus: true,
              decoration: const InputDecoration(
                labelText: 'Name or member number',
                prefixIcon: Icon(Icons.search),
              ),
              onChanged: _onChanged,
            ),
            const SizedBox(height: AppTheme.spacingMD),
            if (_searching) const TeamsLoading(),
            if (_error case final error?)
              AppErrorView(error: error, onRetry: () => _search(_query)),
            if (!_searching && people != null) ...[
              if (people.isEmpty) const Text('No one found.'),
              for (final person in people) _row(person),
            ],
          ],
        ),
      ),
    );
  }

  Widget _row(Person person) {
    final taken = widget.taken.contains(person.token);
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTheme.spacingSM),
      child: AppSurfaceCard(
        key: ValueKey('person-${person.token}'),
        onTap: taken ? null : () => _choose(person),
        child: SizedBox(
          width: double.infinity,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              PersonFacts(person: person),
              for (final team in person.teams)
                Text('${team.teamName}: ${team.position.label}'),
              if (taken)
                Text(
                  widget.takenText,
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
            ],
          ),
        ),
      ),
    );
  }
}
