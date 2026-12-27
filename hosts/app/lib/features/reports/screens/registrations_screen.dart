import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/layout/card_columns.dart';
import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_manage.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../classes/screens/create_class_screen.dart';
import '../models/removed_registrations.dart';
import '../models/unplaced_registrations.dart';
import '../providers/reports_provider.dart';
import '../widgets/registrant_details.dart';
import '../widgets/registration_actions.dart';
import '../widgets/removed_card.dart';
import '../widgets/report_failure.dart';
import '../widgets/report_search.dart';
import '../../../core/widgets/tab_bar_inset.dart';

/// Who the page lists (issue 391).
enum _Category {
  waiting('Waiting list'),
  newly('Newly registered'),
  removed('Removed from a class');

  const _Category(this.label);

  final String label;
}

/// What one category shows: the gender the server answered for, whether there
/// is anyone, and the widgets listing them.
typedef _Listing = ({int gender, bool empty, List<Widget> body});

const int _pageSize = 100;

/// The registrations, on two pages (#605, #614, issue 391). In Manage: who is
/// waiting, to place or reject. In Reports: who is waiting, newly registered or
/// removed from a class, each list also as a file. The server decides which
/// gender the user may see and what they may do.
class RegistrationsScreen extends ConsumerStatefulWidget {
  /// The report: the three lists and their files, nothing to act on.
  const RegistrationsScreen({super.key}) : manages = false;

  /// The Manage page: the waiting list, to place or reject.
  const RegistrationsScreen.manage({super.key}) : manages = true;

  final bool manages;

  @override
  ConsumerState<RegistrationsScreen> createState() =>
      _RegistrationsScreenState();
}

class _RegistrationsScreenState extends ConsumerState<RegistrationsScreen> {
  int? _gender;
  String _search = '';
  RegistrationPeriod _period = RegistrationPeriod.all;
  _Category _category = _Category.waiting;
  int _limit = _pageSize;
  bool _sharing = false;

  Future<void> _share(ReportFormat format) => _shareFile(
    ref.read(switch (_category) {
      _Category.waiting => shareRegistrationsProvider,
      _Category.newly => shareNewlyRegisteredProvider,
      _Category.removed => shareRemovedRegistrationsProvider,
    }),
    format,
  );

  Future<void> _shareAllocated(ReportFormat format) =>
      _shareFile(ref.read(shareAllocatedRegistrationsProvider), format);

  Future<void> _shareFile(ShareRegistrations share, ReportFormat format) async {
    setState(() => _sharing = true);
    try {
      await share(_gender, format);
    } catch (error) {
      if (mounted) {
        AppSnackBar.showError(
          context,
          message: reportFailure(
            error,
            fallback: 'The file could not be prepared. Please try again.',
          ),
        );
      }
    } finally {
      if (mounted) setState(() => _sharing = false);
    }
  }

  /// A place or reject finished, or found the registrant already dealt with:
  /// the list is stale either way.
  void _handled(RegistrationOutcome? outcome) {
    if (outcome == null || !mounted) return;
    ref.invalidate(registrationsProvider(_gender));
    if (outcome.byYou) {
      AppSnackBar.showSuccess(context, message: outcome.message);
    } else {
      AppSnackBar.showInfo(context, message: outcome.message);
    }
  }

  /// Opens the create-a-class form (#636); on success, the new class's manage
  /// screen, where the rest of its details are set.
  Future<void> _newClass() async {
    final classId = await Navigator.of(
      context,
    ).push<int>(MaterialPageRoute(builder: (_) => const CreateClassScreen()));
    if (classId == null || !mounted) return;
    context.push('/classes/$classId/manage');
  }

  Future<void> _place(Registrant registrant) async {
    final outcome = await showModalBottomSheet<RegistrationOutcome>(
      context: context,
      useRootNavigator: true,
      isScrollControlled: true,
      builder: (_) => PlaceRegistrantSheet(registrant: registrant),
    );
    _handled(outcome);
  }

  Future<void> _reject(Registrant registrant) async {
    final outcome = await showDialog<RegistrationOutcome>(
      context: context,
      builder: (_) => RejectRegistrantDialog(registrant: registrant),
    );
    _handled(outcome);
  }

  /// A new filter starts the list at its first page again.
  void _filter(VoidCallback change) => setState(() {
    change();
    _limit = _pageSize;
  });

  AsyncValue<_Listing> _watch() => switch (_category) {
    _Category.waiting =>
      ref.watch(registrationsProvider(_gender)).whenData(_waiting),
    _Category.newly =>
      ref.watch(newlyRegisteredProvider(_gender)).whenData(_newly),
    _Category.removed =>
      ref.watch(removedRegistrationsProvider(_gender)).whenData(_removed),
  };

