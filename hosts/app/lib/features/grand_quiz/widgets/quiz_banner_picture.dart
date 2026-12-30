import 'package:flutter/material.dart';

import '../../../core/constants/app_constants.dart';

/// A quiz's banner, from its public address on the API. Shown whole and never
/// cut, at most a quarter as high as it is wide (the 4:1 shape it is made for).
/// A banner that cannot be loaded leaves nothing in its place.
class QuizBannerPicture extends StatelessWidget {
  const QuizBannerPicture({super.key, required this.path});

  final String path;

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, constraints) => ConstrainedBox(
      constraints: BoxConstraints(maxHeight: constraints.maxWidth / 4),
      child: Image.network(
        '${AppConstants.baseUrl}$path',
        width: double.infinity,
        fit: BoxFit.contain,
        semanticLabel: 'Quiz banner',
        errorBuilder: (context, error, stack) => const SizedBox.shrink(),
      ),
    ),
  );
}
