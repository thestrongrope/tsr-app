import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/network/api_client.dart';
import '../../../core/providers/permissions_provider.dart';
import '../../../core/router/deep_link_provider.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../auth/providers/auth_provider.dart';
import '../models/connected_app.dart';
import '../providers/connected_apps_provider.dart';

const _gone =
    'This request has expired or was already used. Start again from your AI '
    'app.';
const _notPermitted = 'This account may not connect an AI app.';
const _noWayBack =
    'Could not go back to your AI app. Start again from your AI app.';

/// The plain words for a refusal that trying again cannot change, or null.
String? _refusal(Object error) => switch (error) {
  ApiException(statusCode: 404) => _gone,
  ApiException(statusCode: 403) => _notPermitted,
  _ => null,
};

/// Nothing but a web address is opened.
Uri? _webAddress(String address) {
  final uri = Uri.tryParse(address);
  if (uri == null || !uri.hasAuthority) return null;
  return uri.isScheme('https') || uri.isScheme('http') ? uri : null;
}

final _requestIdShape = RegExp(r'^[A-Za-z0-9_-]{1,200}$');

/// The Allow page (535): an AI app asks to connect, and the person says yes or
/// no. A signed-out person signs in first and returns here.
class ConnectScreen extends ConsumerStatefulWidget {
  const ConnectScreen({super.key, required this.requestId});

  final String? requestId;

  @override
  ConsumerState<ConnectScreen> createState() => _ConnectScreenState();
}

class _ConnectScreenState extends ConsumerState<ConnectScreen> {
  /// Set before the first await, so a second press finds it set.
  bool _posting = false;

  /// What replaces the page once the answer was given or cannot be.
  String? _result;

  /// The box for feedback, which only the person ticks.
  bool _feedback = false;

  /// The box for MCQ drafts, which only the person ticks.
  bool _mcqs = false;

