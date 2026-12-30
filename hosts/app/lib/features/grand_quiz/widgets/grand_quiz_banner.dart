import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:url_launcher/url_launcher.dart';

import '../models/quiz_info.dart';
import '../providers/grand_quiz_provider.dart';
import '../../../core/router/route_config.dart';
import '../../../core/services/app_analytics.dart';

/// A beautiful, modern banner widget for Grand/Mega Quiz events
///
/// Displays quiz info with dynamic theming based on API colors,
/// countdown timers, episode progress, and registration actions.
class GrandQuizBanner extends ConsumerStatefulWidget {
  const GrandQuizBanner({super.key, this.open = _launchUrl});

  /// Opens an address outside the app. A test replaces it.
  final Future<void> Function(String url) open;

  @override
  ConsumerState<GrandQuizBanner> createState() => _GrandQuizBannerState();
}

class _GrandQuizBannerState extends ConsumerState<GrandQuizBanner>
    with SingleTickerProviderStateMixin {
  Timer? _countdownTimer;
  late AnimationController _shimmerController;

  @override
  void initState() {
    super.initState();
    _shimmerController = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 2000),
    );

    // Load quiz info on init
    WidgetsBinding.instance.addPostFrameCallback((_) {
      ref.read(grandQuizProvider.notifier).loadQuizInfo();
    });

    // Start countdown timer for live updates
    _countdownTimer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (mounted) setState(() {});
    });
  }

  /// The pulse repeats for ever, so it stops when the member has turned
  /// animations off. That is also what lets Patrol's pumpAndSettle finish.
  /// Android reports that as disableAnimations; iOS only as Reduce Motion.
  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final animationsOff = MediaQuery.maybeDisableAnimationsOf(context) ?? false;
    final iosReduceMotion = View.of(
      context,
    ).platformDispatcher.accessibilityFeatures.reduceMotion;
    if (animationsOff || iosReduceMotion) {
      _shimmerController.stop();
      return;
    }
    if (!_shimmerController.isAnimating) _shimmerController.repeat();
  }

  @override
  void dispose() {
    _countdownTimer?.cancel();
    _shimmerController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final quizState = ref.watch(grandQuizProvider);
    final quizInfo = quizState.quizInfo;

    // Don't show if no quiz or offline
    if (!quizState.shouldShowBanner || quizInfo == null) {
      return const SizedBox.shrink();
    }

    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16),
      child: _QuizBannerCard(
        quizInfo: quizInfo,
        shimmerController: _shimmerController,
        onTap: () => _handleBannerTap(quizInfo),
        onActionTap: () => _handleActionTap(quizInfo),
        onEpisodeTap: (url) {
          // An episode of our own quiz is taken in the app.
          if (quizInfo.competitionId != null) {
            _openOwnQuiz(Uri.parse(url).path);
            return;
          }
          AppAnalytics.grandQuizOpened();
          _open(url);
        },
        actionText: _getActionText(quizInfo),
        actionIcon: _getActionIcon(quizInfo),
        onRules: quizInfo.competitionId == null
            ? null
            : () => context.push('/quiz/${quizInfo.competitionId}/rules'),
        onWinners: quizInfo.competitionId == null || quizInfo.winnersUrl == null
            ? null
            : () => context.push('/quiz/${quizInfo.competitionId}/winners'),
      ),
    );
  }

  /// Opens [url], or says so when the phone cannot (offline, no app for it).
  Future<void> _open(String url) async {
    final messenger = ScaffoldMessenger.of(context);
    try {
      await widget.open(url);
    } on PlatformException catch (e) {
      debugPrint('Quiz link not opened: $e');
      messenger.showSnackBar(
        const SnackBar(
          content: Text(
            "Couldn't open the link. Check your connection and try again.",
          ),
        ),
      );
    }
  }

  /// A live quiz of our own is taken in the app, also by who cannot win or
  /// enter: its first screen says why. A Mega quiz opens on its episodes.
  String? _ownQuizRoute(QuizInfo quizInfo) {
    final id = quizInfo.competitionId;
    if (id == null || quizInfo.needsSignIn || !quizInfo.isLive) return null;
    return quizInfo.isMegaQuiz ? '/quiz/$id' : '/quiz/$id/1';
  }

  void _openOwnQuiz(String route) {
    AppAnalytics.grandQuizOpened();
    context.push(route);
  }

  void _handleBannerTap(QuizInfo quizInfo) {
    if (_ownQuizRoute(quizInfo) case final route?) {
      _openOwnQuiz(route);
      return;
    }
    // Open YouTube channel for live quizzes
    if (quizInfo.isLive && quizInfo.youtubeUrl != null) {
      _open(quizInfo.youtubeUrl!);
    }
  }

  void _handleActionTap(QuizInfo quizInfo) {
    if (quizInfo.needsSignIn) {
      context.push(AppRoutes.login);
      return;
    }
    if (_ownQuizRoute(quizInfo) case final route?) {
      _openOwnQuiz(route);
      return;
    }
    final preferredUrl = _resolvePreferredActionUrl(quizInfo);
    if (preferredUrl != null) {
      AppAnalytics.grandQuizOpened();
      _open(preferredUrl);
    }
  }

  String? _resolvePreferredActionUrl(QuizInfo quizInfo) {
    final episodeFormUrl = _resolveEpisodeFormUrl(quizInfo);
    if (episodeFormUrl != null) {
      return episodeFormUrl;
    }
    return quizInfo.youtubeUrl;
  }

  String? _resolveEpisodeFormUrl(QuizInfo quizInfo) {
    // A member the quiz leaves out is not offered the form (#868).
    if (!quizInfo.canTakePart) return null;

    final episode = quizInfo.currentOrNextEpisode;
    final participation = episode?.participation;

    final formId = participation?.formId ?? episode?.formId;
    final formBaseUrl = participation?.formBaseUrl;

    if (formId == null || formId.isEmpty) {
      return null;
    }

    if (formBaseUrl != null && formBaseUrl.isNotEmpty) {
      return formBaseUrl.replaceAll('{form_id}', formId);
    }

    return 'https://docs.google.com/forms/d/e/$formId/viewform';
  }

  IconData _getActionIcon(QuizInfo quizInfo) {
    if (quizInfo.needsSignIn) return Icons.login;
    if (_ownQuizRoute(quizInfo) != null) return Icons.play_arrow_rounded;
    if (_resolveEpisodeFormUrl(quizInfo) != null) {
      return Icons.description_outlined;
    }
    if (quizInfo.isLive) return Icons.play_arrow_rounded;
    if (quizInfo.isRegistered) return Icons.ondemand_video;
    if (quizInfo.isUpcoming) return Icons.ondemand_video;
    return Icons.arrow_forward_rounded;
  }

  String _getActionText(QuizInfo quizInfo) {
    if (quizInfo.needsSignIn) return 'Sign in to take part';
    if (_ownQuizRoute(quizInfo) != null) return 'Open the quiz';
    if (_resolveEpisodeFormUrl(quizInfo) != null) {
      return 'Quiz Link';
    }
    if (quizInfo.isLive) return 'Watch Live Now';
    if (quizInfo.isRegistered) return 'Go to YouTube Channel';
    if (quizInfo.isUpcoming) return 'Go to YouTube Channel';
    return 'View Details';
  }
}

