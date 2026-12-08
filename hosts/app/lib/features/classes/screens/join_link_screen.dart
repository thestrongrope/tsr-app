import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/network/api_client.dart';
import '../../../core/router/deep_link_provider.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../auth/models/auth_state.dart';
import '../../auth/providers/auth_provider.dart';
import '../providers/classes_provider.dart';

/// The class a join link names: `GET /join/{code}`, public. [open] is false
/// for a class that is no longer taking members.
class JoinPreview {
  const JoinPreview({
    required this.name,
    required this.level,
    required this.language,
    required this.gender,
    required this.open,
  });

  final String name;
  final String level;
  final String language;
  final String gender;
  final bool open;

  factory JoinPreview.fromJson(Map<String, dynamic> json) => JoinPreview(
    name: (json['name'] as String?) ?? '',
    level: (json['level'] as String?) ?? '',
    language: (json['language'] as String?) ?? '',
    gender: (json['gender'] as String?) ?? '',
    open: json['open'] == true,
  );
}

/// Null when the code names no class (the server answers 404).
final joinPreviewProvider = FutureProvider.autoDispose
    .family<JoinPreview?, String>((ref, code) async {
      try {
        final json = await ApiClient().get<Map<String, dynamic>>(
          '/join/${Uri.encodeComponent(code)}',
        );
        return JoinPreview.fromJson(json);
      } on ApiException catch (e) {
        if (e.statusCode == 404) return null;
        rethrow;
      }
    });

/// A join link (#815, #816, #817): shows the class the link names. A signed-out
/// member signs in and returns here; a signed-in member joins here, in the app.
class JoinLinkScreen extends ConsumerStatefulWidget {
  const JoinLinkScreen({super.key, required this.code});

  final String code;

  @override
  ConsumerState<JoinLinkScreen> createState() => _JoinLinkScreenState();
}

class _JoinLinkScreenState extends ConsumerState<JoinLinkScreen> {
  bool _joining = false;

  /// The server's message once the call answered 200.
  String? _joinedMessage;

  /// The server's refusal, until the next try.
  String? _error;

  @override
  Widget build(BuildContext context) {
    final code = widget.code;
    final preview = ref.watch(joinPreviewProvider(code));
    final signedIn =
        ref.watch(authStateProvider).status == AuthStatus.authenticated;

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Join a class')),
      body: preview.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (e, _) => AppErrorView(
          error: e,
          onRetry: () => ref.invalidate(joinPreviewProvider(code)),
        ),
        data: (p) => p == null
            ? const _Message(
                'We could not find this class. The link may be wrong.',
              )
            : _ClassPreview(
                preview: p,
                signedIn: signedIn,
                joining: _joining,
                joinedMessage: _joinedMessage,
                error: _error,
                onSignIn: () {
                  ref
                      .read(pendingDeepLinkProvider.notifier)
                      .setPendingLink('/join/$code');
                  context.push(AppRoutes.login);
                },
                onJoin: _join,
                onGoToClasses: () => context.go(AppRoutes.classes),
              ),
      ),
    );
  }

  Future<void> _join() async {
    if (_joining) return;
    setState(() {
      _joining = true;
      _error = null;
    });
    try {
      final result = await ref
          .read(classesRepositoryProvider)
          .joinClass(widget.code);
      await ref.read(classesProvider.notifier).loadClasses(allowSaved: false);
      if (!mounted) return;
      setState(() => _joinedMessage = result.message);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _error = userMessage(e));
    } finally {
      if (mounted) setState(() => _joining = false);
    }
  }
}

class _Message extends StatelessWidget {
  const _Message(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Center(
    child: Padding(
      padding: const EdgeInsets.all(AppTheme.spacing2XL),
      child: Text(
        text,
        textAlign: TextAlign.center,
        style: Theme.of(context).textTheme.titleMedium,
      ),
    ),
  );
}

class _ClassPreview extends StatelessWidget {
  const _ClassPreview({
    required this.preview,
    required this.signedIn,
    required this.joining,
    required this.joinedMessage,
    required this.error,
    required this.onSignIn,
    required this.onJoin,
    required this.onGoToClasses,
  });

  final JoinPreview preview;
  final bool signedIn;
  final bool joining;
  final String? joinedMessage;
  final String? error;
  final VoidCallback onSignIn;
  final VoidCallback onJoin;
  final VoidCallback onGoToClasses;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    final details = [
      preview.level,
      preview.language,
      preview.gender,
    ].where((s) => s.isNotEmpty).join(' · ');

    return ListView(
      padding: const EdgeInsets.all(AppTheme.spacingLG),
      children: [
        AppSurfaceCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(preview.name, style: textTheme.titleLarge),
              if (details.isNotEmpty) ...[
                const SizedBox(height: AppTheme.spacingSM),
                Text(details, style: textTheme.bodyMedium),
              ],
            ],
          ),
        ),
        const SizedBox(height: AppTheme.spacing2XL),
        if (!preview.open)
          Text(
            'This class is not taking new members.',
            style: textTheme.titleMedium,
          )
        else if (!signedIn)
          ElevatedButton(
            onPressed: onSignIn,
            child: const Text('Sign in to join'),
          )
        else if (joinedMessage != null) ...[
          Text(joinedMessage!, style: textTheme.titleMedium),
          const SizedBox(height: AppTheme.spacingLG),
          ElevatedButton(
            onPressed: onGoToClasses,
            child: const Text('Go to Classes'),
          ),
        ] else ...[
          if (error != null) ...[
            Text(error!, style: textTheme.titleMedium),
            const SizedBox(height: AppTheme.spacingLG),
          ],
          ElevatedButton(
            onPressed: joining ? null : onJoin,
            child: joining
                ? const SizedBox(
                    height: 20,
                    width: 20,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                : const Text('Join this class'),
          ),
        ],
      ],
    );
  }
}