  void _reload() => ref.invalidate(switch (_category) {
    _Category.waiting => registrationsProvider(_gender),
    _Category.newly => newlyRegisteredProvider(_gender),
    _Category.removed => removedRegistrationsProvider(_gender),
  });

  @override
  Widget build(BuildContext context) {
    final capabilities = ref.watch(capabilitiesProvider);
    final listing = _watch();

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: const Text('Registrations'),
        actions: [
          if (widget.manages && capabilities.canCreateClass)
            IconButton(
              tooltip: 'New class',
              icon: const Icon(Icons.add),
              onPressed: _newClass,
            ),
          if (listing.asData case AsyncData(
            :final value,
          ) when !widget.manages && !value.empty)
            PopupMenuButton<ReportFormat>(
              tooltip: 'Share',
              icon: const Icon(Icons.ios_share),
              enabled: !_sharing,
              onSelected: _share,
              itemBuilder: (_) => const [
                PopupMenuItem(
                  value: ReportFormat.xlsx,
                  child: Text('Share as Excel'),
                ),
                PopupMenuItem(
                  value: ReportFormat.pdf,
                  child: Text('Share as PDF'),
                ),
              ],
            ),
          if (!widget.manages)
            PopupMenuButton<ReportFormat>(
              tooltip: 'Placed in a class',
              icon: const Icon(Icons.download),
              enabled: !_sharing,
              onSelected: _shareAllocated,
              itemBuilder: (_) => const [
                PopupMenuItem(
                  value: ReportFormat.xlsx,
                  child: Text('Placed, as Excel'),
                ),
                PopupMenuItem(
                  value: ReportFormat.pdf,
                  child: Text('Placed, as PDF'),
                ),
              ],
            ),
        ],
      ),
      body: ListView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        children: [
          _filters(
            // Only someone who reaches both genders chooses one.
            choosesGender: capabilities.choosesRegistrationsGender,
            answered: listing.asData?.value.gender,
          ),
          ...listing.when(
            loading: () => [
              const Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: CircularProgressIndicator()),
              ),
            ],
            error: (_, _) => [
              const Text('The registrations could not be loaded.'),
              const SizedBox(height: 12),
              Align(
                alignment: Alignment.centerLeft,
                child: ElevatedButton(
                  onPressed: _reload,
                  child: const Text('Try again'),
                ),
              ),
            ],
            data: (value) => value.body,
          ),
        ],
      ),
    );
  }

  /// One column, so the search field keeps its text when the period menu above
  /// it comes and goes.
  Widget _filters({required bool choosesGender, required int? answered}) {
    // As on the web, the period is set aside while searching; a removal has
    // no registration period.
    final hasPeriod = _category != _Category.removed && _search.trim().isEmpty;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (choosesGender) ...[
          SegmentedButton<int>(
            segments: const [
              ButtonSegment(value: 1, label: Text('Gents')),
              ButtonSegment(value: 2, label: Text('Ladies')),
            ],
            selected: {_gender ?? answered ?? 1},
            onSelectionChanged: (choice) =>
                _filter(() => _gender = choice.first),
          ),
          const SizedBox(height: 12),
        ],
        if (!widget.manages) ...[
          DropdownButtonFormField<_Category>(
            key: const Key('registration-category'),
            initialValue: _category,
            decoration: const InputDecoration(labelText: 'Show'),
            items: [
              for (final c in _Category.values)
                DropdownMenuItem(value: c, child: Text(c.label)),
            ],
            onChanged: (c) => _filter(() => _category = c ?? _category),
          ),
          const SizedBox(height: 12),
        ],
        if (hasPeriod) ...[
          DropdownButtonFormField<RegistrationPeriod>(
            key: const ValueKey('registration-period'),
            initialValue: _period,
            decoration: const InputDecoration(labelText: 'Registered'),
            items: [
              for (final p in RegistrationPeriod.values)
                DropdownMenuItem(value: p, child: Text(p.label)),
            ],
            onChanged: (p) => _filter(() => _period = p ?? _period),
          ),
          const SizedBox(height: 12),
        ],
        ReportSearchField(
          key: const ValueKey('registration-search'),
          hint: _category == _Category.removed
              ? 'Search by name, place or class'
              : 'Search by name or place',
          onChanged: (value) => _filter(() => _search = value),
        ),
        const SizedBox(height: 12),
      ],
    );
  }

  _Listing _waiting(UnplacedRegistrations data) => _registrants(
    data,
    what: 'waiting to be placed',
    none: 'Nobody is waiting to be placed.',
    card: (r) => _RegistrantCard(
      registrant: r,
      canReject:
          widget.manages &&
          ref.watch(capabilitiesProvider).canRejectRegistrations,
      onPlace: widget.manages ? () => _place(r) : null,
      onReject: () => _reject(r),
    ),
  );

  _Listing _newly(UnplacedRegistrations data) => _registrants(
    data,
    what: 'newly registered',
    none: 'Nobody is newly registered.',
    card: (r) => _RegistrantCard(registrant: r),
  );

  _Listing _registrants(
    UnplacedRegistrations data, {
    required String what,
    required String none,
    required Widget Function(Registrant) card,
  }) {
    final searching = _search.trim().isNotEmpty;
    final now = DateTime.now();
    final shown = [
      for (final r in data.registrants)
        if (searching
            ? matchesSearch(_search, [r.name, r.city, r.country])
            : _period.includes(r.registeredOn, now))
          r,
    ];
    return (
      gender: data.gender,
      empty: data.registrants.isEmpty,
      body: data.registrants.isEmpty
          ? [Text(none)]
          : _list(
              total: data.registrants.length,
              found: shown.length,
              what: what,
              complete: data.complete,
              // The waiting list has always shown everyone at once.
              cards: [
                for (final r
                    in _category == _Category.waiting
                        ? shown
                        : shown.take(_limit))
                  card(r),
              ],
            ),
    );
  }

  _Listing _removed(RemovedRegistrations data) {
    final shown = [
      for (final p in data.people)
        if (matchesSearch(_search, [
          p.details.name,
          p.details.city,
          p.details.country,
          p.left.classCode ?? '',
        ]))
          p,
    ];
    return (
      gender: data.gender,
      empty: data.people.isEmpty,
      body: data.people.isEmpty
          ? [const Text('Nobody has been removed from a class.')]
          : _list(
              total: data.people.length,
              found: shown.length,
              what: 'removed from a class',
              complete: data.complete,
              cards: [
                for (final p in shown.take(_limit))
                  RemovedCard(key: ValueKey(p.details.token), person: p),
              ],
            ),
    );
  }

  /// The count, then the cards of those [found], with more on request.
  List<Widget> _list({
    required int total,
    required int found,
    required String what,
    required bool complete,
    required List<Widget> cards,
  }) {
    final none = _search.trim().isNotEmpty
        ? 'No one matches your search.'
        : 'No one registered in this period.';
    return [
      Text(found == total ? '$total $what' : '$found of $total $what'),
      if (!complete) const Text('Showing the 5000 most recent only.'),
      const SizedBox(height: 12),
      if (found == 0) Text(none) else CardColumns(children: cards),
      if (cards.length < found)
        TextButton(
          onPressed: () => setState(() => _limit += _pageSize),
          child: const Text('Show more'),
        ),
    ];
  }
}