Future<void> _launchUrl(String url) async {
  final uri = Uri.parse(url);
  if (await canLaunchUrl(uri)) {
    await launchUrl(uri, mode: LaunchMode.platformDefault);
  }
}

/// The main banner card with all quiz information
class _QuizBannerCard extends StatelessWidget {
  final QuizInfo quizInfo;
  final AnimationController shimmerController;
  final VoidCallback onTap;
  final VoidCallback onActionTap;
  final void Function(String url) onEpisodeTap;
  final String actionText;
  final IconData actionIcon;

  /// Set for a quiz of our own, which has a rules page in the app.
  final VoidCallback? onRules;

  /// Set once that quiz's winners are published.
  final VoidCallback? onWinners;

  const _QuizBannerCard({
    required this.quizInfo,
    required this.shimmerController,
    required this.onTap,
    required this.onActionTap,
    required this.onEpisodeTap,
    required this.actionText,
    required this.actionIcon,
    this.onRules,
    this.onWinners,
  });

  static Widget _link(String key, String label, VoidCallback onPressed) =>
      TextButton(
        key: Key(key),
        onPressed: onPressed,
        style: TextButton.styleFrom(foregroundColor: Colors.white),
        child: Text(label),
      );

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      onTap: onTap,
      child: Container(
        decoration: BoxDecoration(
          gradient: LinearGradient(
            colors: [quizInfo.colors.primary, quizInfo.colors.secondary],
            begin: Alignment.topLeft,
            end: Alignment.bottomRight,
          ),
          borderRadius: BorderRadius.circular(16),
          boxShadow: [
            BoxShadow(
              color: quizInfo.colors.primary.withValues(alpha: 0.22),
              blurRadius: 12,
              offset: const Offset(0, 4),
              spreadRadius: 0,
            ),
          ],
        ),
        child: ClipRRect(
          borderRadius: BorderRadius.circular(16),
          child: Stack(
            fit: StackFit.passthrough,
            children: [
              // Main content (this determines the size)
              Padding(
                padding: const EdgeInsets.all(14),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    // Top row: Badge + Status
                    _TopRow(
                      quizInfo: quizInfo,
                      shimmerController: shimmerController,
                    ),
                    const SizedBox(height: 10),

                    // Quiz name
                    Text(
                      quizInfo.name,
                      style: const TextStyle(
                        color: Colors.white,
                        fontSize: 18,
                        fontWeight: FontWeight.bold,
                        letterSpacing: -0.5,
                        height: 1.2,
                      ),
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                    ),
                    const SizedBox(height: 4),

                    // Description/Dates
                    Text(
                      quizInfo.description,
                      style: TextStyle(
                        color: Colors.white.withValues(alpha: 0.9),
                        fontSize: 12,
                        fontWeight: FontWeight.w500,
                      ),
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                    ),
                    const SizedBox(height: 10),

                    // Episode progress for mega quizzes
                    if (quizInfo.isMegaQuiz && quizInfo.episodes != null)
                      _EpisodeProgress(
                        episodes: quizInfo.episodes!,
                        // A member the quiz leaves out is offered none (#868).
                        onOpen: quizInfo.canTakePart ? onEpisodeTap : null,
                      ),

                    // Status message
                    _StatusMessage(
                      quizInfo: quizInfo,
                      shimmerController: shimmerController,
                    ),
                    const SizedBox(height: 10),

                    // Action button
                    _ActionButton(
                      key: const Key('quiz-banner-action'),
                      quizInfo: quizInfo,
                      onTap: onActionTap,
                      actionIcon: actionIcon,
                      actionText: actionText,
                    ),
                    if (onRules != null || onWinners != null)
                      Center(
                        child: Wrap(
                          children: [
                            if (onRules case final rules?)
                              _link('quiz-banner-rules', 'Rules', rules),
                            if (onWinners case final winners?)
                              _link('quiz-banner-winners', 'Winners', winners),
                          ],
                        ),
                      ),
                  ],
                ),
              ),

              // Background decorative elements (positioned, won't affect size)
              Positioned.fill(
                child: IgnorePointer(
                  child: _BackgroundDecorations(colors: quizInfo.colors),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Background decorative elements
class _BackgroundDecorations extends StatelessWidget {
  final QuizColors colors;

  const _BackgroundDecorations({required this.colors});

  @override
  Widget build(BuildContext context) {
    return Stack(
      fit: StackFit.expand,
      clipBehavior: Clip.none,
      children: [
        // Top right circle
        Positioned(
          top: -50,
          right: -50,
          child: Container(
            width: 150,
            height: 150,
            decoration: BoxDecoration(
              shape: BoxShape.circle,
              color: Colors.white.withValues(alpha: 0.08),
            ),
          ),
        ),
        // Bottom left circle
        Positioned(
          bottom: -30,
          left: -30,
          child: Container(
            width: 100,
            height: 100,
            decoration: BoxDecoration(
              shape: BoxShape.circle,
              color: Colors.white.withValues(alpha: 0.05),
            ),
          ),
        ),
        // Geometric pattern
        Positioned(
          right: 20,
          bottom: 60,
          child: Transform.rotate(
            angle: math.pi / 6,
            child: Container(
              width: 60,
              height: 60,
              decoration: BoxDecoration(
                borderRadius: BorderRadius.circular(12),
                border: Border.all(
                  color: Colors.white.withValues(alpha: 0.1),
                  width: 2,
                ),
              ),
            ),
          ),
        ),
      ],
    );
  }
}

/// Top row with quiz type badge and mode
class _TopRow extends StatelessWidget {
  final QuizInfo quizInfo;
  final AnimationController shimmerController;

  const _TopRow({required this.quizInfo, required this.shimmerController});

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        // Quiz type badge
        Container(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
          decoration: BoxDecoration(
            color: Colors.white.withValues(alpha: 0.2),
            borderRadius: BorderRadius.circular(20),
            border: Border.all(
              color: Colors.white.withValues(alpha: 0.3),
              width: 1,
            ),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(
                quizInfo.isMegaQuiz ? Icons.emoji_events : Icons.star,
                color: Colors.white,
                size: 16,
              ),
              const SizedBox(width: 6),
              Text(
                quizInfo.isMegaQuiz ? 'MEGA QUIZ' : 'GRAND QUIZ',
                style: const TextStyle(
                  color: Colors.white,
                  fontSize: 11,
                  fontWeight: FontWeight.w700,
                  letterSpacing: 1.2,
                ),
              ),
            ],
          ),
        ),
        const SizedBox(width: 10),
        // Mode badge: the live pulse while live, else the mode (Live/UAT)
        if (quizInfo.isLive)
          _LivePulse(shimmerController: shimmerController)
        else if (quizInfo.mode.isNotEmpty)
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
            decoration: BoxDecoration(
              color: Colors.white.withValues(alpha: 0.15),
              borderRadius: BorderRadius.circular(20),
            ),
            child: Text(
              quizInfo.mode.toUpperCase(),
              style: const TextStyle(
                color: Colors.white,
                fontSize: 10,
                fontWeight: FontWeight.w700,
                letterSpacing: 0.8,
              ),
            ),
          ),
      ],
    );
  }
}

