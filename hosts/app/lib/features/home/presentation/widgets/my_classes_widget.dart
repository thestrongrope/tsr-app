import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/permissions/capabilities.dart';
import '../../../../core/permissions/capabilities_home.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../../core/widgets/widgets.dart';
import '../../../classes/models/class_model.dart';
import '../../../classes/providers/classes_provider.dart';
import 'class_video_guides.dart';

/// How many classes Home shows besides the ones the person teaches or is
/// class admin of, which always show; the Classes tab holds the rest.
const _homeClassLimit = 2;

/// Classes the person teaches, then manages, then attends; among the
/// attended ones a class they are class admin of comes first. Each kind keeps
/// the server's order: by level, then by the number in the code.
List<ClassModel> orderForHome(List<ClassModel> classes) => [
  ...classes.where((c) => c.isConducting),
  ...classes.where((c) => c.isManaging),
  ...classes.where((c) => c.isAttending && c.mcqAdmin),
  ...classes.where((c) => c.isAttending && !c.mcqAdmin),
];

/// The classes Home shows, in the given order: every responsible one, and
/// the others up to the limit.
List<ClassModel> classesOnHome(List<ClassModel> ordered) {
  final keptOthers = ordered
      .where((c) => !c.isResponsible)
      .take(_homeClassLimit)
      .toSet();
  return ordered
      .where((c) => c.isResponsible || keptOthers.contains(c))
      .toList();
}

String _kindLabel(ClassModel c) {
  if (c.isConducting) return 'Conducting';
  if (c.isManaging) return 'Managing';
  return 'Attending';
}

class MyClassesWidget extends ConsumerWidget {
  const MyClassesWidget({
    super.key,
    this.launch = ClassVideoGuides.openInBrowser,
  });

  /// Opens a how-to video outside the app; false when it could not be opened.
  final Future<bool> Function(Uri) launch;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final classesState = ref.watch(classesProvider);
    final capabilities = ref.watch(capabilitiesProvider);
    // Do not link to a Classes tab that is not there.
    final linksToClasses = capabilities.showClassesLinks;
    final seesAllVideos = capabilities.seesAllClassVideos;
    final ordered = orderForHome(classesState.classes ?? const []);
    final shown = classesOnHome(ordered);

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.symmetric(
            horizontal: AppTheme.screenPadding,
          ),
          child: AppSectionHeader(
            title: 'My Classes',
            actionLabel: linksToClasses && ordered.length > shown.length
                ? 'View all'
                : null,
            onAction: () => context.go('/classes'),
          ),
        ),
        const SizedBox(height: 12),
        // The videos go to whoever conducts a class, to an attendee who is MCQ
        // admin of one, and to a super admin.
        if (seesAllVideos ||
            ordered.any((c) => c.isConducting || c.mcqAdmin)) ...[
          Padding(
            padding: const EdgeInsets.symmetric(
              horizontal: AppTheme.screenPadding,
            ),
            child: Align(
              alignment: Alignment.centerLeft,
              child: ClassVideoGuides(
                launch: launch,
                showClassAdminTour:
                    seesAllVideos || ordered.any((c) => c.mcqAdmin),
              ),
            ),
          ),
          const SizedBox(height: 12),
        ],
        if (classesState.isLoading)
          const Padding(
            padding: EdgeInsets.symmetric(horizontal: AppTheme.screenPadding),
            child: Column(
              children: [
                SkeletonBox(height: 80),
                SizedBox(height: 12),
                SkeletonBox(height: 80),
              ],
            ),
          )
        else if (classesState.error != null)
          AppErrorView(
            error: classesState.error!,
            compact: true,
            onRetry: () => ref.read(classesProvider.notifier).refresh(),
          )
        else if (!classesState.hasClasses)
          Padding(
            padding: const EdgeInsets.symmetric(
              horizontal: AppTheme.screenPadding,
            ),
            child: AppEmptySection(
              icon: Icons.school_outlined,
              message: 'No Classes Yet',
              actionLabel: linksToClasses ? 'See classes' : null,
              onAction: linksToClasses ? () => context.go('/classes') : null,
            ),
          )
        else
          ListView.separated(
            padding: const EdgeInsets.symmetric(
              horizontal: AppTheme.screenPadding,
            ),
            shrinkWrap: true,
            physics: const NeverScrollableScrollPhysics(),
            itemCount: shown.length,
            separatorBuilder: (context, index) => const SizedBox(height: 12),
            itemBuilder: (context, index) {
              final classModel = shown[index];
              // A label opens each kind, so a kind the person lacks has none.
              final opensKind =
                  index == 0 ||
                  _kindLabel(shown[index - 1]) != _kindLabel(classModel);
              final card = _ClassCard(
                classModel: classModel,
                onTap: () {
                  ref.read(selectedClassIdProvider.notifier).state =
                      classModel.id;
                  // Open the class page directly instead of the list.
                  context.push('/classes/${classModel.id}/dashboard');
                },
                onGuide: () => context.push('/classes/${classModel.id}/guide'),
              );
              if (!opensKind) return card;
              return Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Padding(
                    padding: const EdgeInsets.only(bottom: 6),
                    child: Text(
                      _kindLabel(classModel),
                      style: Theme.of(context).textTheme.labelMedium?.copyWith(
                        fontWeight: FontWeight.bold,
                        color: AppTheme.mediumText,
                      ),
                    ),
                  ),
                  card,
                ],
              );
            },
          ),
      ],
    );
  }
}