class _RegistrantCard extends StatefulWidget {
  const _RegistrantCard({
    required this.registrant,
    this.canReject = false,
    this.onPlace,
    this.onReject,
  });

  final Registrant registrant;
  final bool canReject;

  /// Null where the card only lists the person.
  final VoidCallback? onPlace;
  final VoidCallback? onReject;

  @override
  State<_RegistrantCard> createState() => _RegistrantCardState();
}

class _RegistrantCardState extends State<_RegistrantCard> {
  bool _expanded = false;

  @override
  Widget build(BuildContext context) {
    final registrant = widget.registrant;
    final textTheme = Theme.of(context).textTheme;
    final muted = textTheme.bodySmall?.copyWith(color: AppTheme.mediumText);
    final wants = [
      if (registrant.preferredLocation.isNotEmpty)
        'Prefers ${registrant.preferredLocation}',
      if (registrant.requestedClass.isNotEmpty)
        'Asked for ${registrant.requestedClass}',
    ];

    return Card(
      margin: const EdgeInsets.only(bottom: 8),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              registrant.name,
              style: textTheme.titleSmall?.copyWith(
                fontWeight: FontWeight.bold,
              ),
            ),
            if (registrant.place.isNotEmpty)
              Text(registrant.place, style: muted),
            if (wants.isNotEmpty) ...[
              const SizedBox(height: 4),
              Text(wants.join(' · ')),
            ],
            const SizedBox(height: 4),
            Text(
              '${registrant.status} · registered ${registrant.registeredOn}',
              style: muted,
            ),
            if (_expanded) RegistrantDetails(registrant),
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              children: [
                TextButton(
                  onPressed: () => setState(() => _expanded = !_expanded),
                  child: Text(_expanded ? 'Hide details' : 'Details'),
                ),
                if (widget.onPlace != null)
                  FilledButton(
                    onPressed: widget.onPlace,
                    child: const Text('Place'),
                  ),
                if (widget.canReject)
                  OutlinedButton(
                    onPressed: widget.onReject,
                    child: const Text('Reject'),
                  ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
