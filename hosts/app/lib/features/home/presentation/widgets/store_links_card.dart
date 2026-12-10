import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/theme/app_theme.dart';
import '../../../../core/version/store_links.dart';
import '../../../../core/widgets/app_surface_card.dart';
import '../../../search/providers/search_provider.dart';

/// "Get the mobile app", on the web build only. Draws nothing while the
/// addresses load, when the request fails and when no address is usable, so it
/// never delays or disturbs Home.
class StoreLinksCard extends ConsumerWidget {
  const StoreLinksCard({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final links = ref.watch(storeLinksProvider).asData?.value ?? const [];
    if (links.isEmpty) return const SizedBox.shrink();

    final launch = ref.watch(externalLauncherProvider);
    return Padding(
      padding: const EdgeInsets.only(
        left: AppTheme.screenPadding,
        right: AppTheme.screenPadding,
        top: 12,
      ),
      // Full width, like the Home cards around it (Home centres its column).
      child: SizedBox(
        width: double.infinity,
        child: AppSurfaceCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Get the mobile app',
                style: Theme.of(
                  context,
                ).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold),
              ),
              const SizedBox(height: 12),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final link in links)
                    OutlinedButton.icon(
                      onPressed: () => launch(link.url),
                      icon: Icon(link.icon),
                      label: Text(link.label),
                    ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}
