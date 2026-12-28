import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/network/api_client.dart';
import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_manage.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/widgets.dart';
import '../models/connected_app.dart';
import '../providers/connected_apps_provider.dart';

final _date = DateFormat('d MMM y');

String _when(ConnectedApp app) {
  final connected = 'Connected ${_date.format(app.connectedAt.toLocal())}.';
  final lastUsed = app.lastUsedAt;
  return lastUsed == null
      ? '$connected Not used yet.'
      : '$connected Last used ${_date.format(lastUsed.toLocal())}.';
}

/// Connected apps (535): the address to give an AI app, what is connected, and
/// Disconnect. A super admin also sees everyone's.
class ConnectedAppsScreen extends ConsumerStatefulWidget {
  const ConnectedAppsScreen({super.key});

  @override
  ConsumerState<ConnectedAppsScreen> createState() =>
      _ConnectedAppsScreenState();
}

class _ConnectedAppsScreenState extends ConsumerState<ConnectedAppsScreen> {
  /// A change is being saved; nothing else is started until it is done.
  bool _saving = false;

  void _reload() {
    ref.invalidate(connectedAppsProvider);
    ref.invalidate(everyonesAppsProvider);
  }

  Future<bool> _confirmed(ConnectedApp app) async {
    final person = app.person;
    final whose = person == null ? 'your account' : "$person's account";
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Disconnect'),
        content: Text('${app.app} will no longer read from $whose.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(context).pop(true),
            child: const Text('Disconnect'),
          ),
        ],
      ),
    );
    return yes ?? false;
  }

  Future<void> _disconnect(ConnectedApp app, {required bool anyones}) async {
    if (_saving || !await _confirmed(app) || !mounted) return;
    setState(() => _saving = true);
    final messenger = ScaffoldMessenger.of(context);
    final repository = ref.read(connectedAppsRepositoryProvider);
    try {
      await (anyones
          ? repository.disconnectAny(app.id)
          : repository.disconnect(app.id));
      if (mounted) _reload();
    } catch (e) {
      final gone = e is ApiException && e.statusCode == 404;
      if (gone && mounted) _reload();
      messenger.showSnackBar(
        SnackBar(
          content: Text(
            gone ? 'That app was already disconnected.' : userMessage(e),
          ),
        ),
      );
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  /// What the person agrees to before an app may ask about students
  /// (REP-R118).
  Future<bool> _agreed(String app) async {
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Student attendance'),
        scrollable: true,
        content: Text(
          '$app may ask for the attendance of one student or one class at a '
          'time, only for students whose report you may open.\n\n'
          'When part of a name matches several students, it is given up to 10 '
          'names with their class codes.\n\n'
          "The students' names and attendance, children's too, go to the "
          'company behind $app, and TSR cannot take them back.\n\n'
          'You can switch this off here at any time, for what comes after.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(context).pop(true),
            child: const Text('Allow'),
          ),
        ],
      ),
    );
    return yes ?? false;
  }

  /// The switch shows what the server holds, so a failure leaves it as it was.
  Future<void> _setStudents(ConnectedApp app, {required bool allow}) async {
    if (_saving || (allow && !await _agreed(app.app)) || !mounted) return;
    setState(() => _saving = true);
    final messenger = ScaffoldMessenger.of(context);
    final repository = ref.read(connectedAppsRepositoryProvider);
    try {
      await (allow
          ? repository.allowStudents(app.id)
          : repository.stopStudents(app.id));
      if (mounted) _reload();
    } catch (e) {
      if (e is ApiException && e.statusCode == 404 && mounted) _reload();
      messenger.showSnackBar(SnackBar(content: Text(userMessage(e))));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  Future<void> _copy(String address) async {
    final messenger = ScaffoldMessenger.of(context);
    try {
      await Clipboard.setData(ClipboardData(text: address));
      messenger.showSnackBar(const SnackBar(content: Text('Address copied')));
    } on PlatformException {
      messenger.showSnackBar(
        const SnackBar(content: Text("Couldn't copy the address.")),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final superAdmin = ref.watch(capabilitiesProvider).canManagePermissions;
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Connected apps')),
      body: ContentWidthCap(
        child: RefreshIndicator(
          onRefresh: () async => _reload(),
          child: ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.all(AppTheme.screenPadding),
            children: [..._mine(), if (superAdmin) ..._everyones()],
          ),
        ),
      ),
    );
  }

  List<Widget> _mine() => ref
      .watch(connectedAppsProvider)
      .when(
        loading: () => const [Center(child: CircularProgressIndicator())],
        error: (e, _) => [AppErrorView(error: e, onRetry: _reload)],
        data: (mine) => [
          if (mine.canConnect) _address(mine.address),
          const SizedBox(height: AppTheme.sectionSpacing),
          const AppSectionHeader(title: 'Your apps'),
          const SizedBox(height: AppTheme.spacingMD),
          if (mine.apps.isEmpty) const Text('No apps are connected.'),
          for (final app in mine.apps)
            _row(app, anyones: false, students: mine.students),
        ],
      );

  List<Widget> _everyones() => [
    const SizedBox(height: AppTheme.sectionSpacing),
    const AppSectionHeader(title: "Everyone's"),
    const SizedBox(height: AppTheme.spacingMD),
    ...ref
        .watch(everyonesAppsProvider)
        .when(
          loading: () => const [Center(child: CircularProgressIndicator())],
          error: (e, _) => [AppErrorView(error: e, onRetry: _reload)],
          data: (apps) => [
            if (apps.isEmpty) const Text('Nobody has connected an app.'),
            for (final app in apps) _row(app, anyones: true),
          ],
        ),
  ];

  Widget _address(String address) => AppSurfaceCard(
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(child: SelectableText(address)),
            IconButton(
              tooltip: 'Copy address',
              icon: const Icon(Icons.copy_outlined),
              onPressed: () => _copy(address),
            ),
          ],
        ),
        const SizedBox(height: AppTheme.spacingSM),
        const Text(
          'In Claude or ChatGPT, open the connector settings, add a custom '
          'connector and paste this address.',
        ),
      ],
    ),
  );

  /// [students]: the person may allow this. An app already allowed keeps its
  /// switch, to turn it off.
  Widget _row(
    ConnectedApp app, {
    required bool anyones,
    bool students = false,
  }) {
    final person = app.person;
    return Padding(
      key: ValueKey('${anyones ? 'any' : 'mine'}-${app.id}'),
      padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
      child: AppSurfaceCard(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(app.app, style: Theme.of(context).textTheme.titleMedium),
            if (person != null) Text(person),
            Text(_when(app)),
            if (anyones && app.studentsAllowed)
              const Text('May ask about student attendance'),
            if (!anyones && (students || app.studentsAllowed))
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text('Student attendance'),
                value: app.studentsAllowed,
                onChanged: _saving
                    ? null
                    : (allow) => _setStudents(app, allow: allow),
              ),
            Align(
              alignment: Alignment.centerRight,
              child: TextButton(
                onPressed: _saving
                    ? null
                    : () => _disconnect(app, anyones: anyones),
                child: const Text('Disconnect'),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
