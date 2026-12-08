import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/quiz_stats_screen.dart';

/// Persona journey: the super admin opens the quiz statistics from the Quiz
/// admin screen, sees the city table, opens a city's members and goes back
/// (QSTATS-R1, R5).
///
/// Relies on db/synthetic/patrol-quiz-stats.sql, which tools/patrol-lane.sh
/// reset-personas loads: a scoreboard of three invented members of
/// "Mumbai, India". Reads only: the stats screens write nothing, and the
/// journey taps no action of the Quiz admin screen but "View stats".
const _city = 'Mumbai, India';

void main() {
  patrolAppTest('super admin opens the quiz stats and a city\'s members', (
    $,
  ) async {
    await signInAs($, Persona.superAdmin);
    final admin = AdminSurfaceScreenObject($);
    final stats = QuizStatsScreenObject($);
    await refreshHome($);

    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.quizAdminCard.scrollTo();
    await admin.quizAdminCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.quizAdminTitle.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );

    await stats.viewStats.scrollTo();
    await stats.viewStats.tap();
    await stats.title.waitUntilVisible(timeout: const Duration(seconds: 30));
    await stats.participantsRow.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );

    // The seeded city, tapped from the table.
    await stats.cityRow(_city).waitUntilVisible();
    await stats.cityRow(_city).tap();
    await stats
        .memberTitle(_city)
        .waitUntilVisible(timeout: const Duration(seconds: 30));
    await stats.tokenLines.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );
    expect(stats.tokenLines.evaluate().length, 3);

    await $(BackButton).tap();
    await stats.title.waitUntilVisible(timeout: const Duration(seconds: 30));
    await $(BackButton).tap();
    await admin.quizAdminTitle.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );
  });
}