/// The episodes of a mega quiz: how far it has come, and each episode that may
/// be opened now opens its own prefilled form.
class _EpisodeProgress extends StatelessWidget {
  final QuizEpisodes episodes;
  final void Function(String url)? onOpen;

  const _EpisodeProgress({required this.episodes, required this.onOpen});

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          mainAxisAlignment: MainAxisAlignment.spaceBetween,
          children: [
            Text(
              'Episode Progress',
              style: TextStyle(
                color: Colors.white.withValues(alpha: 0.8),
                fontSize: 12,
                fontWeight: FontWeight.w600,
              ),
            ),
            Text(
              '${episodes.completedCount}/${episodes.total} completed',
              style: TextStyle(
                color: Colors.white.withValues(alpha: 0.8),
                fontSize: 12,
                fontWeight: FontWeight.w500,
              ),
            ),
          ],
        ),
        Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            for (var index = 0; index < episodes.total; index++)
              Expanded(
                child: _EpisodeMark(
                  number: index + 1,
                  episode: index < episodes.list.length
                      ? episodes.list[index]
                      : null,
                  onOpen: onOpen,
                ),
              ),
          ],
        ),
      ],
    );
  }
}

/// One episode of a mega quiz: a bar and its number, underlined when it opens.
class _EpisodeMark extends StatelessWidget {
  final int number;
  final QuizEpisode? episode;
  final void Function(String url)? onOpen;

