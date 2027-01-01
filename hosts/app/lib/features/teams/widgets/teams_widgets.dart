import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/skeleton_box.dart';
import '../models/teams.dart';

/// Where a list of cards will be, while it loads.
class TeamsLoading extends StatelessWidget {
  const TeamsLoading({super.key});

  @override
  Widget build(BuildContext context) => Column(
    children: [
      for (var i = 0; i < 3; i++)
        const Padding(
          padding: EdgeInsets.only(bottom: AppTheme.spacingMD),
          child: SkeletonBox(height: 84, radius: AppTheme.radiusLG),
        ),
    ],
  );
}

/// The name of a team or a group on its card.
class CardName extends StatelessWidget {
  const CardName(this.name, {super.key});

  final String name;

  @override
  Widget build(BuildContext context) => Text(
    name,
    style: Theme.of(context).textTheme.titleMedium?.copyWith(
      fontWeight: FontWeight.bold,
      color: AppTheme.darkText,
    ),
  );
}

/// Asks before a change that ends something. True only for [action].
Future<bool> confirmTeamChange(
  BuildContext context, {
  required String title,
  required String body,
  required String action,
}) async =>
    await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(title),
        content: SingleChildScrollView(child: Text(body)),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Back'),
          ),
          TextButton(
            onPressed: () => Navigator.pop(context, true),
            child: Text(action),
          ),
        ],
      ),
    ) ??
    false;

/// One of the three positions, or null when the member goes back.
Future<TeamPosition?> choosePosition(
  BuildContext context, {
  required String title,
  TeamPosition? current,
}) => showDialog<TeamPosition>(
  context: context,
  builder: (context) => SimpleDialog(
    title: Text(title),
    children: [
      for (final position in TeamPosition.values)
        SimpleDialogOption(
          padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 14),
          onPressed: () => Navigator.pop(context, position),
          child: Text(
            position == current ? '${position.label} (now)' : position.label,
          ),
        ),
    ],
  ),
);

/// Who is to stand in, from a team's members who are not coordinators; null
/// when the member goes back.
Future<T?> chooseStandIn<T>(BuildContext context, List<(T, String)> members) =>
    showDialog<T>(
      context: context,
      builder: (context) => SimpleDialog(
        title: const Text('Choose a stand-in'),
        children: [
          if (members.isEmpty)
            const Padding(
              padding: EdgeInsets.symmetric(horizontal: 24, vertical: 14),
              child: Text('Add a member first.'),
            ),
          for (final (value, name) in members)
            SimpleDialogOption(
              padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 14),
              onPressed: () => Navigator.pop(context, value),
              child: Text(name),
            ),
        ],
      ),
    );

/// How often it should meet, and HR's button to set it.
class RhythmLine extends StatelessWidget {
  const RhythmLine({super.key, required this.rhythm, required this.onChosen});

  final Rhythm? rhythm;

  /// Null while a change is being sent.
  final ValueChanged<Rhythm>? onChosen;

  Future<void> _choose(BuildContext context) async {
    final chosen = await showDialog<Rhythm>(
      context: context,
      builder: (context) => SimpleDialog(
        title: const Text('How often should it meet?'),
        children: [
          for (final value in Rhythm.values)
            SimpleDialogOption(
              padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 14),
              onPressed: () => Navigator.pop(context, value),
              child: Text(value.label),
            ),
        ],
      ),
    );
    if (chosen != null && chosen != rhythm) onChosen?.call(chosen);
  }

  @override
  Widget build(BuildContext context) => Wrap(
    spacing: 8,
    crossAxisAlignment: WrapCrossAlignment.center,
    children: [
      Text('Should meet: ${Rhythm.labelOf(rhythm)}'),
      TextButton(
        key: const ValueKey('choose-rhythm'),
        onPressed: onChosen == null ? null : () => _choose(context),
        child: const Text('Change'),
      ),
    ],
  );
}