class _ClassCard extends StatelessWidget {
  final ClassModel classModel;
  final VoidCallback onTap;
  final VoidCallback onGuide;

  const _ClassCard({
    required this.classModel,
    required this.onTap,
    required this.onGuide,
  });

  @override
  Widget build(BuildContext context) {
    final levelDisplay = classModel.levelName ?? 'Level ${classModel.level}';
    final codeDisplay = classModel.code;

    return Container(
      decoration: BoxDecoration(
        color: Colors.white,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: AppTheme.dividerColor),
        boxShadow: [
          BoxShadow(
            color: Colors.black.withValues(alpha: 0.05),
            blurRadius: 10,
            offset: const Offset(0, 2),
          ),
        ],
      ),
      child: Material(
        color: Colors.transparent,
        borderRadius: BorderRadius.circular(16),
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(16),
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              children: [
                Row(
                  children: [
                    Container(
                      padding: const EdgeInsets.all(12),
                      decoration: BoxDecoration(
                        color: AppTheme.primaryGreen.withValues(alpha: 0.1),
                        borderRadius: BorderRadius.circular(12),
                      ),
                      child: const Icon(
                        Icons.auto_stories_rounded,
                        color: AppTheme.primaryGreen,
                        size: 24,
                      ),
                    ),
                    const SizedBox(width: 16),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Row(
                            children: [
                              Flexible(
                                child: Text(
                                  levelDisplay,
                                  style: Theme.of(context).textTheme.titleMedium
                                      ?.copyWith(
                                        fontWeight: FontWeight.bold,
                                        color: AppTheme.darkText,
                                      ),
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                ),
                              ),
                              if (codeDisplay.isNotEmpty) ...[
                                const SizedBox(width: 8),
                                Container(
                                  padding: const EdgeInsets.symmetric(
                                    horizontal: 8,
                                    vertical: 2,
                                  ),
                                  decoration: BoxDecoration(
                                    color: AppTheme.primaryGreen.withValues(
                                      alpha: 0.1,
                                    ),
                                    borderRadius: BorderRadius.circular(6),
                                  ),
                                  child: Text(
                                    codeDisplay,
                                    style: Theme.of(context)
                                        .textTheme
                                        .labelSmall
                                        ?.copyWith(
                                          fontWeight: FontWeight.bold,
                                          color: AppTheme.primaryGreen,
                                        ),
                                  ),
                                ),
                              ],
                            ],
                          ),
                          const SizedBox(height: 4),
                          Row(
                            children: [
                              Icon(
                                Icons.person_outline,
                                size: 14,
                                color: AppTheme.mediumText,
                              ),
                              const SizedBox(width: 4),
                              Expanded(
                                child: Text(
                                  classModel.teacherName ?? 'Teacher',
                                  style: Theme.of(context).textTheme.bodySmall
                                      ?.copyWith(color: AppTheme.mediumText),
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                ),
                              ),
                            ],
                          ),
                        ],
                      ),
                    ),
                    const Icon(
                      Icons.arrow_forward_ios,
                      size: 16,
                      color: AppTheme.lightText,
                    ),
                  ],
                ),
                Align(
                  alignment: Alignment.centerRight,
                  child: Tooltip(
                    message: 'Read the level guide',
                    child: TextButton.icon(
                      key: ValueKey('home-class-guide-${classModel.id}'),
                      style: TextButton.styleFrom(
                        minimumSize: const Size(48, 48),
                      ),
                      onPressed: onGuide,
                      icon: const Icon(Icons.auto_stories_outlined, size: 18),
                      label: const Text('Guide'),
                    ),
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