  const _EpisodeMark({
    required this.number,
    required this.episode,
    required this.onOpen,
  });

  @override
  Widget build(BuildContext context) {
    final isLive = episode?.isLive ?? false;
    final url = episode?.participation?.formBaseUrl;
    final open = onOpen;
    final opens = open != null && url != null && url.isNotEmpty;
    // Tall enough to tap: a miss would open YouTube, as the card does.
    final mark = Padding(
      padding: const EdgeInsets.symmetric(horizontal: 3, vertical: 12),
      child: Column(
        children: [
          _bar(isEnded: episode?.isEnded ?? false, isLive: isLive),
          const SizedBox(height: 4),
          Text(
            'E$number',
            softWrap: false,
            overflow: TextOverflow.visible,
            style: TextStyle(
              color: opens || isLive
                  ? Colors.white
                  : Colors.white.withValues(alpha: 0.6),
              fontSize: opens ? 12 : 9,
              fontWeight: isLive ? FontWeight.w700 : FontWeight.w500,
              decoration: opens ? TextDecoration.underline : null,
              decorationColor: Colors.white,
            ),
          ),
        ],
      ),
    );
    if (!opens) return mark;
    return Semantics(
      button: true,
      label: 'Open the quiz of episode $number',
      excludeSemantics: true,
      onTap: () => open(url),
      child: Material(
        type: MaterialType.transparency,
        child: InkWell(onTap: () => open(url), child: mark),
      ),
    );
  }

  Widget _bar({required bool isEnded, required bool isLive}) {
    final alpha = switch ((isEnded, isLive)) {
      (true, _) => 1.0,
      (_, true) => 0.9,
      _ => 0.3,
    };
    return AnimatedContainer(
      duration: const Duration(milliseconds: 300),
      height: 8,
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(4),
        color: Colors.white.withValues(alpha: alpha),
        boxShadow: isLive
            ? [
                BoxShadow(
                  color: Colors.white.withValues(alpha: 0.5),
                  blurRadius: 8,
                  spreadRadius: 1,
                ),
              ]
            : null,
      ),
    );
  }
}

/// Status message with countdown or info
class _StatusMessage extends StatelessWidget {
  final QuizInfo quizInfo;
  final AnimationController shimmerController;

