import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/network/api_client.dart';
import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_manage.dart';
import '../../../core/router/route_config.dart';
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
/// Disconnect. A super admin also sees everyone's, and the changes AI apps made.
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
          for (final app in mine.apps) _row(app, anyones: false),
        ],
      );

  List<Widget> _everyones() => [
    const SizedBox(height: AppTheme.sectionSpacing),
    const AppSectionHeader(title: "Everyone's"),
    const SizedBox(height: AppTheme.spacingMD),
    AppSurfaceCard(
      child: ListTile(
        contentPadding: EdgeInsets.zero,
        title: const Text('Changes made by AI apps'),
        trailing: const Icon(Icons.chevron_right),
        onTap: () => context.push(AppRoutes.connectedChanges),
      ),
    ),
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

  Widget _row(ConnectedApp app, {required bool anyones}) {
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
