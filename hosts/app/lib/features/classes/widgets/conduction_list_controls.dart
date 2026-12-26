import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../reports/widgets/report_dates.dart';
import '../providers/providers.dart';

/// The period Class Conduction counts and lists, "All time" until one is chosen.
class ConductionPeriodControl extends ConsumerWidget {
  const ConductionPeriodControl({super.key, required this.classId});

  final int classId;

  static String _shown(String day) =>
      DateFormat('MMM d, yyyy').format(DateTime.parse(day));

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final (:from, :to, conducted: _, pages: _) = ref.watch(
      conductionViewProvider(classId),
    );
    final notifier = ref.read(conductionViewProvider(classId).notifier);
    final label = from == null || to == null
        ? 'All time'
        : '${_shown(from)} to ${_shown(to)}';

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 0),
      child: Row(
        children: [
          Flexible(
            child: OutlinedButton.icon(
              key: const ValueKey('conduction-period'),
              onPressed: () async {
                final days = await pickReportDates(context, from, to);
                if (days == null || !context.mounted) return;
                notifier.showPeriod(days.from, days.to);
              },
              icon: const Icon(Icons.date_range_rounded),
              label: Text(
                label,
                semanticsLabel: 'Period: $label. Tap to choose dates',
              ),
            ),
          ),
          if (from != null)
            TextButton(
              key: const ValueKey('conduction-period-clear'),
              onPressed: () => notifier.showPeriod(null, null),
              child: const Text('All time', semanticsLabel: 'Show all time'),
            ),
        ],
      ),
    );
  }
}

/// The three figures of the period. Each opens its own records; the one on
/// screen is marked.
class ConductionSummaryRow extends StatelessWidget {
  const ConductionSummaryRow({
    super.key,
    required this.total,
    required this.conducted,
    required this.missed,
    required this.shown,
    required this.onShow,
  });

  final int total;
  final int conducted;
  final int missed;

  /// Held or missed sessions only; null for all.
  final bool? shown;
  final ValueChanged<bool?> onShow;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: _SummaryChip(
            key: const ValueKey('conduction-chip-total'),
            label: 'Total',
            value: total,
            icon: Icons.list_alt_rounded,
            color: AppTheme.primaryGreen,
            selected: shown == null,
            action: shown == null
                ? 'Showing all sessions'
                : 'Tap to show all sessions',
            onTap: () => onShow(null),
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: _filterChip(
            true,
            'Conducted',
            conducted,
            Icons.check_circle_rounded,
            AppTheme.successGreen,
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: _filterChip(
            false,
            'Missed',
            missed,
            Icons.cancel_rounded,
            AppTheme.warningOrange,
          ),
        ),
      ],
    );
  }

  Widget _filterChip(
    bool held,
    String label,
    int value,
    IconData icon,
    Color color,
  ) {
    final selected = shown == held;
    final kind = label.toLowerCase();
    return _SummaryChip(
      key: ValueKey('conduction-chip-$kind'),
      label: label,
      value: value,
      icon: icon,
      color: color,
      selected: selected,
      action: selected
          ? 'Showing $kind sessions only. Tap to show all sessions'
          : 'Tap to show $kind sessions only',
      onTap: () => onShow(selected ? null : held),
    );
  }
}

class _SummaryChip extends StatelessWidget {
  const _SummaryChip({
    super.key,
    required this.label,
    required this.value,
    required this.icon,
    required this.color,
    required this.selected,
    required this.action,
    required this.onTap,
  });

  final String label;
  final int value;
  final IconData icon;
  final Color color;
  final bool selected;

  /// What a tap does, or that this is what is shown, for a screen reader.
  final String action;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final radius = BorderRadius.circular(AppTheme.radiusMD);
    return Semantics(
      container: true,
      button: true,
      selected: selected,
      label: '$label: $value. $action',
      onTap: onTap,
      excludeSemantics: true,
      child: Material(
        color: AppTheme.cardBackground,
        shape: RoundedRectangleBorder(
          borderRadius: radius,
          side: BorderSide(
            color: selected ? color : Colors.transparent,
            width: 2,
          ),
        ),
        child: InkWell(
          borderRadius: radius,
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.symmetric(vertical: 14, horizontal: 12),
            child: Column(
              children: [
                Icon(icon, color: color, size: 22),
                const SizedBox(height: 6),
                Text(
                  '$value',
                  style: Theme.of(context).textTheme.headlineSmall?.copyWith(
                    fontWeight: FontWeight.bold,
                    color: color,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  label,
                  style: Theme.of(context).textTheme.labelSmall?.copyWith(
                    color: selected ? color : AppTheme.mediumText,
                    fontWeight: selected ? FontWeight.bold : null,
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