  const _StatusMessage({
    required this.quizInfo,
    required this.shimmerController,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(10),
      decoration: BoxDecoration(
        color: Colors.white.withValues(alpha: 0.15),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(
          color: Colors.white.withValues(alpha: 0.2),
          width: 1,
        ),
      ),
      child: Row(
        children: [
          Container(
            padding: const EdgeInsets.all(8),
            decoration: BoxDecoration(
              color: Colors.white.withValues(alpha: 0.2),
              borderRadius: BorderRadius.circular(8),
            ),
            child: Icon(_getStatusIcon(), color: Colors.white, size: 16),
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  _getStatusTitle(),
                  style: const TextStyle(
                    color: Colors.white,
                    fontSize: 12,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  _getStatusSubtitle(),
                  style: TextStyle(
                    color: Colors.white.withValues(alpha: 0.85),
                    fontSize: 10,
                    fontWeight: FontWeight.w500,
                  ),
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }

  IconData _getStatusIcon() {
    switch (quizInfo.status) {
      case 'registered':
        return Icons.check_circle;
      case 'live':
        return Icons.play_circle_fill;
      case 'upcoming':
        return Icons.schedule;
      case 'ended':
        return Icons.emoji_events;
      default:
        return Icons.info;
    }
  }

  String _getStatusTitle() {
    if (!quizInfo.canTakePart && quizInfo.isActive) return 'Quiz Information';
    switch (quizInfo.status) {
      case 'registered':
        return 'You\'re Registered! ✓';
      case 'live':
        return 'Quiz is LIVE Now! 🔴';
      case 'upcoming':
        return 'Registration Open';
      case 'ended':
        return 'Quiz Completed';
      default:
        return 'Quiz Information';
    }
  }

  String _getStatusSubtitle() {
    if (!quizInfo.canTakePart && quizInfo.isActive) {
      return 'You cannot take part in this quiz.';
    }
    // Use the message from API if available
    if (quizInfo.message.isNotEmpty) {
      // Truncate if too long
      return quizInfo.message.length > 100
          ? '${quizInfo.message.substring(0, 100)}...'
          : quizInfo.message;
    }

    switch (quizInfo.status) {
      case 'registered':
        return 'Watch the quiz live on YouTube';
      case 'live':
        return 'Tap to watch on YouTube';
      case 'upcoming':
        return 'Register now to participate';
      case 'ended':
        return 'Thank you for participating';
      default:
        return 'Stay tuned for updates';
    }
  }
}

/// Action button at the bottom
class _ActionButton extends StatelessWidget {
  final QuizInfo quizInfo;
  final VoidCallback onTap;
  final String actionText;
  final IconData actionIcon;

  const _ActionButton({
    super.key,
    required this.quizInfo,
    required this.onTap,
    required this.actionText,
    required this.actionIcon,
  });

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: double.infinity,
      child: ElevatedButton(
        onPressed: onTap,
        style: ElevatedButton.styleFrom(
          backgroundColor: Colors.white,
          foregroundColor: quizInfo.colors.primary,
          elevation: 0,
          padding: const EdgeInsets.symmetric(vertical: 12),
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(10),
          ),
        ),
        child: Row(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            Icon(actionIcon, size: 18),
            const SizedBox(width: 8),
            Text(
              actionText,
              style: const TextStyle(
                fontSize: 13,
                fontWeight: FontWeight.w700,
                letterSpacing: 0.3,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Animated live pulse indicator
class _LivePulse extends StatelessWidget {
  final AnimationController shimmerController;

  const _LivePulse({required this.shimmerController});

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: shimmerController,
      builder: (context, child) {
        final scale =
            1.0 + (math.sin(shimmerController.value * math.pi * 2) * 0.15);
        final opacity =
            0.5 + (math.sin(shimmerController.value * math.pi * 2) * 0.5);

        return Container(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
          decoration: BoxDecoration(
            color: Colors.red,
            borderRadius: BorderRadius.circular(12),
            boxShadow: [
              BoxShadow(
                color: Colors.red.withValues(alpha: opacity * 0.6),
                blurRadius: 12 * scale,
                spreadRadius: 2 * scale,
              ),
            ],
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Transform.scale(
                scale: scale,
                child: Container(
                  width: 8,
                  height: 8,
                  decoration: const BoxDecoration(
                    shape: BoxShape.circle,
                    color: Colors.white,
                  ),
                ),
              ),
              const SizedBox(width: 6),
              const Text(
                'LIVE',
                style: TextStyle(
                  color: Colors.white,
                  fontSize: 10,
                  fontWeight: FontWeight.w800,
                  letterSpacing: 1,
                ),
              ),
            ],
          ),
        );
      },
    );
  }
}