  /// [changes], [feedback] and [mcqs] are the consents, each sent only when the page
  /// offered it.
  Future<void> _answer(
    String id, {
    required bool allow,
    bool changes = false,
    bool feedback = false,
    bool mcqs = false,
  }) async {
    if (_posting) return;
    setState(() => _posting = true);
    try {
      final repository = ref.read(connectedAppsRepositoryProvider);
      final redirect = allow
          ? await repository.allow(
              id,
              changes: changes,
              feedback: feedback,
              mcqs: mcqs,
            )
          : await repository.refuse(id);
      if (!mounted) return;
      final opened = await _goBack(redirect);
      if (!mounted) return;
      setState(
        () => _result = opened
            ? 'Going back to your AI app. You can close this page once it is open.'
            : _noWayBack,
      );
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _posting = false;
        _result = _refusal(e);
      });
      if (_result == null) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(userMessage(e))));
      }
    }
  }

  /// False when [redirect] could not be opened. The request is answered by
  /// then, so this is the end of the page either way.
  Future<bool> _goBack(String redirect) async {
    final uri = _webAddress(redirect);
    if (uri == null) return false;
    try {
      return await ref.read(openRedirectProvider)(uri);
    } on PlatformException {
      return false;
    }
  }

  /// The request is kept, so signing in again comes back here.
  Future<void> _useAnotherAccount(String id) async {
    ref
        .read(pendingDeepLinkProvider.notifier)
        .setPendingLink(AppRoutes.connectPath(id));
    await ref.read(authStateProvider.notifier).signOut();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    backgroundColor: AppTheme.backgroundLight,
    appBar: AppBar(title: const Text('Connect an app')),
    body: ContentWidthCap(child: _body()),
  );

  Widget _body() {
    final id = widget.requestId;
    if (id == null || !_requestIdShape.hasMatch(id)) {
      return const _Ended(_gone);
    }
    final result = _result;
    if (result != null) return _Ended(result);
    return ref
        .watch(connectRequestProvider(id))
        .when(
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (e, _) {
            final refusal = _refusal(e);
            if (refusal != null) return _Ended(refusal);
            return AppErrorView(
              error: e,
              onRetry: () => ref.invalidate(connectRequestProvider(id)),
            );
          },
          data: (request) => _form(id, request),
        );
  }

  Widget _form(String id, ConnectRequest request) {
    final user = ref.watch(currentUserProvider);
    final text = Theme.of(context).textTheme;
    // The box below sends messages, so the page must not deny that it can.
    final noMessages = request.feedback ? '' : ' It cannot send messages.';
    // Until the permissions are loaded, the longer words stand.
    final held = ref.watch(permissionsProvider);
    final translatesOnly = held.isMemberAnswer && !held.payload!.canReadReports;
    final reads = translatesOnly
        ? ' It can read the standard MCQs you may translate. What it reads '
              'goes to the company behind that app. TSR keeps what was asked, '
              'not the answers.'
        : ' It can read the reports you may open, and look up people and '
              'classes you may see: names, contact details, attendance, MCQ '
              'results, recitation and who came to team meetings, children '
              'too. It can also read your own history of reports, with what '
              'you searched for. What it reads goes to the company behind that '
              'app. It can also save queries for you, which only you see; TSR '
              'keeps what was asked, not the answers.';
    return ListView(
      padding: const EdgeInsets.all(AppTheme.spacingLG),
      children: [
        Text.rich(
          TextSpan(
            children: [
              TextSpan(
                text: request.app,
                style: const TextStyle(fontWeight: FontWeight.bold),
              ),
              TextSpan(
                text: ' wants to connect to TSR as you.$reads$noMessages',
              ),
            ],
          ),
          style: text.titleMedium,
        ),
        if (request.changes) ...[
          const SizedBox(height: AppTheme.spacingLG),
          Text(
            'It can also make changes as you, after showing you each one: '
            'teams, classes and students. It cannot change roles or '
            'permissions, ${request.feedback ? 'or delete members.' : 'delete members or send messages.'}',
            style: text.titleMedium,
          ),
        ],
        if (request.feedback) ...[
          const SizedBox(height: AppTheme.spacingLG),
          CheckboxListTile(
            value: _feedback,
            onChanged: _posting
                ? null
                : (v) => setState(() => _feedback = v ?? false),
            controlAffinity: ListTileControlAffinity.leading,
            contentPadding: EdgeInsets.zero,
            title: const Text(
              'Also let it read the feedback members sent, answer it, and record '
              "a member's request. That member gets a message each time.",
            ),
            subtitle: const Text('Without this it cannot send messages.'),
          ),
        ],
        if (request.mcqs) ...[
          const SizedBox(height: AppTheme.spacingLG),
          CheckboxListTile(
            value: _mcqs,
            onChanged: _posting
                ? null
                : (v) => setState(() => _mcqs = v ?? false),
            controlAffinity: ListTileControlAffinity.leading,
            contentPadding: EdgeInsets.zero,
            title: const Text(
              'Also let it save draft translations of MCQs. A person approves '
              'each one in TSR before a class gets it.',
            ),
          ),
        ],
        const SizedBox(height: AppTheme.spacingLG),
        // Someone else's request looks the same, and the next page's address
        // holds the code that lets its sender in.
        Text(
          'Only allow this if you were just adding TSR to that app yourself. Never '
          'send anyone the address of the page that opens next.',
          style: text.bodyMedium,
        ),
        const SizedBox(height: AppTheme.spacingLG),
        if (user != null)
          Text(
            'Signed in as ${user.name} (${user.email})',
            style: text.bodyMedium,
          ),
        Align(
          alignment: Alignment.centerLeft,
          child: TextButton(
            onPressed: _posting ? null : () => _useAnotherAccount(id),
            child: const Text('Use another account'),
          ),
        ),
        const SizedBox(height: AppTheme.spacingLG),
        ElevatedButton(
          onPressed: _posting
              ? null
              : () => _answer(
                  id,
                  allow: true,
                  changes: request.changes,
                  feedback: request.feedback && _feedback,
                  mcqs: request.mcqs && _mcqs,
                ),
          child: const Text('Allow'),
        ),
        const SizedBox(height: AppTheme.spacingMD),
        OutlinedButton(
          onPressed: _posting ? null : () => _answer(id, allow: false),
          child: const Text('Cancel'),
        ),
      ],
    );
  }
}

class _Ended extends StatelessWidget {
  const _Ended(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Center(
    child: Padding(
      padding: const EdgeInsets.all(AppTheme.spacing2XL),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(
            text,
            textAlign: TextAlign.center,
            style: Theme.of(context).textTheme.titleMedium,
          ),
          const SizedBox(height: AppTheme.spacingLG),
          OutlinedButton(
            onPressed: () => context.go(AppRoutes.home),
            child: const Text('Go to home'),
          ),
        ],
      ),
    ),
  );
}
