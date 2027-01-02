import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report_list.dart';
import 'package:the_strong_rope/features/search/destinations.dart';
import 'package:the_strong_rope/features/search/models/search_result.dart';

// The Screens and Reports a person can search for (#557): a built-in list,
// each entry gated by the permission that opens it, as the Manage tab is.

Capabilities _holds(List<String> permissions) => Capabilities.of(
  payload: PermissionsPayload(
    version: 4,
    permissions: permissions,
    scopes: const PermissionScopes(gender: 1),
    issuedAt: '',
  ),
  classes: null,
);

/// What a signed-in member finds.
List<SearchResult> _find(String query, Capabilities capabilities) =>
    matchDestinations(query, capabilities, signedIn: true);

List<String> _titles(List<SearchResult> results) =>
    results.map((r) => r.title).toList();

void main() {
  searchCoversTheLinkedScreens();
  quizAdminIsFoundOnlyByAQuizAdmin();

  test('Teams is found only by whoever manages teams (issue 200)', () {
    final may = _find('teams', _holds(['teams:manage:ladies']));

    expect(_titles(may), ['Teams']);
    expect(may.single.target, AppRoutes.adminTeams);
    expect(_find('teams', _holds(['reports:read:all'])), isEmpty);
  });

  test('registrations are found only by whoever may read them', () {
    final may = _find('regis', _holds(['registrations:read:gender']));
    final mayNot = _find('regis', _holds(['reports:read:gender']));

    expect(_titles(may), ['Registrations', 'Registrations']);
    expect(may.map((r) => r.kind).toSet(), {SearchKind.destination});
    expect(may.map((r) => r.target), [
      AppRoutes.adminPlaceRegistrants,
      AppRoutes.adminRegistrations,
    ]);
    expect(mayNot, isEmpty);
  });

  test('everyday words lead to the page that places registrants, first', () {
    final may = _holds(['registrations:read:gender', 'reports:read:gender']);
    for (final words in const [
      'new students',
      'new student',
      'student registrations',
      'student registration',
      'registrations of new students',
      'waiting list',
      'students waiting',
      'place students',
      'class requests',
      'admissions',
    ]) {
      final found = _find(words, may);
      expect(found, isNotEmpty, reason: words);
      expect(
        found.first.target,
        AppRoutes.adminPlaceRegistrants,
        reason: words,
      );
    }
  });

  test('everyday words find the other tools and reports', () {
    final may = _holds([
      'reports:read:all',
      'students:transfer:all',
      'teachers:read:all',
      'class-access:manage:all',
      'members:enrol-by-token:all',
      'permissions:manage:all',
      'mcqs:copy:all',
    ]);
    const first = {
      'move students': AppRoutes.adminTransfers,
      'change class': AppRoutes.adminTransfers,
      'coordinators': AppRoutes.adminClassAccess,
      'add a student': AppRoutes.adminEnrolByToken,
      'teacher training': AppRoutes.adminTeachers,
      'user rights': AppRoutes.adminPermissions,
      'student attendance': AppRoutes.adminStudentPerformance,
      'pending forms': AppRoutes.adminPendingReport,
      'mcq results': AppRoutes.adminMcqSummary,
    };
    for (final MapEntry(key: words, value: route) in first.entries) {
      final found = _find(words, may);
      expect(found, isNotEmpty, reason: words);
      expect(found.first.target, route, reason: words);
    }
  });

  test('TC-REP-R58-04 the words that found a replaced report find the saved '
      'one', () {
    final may = _holds(['reports:read:all']);
    final listed = savedReportDestinations([
      SavedReportGroup(
        title: 'Class reports (new)',
        reports: [
          for (final key in AppRoutes.replacedReports.values)
            SavedReportEntry(key: key, title: 'Saved $key', description: ''),
        ],
      ),
    ]);
    const finds = {
      'week by week': 'weekly',
      'weekly report': 'weekly',
      'summary of classes': 'class-summary',
      'subject conduction': 'subjects-taught',
      'topics': 'subjects-taught',
      'standard mcqs': 'mcq-adherence',
      'mcq adherence': 'mcq-adherence',
      'active teachers': 'active-teachers',
      'who is teaching': 'active-teachers',
    };
    for (final MapEntry(key: words, value: key) in finds.entries) {
      final found = matchDestinations(
        words,
        may,
        signedIn: true,
        listed: listed,
      );
      expect(
        found.map((r) => r.target),
        contains(AppRoutes.adminSavedReportPath(key)),
        reason: words,
      );
      expect(
        found.where((r) => AppRoutes.replacedReports.containsKey(r.target)),
        isEmpty,
        reason: words,
      );
    }
    for (final d in listed) {
      for (final k in d.keywords) {
        expect(k, k.toLowerCase(), reason: d.title);
      }
    }
  });

  test('keywords are written in lower case, as they are compared', () {
    for (final d in searchDestinations) {
      for (final k in d.keywords) {
        expect(k, k.toLowerCase(), reason: d.title);
      }
    }
  });

  test('a title is listed before a keyword', () {
    final found = _find(
      'registration',
      _holds(['registrations:read:all', 'notifications:send:all']),
    );

    expect(_titles(found), ['Registrations', 'Registrations', 'Class events']);
  });

  test('every word must be found, and small words alone find nothing', () {
    final may = _holds(['registrations:read:all', 'reports:read:all']);

    expect(_find('registrations zebra', may), isEmpty);
    expect(_find('of the', may), isEmpty);
    expect(_find('student registrations', _holds(const [])), isEmpty);
  });

  test('a reports holder finds the reports but not the Manage-only tools', () {
    final payload = _holds(['reports:read:gender']);

    expect(
      _titles(_find('conduction', payload)),
      contains('Conduction Report'),
    );
    expect(_find('donors', payload), isEmpty);
    expect(_find('transfers', payload), isEmpty);
  });

  test(
    'nothing is found without a payload or for a query under two letters',
    () {
      expect(_find('regis', const Capabilities.none()), isEmpty);
      expect(_find('r', _holds(['reports:read:all'])), isEmpty);
      expect(_find('', _holds(['reports:read:all'])), isEmpty);
    },
  );

  test('keywords match as well as titles, in any case', () {
    final payload = _holds(['donors:read:all']);

    expect(_titles(_find('DONORS', payload)), ['Donors']);
  });

  test('the Quran leaderboard has a permission of its own', () {
    final reportsOnly = _holds(['reports:read:gender']);
    final leaderboard = _holds([
      'reports:read:gender',
      'quran-leaderboard:read:gender',
    ]);

    expect(_find('quran', reportsOnly), isEmpty);
    expect(_titles(_find('quran', leaderboard)), ['Quran Leaderboard']);
  });

  test('every entry opens a route the app really has', () {
    final real = <String>{
      AppRoutes.adminThisWeek,
      AppRoutes.adminClassEvents,
      AppRoutes.adminFeedback,
      AppRoutes.adminSearchReport,
      AppRoutes.adminStandardMcqs,
      AppRoutes.mcqReviews,
      AppRoutes.adminMcqCopy,
      AppRoutes.adminQuiz,
      AppRoutes.adminClassAccess,
      AppRoutes.adminEnrolByToken,
      AppRoutes.adminTeams,
      AppRoutes.adminStudentMatrix,
      AppRoutes.adminNotifications,
      AppRoutes.adminSyllabus,
      AppRoutes.adminReports,
      AppRoutes.adminDeactivatedClasses,
      AppRoutes.adminSyllabusCopies,
      AppRoutes.adminClassesMissingDetails,
      AppRoutes.adminTransfers,
      AppRoutes.adminTeachers,
      AppRoutes.adminWhatsappReminders,
      AppRoutes.adminDonors,
      AppRoutes.adminParentLinks,
      AppRoutes.adminPlaceRegistrants,
      AppRoutes.adminDeletionRequests,
      AppRoutes.adminGuides,
      AppRoutes.adminAccessLog,
      AppRoutes.adminPermissions,
      AppRoutes.adminConductionReport,
      AppRoutes.adminStudentPerformance,
      AppRoutes.adminTsrReport,
      AppRoutes.adminPendingReport,
      AppRoutes.adminClassSessions,
      AppRoutes.adminMcqSummary,
      AppRoutes.adminQuranLeaderboard,
      AppRoutes.adminRegistrations,
      AppRoutes.profile,
      AppRoutes.myChildren,
      AppRoutes.myParents,
      AppRoutes.notifications,
      AppRoutes.about,
      AppRoutes.accreditation,
      AppRoutes.contact,
      AppRoutes.sendFeedback,
      AppRoutes.myFeedback,
      AppRoutes.eventCalendar,
      AppRoutes.myClassAlerts,
      AppConstants.donateUrl,
    };

    for (final destination in searchDestinations) {
      expect(real, contains(destination.route), reason: destination.title);
    }
    // Two screens may share a name (Notifications); the subtitle tells them apart.
    expect(
      searchDestinations.map((d) => '${d.subtitle} ${d.title}').toSet().length,
      searchDestinations.length,
    );
  });

  test('a member with no admin permission finds the Me screens', () {
    final member = _holds(const []);

    final feedback = _find('feedback', member);
    expect(_titles(feedback), ['Send feedback', 'My feedback']);
    expect(feedback.map((d) => d.subtitle), everyElement('Me'));
    expect(feedback.map((d) => d.target), [
      AppRoutes.sendFeedback,
      AppRoutes.myFeedback,
    ]);

    expect(_titles(_find('profile', member)), ['Profile']);
    expect(_titles(_find('children', member)), ['My Children']);
    expect(_titles(_find('contact', member)), ['Contact']);
    expect(_titles(_find('accredit', member)), ['Accreditation']);
    expect(_titles(_find('about', member)), ['About']);
    expect(_titles(_find('notif', member)), ['Notifications']);
  });

  test(
    'a member finds the Calendar and their class alerts, a guest neither',
    () {
      final member = _holds(const []);

      for (final word in ['calendar', 'hijri', 'islamic date', 'events']) {
        expect(
          _find(word, member).map((d) => d.target),
          contains(AppRoutes.eventCalendar),
          reason: word,
        );
      }
      expect(_find('class alerts', member).map((d) => d.target), [
        AppRoutes.myClassAlerts,
      ]);
      for (final destination in searchDestinations) {
        if (destination.subtitle == 'Home') {
          expect(destination.signedInOnly, isTrue, reason: destination.title);
        }
      }
    },
  );

  test('Donate is found as a contribution and opens the donation page', () {
    final member = _holds(const []);

    for (final word in ['donate', 'contribution', 'donation']) {
      final found = _find(word, member);
      expect(_titles(found), ['Donate'], reason: word);
      expect(found.single.target, AppConstants.donateUrl, reason: word);
    }
    expect(AppConstants.donateUrl, startsWith('https://'));
  });

  test('a guest finds the public pages but not a member\'s own screens', () {
    List<SearchResult> guest(String query) =>
        matchDestinations(query, _holds(const []), signedIn: false);

    expect(_titles(guest('about')), ['About']);
    expect(_titles(guest('contact')), ['Contact']);
    expect(_titles(guest('accredit')), ['Accreditation']);
    expect(_titles(guest('donate')), ['Donate']);
    expect(guest('feedback'), isEmpty);
    expect(guest('profile'), isEmpty);
    expect(guest('children'), isEmpty);
    expect(guest('notif'), isEmpty);
  });

  test('My Parents is found only by a member who may manage their parents', () {
    final may = _holds(['parents:manage:self']);
    final mayNot = _holds(const []);

    expect(_titles(_find('parents', may)), ['My Parents']);
    // The nearest screen they do have; My Parents itself stays hidden.
    expect(_titles(_find('parents', mayNot)), ['My Children']);
  });

  test('a broadcaster finds both Notifications screens, told apart', () {
    final found = _find(
      'notifications',
      _holds(['notifications:broadcast:all']),
    );

    expect(found.map((r) => '${r.subtitle} ${r.title}').toSet(), {
      'Manage Notifications',
      'Me Notifications',
    });
  });

  test('a superuser finds a report and a tool by a part of the name', () {
    final payload = _holds([
      'reports:read:all',
      'registrations:read:all',
      'quran-leaderboard:read:all',
      'teachers:read:all',
      'guides:manage:all',
    ]);

    expect(_titles(_find('teach', payload)), contains('Teachers'));
    expect(_titles(_find('conduct', payload)), contains('Conduction Report'));
    expect(_titles(_find('guide', payload)), ['Guides']);
  });
}

