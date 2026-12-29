import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../../core/router/route_config.dart';

/// The app bar's way to Home when a quiz page is the only screen, as after a
/// link that asked for sign-in; null leaves the usual back button.
Widget? quizHomeButton(BuildContext context) => Navigator.canPop(context)
    ? null
    : IconButton(
        tooltip: 'Home',
        icon: const Icon(Icons.home_outlined),
        onPressed: () => context.go(AppRoutes.home),
      );