// Every screen the Manage tab and the reports list link to must be in the
// search list, or search silently lacks it (Quiz admin and Update MCQs were
// missing until 10 Dec 2026).
void searchCoversTheLinkedScreens() {
  final linked = RegExp(r'route: AppRoutes\.(\w+),');
  final listed = File(
    'lib/features/search/destinations.dart',
  ).readAsStringSync();

  for (final path in const [
    'lib/features/admin/screens/admin_screen.dart',
    'lib/features/reports/screens/reports_screen.dart',
  ]) {
    final source = File(path).readAsStringSync();
    for (final match in linked.allMatches(source)) {
      final route = match.group(1)!;
      // The reports list itself is a Manage tile and a search entry already.
      test('search lists AppRoutes.$route, linked from $path', () {
        expect(listed, contains('route: AppRoutes.$route,'));
      });
    }
  }
}

void quizAdminIsFoundOnlyByAQuizAdmin() {
  test('Quiz admin is found only by whoever holds quiz:admin', () {
    final may = _find('quiz admin', _holds(['quiz:admin:all']));
    final mayNot = _find('quiz admin', _holds(['reports:read:all']));

    expect(_titles(may), ['Quiz admin']);
    expect(may.single.target, AppRoutes.adminQuiz);
    expect(mayNot, isEmpty);
  });

  test('Standard MCQs is found by "mcq updates", only with its permission', () {
    final may = _find('mcq updates', _holds(['standard-mcqs:update:all']));
    final mayNot = _find('mcq updates', _holds(['reports:read:all']));

    expect(_titles(may), ['Standard MCQs']);
    expect(mayNot, isEmpty);
  });
}
